const { randomInt, randomUUID } = require('node:crypto');

const sizes = new Map([['1v1', 1], ['2v2', 2], ['3v3', 3], ['3vAI', 3]]);

function createPrivateRooms(api, config, queueFor, startBattle, playerSocket) {
  const lobbies = new Map();

  function dismiss(invite, reason) {
    if (!invite || invite.target.data.invite !== invite) return;
    clearTimeout(invite.timer);
    invite.lobby.invites.delete(invite);
    delete invite.target.data.invite;
    if (invite.target.connected && reason !== 'joined')
      invite.target.emit('MATCH_PRIVATE_INVITE_END', { invite_id: invite.id, reason });
  }

  function available(target) {
    return target?.connected && target.data.roomInvites && !target.data.invite && !target.data.lobby
      && !target.data.roomid && !queueFor(target) && !api.inSolo(target.data.gsn);
  }

  function close(lobby) {
    for (const invite of lobby.invites) dismiss(invite, 'closed');
    clearTimeout(lobby.timer);
    lobbies.delete(lobby.code);
    for (const entry of lobby.entries) delete entry.socket.data.lobby;
  }

  function canStart(lobby) {
    return lobby.entries.length === lobby.capacity && lobby.entries.every((p, i) => !i || p.ready);
  }

  function publish(lobby) {
    if (lobby.entries.length === lobby.capacity) {
      for (const invite of lobby.invites) dismiss(invite, 'full');
    }
    const state = {
      code: lobby.code, channelno: lobby.channelno, format: lobby.format, can_start: canStart(lobby),
      players: lobby.entries.map(({ player, side, ready }) => ({
        gsn: player.gsn, nickname: player.nickname, char_id: player.char_id, side, ready,
      })),
    };
    for (const entry of lobby.entries) entry.socket.emit('MATCH_PRIVATE_STATE', state);
  }

  function leave(socket) {
    const lobby = socket.data.lobby;
    if (!lobby) return;
    for (const invite of lobby.invites) if (invite.sender === socket) dismiss(invite, 'left');
    delete socket.data.lobby;
    lobby.entries = lobby.entries.filter(p => p.socket !== socket);
    if (!lobby.entries.length) return close(lobby);
    // The first remaining member inherits the lobby, not necessarily team A.
    lobby.entries[0].ready = false;
    publish(lobby);
  }

  return function register(socket) {
    const dismissInvite = () => dismiss(socket.data.invite, 'busy');
    socket.once('disconnect', () => {
      dismissInvite();
      leave(socket);
    });
    const error = message => socket.emit('MATCH_PRIVATE_ERROR', { message });
    socket.on('MATCH_PRIVATE', request => {
      const action = request?.action;
      let lobby = socket.data.lobby;
      if (action === 'decline') {
        if (socket.data.invite?.id === request.invite_id) dismiss(socket.data.invite, 'declined');
        return;
      }
      if (action === 'leave') {
        if (!lobby || request.code !== lobby.code) return error('Room is no longer available.');
        leave(socket);
        return socket.emit('MATCH_PRIVATE_CLOSED', { code: request.code, reason: 'left' });
      }
      if (action === 'create' || action === 'join') {
        if (lobby || socket.data.roomid || queueFor(socket)) return error('Already in a room or queue.');
        const { channelno, format, char_selection: hero } = request;
        if (![1, 2].includes(channelno) || !config.multiplayer_modes.includes(channelno)
            || !Number.isSafeInteger(hero) || hero < 1) return error('Invalid mode or hero.');
        if (action === 'join') {
          lobby = lobbies.get(request.code);
          if (!lobby || lobby.channelno !== channelno) return error('Room not found in this mode.');
          if (lobby.entries.length >= lobby.capacity) return error('Room full.');
          if (request.invite_id !== undefined) {
            const invite = socket.data.invite;
            if (!invite || invite.id !== request.invite_id || invite.lobby !== lobby
                || invite.expires <= Date.now() || api.inSolo(socket.data.gsn)
                || !api.presencePeers(socket.data.gsn).includes(invite.sender.data.gsn))
              return error('Invitation is no longer available.');
          }
        } else if (!sizes.has(format)) return error('Invalid room format.');
        let player;
        try {
          player = api.matchPlayer(socket.data.gsn, hero, channelno);
        } catch (err) {
          if (['4001', '4003', '4004'].includes(err.code)) return error(err.message);
          console.error('Private room player lookup failed:', err);
          return error('Room unavailable.');
        }
        if (!lobby) {
          const capacity = format === '3vAI' ? 3 : sizes.get(format) * 2;
          if (capacity > config.max_real_players) return error('Format exceeds server player limit.');
          if (lobbies.size >= 900000) return error('No room codes available.');
          let code;
          do code = String(randomInt(100000, 1000000)); while (lobbies.has(code));
          lobby = { code, channelno, format, capacity, entries: [], invites: new Set() };
          lobby.timer = setTimeout(() => {
            close(lobby);
            for (const p of lobby.entries) p.socket.emit('MATCH_PRIVATE_CLOSED', { code });
          }, 15 * 60 * 1000);
          lobbies.set(code, lobby);
        }
        dismiss(socket.data.invite, 'joined');
        const blue = lobby.entries.filter(p => p.side === 0).length;
        const side = lobby.format !== '3vAI' && blue * 2 > lobby.entries.length ? 1 : 0;
        lobby.entries.push({ socket, player, side, ready: false, moveBatch: request.move_batch === true });
        socket.data.lobby = lobby;
        return publish(lobby);
      }
      if (!lobby || request?.code !== lobby.code) return error('Room is no longer available.');
      const entry = lobby.entries.find(p => p.socket === socket);
      const host = entry === lobby.entries[0];
      if (action === 'invite_list' || action === 'invite') {
        if (lobby.entries.length >= lobby.capacity) return error('Room full.');
        const friends = api.presencePeers(socket.data.gsn);
        if (action === 'invite_list') {
          const ids = friends.filter(id => available(playerSocket(id)));
          return socket.emit('MATCH_PRIVATE_FRIENDS', { code: lobby.code, ids });
        }
        const target = playerSocket(request.target_gsn);
        if (!friends.includes(request.target_gsn) || !available(target))
          return error('Friend is unavailable or already invited.');
        const invite = { id: randomUUID(), sender: socket, target, lobby, expires: Date.now() + 30000 };
        invite.timer = setTimeout(() => dismiss(invite, 'expired'), 30000);
        target.data.invite = invite;
        lobby.invites.add(invite);
        target.emit('MATCH_PRIVATE_INVITE', {
          invite_id: invite.id, nickname: entry.player.nickname, code: lobby.code,
          channelno: lobby.channelno, format: lobby.format, count: lobby.entries.length,
          capacity: lobby.capacity, seconds: 30,
        });
        return socket.emit('MATCH_PRIVATE_INVITED', { code: lobby.code, target_gsn: request.target_gsn });
      }
      if (action === 'switch') {
        if (lobby.format === '3vAI' || lobby.entries.filter(p => p.side !== entry.side).length >= sizes.get(lobby.format))
          return error('No free slot on the other team.');
        entry.side = 1 - entry.side;
        entry.ready = false;
      } else if (action === 'ready' && !host && typeof request.ready === 'boolean') {
        entry.ready = request.ready;
      } else if (action === 'start' && host && canStart(lobby)) {
        const blue = lobby.entries.filter(p => p.side === 0);
        const red = lobby.entries.filter(p => p.side === 1);
        close(lobby);
        // Combat and Unity both derive teams from even/odd roster indices.
        startBattle(lobby.channelno, red.length ? blue.flatMap((p, i) => [p, red[i]]) : blue, lobby.format);
        return;
      } else return error('Check host, team size and ready status.');
      publish(lobby);
    });
    return dismissInvite;
  };
}

