const walls = require('./jam-walls.cjs');
const grids = [];
const center = { x: 0, y: 0 };
const distance = (a, b) => Math.hypot(b.x - a.x, b.y - a.y);
const angle = (a, b) => (Math.atan2(a.x - b.x, b.y - a.y) * 180 / Math.PI + 360) % 360;

// List_SpawnPoint in InGameScene_TJB, indexed in roster order.
function spawn(map, slot) {
  const y = map === 0 ? 18 : slot >= 4 ? 19 : slot % 2 ? 18 : 18.4;
  return { x: [-6, 6, 8, -8, 0, 0][slot], y: slot % 2 ? y : -y };
}

function clear(map, a, b, projectile = false) {
  const pad = projectile ? 0 : 0.4;
  const dx = b.x - a.x, dy = b.y - a.y;
  for (const [left, bottom, right, top, hole] of walls[map]) {
    if (projectile && hole) continue;
    if (Math.max(a.x, b.x) < left - pad || Math.min(a.x, b.x) > right + pad
      || Math.max(a.y, b.y) < bottom - pad || Math.min(a.y, b.y) > top + pad) continue;
    if (!dx || !dy) return false;
    const x1 = (left - pad - a.x) / dx, x2 = (right + pad - a.x) / dx;
    const y1 = (bottom - pad - a.y) / dy, y2 = (top + pad - a.y) / dy;
    if (Math.max(Math.min(x1, x2), Math.min(y1, y2)) <= Math.min(Math.max(x1, x2), Math.max(y1, y2))) return false;
  }
  return true;
}

// Shared half-unit navigation grid. Search only when a direct route is blocked.
function grid(map) {
  const nodes = [];
  for (let y = -19; y <= 19; y += 0.5) {
    for (let x = -9; x <= 9; x += 0.5) {
      const node = { x, y, index: nodes.length, neighbors: [] };
      if (clear(map, node, node)) {
        for (const i of [node.index - 1, node.index - 37]) {
          const other = nodes[i];
          if (!other || Math.abs(other.x - x) > 0.5 || !clear(map, node, other)) continue;
          node.neighbors.push(other);
          other.neighbors.push(node);
        }
        nodes.push(node);
      } else nodes.push(null);
    }
  }
  return nodes;
}

function route(map, from, goal) {
  if (clear(map, from, goal)) return [goal];
  const nodes = grids[map] ??= grid(map);
  const queue = [];
  const parent = [];
  const root = Math.round((from.y + 19) * 2) * 37 + Math.round((from.x + 9) * 2);
  for (let y = -2; y <= 2; y++) {
    for (let x = -2; x <= 2; x++) {
      const n = nodes[root + y * 37 + x];
      if (n && distance(from, n) < 1.5 && clear(map, from, n)) {
        parent[n.index] = null;
        queue.push(n);
      }
    }
  }
  let best, closest = Infinity;
  for (let i = 0; i < queue.length; i++) {
    const n = queue[i];
    const d = distance(n, goal);
    if (d < closest) {
      closest = d;
      best = n;
      if (d < 0.4) break;
    }
    for (const other of n.neighbors) {
      if (parent[other.index] !== undefined) continue;
      parent[other.index] = n;
      queue.push(other);
    }
  }
  const path = [];
  for (let n = best; n; n = parent[n.index]) path.push(n);
  return path;
}

