function createFriends({ db, integer, ApiError }) {
  db.exec(`
    CREATE TABLE IF NOT EXISTS friendships (
      low_gsn INTEGER NOT NULL REFERENCES accounts(gsn) ON DELETE CASCADE,
      high_gsn INTEGER NOT NULL REFERENCES accounts(gsn) ON DELETE CASCADE,
      requested_by INTEGER NOT NULL,
      requested_at INTEGER NOT NULL,
      accepted_at INTEGER,
      PRIMARY KEY (low_gsn, high_gsn),
      CHECK (low_gsn < high_gsn),
      CHECK (requested_by IN (low_gsn, high_gsn)),
      CHECK (accepted_at IS NULL OR accepted_at >= requested_at)
    );
    CREATE INDEX IF NOT EXISTS friendships_high ON friendships (high_gsn, low_gsn);
    CREATE TABLE IF NOT EXISTS friend_blocks (
      owner_gsn INTEGER NOT NULL REFERENCES accounts(gsn) ON DELETE CASCADE,
      blocked_gsn INTEGER NOT NULL REFERENCES accounts(gsn) ON DELETE CASCADE,
      blocked_at INTEGER NOT NULL,
      PRIMARY KEY (owner_gsn, blocked_gsn),
      CHECK (owner_gsn <> blocked_gsn)
    );
  `);

  // One row per unordered pair. Pending direction is relative to the viewer.
  const relationship = db.prepare(`
    SELECT requested_by, requested_at, accepted_at FROM friendships WHERE low_gsn = ? AND high_gsn = ?
  `);
  const profile = db.prepare(`
    SELECT state_json FROM accounts WHERE gsn = ? AND tutorial_completed = 1
    AND NOT EXISTS (
      SELECT 1 FROM friend_blocks WHERE (owner_gsn = ? AND blocked_gsn = ?)
        OR (owner_gsn = ? AND blocked_gsn = ?)
    )
  `);

  const visiblePeers = `
    FROM friendships f JOIN accounts a ON a.gsn =
      CASE WHEN f.low_gsn = :viewer THEN f.high_gsn ELSE f.low_gsn END
    WHERE (f.low_gsn = :viewer OR f.high_gsn = :viewer) AND a.tutorial_completed = 1
      AND NOT EXISTS (SELECT 1 FROM friend_blocks WHERE
        (owner_gsn = :viewer AND blocked_gsn = a.gsn) OR (owner_gsn = a.gsn AND blocked_gsn = :viewer))
  `;
  const peerNames = `SELECT a.gsn, json_extract(a.state_json, '$.user_info.nickname') AS nickname ${visiblePeers}`;
  const incoming = db.prepare(`${peerNames}
    AND f.accepted_at IS NULL AND f.requested_by <> :viewer
    ORDER BY f.requested_at DESC, f.requested_by
  `);
  const acceptedOrder = 'AND f.accepted_at IS NOT NULL ORDER BY nickname COLLATE NOCASE, a.gsn';
  const accepted = db.prepare(`${peerNames} ${acceptedOrder}`);
  const friendCards = db.prepare(`SELECT a.gsn, json_extract(a.state_json, '$.user_info.nickname') AS nickname,
    json_extract(a.state_json, '$.user_info.rep_hero') AS rep_hero,
    json_extract(a.state_json, '$.user_info.trophy_sum') AS trophy_sum
    ${visiblePeers} ${acceptedOrder}`);
  const presencePeers = db.prepare(`SELECT a.gsn ${visiblePeers} AND f.accepted_at IS NOT NULL
    AND EXISTS (SELECT 1 FROM accounts WHERE gsn = :viewer AND tutorial_completed = 1)`);
  const count = db.prepare(`SELECT count(*) AS total FROM friendships
    WHERE (low_gsn = ? OR high_gsn = ?) AND accepted_at IS NOT NULL`);
  const send = db.prepare(`INSERT INTO friendships (low_gsn, high_gsn, requested_by, requested_at)
    VALUES (?, ?, ?, ?)`);
  const accept = db.prepare(`UPDATE friendships SET accepted_at = max(requested_at, ?)
    WHERE low_gsn = ? AND high_gsn = ?`);
  const remove = db.prepare('DELETE FROM friendships WHERE low_gsn = ? AND high_gsn = ?');
  const deliver = db.prepare(`INSERT INTO mailbox
    (gsn, delivery_key, title, contents, sent_at, expires_at, attachments_json)
    VALUES (?, ?, ?, ?, ?, ?, '[]')`);
  const retire = db.prepare(`UPDATE mailbox SET deleted_at = ?
    WHERE gsn = ? AND delivery_key = ? AND deleted_at IS NULL`);

  function requestKey(sender, timestamp) {
    return `friend-request:${sender}:${timestamp}`;
  }

  function mailFields(row) {
    const request = /^friend-request:(\d+):(\d+)$/.exec(row.delivery_key);
    return request ? { friend_gsn: request[1], requested_at: request[2] } : {};
  }

  function peers(account, query) {
    if (!account.tutorial_completed) throw new ApiError(4003, 'Complete the tutorial before using friends.');
    return query.all({ viewer: account.gsn }).map(row => ({ ...row, gsn: String(row.gsn) }));
  }

  function playerProfile(account, fields) {
    if (!account.tutorial_completed) throw new ApiError(4003, 'Complete the tutorial before viewing profiles.');
    const viewer = account.gsn;
    const target = integer(fields, 'target_gsn', 1, Number.MAX_SAFE_INTEGER);
    const row = profile.get(target, viewer, target, target, viewer);
    if (!row) throw new ApiError(4004, 'Player not found.');
    const { user_info: user, heroes } = JSON.parse(row.state_json);
    const pair = relationship.get(Math.min(viewer, target), Math.max(viewer, target));
    let status = viewer === target ? 'self' : 'none';
    if (pair) {
      if (pair.accepted_at !== null) status = 'friends';
      else status = pair.requested_by === viewer ? 'outgoing' : 'incoming';
    }
    return {
      gsn: String(target), nickname: user.nickname, rep_hero: user.rep_hero,
      level: user.level, grade: user.grade, trophy_sum: user.trophy_sum,
      trophy_max: user.trophy_max, win_sum: user.win_sum, hero_count: String(heroes.length),
      friend_status: status,
      ...(pair && pair.accepted_at === null ? { requested_at: String(pair.requested_at) } : {}),
    };
  }

  function change(account, fields, now, seq) {
    const current = playerProfile(account, fields);
    const viewer = account.gsn;
    const target = Number(current.gsn);
    const low = Math.min(viewer, target);
    const high = Math.max(viewer, target);
    const { action } = fields;
    if (!['send', 'accept', 'decline', 'cancel'].includes(action) || viewer === target)
      throw new ApiError(4000, 'Invalid friend request.');
    const expected = action === 'send' ? 'none' : action === 'cancel' ? 'outgoing' : 'incoming';
    if (current.friend_status !== expected || (action !== 'send' && current.requested_at !== fields.requested_at))
      throw new ApiError(4090, 'Friend request changed. Reopen the profile.');
    if (action === 'send' || action === 'accept') {
      if (count.get(viewer, viewer).total >= 100 || count.get(target, target).total >= 100)
        throw new ApiError(4091, 'Friend list is full.');
      if (action === 'send') {
        if (incoming.all({ viewer: target }).length >= 30) throw new ApiError(4092, 'Friend request inbox is full.');
        send.run(low, high, viewer, now);
      } else {
        accept.run(now, low, high);
      }
    } else {
      remove.run(low, high);
    }
    const changed = [];
    if (action !== 'send') {
      const recipient = action === 'cancel' ? target : viewer;
      const sender = action === 'cancel' ? viewer : target;
      retire.run(now, recipient, requestKey(sender, current.requested_at));
      changed.push(recipient);
    }
    if (action === 'send' || action === 'accept') {
      const name = JSON.parse(account.state_json).user_info.nickname.replace(/[<>]/g, '');
      if (action === 'send') {
        // Pending requests have no deadline. The legacy mailbox requires a date.
        deliver.run(target, requestKey(viewer, now), 'Friend Request',
          `${name} (#${viewer}) sent you a friend request.`, now, Date.UTC(2099, 0, 1));
      } else {
        deliver.run(target, `friend-accepted:${seq}`, 'Friend Request Accepted',
          `${name} (#${viewer}) accepted your friend request.`, now, now + 7 * 86400000);
      }
      changed.push(target);
    }
    return changed;
  }

  return {
    playerProfile, change, mailFields,
    presencePeers: viewer => presencePeers.all({ viewer }).map(row => String(row.gsn)),
    inbox: account => ({ requests: peers(account, incoming) }),
    list: (account, details) => ({ friends: peers(account, details ? friendCards : accepted) }),
  };
}

module.exports = { createFriends };