function finishFriendly(room, scores, release, winner) {
  const { scoreA, scoreB } = scores;
  if (winner === undefined) winner = scoreA === scoreB ? -1 : Number(scoreB > scoreA);
  const receipts = new Map();
  room.profiles.forEach(({ gsn }, i) => {
    receipts.set(gsn, { friendly: true, win: winner === -1 ? 3 : winner === i % 2 ? 1 : 2, scoreA, scoreB });
  });
  release(room, 'finished', receipts);
}

function leaveFriendly(room, socket, reason, leaveRoom, release, io, now) {
  room.members = room.members.filter(member => member !== socket);
  leaveRoom(room, socket, reason);
  if (!room.members.length) return release(room, reason);
  const side = room.profiles.findIndex(p => p.gsn === socket.data.gsn) % 2;
  if (!room.members.some(member => room.profiles.findIndex(p => p.gsn === member.data.gsn) % 2 === side))
    return finishFriendly(room, room.game.standings(), release, 1 - side);
  room.game.retire(socket.data.gsn, now);
  if (room.master === socket.data.gsn) {
    room.master = room.members[0].data.gsn;
    io.to(room.roomid).emit('HISYNC', {
      tag: 'MASTER_CHANGED', roomid: room.roomid, master: room.master, ...room.game.botCounters(room.bots),
    });
  }
}

module.exports = { createPrivateRooms, finishFriendly, leaveFriendly };
