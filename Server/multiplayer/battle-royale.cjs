// InGameScene_BR: List_SpawnPoint children in scene order, relative to the world origin.
const royaleSpawns = [
  [[-9, 18], [0, 18], [9, 18], [18, 8], [18, -8], [9, -18], [0, -18], [-9, -18], [-18, -8], [-18, 8]],
  [[-13, 18.5], [0, 18], [13, 18.5], [18.5, 13], [18.5, 0], [18.5, -13], [13, -18.5], [0, -18], [-13, -18.5], [-18.5, -13], [-18.5, 0], [-18.5, 13]],
  [[-10, 16], [0, 18], [10, 16], [16, 8], [16, -8], [9, -16], [0, -18], [-9, -16], [-16, -8], [-16, 8]],
];

// Map_BR_01..03 neutral chests, ordered by idx_Chest (1-12).
const royaleBoxes = [
  [[9.5, 9.5], [9.5, -9.5], [-9.5, -9.5], [-9.5, 9.5],
    [15, -15], [-15, -15], [15, 15], [-15, 15],
    [3.5, -3.5], [-3.5, -3.5], [-3.5, 3.5], [3.5, 3.5]],
  [[13.2, 8.6], [13.3, -8.4], [-13.2, -8.4], [-13.2, 8.4],
    [8.4, -13.2], [-8.4, -13.2], [8.4, 13.2], [-8.4, 13.2],
    [3.5, -3.5], [-3.5, -3.5], [-3.5, 3.5], [3.5, 3.5]],
  [[16.4, 16.3], [16.4, -16.3], [-16.4, -16.3], [-16.4, 16.3],
    [11.36, -12.3], [-11.38, -12.3], [11.36, 12.7], [-11.38, 12.7],
    [-5.5, 0], [0, -5.5], [0, 5.5], [5.5, 0]],
];

function createBattleRoyaleRules(profiles, tables, start) {
  const mode = tables.get('BattleModeTable')?.find(row => row.ModeID === 3);
  if (!Number.isInteger(mode?.EntryMemberCount) || mode.EntryMemberCount < 2
      || !Number.isFinite(mode.PlayTime) || mode.PlayTime <= 0 || !Number.isFinite(start)) {
    throw new RangeError('Invalid Battle Royale settings or start time.');
  }
  const end = start + mode.PlayTime * 1000;
  // InGameScene_BR: nine square rings, then a solid 6x6 center.
  const safeEdges = [19, 17, 15, 13, 11, 9, 7, 5, 3, 0];
  const interval = mode.PlayTime * 1000 / (safeEdges.length + 6);
  const poisonMs = safeEdges.map((_, i) => 3000 + (i + 1) * interval);

  function poisonAt(x, y, extent) {
    const reach = Math.max(Math.abs(x), Math.abs(y)) + extent;
    const wave = safeEdges.findIndex(edge => reach >= edge);
    return start + poisonMs[wave] + 2000;
  }

  function trackExposure(actor, now) {
    const { x, y, z } = actor.position;
    if (z !== undefined && z !== 1000) actor.facing = z;
    // Collider_Body is a rotated 0.8 square; Unity checks its axis-aligned bounds.
    const angle = (actor.facing ?? 0) * Math.PI / 180;
    const sin = Math.sin(angle), cos = Math.cos(angle);
    const offset = actor.bodyOffset;
    const onset = poisonAt(x - offset * sin, y + offset * cos, 0.4 * (Math.abs(sin) + Math.abs(cos)));
    // Crossing between active rings must not reset continuous exposure.
    if (onset > now) actor.poisonSince = onset;
    else if (!(actor.poisonSince <= now)) actor.poisonSince = now;
  }
  if (!Array.isArray(profiles) || profiles.length < 2 || profiles.length > mode.EntryMemberCount) {
    throw new RangeError('Invalid Battle Royale roster size.');
  }
  const players = new Map();
  for (const profile of profiles) {
    const gsn = profile?.gsn;
    if (typeof gsn !== 'string' || !gsn.trim() || players.has(gsn)) {
      throw new RangeError('Battle Royale requires distinct player IDs.');
    }
    players.set(gsn, { gsn, slot: players.size, alive: true, rank: null, kills: 0, deaths: 0, firstKill: false });
  }
  let remaining = players.size;
  let firstKiller;
  let result;

  function standings() {
    return { remaining, rows: Array.from(players.values(), player => ({ ...player })) };
  }

  function tick(now) {
    if (!Number.isFinite(now)) throw new RangeError('Invalid Battle Royale match time.');
    if (!result && (remaining === 1 || now >= end)) {
      // InGameMgr_BR ranks each survivor by the number of living opponents plus one.
      for (const player of players.values()) if (player.alive) player.rank = remaining;
      result = { reason: remaining === 1 ? 'last_survivor' : 'timeout', ...standings() };
    }
    return result;
  }

  function isAlive(gsn) {
    return players.get(gsn)?.alive === true;
  }

  // Only confirmed hero deaths enter here. A null killer means environmental damage.
  function eliminate(gsn, killerGsn, now) {
    if (tick(now) || now < start || !isAlive(gsn)) return false;
    if (killerGsn !== null && (killerGsn === gsn || !isAlive(killerGsn))) return false;
    const victim = players.get(gsn);
    victim.alive = false;
    victim.deaths++;
    victim.rank = remaining--;
    if (killerGsn !== null) {
      const killer = players.get(killerGsn);
      killer.kills++;
      if (!firstKiller) {
        firstKiller = killerGsn;
        killer.firstKill = true;
      }
    }
    tick(now);
    return true;
  }

  return { isAlive, eliminate, standings, tick, poisonMs, poisonAt, trackExposure };
}

module.exports = { createBattleRoyaleRules, royaleSpawns, royaleBoxes };
