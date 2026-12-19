const { randomInt, randomUUID } = require('node:crypto');
const { createTeamJam, createDefenseCombat, createRoyaleCombat } = require('./team-jam.cjs');
const { royaleSpawns } = require('./battle-royale.cjs');
const { createPrivateRooms, finishFriendly, leaveFriendly } = require('./private-rooms.cjs');
const simulationMs = 50;

function vector(value) {
  if (!value || ![value.x, value.y, value.z].every((n) => Number.isFinite(n) && Math.abs(n) <= 1000)) return null;
  return { x: value.x, y: value.y, z: value.z };
}

function controlsActor(room, sender, actor) {
  if (typeof actor !== 'string') return false;
  const owner = room.game.summonOwner(actor) ?? actor;
  if (sender === owner) return true;
  if (sender !== room.master) return false;
  return room.bots.has(owner) || (room.channelno === 2 && /^TurretAi_0[0-7]$/.test(actor));
}

function movePosition(value) {
  const position = vector(value);
  if (!position || (position.z !== 1000 && (position.z < 0 || position.z > 360))) return null;
  return position;
}

function moveBatch(packet, sender, room, now) {
  if (!room.moveBatch || !Array.isArray(packet.moves) || !packet.moves.length
      || packet.moves.length > room.profiles.length) return null;
  const moves = [];
  const seen = new Set();
  for (const entry of packet.moves) {
    const gsn = entry?.gsn;
    if (seen.has(gsn) || (gsn !== sender && !(sender === room.master && room.bots.has(gsn)))) return null;
    const cPos = movePosition(entry.cPos);
    if (!cPos || !room.game.inBounds(cPos)) return null;
    seen.add(gsn);
    moves.push({ gsn, cPos });
  }
  // Validate the entire batch before applying it. A death in flight only
  // invalidates that hero's sample, not the other living actors.
  const accepted = moves.filter(move => room.game.action({ tag: 'MOVE', ...move }, now));
  if (!accepted.length) return null;
  return { tag: 'MOVE_BATCH', roomid: room.roomid, sender, moves: accepted };
}

function playerAction(packet, sender, room) {
  const { tag, gsn, roomid, idx, wID } = packet;
  if (!controlsActor(room, sender, gsn)) return null;
  const action = { tag, roomid, gsn, sender };
  if (tag === 'MOVE') {
    const cPos = movePosition(packet.cPos);
    if (!cPos) return null;
    return { ...action, cPos };
  }
  if (!Number.isSafeInteger(idx) || idx < 1 || idx > 2147483647 || (wID !== 0 && wID !== 1)) return null;
  if (tag === 'FIRE_END') return { ...action, idx, wID };
  if (tag !== 'FIRE') return null;
  const cPos = vector(packet.cPos);
  const dPos = vector(packet.dPos);
  if (!cPos || !dPos) return null;
  return { ...action, idx, wID, cPos, dPos };
}

// At most 64 partitions. Keep arrival order when strengths are tied.
function balanceTeams(entries, tables) {
  const strength = entries.map(({ player }) => {
    const hero = tables.get('CharacterTable').find((row) => row.CharacterID === player.char_id);
    return hero.Tier + player.health_lv + player.primary_lv + player.super_lv;
  });
  let best = entries;
  let gap = Math.abs(strength.reduce((total, value, i) => total + (i % 2 ? -value : value), 0));
  for (let mask = 0; mask < 1 << entries.length; mask++) {
    const a = [], b = [];
    let difference = 0;
    entries.forEach((entry, i) => {
      const teamA = (mask & (1 << i)) !== 0;
      (teamA ? a : b).push(entry);
      difference += teamA ? strength[i] : -strength[i];
    });
    if (a.length !== Math.ceil(entries.length / 2) || Math.abs(difference) >= gap) continue;
    gap = Math.abs(difference);
    best = entries.map((_, i) => (i % 2 ? b : a)[Math.floor(i / 2)]);
  }
  return best;
}

const modeNames = { 1: 'Team Jam', 2: 'Defense', 3: 'Battle Royale' };

function logRoom(room, event, reason) {
  const ready = room.started ? '' : ` ready=${room.ready.size}/${room.members.length}`;
  console.log(`[Match] ${modeNames[room.channelno]} ${event}: ${room.roomid}`
    + ` humans=${room.members.length} bots=${room.bots.size}${ready}${reason ? ` reason=${reason}` : ''}`);
}

