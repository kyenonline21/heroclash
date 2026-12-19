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
  const cover = [];
  for (const [left, bottom, right, top, hole] of walls[map]) {
    if (hole) continue;
    const x = (left + right) / 2;
    const y = top < 0 ? bottom - 0.8 : top + 0.8;
    const spot = { x, y };
    if (Math.abs(y) >= 4 && Math.abs(y) <= 19 && clear(map, spot, spot)
        && !clear(map, center, spot, true)) cover.push(spot);
  }

  function shelter(player, brain) {
    const safe = spot => !players.some(other => other.side !== player.side && other.hp && other.position
      && (distance(spot, other.position) < 4 || (distance(spot, other.position) < 8
        && clear(map, spot, other.position, true))));
    if (brain.shelter && safe(brain.shelter)) return brain.shelter;
    const home = spawn(map, player.slot);
    let best = home, cost = safe(home) ? distance(home, player.position) : Infinity;
    for (const spot of cover) {
      if (spot.y * home.y <= 0) continue;
      const d = distance(spot, player.position);
      if (d < cost && safe(spot)) {
        best = spot;
        cost = d;
      }
    }
    brain.shelter = best;
    return best;
  }

  function patrol(player, brain) {
    const current = player.position;
    if (!brain.patrol || distance(current, brain.patrol) < 0.5) {
      const bearing = (Math.random() + Math.floor(player.slot / 2) / 3) * Math.PI * 2;
      const radius = 1.5 + Math.random() * 2;
      brain.patrol = { x: radius * Math.cos(bearing), y: radius * Math.sin(bearing) };
    }
    return brain.patrol;
  }

  function makeBrain(player, now) {
    const hero = tables.get('CharacterTable').find(h => h.CharacterID === profiles[player.slot].char_id);
    const weapons = ['Primary', 'Super'].map(kind => ({
      ...tables.get('ShotTypeTable').find(s => s.ShotID === hero[`${kind}_ShotID`]),
      radius: tables.get('BulletTypeTable').find(b => b.BulletID === hero[`${kind}_BulletID`]).BulletRange,
    }));
    return { hero, weapons, fireAt: now, skillAt: now + hero.Super_ReloadTime * 1000, planAt: now, path: [],
      strafe: Math.random() < 0.5 ? 1 : -1, turnAt: now };
  }

  function canFire(player, brain, enemy, wID, now) {
    const attack = player.attacks[wID], spec = brain.weapons[wID];
    if (attack.mine || attack.summon || (wID && now < brain.skillAt)) return false;
    if (!attack.damage && attack.heal) return player.hp < player.maxHp;
    return distance(player.position, enemy.position) <= (spec.ShotRange || spec.radius)
      && (spec.ShotShape === 4 || spec.ShotShape === 0 || clear(map, player.position, enemy.position, true));
  }

  function fire(player, brain, preferred, now) {
    if (!preferred || now < brain.fireAt) return;
    let enemy, wID;
    for (const other of players) {
      if (!other.hp || !other.position || other.side === player.side || now < (other.shieldUntil || start + 5000)) continue;
      if (brain.resting && (distance(player.position, other.position) > 3
          || !clear(map, player.position, other.position, true))) continue;
      const weapon = canFire(player, brain, other, 1, now) ? 1 : 0;
      if (!weapon && !canFire(player, brain, other, 0, now)) continue;
      if (!enemy || other === preferred || distance(player.position, other.position) < distance(player.position, enemy.position)) {
        enemy = other;
        wID = weapon;
        if (other === preferred) break;
      }
    }
    if (!enemy) return;
    const origin = player.position;
    const spec = brain.weapons[wID], attack = player.attacks[wID];
    const heal = !attack.damage && attack.heal;
    const target = heal ? player.position : enemy.position;
    const range = spec.ShotRange || spec.radius;
    const arc = spec.ShotShape === 4 || spec.ShotShape === 0;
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

  function goalFor(player, brain, now) {
    const current = player.position;
    let nearest = Infinity, enemy, carrier, enemyScore = 0;
    for (const other of players) {
      if (other.side === player.side || !other.hp) continue;
      enemyScore += other.gems;
      if (!other.position) continue;
      const d = distance(current, other.position);
      if (d < nearest) {
        nearest = d;
        enemy = other;
      }
      if (!carrier || other.gems > carrier.gems
          || (other.gems === carrier.gems && d < distance(current, carrier.position))) carrier = other;
    }
    // Apply Unity's allied carrier rule symmetrically: there is no local team on the server.
    const retreat = player.gems >= 8;
    const urgent = player.gems < 3 && enemyScore >= 10 && carrier;
    const hunt = urgent && nearest >= 4;
    brain.target = hunt ? carrier : enemy;
    brain.resting = brain.recovering && !urgent;
    if (!brain.resting) brain.shelter = null;
    if (retreat) return spawn(map, player.slot);
    if (brain.resting) return shelter(player, brain);

    const spec = brain.weapons[0];
    const range = spec.ShotRange || spec.radius;
    if (!urgent && player.hp <= player.maxHp * 0.6 && nearest < 7) {
      if (!clear(map, current, enemy.position, true) || nearest >= range * 0.8) return current;
      if (nearest > 0) {
        const back = { x: current.x + (current.x - enemy.position.x) / nearest,
          y: current.y + (current.y - enemy.position.y) / nearest };
        if (Math.abs(back.x) <= 9 && Math.abs(back.y) <= 19 && clear(map, current, back)) return back;
      }
      return spawn(map, player.slot);
    }

    if (!urgent) {
      let pickup, best = Infinity;
      for (const gem of gems.values()) {
        const d = distance(current, gem);
        if (d >= best) continue;
        // Let the closest available teammate collect while the others engage.
        if (players.some(ally => {
          if (ally === player || !bots.has(ally.gsn) || ally.side !== player.side || !ally.hp
              || !ally.position || ally.gems >= 8 || brains.get(ally)?.resting) return false;
          const other = distance(ally.position, gem);
          return other < d || (other === d && ally.slot < player.slot);
        })) continue;
        best = d;
        pickup = gem;
      }
      if (pickup) return pickup;
      if (nearest >= 7) return patrol(player, brain);
    }
    const goal = brain.target.position;
    const d = distance(current, goal);
    if (!d || d > range * 0.5 || !clear(map, current, goal, true)) return goal;
    if (now >= brain.turnAt) {
      brain.strafe *= -1;
      brain.turnAt = now + 650 + Math.random() * 1000;
    }
    for (const offset of [brain.strafe, -brain.strafe]) {
      const step = { x: current.x + offset * (goal.y - current.y) / d,
        y: current.y - offset * (goal.x - current.x) / d };
      if (Math.abs(step.x) <= 9 && Math.abs(step.y) <= 19 && clear(map, current, step)
          && clear(map, step, goal, true)) return step;
    }
    return current;
  }

  function steer(player, next) {
    const current = player.position;
    let dx = 0, dy = 0;
    for (const ally of players) {
      if (ally === player || ally.side !== player.side || !ally.hp || !ally.position) continue;
      const d = distance(current, ally.position);
      if (d >= 1.8 || !clear(map, current, ally.position)) continue;
      if (d < 0.01) {
        dx += player.slot < ally.slot ? -2 : 2;
      } else {
        const push = (1.8 - d) * 1.5 / d;
        dx += (current.x - ally.position.x) * push;
        dy += (current.y - ally.position.y) * push;
      }
    }
    if (!dx && !dy) return next;
    if (next) {
      const scale = 1 / Math.max(1, distance(current, next));
      const forwardX = (next.x - current.x) * scale, forwardY = (next.y - current.y) * scale;
      // When directly behind a teammate, pass to one side instead of braking in place.
      if (dx * forwardX + dy * forwardY < -0.5 && Math.abs(dx * forwardY - dy * forwardX) < 0.5) {
        dx -= forwardY;
        dy += forwardX;
      }
      dx += forwardX;
      dy += forwardY;
    }
    // Keep the waypoint reachable after sidestepping, particularly at tight corners.
    const length = Math.hypot(dx, dy);
    if (length < 0.01) return undefined;
    const scale = Math.min(1, 0.5 / length);
    const probe = { x: current.x + dx * scale, y: current.y + dy * scale };
    if (Math.abs(probe.x) > 9 || Math.abs(probe.y) > 19 || !clear(map, current, probe)
        || (next && !clear(map, probe, next))) return next;
    return probe;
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
      const recovering = player.hp < player.maxHp * (brain.recovering ? 0.75 : 0.3);
      if (now >= brain.planAt || brain.recovering !== recovering) {
        brain.recovering = recovering;
        brain.planAt = now + 300 + Math.random() * 200;
        brain.path = route(map, current, goalFor(player, brain, now));
      }
      const path = brain.path;
      while (path.length && distance(current, path.at(-1)) < 0.01) path.pop();
      while (path.length > 1 && clear(map, current, path.at(-2))) path.pop();
      const next = steer(player, path.at(-1));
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
      fire(player, brain, brain.target, now);
    }
    if (moves.length) send({ tag: 'MOVE_BATCH', moves });
  };
}

module.exports = { createJamBots };
