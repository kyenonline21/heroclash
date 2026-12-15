function createDefenseTowers(maxHp, start, end) {
  if (!Number.isFinite(maxHp) || maxHp <= 0 || !Number.isFinite(start) || !Number.isFinite(end) || end <= start) {
    throw new RangeError('Invalid Defense tower HP or match interval.');
  }
  const hp = [maxHp, maxHp];
  let finished = false;

  function score() {
    return { scoreA: hp[0], scoreB: hp[1] };
  }

  function tick(now) {
    if (!Number.isFinite(now)) throw new RangeError('Invalid Defense match time.');
    if (now >= end) finished = true;
    if (finished) return score();
  }

  function hit(attackerSide, damage, now) {
    if ((attackerSide !== 0 && attackerSide !== 1) || !Number.isFinite(damage) || damage <= 0) {
      throw new RangeError('Invalid Defense tower hit.');
    }
    if (tick(now) || now < start) return 0;
    const target = 1 - attackerSide;
    const applied = Math.min(hp[target], damage);
    hp[target] -= applied;
    finished = hp[target] === 0;
    return applied;
  }

  return { hit, score, tick };
}

// InGameScene_TDB spawn points, in Idx_Turret order (0-3 team A, 4-7 team B).
const layouts = [
  { towerY: 15.8, turrets: [[5, -13], [-5, -13], [4, -7], [-4, -7], [-5, 13], [5, 13], [-4, 7], [4, 7]] },
  { towerY: 17.6, turrets: [[4, -12], [-4, -12], [5, -5], [-5, -5], [-4, 13], [4, 13], [-5, 6], [5, 6]] },
  { towerY: 15.8, turrets: [[5, -12], [-5, -12], [5, -5], [-5, -5], [-5, 12.6], [5, 12.6], [-5, 5.6], [5, 5.6]] },
];

// Map_DB_01..03 neutral chests, ordered by idx_Chest (1-6).
const boxPositions = [
  [[7.7, -5.4], [7.7, 5.2], [-7.7, -5.4], [-7.7, 5.2], [-1.6, 0.3], [1.6, 0.3]],
  [[9, -1.5], [9, 1.5], [-9, -1.5], [-9, 1.5], [-1.2, 0], [1.2, 0]],
  [[2.8, -8.4], [2.8, 8.4], [-2.8, -8.4], [-2.8, 8.4], [-9, 0], [9, 0]],
];

function createDefenseMap(tables, mapIdx, start, end, makeActor) {
  const layout = layouts[mapIdx];
  const characters = tables.get('CharacterTable');
  const maxHp = characters.find((row) => row.PrefabID === 'T_002').Hp;
  const turret = characters.find((row) => row.PrefabID === 'T_001');
  const towers = createDefenseTowers(maxHp, start, end);
  const bases = [0, 1].map((side) => ({
    gsn: `tower-${side}`, side, base: true, position: { x: 0, y: side ? layout.towerY : -layout.towerY },
    hp: maxHp,
  }));
  const turrets = layout.turrets.map(([x, y], index) => ({
    ...makeActor({ gsn: `TurretAi_0${index}`, char_id: turret.CharacterID, health_lv: 0, primary_lv: 0, super_lv: 0 }),
    turret: true, side: index < 4 ? 0 : 1, position: { x, y },
  }));
  return { towers, bases, turrets, maxHp, potions: createPotions(boxPositions[mapIdx]) };
}

function createPotions(positions) {
  const boxes = positions.map(([x, y], index) => ({
    gsn: `box-${index + 1}`, objID: index + 1, position: { x, y }, hp: 1400, maxHp: 1400,
  }));

  const drops = new Map();
  let nextDropId = 100;

  function dropPotion({ x, y }, now, emit) {
    const objID = ++nextDropId;
    drops.set(objID, { objID, position: { x, y }, openAt: now + 200 });
    emit({ tag: 'DROP_POTION', objID, x, y });
  }

  function updatePotions(players, now, emit) {
    function collect({ objID, position, openAt }) {
      if (now < openAt) return false;
      const player = players.find((p) => p.hp > 0 && p.position
        && Math.hypot(p.position.x - position.x, p.position.y - position.y) < 1.2);
      if (!player) return false;
      player.potions++;
      player.totalPotions++;
      player.maxHp += 200;
      player.hp += 200;
      emit({ tag: 'POTION', objID, gsn: player.gsn, cCnt: player.potions });
      return true;
    }

    for (const box of boxes) {
      if (now >= box.disableAt) {
        if (!box.disabled) {
          box.disabled = true;
          box.hp = 0;
          emit({ tag: 'BOX_HIDE', objID: box.objID });
        }
        continue;
      }
      if (box.hp > 0) continue;
      if (box.respawnAt) {
        if (now >= box.respawnAt) {
          box.hp = box.maxHp;
          box.respawnAt = 0;
          emit({ tag: 'BOX_RESPAWN', objID: box.objID });
        }
        continue;
      }
      if (collect(box)) box.respawnAt = now + 25000;
    }
    for (const drop of drops.values()) {
      if (collect(drop)) drops.delete(drop.objID);
    }
  }

  return { boxes, dropPotion, updatePotions };
}

module.exports = { createDefenseTowers, createDefenseMap, createPotions };
