const { createDefenseMap, createPotions } = require('./team-defense.cjs');
const { createBattleRoyaleRules, royaleSpawns, royaleBoxes } = require('./battle-royale.cjs');

function battlePlayer(profile, tables, slot) {
  const hero = tables.get('CharacterTable').find((row) => row.CharacterID === profile.char_id);
  const upgrade = tables.get('CharacterUpgradeTable').find((row) =>
    row.Tier === hero.Tier && row.Level === profile.health_lv);
  const maxHp = profile.health_lv ? hero.Hp * upgrade.Upgrade_HP / 100 : hero.Hp;
  function attack(kind, level) {
    const shot = tables.get('ShotTypeTable').find((row) => row.ShotID === hero[`${kind}_ShotID`]);
    const bullet = tables.get('BulletTypeTable').find((row) => row.BulletID === hero[`${kind}_BulletID`]);
    const scale = JSON.parse(hero[`${kind}_Upgrade`])[level] / 100;
    return {
      count: shot.ProjectileCount, damage: bullet.BulletDamage * scale, heal: bullet.BulletCure * scale,
      delay: shot.ShotDelay * 1000,
      speedRate: bullet.IsRestrict ? 0 : bullet.SpeedChangeRate,
      speedTime: bullet.IsRestrict ? bullet.RestrictTime : bullet.IsSpeedChange ? bullet.SpeedChangeTime : 0,
      summon: bullet.IsSummon ? { prefab: bullet.TurretID, limit: bullet.MaxSummon, level, range: shot.ShotRange } : null,
      followsCaster: bullet.BulletType === 3 || bullet.BulletType === 4,
      mine: bullet.BulletType === 5,
      pulseArea: bullet.BulletID === 'Bullet_S_020' || (bullet.BulletType === 2 && bullet.BulletDamage > 0 && bullet.BulletCure > 0)
        ? { range: shot.ShotRange, radius: bullet.BulletRange, travel: shot.ShotSpeed * 1000 } : null,
      repeat: bullet.AttackTerm * 1000, duration: bullet.AttackDuration * 1000,
      range: shot.ShotRange + bullet.BulletRange + 2,
      lifetime: (shot.ShotSpeed + shot.ProjectileCount * shot.ShotInterval + bullet.AttackDuration + 2) * 1000,
    };
  }
  return {
    gsn: profile.gsn, slot, side: slot % 2, maxHp, hp: maxHp, gems: 0, shots: new Map(),
    bodyOffset: ['C_003', 'C_005', 'C_006', 'C_021'].includes(hero.PrefabID) ? 0.1
      : ['C_010', 'C_014', 'C_015', 'C_016'].includes(hero.PrefabID) ? -0.1 : 0,
    kills: 0, deaths: 0, collected: 0, potions: 0,
    totalPotions: 0, turretKills: 0, towerDamage: 0,
    attacks: [attack('Primary', profile.primary_lv), attack('Super', profile.super_lv)],
  };
}