function createJamBots({ players, profiles, tables, gems, bots, map, start, action, contact, send }) {
  const shots = new Set();
  let previous = start;
  const brains = new Map();
  function makeBrain(player, now) {
    const hero = tables.get('CharacterTable').find(h => h.CharacterID === profiles[player.slot].char_id);
    const weapons = ['Primary', 'Super'].map(kind => ({
      ...tables.get('ShotTypeTable').find(s => s.ShotID === hero[`${kind}_ShotID`]),
      radius: tables.get('BulletTypeTable').find(b => b.BulletID === hero[`${kind}_BulletID`]).BulletRange,
    }));
    return { hero, weapons, fireAt: now, skillAt: now + hero.Super_ReloadTime * 1000, planAt: now, path: [] };
  }

  function fire(player, brain, enemy, now) {
    if (!enemy || now < brain.fireAt) return;
    const origin = player.position;
    const wID = now >= brain.skillAt ? 1 : 0;
    const spec = brain.weapons[wID], attack = player.attacks[wID];
    const heal = !attack.damage && attack.heal;
    const target = heal ? player.position : enemy.position;
    const range = spec.ShotRange || spec.radius;
    const arc = spec.ShotShape === 4 || spec.ShotShape === 0;
    if (distance(origin, target) > range || (!arc && !clear(map, origin, target, true)) || attack.mine || attack.summon) {
      if (wID) brain.skillAt = now + 1000;
      return;
    }
    const cPos = { x: origin.x, y: origin.y, z: angle(origin, enemy.position) };
    const dPos = { x: target.x, y: target.y, z: 0 };
    const idx = (player.lastShot || 0) + 1;
    const packet = { tag: 'FIRE', gsn: player.gsn, idx, wID, cPos, dPos };
    if (!action(packet, now)) return;
    send(packet);
    if (wID) brain.skillAt = now + brain.hero.Super_ReloadTime * 1000;
    brain.fireAt = now + Math.max(attack.delay, brain.hero.Primary_ReloadTime * 1000 / 3);
    if (attack.pulseArea) return;
    for (let i = 0; i < attack.count; i++) {
      const spread = (i - (attack.count - 1) / 2) * spec.ShotAngle;
      const radians = (cPos.z + spread) * Math.PI / 180;
      const end = arc ? (spec.ShotRange ? dPos : cPos)
        : { x: cPos.x - Math.sin(radians) * range, y: cPos.y + Math.cos(radians) * range };
      shots.add({ player, idx: idx + i, wID, arc, radius: arc ? spec.radius : 0.55, from: cPos, end, pos: cPos,
        at: now + i * spec.ShotInterval * 1000, travel: spec.ShotSpeed * 1000 });
    }
  }

  function updateShots(now) {
    for (const shot of shots) {
      const { player, idx, wID, from, end, pos, at, travel, arc } = shot;
      if (!player.shots.has(`${wID}:${idx}`)) {
        shots.delete(shot);
        continue;
      }
      if (now < at || (arc && now < at + travel)) continue;
      const t = travel ? Math.min(1, (now - at) / travel) : 1;
      const next = { x: from.x + (end.x - from.x) * t, y: from.y + (end.y - from.y) * t };
      let done = !arc && !clear(map, pos, next, true);
      if (!done) {
        const attack = player.attacks[wID];
        for (const target of players) {
          if (!target.hp || !target.position || (target.side === player.side ? !attack.heal : !attack.damage)) continue;
          const dx = next.x - pos.x, dy = next.y - pos.y;
          const p = target.position;
          const u = arc ? 1 : Math.max(0, Math.min(1, ((p.x - pos.x) * dx + (p.y - pos.y) * dy) / (dx * dx + dy * dy || 1)));
          if (Math.hypot(pos.x + u * dx - p.x, pos.y + u * dy - p.y) > shot.radius) continue;
          if (contact(player.gsn, { gsn: target.gsn, wID, idx }, now) && !arc) {
            done = true;
            break;
          }
        }
      }
      if (!done && (t < 1 || (arc && now < at + travel + player.attacks[wID].duration))) {
        shot.pos = next;
        continue;
      }
      shots.delete(shot);
      const packet = { tag: 'FIRE_END', gsn: player.gsn, idx, wID };
      if (action(packet, now)) send(packet);
    }
  }

  return function step(now) {
    const dt = Math.min(100, now - previous) / 1000;
    previous = now;
    updateShots(now);
    const moves = [];
    for (const player of players) {
      if (!bots.has(player.gsn)) continue;
      if (!player.hp) {
        brains.delete(player);
        continue;
      }
      if (!brains.has(player)) brains.set(player, makeBrain(player, now));
      const brain = brains.get(player);
      const current = player.position ??= spawn(map, player.slot);
      let enemy, nearest = Infinity;
      for (const other of players) {
        if (other.side === player.side || !other.hp || !other.position) continue;
        const d = distance(current, other.position);
        if (d < nearest) {
          nearest = d;
          enemy = other;
        }
      }
      if (now >= brain.planAt) {
        brain.planAt = now + 400;
        let goal = nearest < 7 ? enemy.position : center;
        let best = Infinity;
        for (const gem of gems.values()) {
          const d = distance(current, gem);
          if (d < best) {
            best = d;
            goal = gem;
          }
        }
        if (!gems.size && nearest < Math.max(1.5, brain.weapons[0].ShotRange * 0.6)
            && clear(map, current, goal, true)) goal = current;
        brain.path = route(map, current, goal);
      }
      const path = brain.path;
      while (path.length && distance(current, path.at(-1)) < 0.01) path.pop();
      while (path.length > 1 && clear(map, current, path.at(-2))) path.pop();
      const next = path.at(-1);
      const speed = brain.hero.Speed * (now < player.speedUntil ? player.speedRate : 1);
      const fraction = next ? Math.min(1, speed * dt / distance(current, next)) : 0;
      const cPos = fraction > 0 ? { x: current.x + (next.x - current.x) * fraction,
        y: current.y + (next.y - current.y) * fraction, z: angle(current, next) }
        : { x: current.x, y: current.y, z: 1000 };
      if (fraction > 0 || !brain.stopped) {
        const move = { gsn: player.gsn, cPos };
        if (action({ tag: 'MOVE', ...move }, now)) moves.push(move);
        brain.stopped = !fraction;
      }
      fire(player, brain, enemy, now);
    }
    if (moves.length) send({ tag: 'MOVE_BATCH', moves });
  };
}

module.exports = { createJamBots };