function createMatchmaking(io, api, config, tables, battleChanged, playerSocket) {
  const { match_timeout: timeoutSeconds, max_real_players: maxPlayers } = config;
  // Ctr_Chr.SetNickName displays only the first 12 characters.
  const displayKey = (name) => name.slice(0, 12).toLowerCase();
  const botNames = new Map(tables.get('RandomNicknameTable').map(row => [displayKey(row.NickName), row]));
  const queues = new Map();
  const channels = config.battle_royale_preview ? [1, 2, 3] : [1, 2];
  for (const channelno of channels) {
    const slots = tables.get('BattleModeTable').find(mode => mode.ModeID === channelno).EntryMemberCount;
    if (botNames.size < slots) throw new Error(`RandomNicknameTable needs at least ${slots} distinct display names.`);
    queues.set(channelno, { channelno, slots, capacity: Math.min(maxPlayers, slots), waiting: new Map() });
  }
  const rooms = new Map();
  const registerPrivate = createPrivateRooms(api, config, queueFor, startBattle, playerSocket);

  function queueFor(socket) {
    return [...queues.values()].find((queue) => queue.waiting.has(socket));
  }

  function publishQueue({ channelno, waiting, timer, deadline, capacity }, reason) {
    const timeout = waiting.size ? Math.max(0, Math.ceil((deadline - Date.now()) / 1000)) : 0;
    console.log(`[Match] ${modeNames[channelno]} QUEUE waiting=${waiting.size}/${capacity}`
      + ` remaining=${timeout}s reason=${reason}`);
    if (!waiting.size) {
      clearTimeout(timer);
      return;
    }
    for (const { socket } of waiting.values()) {
      socket.emit('MATCH_WAITING', { count: waiting.size, capacity, timeout });
    }
  }

  function formRoom(queue) {
    const { channelno, waiting, capacity, slots } = queue;
    const queued = [...waiting.values()];
    if (config.allow_bot_fill && queued.length === 1 && queued[0].localBots) {
      const { socket, player } = queued[0];
      waiting.clear();
      publishQueue(queue, 'solo');
      const map_idx = randomInt(3);
      const roomid = api.reserveSolo(player.gsn, channelno, player.char_id, map_idx);
      console.log(`[Match] ${modeNames[channelno]} SOLO: ${roomid} humans=1 bots=${slots - 1}`);
      socket.emit('MATCH_SOLO', { roomid, channelno, map_idx });
      return;
    }
    const entries = channelno === 3 ? queued : balanceTeams(queued, tables);
    waiting.clear();
    const timedOut = !config.allow_bot_fill && entries.length < capacity;
    publishQueue(queue, timedOut ? 'timeout' : 'matched');
    if (timedOut) {
      for (const { socket } of entries) socket.emit('MATCH_TIMEOUT', {});
      return;
    }
    startBattle(channelno, entries);
  }

  function startBattle(channelno, entries, format) {
    const slots = format ? (format === '3vAI' ? 6 : entries.length) : queues.get(channelno).slots;
    const roomid = (format ? 'friendly-' : '') + randomUUID();
    const members = entries.map((entry) => entry.socket);
    const profiles = entries.map((entry) => entry.player);
    const names = [...botNames.keys()].filter(key => !profiles.some(p => displayKey(p.nickname) === key));
    const bots = new Set();
    const pool = channelno === 3
      ? tables.get('CharacterTable').filter(hero => hero.Type === 0 && hero.ViewType === 1).map(hero => hero.CharacterID)
      : [201001, 201002, 201003, 201004, 201007, 202001];
    const heroes = pool.filter((id) => !profiles.some((player) => player.char_id === id));
    for (let slot = entries.length; (format || config.allow_bot_fill) && slot < slots; slot++) {
      const gsn = `bot-${format === '3vAI' ? 2 * (slot - entries.length) + 1 : slot}`;
      const { NickName, CountryCode } = botNames.get(names.splice(randomInt(names.length), 1)[0]);
      bots.add(gsn);
      profiles.push({
        gsn, nickname: NickName, country: CountryCode, char_id: heroes.splice(randomInt(heroes.length), 1)[0],
        health_lv: 0, primary_lv: 0, super_lv: 0,
      });
    }
    if (format === '3vAI') {
      const opponents = profiles.splice(entries.length);
      opponents.forEach((bot, i) => profiles.splice(2 * i + 1, 0, bot));
    }
    const serverBots = config.environment === 'staging' && channelno === 1 && !format && config.allow_bot_fill
      && entries.length >= 2 && entries.every(entry => entry.jamServerBots && entry.moveBatch);
    const room = {
      roomid, channelno, members, map_idx: randomInt(3), ready: new Set(), started: false,
      profiles, bots, master: serverBots ? 'server' : profiles[0].gsn, format, serverBots,
      moveBatch: entries.every(entry => entry.moveBatch),
      timer: setTimeout(() => release(room, 'room_timeout'), 30000),
    };
    if (channelno === 3) {
      // Child indices of List_SpawnPoint in InGameScene_BR, in map order.
      const points = [...royaleSpawns[room.map_idx].keys()];
      for (const profile of profiles) profile.spawn_idx = points.splice(randomInt(points.length), 1)[0];
    }
    rooms.set(roomid, room);
    for (const socket of members) {
      socket.data.roomid = roomid;
      socket.join(roomid);
    }
    io.to(roomid).emit('MATCH_INFO', {
      roomid, channelno, map_idx: room.map_idx, userlist: room.profiles,
      ...(serverBots && { jam_server_bots: true }),
      ...(format && { format }),
    });
    logRoom(room, 'matched');
  }

  function leaveRoom(room, socket, reason, receipt) {
    delete socket.data.roomid;
    if (room.started) {
      socket.data.inBattle = false;
      if (socket.connected) battleChanged(socket.data.gsn);
    }
    socket.leave(room.roomid);
    if (socket.connected) {
      socket.emit(room.started ? 'LEAVE_ROOM' : 'MATCH_CANCEL', {
        roomid: room.roomid, reason, ...receipt,
      });
    }
  }

  function release(room, reason, receipts) {
    if (room.channelno === 3 && room.started && !receipts) {
      try {
        api.closeRoyaleEntries(room.roomid, room.members.map(s => s.data.gsn), true);
      } catch (error) {
        console.error('Battle Royale refund failed:', room.roomid, error);
        reason = 'refund_failed';
      }
    }
    clearTimeout(room.timer);
    clearInterval(room.tick);
    rooms.delete(room.roomid);
    logRoom(room, 'CLOSED', reason);
    for (const socket of room.members) {
      leaveRoom(room, socket, reason, receipts?.get(socket.data.gsn));
    }
  }

  function advance(room, now) {
    if (now < room.startMs) return true;
    return settle(room, room.game.tick(now));
  }

  function settle(room, result) {
    if (!result && room.channelno !== 3) return true;
    if (room.format) {
      finishFriendly(room, result, release);
      return false;
    }
    if (!result && !room.members.some(socket => socket.connected && !room.game.isAlive(socket.data.gsn))) return true;
    const settled = room.members.filter(socket => socket.connected && (result || !room.game.isAlive(socket.data.gsn)));
    const participants = settled.map(socket => socket.data.gsn);
    let receipts;
    try {
      receipts = api.finishRoomBattle(room.roomid, room.channelno, room.map_idx, room.profiles, participants, room.game.standings());
    } catch (error) {
      console.error('Multiplayer battle settlement failed:', error);
      release(room, 'settlement_failed');
      return false;
    }
    if (result) {
      release(room, room.channelno === 3 ? result.reason : 'finished', receipts);
      return false;
    }
    // Finish only eliminated guests. Their heroes stay in the original standings.
    room.members = room.members.filter(socket => !receipts.has(socket.data.gsn));
    for (const socket of settled) leaveRoom(room, socket, 'eliminated', receipts.get(socket.data.gsn));
    if (!room.members.length) {
      release(room, 'eliminated', receipts);
      return false;
    }
    logRoom(room, 'PLAYING', 'eliminated');
    if (receipts.has(room.master)) {
      room.master = room.members[0].data.gsn;
      io.to(room.roomid).emit('HISYNC', {
        tag: 'MASTER_CHANGED', roomid: room.roomid, master: room.master, ...room.game.botCounters(room.bots),
      });
    }
    return true;
  }

  return function register(socket) {
    const dismissInvite = registerPrivate(socket);
    function error(code, message) {
      socket.emit('MATCH_ERROR', { code, message });
    }

    socket.on('MATCH_REQUEST', (request) => {
      if (socket.data.roomid || socket.data.lobby || queueFor(socket)) {
        return error('4003', 'Already waiting or matched.');
      }
      if (request?.gsn !== socket.data.gsn) {
        return error('4001', 'Player does not match socket login.');
      }
      const queue = queues.get(request.channelno);
      if (!queue || !Number.isSafeInteger(request.char_selection) || request.char_selection < 1) {
        return error('4000', 'Select an available mode and a valid hero.');
      }
      let player;
      try {
        player = api.matchPlayer(socket.data.gsn, request.char_selection, request.channelno);
      } catch (err) {
        if (['4001', '4003', '4004'].includes(err.code)) return error(err.code, err.message);
        console.error('Match player lookup failed:', err);
        return error('5000', 'Matchmaking unavailable.');
      }
      const { waiting } = queue;
      if (waiting.size && Date.now() >= queue.deadline) formRoom(queue);
      if (!waiting.size) {
        queue.deadline = Date.now() + timeoutSeconds * 1000;
        queue.timer = setTimeout(formRoom, timeoutSeconds * 1000, queue);
      }
      dismissInvite();
      waiting.set(socket, { socket, player, localBots: request.local_bots === true, moveBatch: request.move_batch === true,
        jamServerBots: request.jam_server_bots === true });
      if (waiting.size === queue.capacity) formRoom(queue);
      else publishQueue(queue, 'joined');
    });

    socket.on('JOIN_ROOM', (request) => {
      const room = rooms.get(socket.data.roomid);
      if (!room || request?.roomid !== room.roomid || request.gsn !== socket.data.gsn
        || request.channelno !== room.channelno || request.map_idx !== room.map_idx) {
        return error('4003', 'Room or player does not match the reservation.');
      }
      if (!config.multiplayer_modes.includes(room.channelno)) return error('4003', 'Room mode is disabled.');
      if (!room.ready.has(socket.id)) {
        room.ready.add(socket.id);
        logRoom(room, 'JOIN');
      }
      socket.emit('JOIN_ROOM', {
        roomid: room.roomid, ready: room.ready.size, server_ms: String(Date.now()),
      });
      if (room.started || room.ready.size !== room.members.length) return;
      const defense = room.channelno === 2;
      const royale = room.channelno === 3;
      try {
        if (!room.format) api.registerRoomBattle(room.roomid, room.channelno, room.map_idx, room.profiles.filter((p) => !room.bots.has(p.gsn)));
      } catch (error) {
        console.error('Multiplayer battle registration failed:', error);
        return release(room, 'registration_failed');
      }
      const playSeconds = tables.get('BattleModeTable').find((mode) => mode.ModeID === room.channelno).PlayTime;
      room.started = true;
      for (const member of room.members) member.data.inBattle = true;
      for (const member of room.members) battleChanged(member.data.gsn);
      clearTimeout(room.timer);
      const delay = 1500;
      room.startMs = Date.now() + delay;
      const createGame = royale ? createRoyaleCombat : defense ? createDefenseCombat : createTeamJam;
      room.game = createGame(room.profiles, tables, room.startMs, room.startMs + playSeconds * 1000,
        (event) => io.to(room.roomid).emit('HISYNC', { roomid: room.roomid, ...event }), room.map_idx);
      if (room.serverBots) {
        room.game.enableJamBots(room.bots, room.map_idx, event =>
          io.to(room.roomid).emit('HIPASS', { roomid: room.roomid, sender: room.master, ...event }));
      }
      room.tick = setInterval(() => {
        const now = Date.now();
        if (advance(room, now) && room.serverBots && now >= room.startMs) room.game.stepBots(now);
      }, simulationMs);
      io.to(room.roomid).emit('START', {
        roomid: room.roomid, map_idx: room.map_idx, userlist: room.profiles.map((player) => player.gsn),
        master: room.master, channelno: room.channelno,
        ...(room.moveBatch && { move_batch: true }),
        ...(defense && { tower_hp: room.game.towerHp }),
        ...(royale && { poison_ms: room.game.poisonMs }),
        start_ms: String(room.startMs), play_seconds: playSeconds,
      });
      logRoom(room, 'START', room.serverBots ? 'jam_server_bots' : undefined);
    });
    socket.on('HIPASS', (packet) => {
      const room = rooms.get(socket.data.roomid);
      const now = Date.now();
      if (!room?.started || packet?.roomid !== room.roomid || now < room.startMs) {
        return socket.emit('HIPASS_ERROR', { code: '4003', message: 'Room is not active.' });
      }
      const needsTick = packet.tag === 'FIRE' || room.game.movementNeedsTick(now);
      if (needsTick && (!advance(room, now) || socket.data.roomid !== room.roomid)) {
        return socket.emit('HIPASS_ERROR', { code: '4003', message: 'Room is not active.' });
      }
      const batch = packet.tag === 'MOVE_BATCH';
      const action = batch ? moveBatch(packet, socket.data.gsn, room, now) : playerAction(packet, socket.data.gsn, room);
      if (!action || (!batch && !room.game.action(action, now))) {
        return socket.emit('HIPASS_ERROR', { code: '4000', message: 'Invalid battle action.' });
      }
      socket.to(room.roomid).emit('HIPASS', action);
    });
    socket.on('HISYNC', (packet) => {
      const room = rooms.get(socket.data.roomid);
      const now = Date.now();
      const actor = packet?.actor ?? socket.data.gsn;
      if (!room?.started || packet?.roomid !== room.roomid || now < room.startMs
          || packet.tag !== 'HIT' || !advance(room, now) || socket.data.roomid !== room.roomid
          || !controlsActor(room, socket.data.gsn, actor) || !room.game.contact(actor, packet, now)) {
        return socket.emit('HISYNC_ERROR', { message: 'Contact rejected or no longer active.' });
      }
      if (room.channelno === 3 || (room.channelno === 2 && packet.gsn.startsWith('tower-'))) {
        settle(room, room.game.outcome(now));
      }
    });
    function depart(room, reason) {
      const now = Date.now();
      if (!room.started || now < room.startMs
          || (room.channelno !== 3 && reason === 'peer_disconnected' && room.members.length === 1)) {
        return release(room, reason);
      }
      if (!advance(room, now) || socket.data.roomid !== room.roomid) return;
      if (room.format) return leaveFriendly(room, socket, reason, leaveRoom, release, io, now);
      if (!config.allow_bot_fill || (room.channelno !== 3 && (reason === 'left' || room.members.length === 1))) {
        return release(room, reason);
      }
      if (room.channelno === 3) {
        try {
          api.closeRoyaleEntries(room.roomid, [socket.data.gsn], false);
        } catch (error) {
          console.error('Battle Royale departure failed:', error);
          return release(room, 'settlement_failed');
        }
      }
      room.members = room.members.filter((member) => member !== socket);
      leaveRoom(room, socket, reason);
      if (!room.members.length) return release(room, reason);
      if (room.master === socket.data.gsn) room.master = room.members[0].data.gsn;
      room.bots.add(socket.data.gsn);
      logRoom(room, 'PLAYING', reason);
      io.to(room.roomid).emit('HISYNC', {
        tag: 'BOT_TAKEOVER', roomid: room.roomid, master: room.master, gsn: socket.data.gsn,
        ...room.game.botCounters(room.bots),
      });
    }
    socket.on('LEAVE_ROOM', (request) => {
      const room = rooms.get(socket.data.roomid);
      if (room && request?.roomid === room.roomid) depart(room, 'left');
    });
    socket.on('MATCH_CANCEL', () => {
      const room = rooms.get(socket.data.roomid);
      if (room && !room.started) return release(room, 'cancelled');
      const queue = queueFor(socket);
      if (!queue) return error('4003', 'Not waiting for a match.');
      queue.waiting.delete(socket);
      publishQueue(queue, 'cancelled');
      socket.emit('MATCH_CANCEL', { reason: 'cancelled' });
    });
    socket.once('disconnect', () => {
      const queue = queueFor(socket);
      if (queue) {
        queue.waiting.delete(socket);
        publishQueue(queue, 'disconnected');
      }
      const room = rooms.get(socket.data.roomid);
      if (room) depart(room, 'peer_disconnected');
    });
  };
}

module.exports = { createMatchmaking, balanceTeams };