function createCombat(profiles, tables, start, end, emit, { defense, royale, spawns, potions = defense?.potions } = {}) {
  const withGems = !defense && !royale;
  const maxX = royale ? 21 : 11;
  let nextDeadline = end;
  const players = profiles.map((profile, slot) => battlePlayer(profile, tables, slot));
  if (royale) {
    for (const player of players) {
      player.side = player.slot;
      const [x, y] = spawns[profiles[player.slot].spawn_idx];
      player.position = { x, y };
      trackExposure(player, start);
    }
    for (const box of potions.boxes) {
      box.disableAt = royale.poisonAt(box.position.x, box.position.y + 0.1, 0.6) + 5000;
    }
  }
  const actors = defense ? [...players, ...defense.turrets] : players;
  const targets = [...actors, ...(defense?.bases ?? []), ...(potions?.boxes ?? [])];
  const summons = new Map();
  const tickActors = [];
  const summonOwner = (gsn) => summons.get(gsn)?.owner.gsn;
  const gems = new Map();
  let nextId = 0;
  let nextSpawn = start + 100;
  let countdown = 0;
  let firstKill;

  // A position change must not move a player out of damage already due.
  function movementNeedsTick(now) {
    return now >= nextDeadline || (countdown !== 0 && now >= countdown);
  }

  function trackExposure(actor, now) {
    royale.trackExposure(actor, now);
    // Poison damage uses a strict > comparison with integer millisecond timestamps.
    nextDeadline = Math.min(nextDeadline, actor.poisonSince + 2001);
  }

  function score() {
    let scoreA = 0;
    let scoreB = 0;
    for (const player of players) {
      if (player.side === 0) scoreA += player.gems;
      else scoreB += player.gems;
    }
    return { scoreA, scoreB };
  }

  function updateScore(now) {
    const totals = score();
    if (totals.scoreA < 10 && totals.scoreB < 10) countdown = 0;
    else if (!countdown) countdown = now + 15000;
    emit({ tag: 'SCORE', ...totals, countdown_ms: String(countdown) });
  }

  function spawn(x, y, now) {
    const objID = ++nextId;
    gems.set(objID, { x, y, ready: now + 250 });
    emit({ tag: 'SPAWNJAM', objID, x, y });
  }

  function life(player, delta, now, attacker) {
    player.hp = Math.max(0, Math.min(player.maxHp, player.hp + delta));
    if (delta < 0) player.recoverAt = now + 6000;
    emit({ tag: 'LIFE', gsn: player.gsn, hp: player.hp, sGsn: attacker?.gsn,
      ...(royale && delta < 0 && !attacker && { cause: 'poison' }) });
    if (player.hp > 0) return;
    if (player.owner || player.turret) {
      player.shots.clear();
      if (player.owner) summons.delete(player.gsn);
      if (player.turret) attacker.turretKills++;
      return;
    }
    potions?.dropPotion(player.position, now, emit);
    if (royale) {
      player.shots.clear();
      for (const unit of summons.values()) {
        if (unit.owner !== player) continue;
        summons.delete(unit.gsn);
        emit({ tag: 'LIFE', gsn: unit.gsn, hp: 0 });
      }
      royale.eliminate(player.gsn, attacker?.gsn ?? null, now);
      const { remaining } = royale.standings();
      emit({ tag: 'ELIMINATED', gsn: player.gsn, remaining, rank: remaining + 1 });
      return;
    }
    player.deaths++;
    attacker.kills++;
    if (!attacker.turret) firstKill ??= attacker.gsn;
    player.respawnAt = now + 5000;
    nextDeadline = Math.min(nextDeadline, player.respawnAt);
    for (const [key, shot] of player.shots) {
      if (!shot.attack.mine) player.shots.delete(key);
    }
    if (defense) return;
    dropGems(player, now);
  }

  function dropGems(player, now) {
    for (let i = 0; i < player.gems; i++) {
      const angle = i * 2 * Math.PI / player.gems;
      const { x, y } = player.position;
      spawn(Math.max(-10, Math.min(10, x + Math.cos(angle) * 0.6)),
        Math.max(-20, Math.min(20, y + Math.sin(angle) * 0.6)), now);
    }
    player.gems = 0;
    updateScore(now);
  }

  function retire(gsn, now) {
    const player = players.find(p => p.gsn === gsn);
    player.respawnAt = Infinity;
    player.shots.clear();
    for (const unit of summons.values()) {
      if (unit.owner === player) life(unit, -unit.hp, now);
    }
    if (!player.hp) return;
    player.hp = 0;
    emit({ tag: 'LIFE', gsn, hp: 0 });
    if (player.gems) dropGems(player, now);
  }

  function spawnSummon(owner, spec, { idx, dPos, cPos }, now) {
    if (!dPos || Math.abs(dPos.x) > maxX || Math.abs(dPos.y) > 21
        || Math.hypot(dPos.x - cPos.x, dPos.y - cPos.y) > spec.range + 2) return false;
    const active = [...summons.values()].filter((actor) => actor.owner === owner);
    if (active.length >= spec.limit) summons.delete(active[0].gsn);
    const type = tables.get('CharacterTable').find((row) => row.PrefabID === spec.prefab);
    const unit = battlePlayer({
      gsn: `${owner.gsn}_${idx}`, char_id: type.CharacterID, health_lv: 0, primary_lv: spec.level, super_lv: 0,
    }, tables, owner.slot);
    unit.owner = owner;
    unit.side = owner.side;
    unit.position = { x: dPos.x, y: dPos.y };
    if (royale) trackExposure(unit, now);
    summons.set(unit.gsn, unit);
    return true;
  }

  function inBounds(position) {
    return Math.abs(position.x) <= maxX && Math.abs(position.y) <= 21;
  }

  function action(packet, now) {
    if (royale && (now < start || royale.tick(now))) return false;
    const player = actors.find((p) => p.gsn === packet.gsn) || summons.get(packet.gsn);
    if (!player) return false;
    const { tag, cPos, idx, wID } = packet;
    if (!player.hp && (royale || !(tag === 'FIRE_END' && player.attacks[wID]?.mine))) return false;
    if ((player.turret || player.owner) && (tag === 'MOVE' || wID !== 0)) return false;
    if (tag === 'FIRE_END') {
      player.shots.delete(`${wID}:${idx}`);
      return true;
    }
    if (!inBounds(cPos)) return false;
    if (tag === 'FIRE') {
      const attack = player.attacks[wID];
      if (idx <= (player.lastShot || 0)) return false;
      if (player.turret || player.owner) {
        if (now < player.nextFire || Math.hypot(cPos.x - player.position.x, cPos.y - player.position.y) > 0.1) return false;
        player.nextFire = now + attack.delay * 0.9;
      }
      if (attack.summon && !spawnSummon(player, attack.summon, packet, now)) return false;
      let area;
      if (attack.pulseArea && attack.followsCaster) {
        area = { next: now, until: now + attack.duration };
      } else if (attack.pulseArea) {
        if (!packet.dPos) return false;
        const dx = packet.dPos.x - cPos.x, dy = packet.dPos.y - cPos.y;
        const { range, travel } = attack.pulseArea;
        const scale = Math.min(1, range / (Math.hypot(dx, dy) || 1));
        area = { x: cPos.x + dx * scale, y: cPos.y + dy * scale, next: now + travel, until: now + travel + attack.duration };
      }
      player.lastShot = idx + attack.count - 1;
      if (area) nextDeadline = Math.min(nextDeadline, area.next);
      player.recoverAt = now + 6000;
      for (let i = 0; !attack.summon && i < attack.count; i++) {
        // A placed mine waits for contact; Unity sends FIRE_END when it returns to the pool.
        const expires = attack.mine ? end : now + attack.lifetime;
        player.shots.set(`${wID}:${idx + i}`, { attack, area, origin: cPos, expires, hits: new Map() });
      }
    }
    if (!player.turret && !player.owner) player.position = cPos;
    if (royale) {
      if (player.owner) player.facing = cPos.z;
      trackExposure(player, now);
    }
    return true;
  }

  // Unity reports projectile contact, never the amount of damage or the resulting HP.
  function contact(sender, packet, now) {
    if (royale && (now < start || royale.tick(now))) return false;
    const player = actors.find((p) => p.gsn === sender) || summons.get(sender);
    const target = targets.find((p) => p.gsn === packet.gsn) || summons.get(packet.gsn);
    if (!player || !target?.hp || !Number.isInteger(packet.idx) || ![0, 1].includes(packet.wID)) return false;
    const shot = player.shots.get(`${packet.wID}:${packet.idx}`);
    if (!shot || now >= shot.expires || (!player.hp && !shot.attack.mine)) return false;
    const { attack, origin, hits } = shot;
    if (royale && player.side === target.side && player !== target) return false;
    const delta = player.side === target.side ? attack.heal : -attack.damage;
    const structure = target.base || target.turret || target.objID;
    if (shot.area && !structure && !target.owner) return false;
    if (structure && (player.side === target.side || player.turret)) return false;
    if (!delta || (!structure && !target.owner && delta < 0 && now < (target.shieldUntil || start + 5000))) return false;
    const source = attack.followsCaster ? player.position : origin;
    if (!target.position || Math.hypot(source.x - target.position.x, source.y - target.position.y) > attack.range) return false;
    const hit = hits.get(target);
    if (hit && (!attack.repeat || now < hit.next || now >= hit.until)) return false;
    hits.set(target, { next: now + attack.repeat * 0.9, until: hit?.until ?? now + attack.duration });
    if (target.objID) {
      const damage = Math.min(target.hp, attack.damage);
      target.hp -= damage;
      if (!target.hp) target.openAt = now + 500;
      emit({ tag: 'BOX_HP', objID: target.objID, hp: target.hp });
    } else if (target.base) {
      const damage = defense.towers.hit(player.side, attack.damage, now);
      if (!damage) return false;
      target.hp -= damage;
      (player.owner ?? player).towerDamage += damage;
      emit({ tag: 'TOWER', side: target.side, hp: target.hp, sGsn: player.owner?.gsn ?? sender });
    } else {
      life(target, delta, now, player.owner ?? player);
      if (!target.owner && !target.turret && target.hp && delta < 0 && attack.speedTime > 0) {
        if (botStep) {
          target.speedRate = attack.speedRate;
          target.speedUntil = now + attack.speedTime * 1000;
        }
        emit({ tag: 'SPEED', gsn: target.gsn, rate: attack.speedRate, time: attack.speedTime });
      }
    }
    return true;
  }

  // Fixed fields stay at the landing point; Pharaoh's field moves with the caster.
  function pulseArea(caster, { attack, area }, now) {
    if (now < area.next || now >= area.until) return;
    area.next += attack.repeat;
    const center = attack.followsCaster ? caster.position : area;
    for (const target of players) {
      if (!target.hp || !target.position
          || Math.hypot(target.position.x - center.x, target.position.y - center.y) > attack.pulseArea.radius) continue;
      if (caster.side === target.side) {
        if (attack.heal > 0 && target.hp < target.maxHp) life(target, attack.heal, now, caster);
      } else if (now >= (target.shieldUntil || start + 5000)) {
        life(target, -attack.damage, now, caster);
      }
    }
  }

  function outcome(now) {
    if (royale) return royale.tick(now);
    if (defense) return defense.towers.tick(now);
    if (now >= end || (countdown && now >= countdown)) return score();
  }

  function tick(now) {
    if (now < start) return;
    const result = outcome(now);
    if (result) return result;
    nextDeadline = end;
    if (royale) {
      for (const actor of actorsForTick()) {
        if (!actor.hp || (actor.owner && !actor.owner.hp)) continue;
        const exposed = now >= actor.poisonSince;
        if (!actor.owner && exposed !== Boolean(actor.exposed)) {
          actor.exposed = exposed;
          emit({ tag: 'POISON', gsn: actor.gsn, exposed });
        }
        while (actor.hp && now > actor.poisonSince + 2000) {
          actor.poisonSince += 2000;
          life(actor, -800, now);
          const finished = royale.tick(now);
          if (finished) return finished;
        }
        if (actor.hp) nextDeadline = Math.min(nextDeadline, actor.poisonSince + 2001);
      }
    }
    potions?.updatePotions(players, now, emit);
    if (withGems && now >= nextSpawn) {
      spawn(Math.random() * 3 - 1.5, Math.random() * 3 - 1.5, now);
      nextSpawn += 10000;
    }
    for (const player of actorsForTick()) {
      for (const [key, shot] of player.shots) {
        if (now >= shot.expires) player.shots.delete(key);
        else if (shot.area) {
          pulseArea(player, shot, now);
          if (shot.area.next < shot.area.until) nextDeadline = Math.min(nextDeadline, shot.area.next);
          const result = royale?.tick(now);
          if (result) return result;
        }
      }
      if (player.turret || player.owner) continue;
      if (!royale && !player.hp && now >= player.respawnAt) {
        player.maxHp -= player.potions * 200;
        player.potions = 0;
        player.hp = player.maxHp;
        player.position = null;
        player.shieldUntil = now + 5000;
        emit({ tag: 'RESPAWN', gsn: player.gsn, spawn: player.slot });
      }
      if (!player.hp) {
        if (!royale) nextDeadline = Math.min(nextDeadline, player.respawnAt);
        continue;
      }
      if (player.hp < player.maxHp && now >= player.recoverAt) {
        life(player, player.maxHp * 0.2, now);
        player.recoverAt = now + 1500;
      }

      if (!withGems || !player.position) continue;
      for (const [objID, gem] of gems) {
        if (now < gem.ready || Math.hypot(player.position.x - gem.x, player.position.y - gem.y) > 0.8) continue;
        gems.delete(objID);
        player.gems++;
        player.collected++;
        emit({ tag: 'GETJAM', objID, gsn: player.gsn, cCnt: player.gems });
        updateScore(now);
      }
    }
  }

  // Summons can disappear during a pulse. Keep the original iteration order
  // without allocating a fresh snapshot on every pass.
  function actorsForTick() {
    tickActors.length = 0;
    if (!summons.size) return actors;
    for (const actor of actors) tickActors.push(actor);
    for (const unit of summons.values()) tickActors.push(unit);
    return tickActors;
  }

  function botCounters(bots) {
    const counter = (p) => ({ gsn: p.gsn, idx: p.lastShot || 0,
      ...(royale && { x: p.position.x, y: p.position.y }) });
    const handoff = { actors: players.filter((p) => bots.has(p.gsn)).map(counter) };
    if (defense) handoff.turrets = defense.turrets.filter((p) => p.hp > 0).map(counter);
    return handoff;
  }

  function standings() {
    if (royale) {
      const result = royale.standings();
      for (const row of result.rows) row.totalPotions = players[row.slot].totalPotions;
      return result;
    }
    const rows = players.map(({ gsn, slot, kills, deaths, collected, gems, totalPotions, turretKills, towerDamage }) => ({
      gsn, slot, kills, deaths, collected, gems, totalPotions, turretKills, towerDamage, firstKill: firstKill === gsn,
    }));
    // Use one scoring rule for both teams. Slot order breaks otherwise exact ties.
    const objective = (p) => defense ? Math.floor(p.towerDamage * 10 / defense.maxHp) : p.gems;
    const points = (p) => p.kills * 3 - p.deaths * 2 + objective(p) * 5;
    const mvp = [...rows].sort((a, b) => points(b) - points(a) || b.kills - a.kills
      || a.deaths - b.deaths || objective(b) - objective(a))[0].gsn;
    return { ...(defense ? defense.towers.score() : score()), mvp, rows };
  }

  let botStep;
  function enableJamBots(bots, map, send) {
    const { createJamBots } = require('./jam-bots.cjs');
    botStep = createJamBots({ players, profiles, tables, gems, bots, map, start, action, contact, send });
  }

  return { action, contact, tick, outcome, movementNeedsTick, inBounds, botCounters, summonOwner, standings, retire, towerHp: defense?.maxHp,
    enableJamBots, stepBots: now => botStep(now),
    poisonMs: royale?.poisonMs, isAlive: royale?.isAlive };
}

function createTeamJam(profiles, tables, start, end, emit) {
  return createCombat(profiles, tables, start, end, emit);
}

function createDefenseCombat(profiles, tables, start, end, emit, mapIdx) {
  const defense = createDefenseMap(tables, mapIdx, start, end, (profile) => battlePlayer(profile, tables));
  return createCombat(profiles, tables, start, end, emit, { defense });
}

function createRoyaleCombat(profiles, tables, start, end, emit, mapIdx) {
  const royale = createBattleRoyaleRules(profiles, tables, start);
  return createCombat(profiles, tables, start, end, emit, {
    royale, spawns: royaleSpawns[mapIdx], potions: createPotions(royaleBoxes[mapIdx]),
  });
}

module.exports = { createTeamJam, createDefenseCombat, createRoyaleCombat };
