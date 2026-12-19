const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { test } = require('node:test');
const { DatabaseSync } = require('node:sqlite');
const { createBootstrapServer, developmentOptions, productionOptions } = require('./bootstrap-server.cjs');

const project = path.join(__dirname, '..');
const table = (name) => JSON.parse(fs.readFileSync(path.join(
  project, 'Assets', 'Resources', 'jsonres', `JSON${name}Table.json`,
), 'utf8'));

async function start(databasePath = ':memory:', options = {}) {
  const server = createBootstrapServer({ ...options, databasePath });
  await new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(0, '127.0.0.1', resolve);
  });
  const baseUrl = `http://127.0.0.1:${server.address().port}`;
  return {
    baseUrl,
    io: server.io,
    async post(fields, multipart = false) {
      let body = new URLSearchParams(fields);
      if (multipart) {
        body = new FormData();
        for (const [key, value] of Object.entries(fields)) {
          body.append(key, value);
        }
      }
      const response = await fetch(`${baseUrl}/mph`, { method: 'POST', body });
      assert.equal(response.status, 200);
      return response.json();
    },
    async close() {
      if (server.io) {
        await server.io.close();
        return;
      }
      await new Promise((resolve, reject) => {
        server.close((error) => error ? reject(error) : resolve());
        server.closeAllConnections();
      });
    },
  };
}

function guest(identity = crypto.randomUUID(), extra = {}) {
  return {
    pg: 'check_login', memberType: '1', memberId: identity, udid: identity,
    gsn: '', timezone_offset: '420', ...extra,
  };
}

function authenticated(login, pg, extra = {}) {
  return { pg, gsn: login.data.gsn, sessionid: login.data.sessionid, ...extra };
}

function success(response) {
  assert.equal(response.result, 'success', JSON.stringify(response));
  return response.data;
}

function error(response, code) {
  assert.equal(response.result, 'error');
  assert.equal(response.data.code, code);
  assert.match(response.data.code, /^\d+$/, 'SystemMsg.net_error must be able to int.Parse(code)');
  assert.ok(response.data.message.length > 0);
}

test('device region updates the saved flag only for supported codes on successful login', async (t) => {
  const app = await start();
  t.after(() => app.close());
  const identity = guest();
  const original = success(await app.post({ ...identity, country: 'ZZ' }));
  assert.equal(original.country, 'G9');
  assert.equal(success(await app.post({ ...identity, country: 'vn' }, true)).country, 'VN');
  for (const country of ['', 'ZZ', 'G9', 'en-US']) {
    assert.equal(success(await app.post({ ...identity, country })).country, 'VN');
  }
  error(await app.post(guest(undefined, { gsn: original.gsn, country: 'US' })), '4001');
  assert.equal(success(await app.post(identity)).country, 'VN');
  assert.equal(success(await app.post({ ...identity, country: 'JP' })).country, 'JP');
  assert.equal(success(await app.post(identity)).country, 'JP');
});

test('email registration keeps the current save and restores it on another device', async (t) => {
  const app = await start();
  t.after(() => app.close());
  const identity = guest();
  const first = await app.post(identity);
  const other = await app.post(guest());
  success(await app.post(authenticated(first, 'user_nickupdate', { nickname: 'Hero123' })));
  const lobby = success(await app.post(authenticated(first, 'check_lobby')));
  const credentials = { email: 'Player@example.org', password: 'test + & = password' };
  const register = authenticated(first, 'email_register', credentials);
  error(await app.post({ ...register, sessionid: other.data.sessionid }), '4001');
  error(await app.post({ ...register, password: 'short' }), '4000');
  assert.deepEqual(success(await app.post(register, true)), { gsn: first.data.gsn });
  assert.deepEqual(success(await app.post(authenticated(first, 'check_lobby'))), lobby);
  assert.equal(success(await app.post(identity)).email_registered, '1');
  error(await app.post(authenticated(other, 'email_register', credentials)), '4090');
  error(await app.post({ ...register, email: 'different@example.org' }), '4090');
  const login = authenticated(other, 'email_login', { ...credentials, email: 'player@example.org' });
  error(await app.post({ ...login, password: 'incorrect' }), '4003');
  const restored = success(await app.post(login));
  assert.equal(restored.gsn, first.data.gsn);
  assert.notEqual(restored.device, identity.memberId);
  error(await app.post(guest(restored.device + '0')), '4001');
  const next = await app.post(guest(restored.device, { gsn: restored.gsn }));
  assert.equal(success(next).google_play_account,
    crypto.createHash('sha256').update(`google-play:${identity.memberId}`).digest('hex'));
  assert.deepEqual(success(await app.post(authenticated(next, 'check_lobby'))), lobby);
});

test('guest -> tutorial nickname -> exact lobby and legacy string-encoded heroes', async (t) => {
  const app = await start();
  t.after(() => app.close());
  const identity = guest();
  const login = await app.post(identity, true);
  success(login);
  assert.equal(login.data.result, '2');
  assert.match(login.data.gsn, /^\d+$/);
  assert.match(login.data.sessionid, /^[a-f0-9]{64}$/);
  const pending = await app.post({ ...identity, gsn: login.data.gsn });
  assert.equal(success(pending).gsn, login.data.gsn);
  assert.equal(pending.data.result, '2', 'Unfinished tutorial must resume on next login');

  const before = success(await app.post(authenticated(login, 'check_lobby')));
  assert.equal(before.tutorial_completed, '0', 'Lobby must expose the server tutorial gate for client recovery');
  error(await app.post(authenticated(login, 'game_entryfee', battleFields(1))), '4003');
  assert.equal(before.user_info.gold, '0');
  assert.equal(before.chest_info[2].chest_id, '0');
  const nickname = 'AnhH\u00f9ng';
  assert.deepEqual(success(await app.post(
    authenticated(login, 'user_nickupdate', { nickname }), true,
  )), { nick: nickname });
  const lobby = success(await app.post(authenticated(login, 'check_lobby')));
  assert.equal(lobby.tutorial_completed, '1');
  const user = lobby.user_info;
  const common = table('Common')[0];
  const userSource = fs.readFileSync(path.join(
    project, 'Assets', 'Scripts', 'Assembly-CSharp', 'NetUserInfo.cs',
  ), 'utf8');
  const requiredKeys = [...userSource.matchAll(/dictionary\["([^"]+)"\]/g)].map((match) => match[1]);
  assert.deepEqual(Object.keys(user).sort(), requiredKeys.sort());
  assert.equal(user.nickname, nickname);
  for (const key of requiredKeys.filter((key) => key !== 'nickname')) {
    assert.match(user[key], /^-?\d+$/, key);
  }
  assert.equal(user.gold, String(common.TutoReward_Gold));
  assert.equal(user.jewel, String(common.TutoReward_Jewel));
  assert.equal(user.level, '1');
  assert.equal(user.exp, '0');
  assert.equal(user.league_flag, '0');
  assert.ok(table('League').some((row) => String(row.LeagueID) === user.grade));
  assert.deepEqual(lobby.purchase, []);
  assert.deepEqual(lobby.chest_info.map((chest) => chest.slot_id), ['1', '2', '3', '4', '5', '6']);
  for (const chest of lobby.chest_info) {
    if (chest.chest_id !== '0') {
      assert.ok(table('Chest').some((row) => String(row.ChestID) === chest.chest_id));
    }
    assert.match(chest.complete_value, chest.complete_type === '1' ? /^\d{14}$/ : /^\d+$/);
  }
  assert.equal(lobby.chest_info[0].complete_type, '1');
  assert.equal(lobby.chest_info[1].complete_type, '2');
  assert.equal(lobby.chest_info[2].complete_type, '0');
  assert.equal(lobby.chest_info[2].chest_id, '304001');
  assert.deepEqual(lobby.battle_mode.map((mode) => mode.modeId),
    table('BattleMode').map((row) => String(row.ModeID)));
  const now = new Date().toISOString().slice(0, 19).replace(/[-T:]/g, '');
  for (const mode of lobby.battle_mode) {
    assert.equal(mode.bonusGold, '0');
    assert.match(mode.init_time, /^\d{14}$/);
    assert.ok(mode.init_time > now, 'Expired reset times would make the lobby refresh forever');
  }
  const heroes = success(await app.post(authenticated(login, 'character_getlist', { char_id: '0' })));
  const parsed = heroes.characterList.map((value) => {
    assert.equal(typeof value, 'string', 'NetHeroInfo reads JSONObject.str');
    return JSON.parse(value);
  });
  assert.deepEqual(parsed.map((hero) => hero.char_id),
    [String(common.TutoReward_Char_1), String(common.TutoReward_Char_2)]);
  assert.ok(parsed.some((hero) => hero.char_id === user.rep_hero));
  const heroSource = fs.readFileSync(path.join(
    project, 'Assets', 'Scripts', 'Assembly-CSharp', 'NetHeroInfo.cs',
  ), 'utf8');
  const heroKeys = [...heroSource.matchAll(/dictionary\["([^"]+)"\]/g)].map((match) => match[1]);
  for (const hero of parsed) {
    assert.deepEqual(Object.keys(hero).sort(), [...heroKeys].sort());
    for (const value of Object.values(hero)) {
      assert.match(value, /^\d+$/);
    }
  }
  const filtered = success(await app.post(authenticated(
    login, 'character_getlist', { char_id: user.rep_hero },
  )));
  assert.equal(filtered.characterList.length, 1);
  const returning = success(await app.post({ ...identity, gsn: login.data.gsn }));
  assert.equal(returning.result, '1');
  assert.equal(returning.gsn, login.data.gsn);
});

test('profile_imageupdate persists only owned icons and returns the Unity string ID', async t => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true' }));
  t.after(() => app.close());
  const identity = guest();
  const login = await app.post(identity);
  const change = (rep_hero, extra = {}) => app.post(authenticated(login, 'profile_imageupdate', { rep_hero, ...extra }), true);
  const heroes = success(await app.post(authenticated(login, 'character_getlist', { char_id: '0' })));
  const [first, second] = heroes.characterList.map(value => JSON.parse(value).char_id);
  error(await change(second), '4003');
  success(await app.post(authenticated(login, 'user_nickupdate', { nickname: 'IconTest' })));
  const before = success(await app.post(authenticated(login, 'check_lobby'))).user_info;
  assert.equal(before.rep_hero, first);
  assert.deepEqual(success(await change(second)), { rep_hero: second });
  assert.deepEqual(success(await change(second)), { rep_hero: second });
  error(await change(first, { sessionid: 'invalid' }), '4001');
  error(await change('1.5'), '4000');
  error(await change('999999'), '4004');
  const returning = await app.post({ ...identity, gsn: login.data.gsn });
  success(returning);
  const after = success(await app.post(authenticated(returning, 'check_lobby'))).user_info;
  assert.deepEqual(after, { ...before, rep_hero: second });
  assert.equal(success(await app.post(authenticated(returning, 'ranking_list'))).my_icon, second);
  const viewer = await battleGuest(app);
  const profile = success(await app.post(authenticated(viewer, 'player_profile', { target_gsn: login.data.gsn })));
  assert.equal(profile.rep_hero, second);
});

test('account, session, tutorial rewards and unlock timer persist across a server restart', async (t) => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'hero-pocket-api-'));
  const databasePath = path.join(directory, 'game.sqlite');
  let app;
  t.after(async () => {
    if (app) {
      await app.close();
    }
    fs.rmSync(directory, { recursive: true });
  });
  app = await start(databasePath);
  const identity = guest();
  const login = await app.post(identity);
  success(login);
  success(await app.post(authenticated(login, 'user_nickupdate', { nickname: 'TestHero' })));
  const chest = success(await app.post(authenticated(login, 'check_lobby'))).chest_info[2];
  const fields = authenticated(login, 'chest_unlock', {
    slot_id: '3', chest_id: '304001', chest_instance: chest.chest_instance, request_id: crypto.randomUUID(),
  });
  const unlocked = success(await app.post(fields));
  assert.match(unlocked.completeValue, /^\d{14}$/);
  const duration = table('Chest').find((row) => row.ChestID === 304001).OpenTime;
  const parts = unlocked.completeValue.match(/^(\d{4})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})$/);
  const unlockedAt = Date.UTC(Number(parts[1]), Number(parts[2]) - 1, Number(parts[3]),
    Number(parts[4]), Number(parts[5]), Number(parts[6]));
  assert.ok(Math.abs(unlockedAt - (Date.now() + duration * 60000)) < 2000,
    'Tutorial chest must use its table duration rather than an instant test unlock');
  assert.deepEqual(success(await app.post(fields)), unlocked, 'Retry must not reset the timer');
  const before = success(await app.post(authenticated(login, 'check_lobby')));
  await app.close();
  app = undefined;
  app = await start(databasePath);
  const after = success(await app.post(authenticated(login, 'check_lobby')));
  assert.deepEqual(after, before, 'Saved session and all state survive reopening SQLite');
  assert.deepEqual(success(await app.post(fields)), unlocked);
  success(await app.post(authenticated(login, 'user_nickupdate', { nickname: 'TestHero' })));
  assert.deepEqual(success(await app.post(authenticated(login, 'check_lobby'))), before,
    'Repeated tutorial completion must not grant gold, jewels or chests again');
  error(await app.post(authenticated(login, 'user_nickupdate', { nickname: 'AnotherName' })), '4003');
  const relogin = success(await app.post({ ...identity, gsn: login.data.gsn }));
  assert.equal(relogin.gsn, login.data.gsn);
  assert.equal(relogin.result, '1');
  const db = new DatabaseSync(databasePath);
  try {
    assert.equal(db.prepare('SELECT COUNT(*) AS count FROM accounts').get().count, 1);
    const hash = crypto.createHash('sha256').update(login.data.sessionid).digest('hex');
    assert.ok(db.prepare('SELECT token_hash FROM sessions WHERE token_hash = ?').get(hash),
      'Only the session token hash is stored');
    const state = JSON.parse(db.prepare('SELECT state_json FROM accounts').get().state_json);
    state.battle_mode.forEach((mode) => {
      mode.init_time = '20000101000000';
      mode.bonusGold = '10';
    });
    db.prepare('UPDATE accounts SET state_json = ?').run(JSON.stringify(state));
    const refreshed = success(await app.post(authenticated(login, 'check_lobby')));
    assert.ok(refreshed.battle_mode.every((mode) => mode.init_time > '20000101000000' && mode.bonusGold === '0'));
    db.prepare('UPDATE sessions SET expires_at = 0').run();
    error(await app.post(authenticated(login, 'check_lobby')), '4001');
  } finally {
    db.close();
  }
});

test('tutorial completion rolls back its rewards if the database update fails', async (t) => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'hero-pocket-transaction-'));
  const databasePath = path.join(directory, 'game.sqlite');
  const app = await start(databasePath);
  const db = new DatabaseSync(databasePath);
  t.after(async () => {
    db.close();
    await app.close();
    fs.rmSync(directory, { recursive: true });
  });
  const login = await app.post(guest());
  success(login);
  const before = success(await app.post(authenticated(login, 'check_lobby')));
  db.exec(`CREATE TRIGGER reject_completion BEFORE UPDATE OF tutorial_completed ON accounts
    BEGIN SELECT RAISE(ABORT, 'Test-only simulated database failure'); END`);
  const failed = await fetch(`${app.baseUrl}/mph`, {
    method: 'POST',
    body: new URLSearchParams(authenticated(login, 'user_nickupdate', { nickname: 'AtomicHero' })),
  });
  assert.equal(failed.status, 500);
  error(await failed.json(), '5000');
  assert.deepEqual(success(await app.post(authenticated(login, 'check_lobby'))), before,
    'No nickname, gold, jewels or chest may be partially committed');
  assert.equal(db.prepare('SELECT tutorial_completed FROM accounts').get().tutorial_completed, 0);
  db.exec('DROP TRIGGER reject_completion');
  success(await app.post(authenticated(login, 'user_nickupdate', { nickname: 'AtomicHero' })));
  const after = success(await app.post(authenticated(login, 'check_lobby')));
  assert.equal(after.user_info.gold, String(table('Common')[0].TutoReward_Gold));
});

test('invalid identities, mismatched sessions and unimplemented APIs do not return fake success', async (t) => {
  const app = await start();
  t.after(() => app.close());
  const firstGuest = guest();
  const first = await app.post(firstGuest);
  const second = await app.post(guest());
  success(first);
  success(second);
  error(await app.post(guest(undefined, { gsn: first.data.gsn })), '4001');
  error(await app.post(guest(undefined, { memberType: '3' })), '4003');
  error(await app.post(guest(undefined, { memberId: 'different-from-udid' })), '4000');
  const legacy = success(await app.post(guest(undefined, { gsn: '999999999' })));
  assert.notEqual(legacy.gsn, '999999999');
  error(await app.post(authenticated(first, 'check_lobby', { gsn: second.data.gsn })), '4001');
  error(await app.post({ pg: 'check_lobby', gsn: first.data.gsn }), '4000');
  error(await app.post(authenticated(first, 'check_lobby', { sessionid: 'invalid' })), '4001');
  error(await app.post(authenticated(first, 'character_getlist', { char_id: '999999' })), '4004');
  error(await app.post(authenticated(first, 'user_nickupdate', { nickname: 'TooLongNickname' })), '4000');
  error(await app.post(authenticated(first, 'user_nickupdate', { nickname: ' ' })), '4000');
  error(await app.post(authenticated(first, 'chest_unlock', { slot_id: '3', chest_id: '304001' })), '4003');
  for (const pg of ['shop_repurchase', 'membership_switching', 'chest_double', 'chest_adtime', 'game_double']) {
    error(await app.post(authenticated(first, pg)), '4004');
  }
  const before = success(await app.post(authenticated(first, 'check_lobby')));
  success(await app.post(authenticated(second, 'user_nickupdate', { nickname: 'SecondHero' })));
  assert.deepEqual(success(await app.post(authenticated(first, 'check_lobby'))), before);
});

test('HTTP form validation and private database routes', async (t) => {
  const app = await start();
  t.after(() => app.close());
  for (const requestPath of ['/mph', '/data/game.sqlite']) {
    const response = await fetch(`${app.baseUrl}${requestPath}`);
    assert.equal(response.status, requestPath === '/mph' ? 405 : 404);
  }
  const cases = [
    { headers: { 'Content-Type': 'application/json' }, body: '{}', status: 415 },
    { headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, body: 'pg=check_login&pg=check_lobby', status: 400 },
    { headers: { 'Content-Type': 'multipart/form-data' }, body: 'not-a-form', status: 400 },
    { headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, body: 'x'.repeat(65537), status: 413 },
  ];
  for (const { headers, body, status } of cases) {
    const response = await fetch(`${app.baseUrl}/mph`, { method: 'POST', headers, body });
    assert.equal(response.status, status);
    error(await response.json(), '4000');
  }
  const fields = new FormData();
  fields.append('pg', 'check_login');
  fields.append('file', new Blob(['not-supported']), 'file.txt');
  const response = await fetch(`${app.baseUrl}/mph`, { method: 'POST', body: fields });
  assert.equal(response.status, 400);
  error(await response.json(), '4000');
});

async function battleGuest(app, identity = guest()) {
  const login = await app.post(identity);
  success(login);
  success(await app.post(authenticated(login, 'user_nickupdate', { nickname: 'BattleHero' })));
  return login;
}

function battleFields(mode = 1, overrides = {}) {
  return {
    room_id: crypto.randomUUID(), mode: String(mode), play_char_id: '201001', map_idx: '0',
    entry_user_cnt: '1', win: '1', battle_rank: mode === 3 ? '1' : '0', mvp: '0',
    ...overrides,
  };
}

async function play(app, login, fields) {
  success(await app.post(authenticated(login, 'game_entryfee', fields)));
  return success(await app.post(authenticated(login, 'game_singleresult', fields)));
}

test('Dev ignores the retired all-heroes flag and preserves normal hero ownership on login', async (t) => {
  const app = await start(':memory:', developmentOptions({ DEV_ALL_HEROES: 'true' }));
  const normal = await start();
  t.after(() => Promise.all([app.close(), normal.close()]));
  const identity = guest();
  const list = async (server, login) => success(await server.post(authenticated(login,
    'character_getlist', { char_id: '0' }))).characterList.map(JSON.parse);
  const starters = await list(normal, await normal.post(identity));
  const login = await app.post(identity);
  success(await app.post(authenticated(login, 'user_nickupdate', { nickname: 'Tester' })));
  const heroes = await list(app, login);
  assert.equal(heroes.length, 2);
  assert.deepEqual(heroes, starters);
  error(await app.post(authenticated(login, 'game_entryfee', battleFields(2, { play_char_id: '201005' }))), '4004');
  const returning = await app.post({ ...identity, gsn: login.data.gsn });
  assert.equal(success(returning).result, '1');
  assert.deepEqual(await list(app, returning), heroes);
});

test('local Dev isolates its API, preserves bot battles and disables payments', async (t) => {
  const options = developmentOptions({});
  assert.equal(path.basename(options.databasePath), 'game-dev.sqlite');
  assert.throws(() => createBootstrapServer({ development: true }), /production database/);
  assert.throws(() => developmentOptions({ MULTIPLAYER_ENABLED: 'yes' }), /true or false/);
  const app = await start(':memory:', options);
  t.after(() => app.close());
  assert.equal(app.io, undefined);
  const config = await (await fetch(`${app.baseUrl}/mph_config.json`)).json();
  assert.equal(config.environment, 'development');
  assert.equal(config.api, 'http://127.0.0.1:3100/mph');
  assert.equal(config.host, '127.0.0.1');
  assert.equal(config.port, '3100');
  assert.equal(config.multiplayer_enabled, false);
  const login = await battleGuest(app);
  await play(app, login, battleFields());
  for (const operation of ['store_catalog', 'google_play_prepare', 'amazon_purchase', 'ad_prepare']) {
    error(await app.post(authenticated(login, operation)), '4003');
  }
  assert.equal((await fetch(`${app.baseUrl}/vungle/reward`)).status, 404);
});

test('Dev multiplayer opt-in publishes only team jam and does not affect legacy config', async (t) => {
  const dev = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true' }));
  t.after(() => dev.close());
  const legacy = await start(':memory:', { multiplayerEnabled: true });
  t.after(() => legacy.close());
  assert.equal(legacy.io, undefined);
  const config = await (await fetch(`${dev.baseUrl}/mph_config.json`)).json();
  assert.equal(config.multiplayer_enabled, true);
  assert.deepEqual(config.multiplayer_modes, [1]);
  assert.equal(config.match_timeout, 10);
  assert.equal(config.max_real_players, 6);
  assert.throws(() => developmentOptions({ MAX_REAL_PLAYERS: '7' }), /MAX_REAL_PLAYERS/);
  assert.equal(config.allow_bot_fill, true);
  const original = await (await fetch(`${legacy.baseUrl}/mph_config.json`)).json();
  assert.equal(original.multiplayer_enabled, undefined);
  assert.equal(original.environment, undefined);
});

const nextEvent = (socket, event) => new Promise((resolve) => socket.once(event, resolve));

function loginSocket(app, fields, roomInvites = false) {
  const { io } = require('socket.io-client');
  const socket = io(app.baseUrl, { transports: ['websocket'], reconnection: false, forceNew: true });
  socket.emit('LOGIN', { gsn: fields.gsn, sessionid: fields.sessionid, room_invites: roomInvites });
  return socket;
}

test('Dev Socket.IO authenticates two guests, rejects invalid and duplicate logins and frees slots', {
  timeout: 10000,
}, async (t) => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true' }));
  t.after(() => app.close());
  const first = success(await app.post(guest()));
  const second = success(await app.post(guest()));
  async function connect(fields, expectedCount, expectedError) {
    const socket = loginSocket(app, fields);
    const response = nextEvent(socket, expectedError ? 'LOGIN_ERROR' : 'LOGIN');
    const change = nextEvent(socket, expectedError ? 'disconnect' : 'ONLINE_COUNT');
    if (expectedError) {
      assert.equal((await response).code, expectedError);
      assert.equal(await change, 'io server disconnect');
    } else {
      assert.deepEqual(await response, { result: 'success', gsn: fields.gsn });
      assert.deepEqual(await change, { count: expectedCount });
    }
    return socket;
  }

  const a = await connect(first, 1);
  await connect({ gsn: first.gsn }, null, '4000');
  await connect({ ...first, sessionid: second.sessionid }, null, '4001');
  await connect(first, null, '4003');
  const joined = nextEvent(a, 'ONLINE_COUNT');
  const b = await connect(second, 2);
  assert.deepEqual(await joined, { count: 2 });
  const left = nextEvent(a, 'ONLINE_COUNT');
  b.disconnect();
  assert.deepEqual(await left, { count: 1 });
  await connect(second, 2);
});

function checkBotNames(roster) {
  const names = table('RandomNickname');
  const displayed = roster.map(p => p.nickname.slice(0, 12).toLowerCase());
  for (const [i, player] of roster.entries()) {
    if (!player.gsn.startsWith('bot-')) continue;
    assert.ok(names.some(row => row.NickName === player.nickname && row.CountryCode === player.country));
    assert.equal(displayed.filter(name => name === displayed[i]).length, 1);
  }
}

test('Dev Socket.IO Team Jam validates guests, pairs opposite sides and releases the survivor', {
  timeout: 10000,
}, async (t) => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true', MAX_REAL_PLAYERS: '2' }));
  t.after(() => app.close());
  const first = await battleGuest(app, guest(undefined, { country: 'VN' }));
  const second = await app.post(guest());
  const a = loginSocket(app, first.data);
  const b = loginSocket(app, second.data);
  await Promise.all([nextEvent(a, 'LOGIN'), nextEvent(b, 'LOGIN')]);
  const request = { channelno: 1, char_selection: 201001, gsn: first.data.gsn };
  const other = { ...request, gsn: second.data.gsn };
  async function rejected(socket, fields, code) {
    socket.emit('MATCH_REQUEST', fields);
    assert.equal((await nextEvent(socket, 'MATCH_ERROR')).code, code);
  }
  await rejected(a, other, '4001');
  await rejected(a, { ...request, channelno: 3 }, '4000');
  await rejected(a, { ...request, char_selection: 999999 }, '4004');
  await rejected(b, other, '4003');
  success(await app.post(authenticated(second, 'user_nickupdate', { nickname: 'SecondHero' })));
  a.emit('MATCH_REQUEST', { ...request, nickname: 'Ignored', health_lv: 99, country: 'US' });
  await nextEvent(a, 'MATCH_WAITING');
  await rejected(a, request, '4003');
  const info = Promise.all([nextEvent(a, 'MATCH_INFO'), nextEvent(b, 'MATCH_INFO')]);
  b.emit('MATCH_REQUEST', other);
  const [left, right] = await info;
  assert.deepEqual(left, right);
  assert.ok(left.roomid);
  assert.ok([0, 1, 2].includes(left.map_idx));
  assert.deepEqual(left.userlist, ['BattleHero', 'SecondHero'].map((nickname, i) => ({
    gsn: [first, second][i].data.gsn, nickname, country: ['VN', 'G9'][i], char_id: 201001,
    health_lv: 0, primary_lv: 0, super_lv: 0,
  })));
  await rejected(b, other, '4003');
  const cancelled = Promise.all([nextEvent(a, 'MATCH_CANCEL'), nextEvent(b, 'MATCH_CANCEL')]);
  a.emit('MATCH_CANCEL', {});
  for (const event of await cancelled) {
    assert.deepEqual(event, { roomid: left.roomid, reason: 'cancelled' });
  }
  a.emit('MATCH_REQUEST', request);
  await nextEvent(a, 'MATCH_WAITING');
  const rematch = nextEvent(a, 'MATCH_INFO');
  b.emit('MATCH_REQUEST', other);
  const newRoom = await rematch;
  assert.notEqual(newRoom.roomid, left.roomid);
  b.disconnect();
  assert.deepEqual(await nextEvent(a, 'MATCH_CANCEL'), { roomid: newRoom.roomid, reason: 'peer_disconnected' });
  a.emit('MATCH_REQUEST', request);
  await nextEvent(a, 'MATCH_WAITING');
  a.emit('MATCH_CANCEL', {});
  assert.deepEqual(await nextEvent(a, 'MATCH_CANCEL'), { reason: 'cancelled' });
});

async function matchClient(app, nickname, channelno, identity = guest()) {
  const login = await app.post(identity);
  success(await app.post(authenticated(login, 'user_nickupdate', { nickname })));
  const socket = loginSocket(app, login.data, true);
  await nextEvent(socket, 'LOGIN');
  return { socket, login, request: { gsn: login.data.gsn, channelno, char_selection: 201001 } };
}

test('Staging Team Jam negotiates server bots, rejects client control and retains authority on disconnect',
  { timeout: 12000 }, async t => {
    const app = await start(':memory:', { ...developmentOptions({ MULTIPLAYER_ENABLED: 'true', MAX_REAL_PLAYERS: '3' }),
      stagingHttps: true });
    t.after(() => app.close());
    const clients = [];
    for (const name of ['Aster', 'Berry', 'Clover']) {
      const client = await matchClient(app, name, 1);
      Object.assign(client.request, { move_batch: true, jam_server_bots: true });
      clients.push(client);
    }
    const [a, b, c] = clients.map(client => client.socket);
    async function match() {
      const info = nextEvent(a, 'MATCH_INFO');
      for (const { socket, request } of clients) {
        socket.emit('MATCH_REQUEST', request);
        if (socket !== c) await nextEvent(socket, 'MATCH_WAITING');
      }
      return info;
    }
    clients[2].request.jam_server_bots = false;
    const legacy = await match();
    assert.equal(legacy.jam_server_bots, undefined);
    const cancelled = Promise.all(clients.map(({ socket }) => nextEvent(socket, 'MATCH_CANCEL')));
    a.emit('MATCH_CANCEL', {});
    await cancelled;
    clients[2].request.jam_server_bots = true;
    const { roomid, map_idx, jam_server_bots } = await match();
    assert.equal(jam_server_bots, true);
    const started = nextEvent(a, 'START');
    for (const { socket, request } of clients) {
      socket.emit('JOIN_ROOM', { roomid, map_idx, channelno: 1, gsn: request.gsn });
    }
    assert.equal((await started).master, 'server');
    const [first, second] = await Promise.all([nextEvent(a, 'HIPASS'), nextEvent(b, 'HIPASS')]);
    assert.deepEqual(first, second);
    assert.equal(first.sender, 'server');
    assert.equal(first.tag, 'MOVE_BATCH');
    assert.deepEqual(first.moves.map(m => m.gsn), ['bot-3', 'bot-4', 'bot-5']);
    for (const packet of [{ tag: 'MOVE', ...first.moves[0] }, first]) {
      a.emit('HIPASS', { roomid, ...packet });
      assert.equal((await nextEvent(a, 'HIPASS_ERROR')).code, '4000');
    }
    const takeover = new Promise(resolve => b.on('HISYNC', e => {
      if (e.tag === 'BOT_TAKEOVER') resolve(e);
    }));
    a.disconnect();
    assert.equal((await takeover).master, 'server');
    const batch = await nextEvent(b, 'HIPASS');
    assert.ok(batch.moves.some(move => move.gsn === clients[0].request.gsn));
  });

async function privateCommand(client, action, data, event = 'MATCH_PRIVATE_STATE') {
  const response = nextEvent(client.socket, event);
  client.socket.emit('MATCH_PRIVATE', { ...client.request, action, ...data, move_batch: true });
  return response;
}

test('Private room roster IDs resolve to public profiles only for authenticated players', { timeout: 10000 }, async t => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true' }));
  t.after(() => app.close());
  const config = await (await fetch(`${app.baseUrl}/mph_config.json`)).json();
  assert.equal(config.player_profiles, true);
  assert.equal(config.friend_requests, true);
  assert.equal(config.friend_list, true);
  assert.equal(config.friend_presence, true);
  assert.equal(config.room_invites, true);
  const a = await matchClient(app, 'Viewer', 1);
  const b = await matchClient(app, 'Partner', 1);
  const { code } = await privateCommand(a, 'create', { format: '2v2' });
  const state = await privateCommand(b, 'join', { code });
  const target = state.players[1].gsn;
  const lookup = (login, target_gsn, extra = {}) => app.post(authenticated(login, 'player_profile', { target_gsn, ...extra }));
  const lobby = success(await app.post(authenticated(b.login, 'check_lobby')));
  const user = lobby.user_info;
  assert.deepEqual(success(await lookup(a.login, target)), {
    gsn: b.request.gsn, nickname: 'Partner', rep_hero: user.rep_hero, level: user.level,
    grade: user.grade, trophy_sum: user.trophy_sum, trophy_max: user.trophy_max,
    win_sum: user.win_sum, hero_count: '2', friend_status: 'none',
  });
  assert.equal(success(await lookup(b.login, target)).friend_status, 'self');
  error(await lookup(a.login, target, { gsn: target }), '4001');
  const pending = await app.post(guest());
  error(await lookup(pending, target), '4003');
  error(await lookup(a.login, pending.data.gsn), '4004');
  error(await lookup(a.login, '999999'), '4004');
  for (const id of ['bot-1', '0', '1.5', '9007199254740992']) error(await lookup(a.login, id), '4000');
  assert.equal((await privateCommand(b, 'ready', { code, ready: true })).players[1].ready, true);
});

test('Friend requests enforce direction, retries, cancellation, decline and mutual acceptance', async t => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true' }));
  t.after(() => app.close());
  const a = await battleGuest(app);
  const b = await app.post(guest());
  success(await app.post(authenticated(b, 'user_nickupdate', { nickname: 'Partner' })));
  const inbox = async login => success(await app.post(authenticated(login, 'friend_requests'))).requests;
  const change = (from, to, action, requested_at = '', request_id = crypto.randomUUID()) =>
    app.post(authenticated(from, 'friend_request', { target_gsn: to.data.gsn, action, requested_at, request_id }));
  error(await change(a, a, 'send'), '4000');
  error(await change(a, { data: { gsn: 'bot-1' } }, 'send'), '4000');
  const first = success(await change(a, b, 'send', '', 'first'));
  assert.equal(first.friend_status, 'outgoing');
  assert.deepEqual(success(await change(a, b, 'send', '', 'first')), first);
  assert.deepEqual(await inbox(b), [{ gsn: a.data.gsn, nickname: 'BattleHero' }]);
  assert.deepEqual(await inbox(a), []);
  error(await change(b, a, 'send'), '4090');
  error(await change(a, b, 'accept', first.requested_at), '4090');
  error(await change(b, a, 'cancel', first.requested_at), '4090');
  error(await change(a, b, 'cancel', first.requested_at, 'first'), '4003');
  assert.equal(success(await change(a, b, 'cancel', first.requested_at)).friend_status, 'none');
  assert.equal(success(await change(a, b, 'send', '', 'first')).friend_status, 'none');
  const second = success(await change(a, b, 'send'));
  error(await change(b, a, 'accept', first.requested_at), '4090');
  assert.equal(success(await change(b, a, 'decline', second.requested_at)).friend_status, 'none');
  const third = success(await change(b, a, 'send'));
  assert.equal(success(await change(a, b, 'accept', third.requested_at)).friend_status, 'friends');
  assert.deepEqual(await inbox(a), []);
  error(await change(b, a, 'cancel', third.requested_at), '4090');
  assert.equal(success(await app.post(authenticated(b, 'player_profile', { target_gsn: a.data.gsn }))).friend_status, 'friends');
});

test('Friend presence is mutual, private, and follows room start, exit and reconnect', { timeout: 10000 }, async t => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true' }));
  t.after(() => app.close());
  const a = await matchClient(app, 'Alpha', 1);
  const b = await matchClient(app, 'Beta', 1);
  const other = await matchClient(app, 'Other', 1);
  const leaked = [];
  other.socket.on('FRIEND_PRESENCE', event => leaked.push(event));
  const changes = [];
  a.socket.on('FRIEND_PRESENCE', event => changes.push(event));
  const pending = success(await app.post(authenticated(a.login, 'friend_request', {
    action: 'send', target_gsn: b.request.gsn, request_id: 'send',
  })));
  const added = nextEvent(a.socket, 'FRIEND_PRESENCE');
  const reverse = nextEvent(b.socket, 'FRIEND_PRESENCE');
  success(await app.post(authenticated(b.login, 'friend_request', {
    action: 'accept', target_gsn: a.request.gsn, requested_at: pending.requested_at, request_id: 'accept',
  })));
  const beta = status => ({ gsn: b.request.gsn, status });
  assert.deepEqual(await added, beta('online'));
  assert.deepEqual(await reverse, { gsn: a.request.gsn, status: 'online' });
  const { code } = await privateCommand(b, 'create', { format: '1v1' });
  await privateCommand(other, 'join', { code });
  await privateCommand(other, 'ready', { code, ready: true });
  const { roomid, map_idx } = await privateCommand(b, 'start', { code }, 'MATCH_INFO');
  const started = nextEvent(a.socket, 'FRIEND_PRESENCE');
  for (const c of [b, other]) c.socket.emit('JOIN_ROOM', { ...c.request, roomid, map_idx });
  assert.deepEqual(await started, beta('in_battle'));
  const finished = nextEvent(a.socket, 'FRIEND_PRESENCE');
  b.socket.emit('LEAVE_ROOM', { roomid });
  assert.deepEqual(await finished, beta('online'));
  const left = nextEvent(a.socket, 'FRIEND_PRESENCE');
  b.socket.disconnect();
  assert.deepEqual(await left, beta('offline'));
  const returned = nextEvent(a.socket, 'FRIEND_PRESENCE');
  const reconnect = loginSocket(app, b.login.data);
  assert.deepEqual(await nextEvent(reconnect, 'FRIEND_SNAPSHOT'), {
    friends: [{ gsn: a.request.gsn, status: 'online' }],
  });
  await returned;
  assert.deepEqual(changes, ['online', 'in_battle', 'online', 'offline', 'online'].map(beta));
  assert.deepEqual(leaked, []);
});

test('Friend mailbox persists offline, notifies online, and resolves once without touching gifts', { timeout: 10000 }, async t => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true' }));
  t.after(() => app.close());
  const a = await matchClient(app, 'Alpha', 1);
  const b = await app.post(guest());
  success(await app.post(authenticated(b, 'user_nickupdate', { nickname: 'Beta' })));
  const mail = async login => success(await app.post(authenticated(login, 'post_getpostlist',
    { cur_page: '1', list_item_cnt: '100' })));
  const change = async (from, to, action, requested_at = '', request_id = crypto.randomUUID()) =>
    success(await app.post(authenticated(from, 'friend_request', {
      target_gsn: to.data.gsn, action, requested_at, request_id,
    })));
  const initial = await mail(b);
  const sent = await change(a.login, b, 'send', '', 'send-once');
  await change(a.login, b, 'send', '', 'send-once');
  assert.equal(success(await app.post(authenticated(b, 'check_lobby'))).user_info.post_cnt, '2');
  const socket = loginSocket(app, b.data);
  assert.deepEqual(await nextEvent(socket, 'MAILBOX_CHANGED'), { post_cnt: '2' });
  const list = await mail(b);
  assert.equal(list.post.length, 2);
  const request = list.post[0];
  assert.equal(request.friend_gsn, a.login.data.gsn);
  assert.equal(request.requested_at, sent.requested_at);
  assert.deepEqual(request.attachlist, []);
  assert.match(request.contents, /Alpha/);
  const post = pg => app.post(authenticated(b, pg, { post_seq: request.post_seq, request_id: crypto.randomUUID() }));
  error(await app.post(authenticated(a.login, 'friend_mail', { post_seq: request.post_seq })), '4003');
  error(await app.post(authenticated(b, 'friend_mail', { post_seq: initial.post[0].post_seq })), '4003');
  const opened = success(await post('friend_mail'));
  assert.equal(opened.gsn, a.login.data.gsn);
  assert.equal(opened.friend_status, 'incoming');
  assert.equal(opened.requested_at, sent.requested_at);
  assert.deepEqual(success(await post('friend_mail')), opened);
  assert.equal((await mail(b)).post[0].state, '1');
  error(await post('post_receive'), '4003');
  error(await post('post_postdelete'), '4003');
  const removed = nextEvent(socket, 'MAILBOX_CHANGED');
  await change(a.login, b, 'cancel', sent.requested_at);
  assert.deepEqual(await removed, { post_cnt: '1' });
  assert.deepEqual(await mail(b), initial);
  error(await post('post_read'), '4003');
  const incoming = nextEvent(socket, 'MAILBOX_CHANGED');
  const second = await change(a.login, b, 'send');
  error(await post('friend_mail'), '4003');
  assert.deepEqual(await incoming, { post_cnt: '2' });
  assert.equal((await change(b, a.login, 'decline', second.requested_at)).post_cnt, '1');
  assert.deepEqual(await mail(b), initial);
  assert.equal((await mail(a.login)).post.length, 1);
  const third = await change(a.login, b, 'send');
  const accepted = nextEvent(a.socket, 'MAILBOX_CHANGED');
  await change(b, a.login, 'accept', third.requested_at, 'accept-once');
  assert.deepEqual(await accepted, { post_cnt: '2' });
  await change(b, a.login, 'accept', third.requested_at, 'accept-once');
  assert.deepEqual(await mail(b), initial);
  const notices = await mail(a.login);
  assert.equal(notices.post.length, 2);
  assert.match(notices.post[0].contents, /Beta .*accepted/);
  assert.equal(notices.post[0].friend_gsn, undefined);
  assert.deepEqual(notices.post[0].attachlist, []);
});

test('Friend list exposes only accepted peers in both directions and supports exact ID lookup', async t => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true' }));
  t.after(() => app.close());
  const a = await battleGuest(app);
  const b = await app.post(guest());
  const c = await app.post(guest());
  const list = async login => success(await app.post(authenticated(login, 'friend_list'))).friends;
  error(await app.post(authenticated(b, 'friend_list')), '4003');
  error(await app.post(authenticated(a, 'friend_list', { gsn: b.data.gsn })), '4001');
  for (const [login, nickname] of [[b, 'Partner'], [c, 'Alpha']]) {
    success(await app.post(authenticated(login, 'user_nickupdate', { nickname })));
    const found = success(await app.post(authenticated(login, 'player_profile', { target_gsn: a.data.gsn })));
    assert.equal(found.friend_status, 'none');
    const pending = success(await app.post(authenticated(login, 'friend_request', {
      action: 'send', target_gsn: found.gsn, request_id: crypto.randomUUID(),
    })));
    assert.deepEqual(await list(login), []);
    assert.ok(!(await list(a)).some(row => row.gsn === login.data.gsn));
    success(await app.post(authenticated(a, 'friend_request', {
      action: 'accept', target_gsn: login.data.gsn, requested_at: pending.requested_at, request_id: crypto.randomUUID(),
    })));
    assert.deepEqual(await list(login), [{ gsn: a.data.gsn, nickname: 'BattleHero' }]);
  }
  assert.deepEqual(await list(a), [
    { gsn: c.data.gsn, nickname: 'Alpha' }, { gsn: b.data.gsn, nickname: 'Partner' },
  ]);
  const cards = success(await app.post(authenticated(a, 'friend_list', { details: '1' }))).friends;
  const user = success(await app.post(authenticated(c, 'check_lobby'))).user_info;
  assert.equal(cards.length, 2);
  assert.deepEqual(cards[0], {
    gsn: c.data.gsn, nickname: 'Alpha', rep_hero: user.rep_hero, trophy_sum: user.trophy_sum,
  });
});

test('Friend requests enforce the 30 incoming and 100 accepted limits at the boundary', async t => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'hero-friend-limits-'));
  const filename = path.join(directory, 'game.sqlite');
  const app = await start(filename, productionOptions({ NODE_ENV: 'production', MULTIPLAYER_ENABLED: 'true' }));
  const db = new DatabaseSync(filename);
  t.after(async () => {
    db.close();
    await app.close();
    fs.rmSync(directory, { recursive: true });
  });
  const app_version = process.env.MIN_APP_VERSION ?? '1.1.13';
  const a = await battleGuest(app, { ...guest(), app_version });
  const b = await app.post({ ...guest(), app_version });
  success(await app.post(authenticated(b, 'user_nickupdate', { nickname: 'Partner' })));
  const copy = db.prepare(`INSERT INTO accounts (member_id, tutorial_completed, state_json)
    SELECT ?, 1, state_json FROM accounts WHERE gsn = ?`);
  const add = db.prepare(`INSERT INTO friendships (low_gsn, high_gsn, requested_by, requested_at, accepted_at)
    VALUES (?, ?, ?, 1, ?)`);
  const target = Number(b.data.gsn);
  for (let i = 0; i < 129; i++) {
    const id = copy.run(`friend-${i}`, target).lastInsertRowid;
    add.run(target, id, id, i < 30 ? null : 2);
  }
  const send = () => app.post(authenticated(a, 'friend_request', {
    action: 'send', request_id: crypto.randomUUID(), target_gsn: b.data.gsn,
  }));
  error(await send(), '4092');
  db.prepare('DELETE FROM friendships WHERE high_gsn = ?').run(target + 1);
  const pending = success(await send());
  assert.equal(success(await app.post(authenticated(b, 'friend_requests'))).requests.length, 30);
  const accept = () => app.post(authenticated(b, 'friend_request', {
    action: 'accept', request_id: crypto.randomUUID(), requested_at: pending.requested_at, target_gsn: a.data.gsn,
  }));
  db.prepare('UPDATE friendships SET accepted_at = 2 WHERE high_gsn = ?').run(target + 2);
  error(await accept(), '4091');
  db.prepare('DELETE FROM friendships WHERE high_gsn = ?').run(target + 2);
  assert.equal(success(await accept()).friend_status, 'friends');
  assert.equal(db.prepare('SELECT count(*) AS n FROM friendships WHERE accepted_at IS NOT NULL').get().n, 100);
  assert.equal(success(await app.post(authenticated(b, 'friend_list'))).friends.length, 100);
});

test('Player profiles preserve existing accounts, mutual friendship and blocks across startup', async t => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'hero-friends-'));
  const filename = path.join(directory, 'game.sqlite');
  const options = productionOptions({ NODE_ENV: 'production', MULTIPLAYER_ENABLED: 'true' });
  let app = await start(filename);
  const db = new DatabaseSync(filename);
  t.after(async () => {
    db.close();
    if (app) await app.close();
    fs.rmSync(directory, { recursive: true });
  });
  const app_version = process.env.MIN_APP_VERSION ?? '1.1.13';
  const a = await battleGuest(app, { ...guest(), app_version });
  const b = await app.post({ ...guest(), app_version });
  success(await app.post(authenticated(b, 'user_nickupdate', { nickname: 'Partner' })));
  const lookup = (from, to) => app.post(authenticated(from, 'player_profile', { target_gsn: to.data.gsn }));
  error(await lookup(a, b), '4003');
  await app.close();
  app = null;
  app = await start(filename, options);
  const low = Number(a.data.gsn);
  const high = Number(b.data.gsn);
  const insert = db.prepare('INSERT INTO friendships (low_gsn, high_gsn, requested_by, requested_at) VALUES (?, ?, ?, 100)');
  insert.run(low, high, high);
  assert.throws(() => insert.run(high, low, low), /CHECK constraint/);
  assert.throws(() => insert.run(low, high, low), /UNIQUE constraint/);
  assert.equal(success(await lookup(a, b)).friend_status, 'incoming');
  assert.equal(success(await lookup(b, a)).friend_status, 'outgoing');
  const block = db.prepare('INSERT INTO friend_blocks (owner_gsn, blocked_gsn, blocked_at) VALUES (?, ?, 300)');
  block.run(low, high);
  assert.deepEqual(success(await app.post(authenticated(a, 'friend_requests'))).requests, []);
  error(await app.post(authenticated(a, 'friend_request', {
    target_gsn: b.data.gsn, action: 'accept', requested_at: '100', request_id: 'blocked',
  })), '4004');
  db.exec('DELETE FROM friend_blocks');
  db.prepare('UPDATE friendships SET accepted_at = 200').run();
  await app.close();
  app = null;
  app = await start(filename, options);
  assert.equal(success(await lookup(a, b)).friend_status, 'friends');
  assert.equal(success(await lookup(b, a)).friend_status, 'friends');
  block.run(low, high);
  for (const login of [a, b]) assert.deepEqual(success(await app.post(authenticated(login, 'friend_list'))).friends, []);
  const blocked = loginSocket(app, b.data);
  assert.deepEqual(await nextEvent(blocked, 'FRIEND_SNAPSHOT'), { friends: [] });
  error(await lookup(a, b), '4004');
  error(await lookup(b, a), '4004');
});

test('Room invites bind a friend and hero to the correct room, expire and invalidate on full or exit', { timeout: 10000 }, async t => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true', DEFENSE_PREVIEW: 'true' }));
  t.after(() => app.close());
  const a = await matchClient(app, 'Alpha', 2);
  const b = await matchClient(app, 'Beta', 2);
  const c = await matchClient(app, 'Other', 2);
  const target_gsn = b.request.gsn;
  const { code } = await privateCommand(a, 'create', { format: '1v1' });
  const errorEvent = 'MATCH_PRIVATE_ERROR';
  const candidates = () => privateCommand(a, 'invite_list', { code }, 'MATCH_PRIVATE_FRIENDS');
  const invite = async () => {
    const received = nextEvent(b.socket, 'MATCH_PRIVATE_INVITE');
    await privateCommand(a, 'invite', { code, target_gsn }, 'MATCH_PRIVATE_INVITED');
    return received;
  };
  const pending = success(await app.post(authenticated(a.login, 'friend_request', {
    action: 'send', target_gsn, request_id: 'send',
  })));
  await privateCommand(a, 'invite', { code, target_gsn }, errorEvent);
  success(await app.post(authenticated(b.login, 'friend_request', {
    action: 'accept', target_gsn: a.request.gsn, requested_at: pending.requested_at, request_id: 'accept',
  })));
  assert.deepEqual(await candidates(), { code, ids: [target_gsn] });
  await privateCommand(c, 'invite', { code, target_gsn }, errorEvent);
  await privateCommand(a, 'invite', { code: '000000', target_gsn }, errorEvent);
  const first = await invite();
  assert.deepEqual(first, {
    invite_id: first.invite_id, code, channelno: 2, format: '1v1', nickname: 'Alpha',
    count: 1, capacity: 2, seconds: 30,
  });
  assert.deepEqual((await candidates()).ids, []);
  await privateCommand(a, 'invite', { code, target_gsn }, errorEvent);
  await privateCommand(c, 'join', { code, invite_id: first.invite_id }, errorEvent);
  await privateCommand(b, 'join', { code, invite_id: first.invite_id, char_selection: 999999 }, errorEvent);
  const declined = await privateCommand(b, 'decline', { invite_id: first.invite_id }, 'MATCH_PRIVATE_INVITE_END');
  assert.equal(declined.reason, 'declined');
  await privateCommand(b, 'join', { code, invite_id: first.invite_id }, errorEvent);
  t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
  const expired = await invite();
  t.mock.timers.tick(30000);
  await privateCommand(b, 'join', { code, invite_id: expired.invite_id }, errorEvent);
  t.mock.timers.reset();
  b.socket.emit('MATCH_REQUEST', b.request);
  await nextEvent(b.socket, 'MATCH_WAITING');
  assert.deepEqual((await candidates()).ids, []);
  b.socket.emit('MATCH_CANCEL', {});
  await nextEvent(b.socket, 'MATCH_CANCEL');
  await invite();
  const full = nextEvent(b.socket, 'MATCH_PRIVATE_INVITE_END');
  await privateCommand(c, 'join', { code });
  assert.equal((await full).reason, 'full');
  await privateCommand(c, 'leave', { code }, 'MATCH_PRIVATE_CLOSED');
  const final = await invite();
  const joined = await privateCommand(b, 'join', { code, invite_id: final.invite_id });
  assert.equal(joined.code, code);
  assert.deepEqual(joined.players.map(player => player.gsn), [a.request.gsn, target_gsn]);
  await privateCommand(b, 'leave', { code }, 'MATCH_PRIVATE_CLOSED');
  await invite();
  const left = nextEvent(b.socket, 'MATCH_PRIVATE_INVITE_END');
  a.socket.disconnect();
  assert.equal((await left).reason, 'left');
});

test('Private rooms enforce capacity, sides, host changes and lobby exclusivity', { timeout: 10000 }, async t => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true' }));
  t.after(() => app.close());
  const a = await matchClient(app, 'Alpha', 1);
  const b = await matchClient(app, 'Beta', 1);
  const c = await matchClient(app, 'Gamma', 1);
  const rejected = 'MATCH_PRIVATE_ERROR';
  await privateCommand(a, 'create', { format: '3vAI', channelno: 3 }, rejected);
  await privateCommand(a, 'create', { format: '4v4' }, rejected);
  const { code } = await privateCommand(a, 'create', { format: '1v1' });
  assert.match(code, /^\d{6}$/);
  a.socket.emit('MATCH_REQUEST', a.request);
  assert.equal((await nextEvent(a.socket, 'MATCH_ERROR')).code, '4003');
  await privateCommand(a, 'start', { code }, rejected);
  await privateCommand(b, 'join', { code: '000000' }, rejected);
  assert.equal((await privateCommand(a, 'switch', { code })).players[0].side, 1);
  const state = await privateCommand(b, 'join', { code });
  assert.deepEqual(state.players.map(p => p.side), [1, 0]);
  await privateCommand(c, 'join', { code }, rejected);
  await privateCommand(b, 'switch', { code }, rejected);
  await privateCommand(b, 'start', { code }, rejected);
  await privateCommand(b, 'ready', { code, ready: true });
  const promoted = nextEvent(b.socket, 'MATCH_PRIVATE_STATE');
  a.socket.disconnect();
  assert.deepEqual((await promoted).players.map(p => p.gsn), [b.request.gsn]);
  await privateCommand(b, 'leave', { code }, 'MATCH_PRIVATE_CLOSED');
  await privateCommand(c, 'join', { code }, rejected);
  b.socket.emit('MATCH_REQUEST', b.request);
  await nextEvent(b.socket, 'MATCH_WAITING');
  await privateCommand(b, 'create', { format: '1v1' }, rejected);
});

for (const channelno of [1, 2]) {
  for (const [format, count] of [['1v1', 2], ['2v2', 4], ['3v3', 6], ['3vAI', 3]]) {
    test(`Private rooms mode ${channelno} ${format}: roster, handoff and no rewards`, { timeout: 10000 }, async t => {
      const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true', DEFENSE_PREVIEW: 'true' }));
      t.after(() => app.close());
      const clients = [];
      for (let i = 0; i < count; i++) clients.push(await matchClient(app, `Player${i}`, channelno));
      const [host, guest] = clients;
      const { code } = await privateCommand(host, 'create', { format });
      for (const client of clients.slice(1)) await privateCommand(client, 'join', { code });
      await privateCommand(host, 'start', { code }, 'MATCH_PRIVATE_ERROR');
      if (format === '3vAI') await privateCommand(guest, 'switch', { code }, 'MATCH_PRIVATE_ERROR');
      for (const client of clients.slice(1)) {
        const updated = nextEvent(host.socket, 'MATCH_PRIVATE_STATE');
        await privateCommand(client, 'ready', { code, ready: true });
        await updated;
      }
      const { roomid, userlist, map_idx } = await privateCommand(host, 'start', { code }, 'MATCH_INFO');
      const ids = clients.map(c => c.request.gsn);
      const roster = format === '3vAI' ? ids.flatMap((id, i) => [id, `bot-${2 * i + 1}`]) : ids;
      assert.deepEqual(userlist.map(p => p.gsn), roster);
      error(await app.post(authenticated(host.login, 'game_entryfee', {
        room_id: roomid, mode: channelno, map_idx, play_char_id: 201001,
      })), '4003');
      t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
      const starts = Promise.all(clients.map(c => nextEvent(c.socket, 'START')));
      for (const c of clients) c.socket.emit('JOIN_ROOM', { roomid, map_idx, channelno, gsn: c.request.gsn });
      const [startInfo] = await starts;
      assert.deepEqual(startInfo.userlist, roster);
      const startMs = Number(startInfo.start_ms);
      t.mock.timers.setTime(startMs + 100);
      const result = nextEvent(guest.socket, 'LEAVE_ROOM');
      const events = [];
      guest.socket.on('HISYNC', e => events.push(e));
      const change = count > 2 && new Promise(resolve => guest.socket.on('HISYNC', e => {
        if (e.tag === 'MASTER_CHANGED') resolve(e);
      }));
      host.socket.disconnect();
      if (change) {
        const handoff = await change;
        assert.equal(handoff.master, ids[1]);
        assert.deepEqual(handoff.actors.map(p => p.gsn), roster.filter(id => id.startsWith('bot-')));
        if (channelno === 2) assert.equal(handoff.turrets.length, 8);
        assert.ok(events.some(e => e.tag === 'LIFE' && e.gsn === ids[0] && e.hp === 0));
        t.mock.timers.setTime(startMs + 6500);
        const move = { roomid, tag: 'MOVE', gsn: format === '3vAI' ? 'bot-1' : ids[1], cPos: { x: 0, y: 0, z: 0 } };
        guest.socket.emit('HIPASS', move);
        assert.equal((await nextEvent(clients[2].socket, 'HIPASS')).gsn, move.gsn);
        t.mock.timers.setTime(startMs + startInfo.play_seconds * 1000);
      }
      const receipt = await result;
      assert.equal(receipt.friendly, true);
      assert.equal(receipt.win, count === 2 ? 1 : 3);
      assert.equal(receipt.reward, undefined);
      assert.ok(!events.some(e => e.tag === 'BOT_TAKEOVER' || e.tag === 'RESPAWN'));
    });
  }
}

async function startRoyaleRoom(room, clients) {
  const ids = room.userlist.map(p => p.gsn);
  const points = room.userlist.map(p => p.spawn_idx);
  assert.equal(new Set(points).size, ids.length);
  assert.ok(points.every(i => Number.isInteger(i) && i >= 0 && i < [10, 12, 10][room.map_idx]));
  const starts = Promise.all(clients.map(c => nextEvent(c.socket, 'START')));
  let startCount = 0;
  clients[0].socket.on('START', () => startCount++);
  const join = { roomid: room.roomid, map_idx: room.map_idx, channelno: 3 };
  for (const [i, { socket, request }] of clients.entries()) {
    socket.emit('JOIN_ROOM', { ...join, gsn: request.gsn });
    const ack = await nextEvent(socket, 'JOIN_ROOM');
    assert.equal(ack.ready, i + 1);
    assert.equal(ack.roomid, room.roomid);
    assert.ok(Number(ack.server_ms) > 0);
    if (i === 0 && clients.length > 1) {
      socket.emit('JOIN_ROOM', { ...join, gsn: request.gsn });
      assert.equal((await nextEvent(socket, 'JOIN_ROOM')).ready, 1);
      assert.equal(startCount, 0);
    }
  }
  const [start, ...others] = await starts;
  const first = clients[0];
  first.socket.emit('JOIN_ROOM', { ...join, gsn: first.request.gsn });
  assert.equal((await nextEvent(first.socket, 'JOIN_ROOM')).ready, clients.length);
  assert.equal(startCount, 1);
  for (const other of others) assert.deepEqual(other, start);
  assert.deepEqual(start, { ...join, userlist: ids, master: ids[0], play_seconds: 150, start_ms: start.start_ms,
    ...(clients.every(c => c.request.move_batch) && { move_batch: true }),
    poison_ms: [12375, 21750, 31125, 40500, 49875, 59250, 68625, 78000, 87375, 96750] });
  assert.ok(Number(start.start_ms) > Date.now());
  return Number(start.start_ms);
}

test('Production multiplayer requires opt-in, advertises WSS and preserves store and bot APIs', { timeout: 10000 }, async t => {
  const env = { NODE_ENV: 'production', MULTIPLAYER_ENABLED: 'true' };
  assert.throws(() => productionOptions({ MULTIPLAYER_ENABLED: 'true' }), /NODE_ENV/);
  assert.throws(() => productionOptions({ ...env, MULTIPLAYER_ENABLED: 'yes' }), /true or false/);
  assert.throws(() => productionOptions({ ...env, PUBLIC_API_URL: 'http://localhost/mph' }), /PUBLIC_API_URL/);
  assert.throws(() => productionOptions({ ...env, MAX_REAL_PLAYERS: '9' }), /MAX_REAL_PLAYERS/);
  const app = await start(':memory:', productionOptions(env));
  t.after(() => app.close());
  const config = await (await fetch(`${app.baseUrl}/mph_config.json`)).json();
  assert.equal(config.environment, 'production');
  assert.equal(config.api, 'https://heroclasharena.info/mph');
  assert.equal(config.host, 'heroclasharena.info');
  assert.equal(config.port, '443');
  assert.equal(config.socket_url, 'wss://heroclasharena.info/socket.io/?EIO=4&transport=websocket');
  assert.equal(config.multiplayer_enabled, true);
  assert.deepEqual(config.multiplayer_modes, [1, 2, 3]);
  assert.equal(config.allow_bot_fill, true);
  assert.equal(config.version, '1.1.12');
  for (const version of [undefined, '1.1.11', 'invalid']) {
    error(await app.post(version ? guest(undefined, { app_version: version }) : guest()), '4260');
  }
  const login = await battleGuest(app, guest(undefined, { app_version: '1.1.12' }));
  success(await app.post(authenticated(login, 'store_catalog')));
  await play(app, login, battleFields());
  for (const channel of [1, 2, 3]) {
    const { socket, request } = await matchClient(app, `Prod${channel}`, channel, guest(undefined, { app_version: '1.1.13' }));
    socket.emit('MATCH_REQUEST', request);
    assert.equal((await nextEvent(socket, 'MATCH_WAITING')).capacity, channel === 3 ? 8 : 6);
    socket.disconnect();
  }
});

test('Production rooms settle all modes, refund a cancelled duel and preserve progress after Bot rollback',
  { timeout: 10000 }, async t => {
    const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'hero-pocket-rollout-'));
    const db = path.join(directory, 'game.sqlite');
    const env = { NODE_ENV: 'production', MAX_REAL_PLAYER: '2' };
    const identity = guest();
    let app;
    t.after(async () => {
      if (app) await app.close();
      fs.rmSync(directory, { recursive: true, force: true });
    });
    app = await start(db, productionOptions(env));
    assert.equal(app.io, undefined);
    const original = await app.post(identity);
    const old = await app.post({ ...identity, app_version: '1.1.11' });
    const gsn = success(original).gsn;
    assert.equal(success(old).gsn, gsn);
    await app.close();
    app = await start(db, productionOptions({ ...env, MULTIPLAYER_ENABLED: 'true' }));
    for (const session of [original, old]) {
      error(await app.post(authenticated(session, 'check_lobby')), '4260');
      const socket = loginSocket(app, session.data);
      assert.equal((await nextEvent(socket, 'LOGIN_ERROR')).code, '4260');
    }
    const a = await matchClient(app, 'HeroOne', 1, { ...identity, gsn, app_version: '1.1.12' });
    const b = await matchClient(app, 'HeroTwo', 1, guest(undefined, { app_version: '1.1.12' }));
    assert.equal(a.login.data.gsn, gsn);
    const lobby = async login => success(await app.post(authenticated(login, 'check_lobby'))).user_info;
    for (const [channelno, cancel] of [[1, false], [2, false], [3, false], [3, true]]) {
      const matched = nextEvent(a.socket, 'MATCH_INFO');
      for (const c of [a, b]) c.socket.emit('MATCH_REQUEST', { ...c.request, channelno });
      const { roomid, map_idx } = await matched;
      const before = await lobby(a.login);
      const started = nextEvent(a.socket, 'START');
      for (const c of [a, b]) c.socket.emit('JOIN_ROOM', { gsn: c.request.gsn, roomid, map_idx, channelno });
      const clock = await started;
      const result = nextEvent(a.socket, 'LEAVE_ROOM');
      if (channelno === 3) {
        assert.equal(Number((await lobby(a.login)).jewel), Number(before.jewel) - 1);
        if (cancel) {
          b.socket.disconnect();
          assert.equal((await result).reason, 'peer_disconnected');
          assert.equal((await lobby(a.login)).jewel, before.jewel);
          break;
        }
      }
      // Advance just the settlement tick, not the next Socket.IO heartbeat.
      t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
      t.mock.timers.setTime(Number(clock.start_ms) + clock.play_seconds * 1000);
      const receipt = await result;
      t.mock.timers.reset();
      assert.equal(receipt.reward.result, '1');
      assert.equal((await lobby(a.login)).exp, receipt.reward.accExp);
    }
    const saved = await lobby(a.login);
    await app.close();
    app = await start(db, productionOptions({ ...env, MULTIPLAYER_ENABLED: 'false' }));
    assert.equal(app.io, undefined);
    const returning = await app.post({ ...identity, gsn, app_version: '1.1.12' });
    const after = await lobby(returning);
    assert.equal(after.exp, saved.exp);
    assert.equal(after.jewel, saved.jewel);
    await play(app, returning, battleFields());
  });

async function paidRoyaleDuel(t) {
  const app = await start(':memory:', developmentOptions({
    MULTIPLAYER_ENABLED: 'true', BATTLE_ROYALE_PREVIEW: 'true', MAX_REAL_PLAYER: '2',
  }));
  t.after(() => app.close());
  return app;
}

function checkRoyaleReceipt(receipt, roomid, reason, rank, kills) {
  const { reward, ...standing } = receipt;
  assert.deepEqual(standing, { roomid, reason, rank, kills });
  const row = table('IngameReward').find(r => r.IngameModeID === 3 && r.IngameResult === rank);
  assert.equal(reward.result, '1');
  assert.equal(reward.entryFeeType, '6');
  assert.equal(reward.entryFee, String(row.GetEntryFee));
  assert.equal(reward.accExp, String(row.GetExp));
  assert.equal(reward.trophy, String(Math.max(0, row.GetTrophy)));
  assert.equal(reward.winGold, String(row.GetBonusGold));
  if (rank <= 2) assert.equal(reward.chestReceive, '1');
}

test('Battle Royale starts eight solo slots and settles all tied survivors without changing team capacity',
  { timeout: 10000 }, async t => {
    assert.throws(() => developmentOptions({ BATTLE_ROYALE_PREVIEW: 'yes' }), /BATTLE_ROYALE_PREVIEW/);
    assert.throws(() => developmentOptions({ BATTLE_ROYALE_PREVIEW: 'true', MAX_REAL_PLAYERS: '9' }), /MAX_REAL_PLAYERS/);
    const app = await start(':memory:', developmentOptions({
      MULTIPLAYER_ENABLED: 'true', DEFENSE_PREVIEW: 'true', BATTLE_ROYALE_PREVIEW: 'true', MAX_REAL_PLAYERS: '8',
    }));
    t.after(() => app.close());
    const config = await (await fetch(`${app.baseUrl}/mph_config.json`)).json();
    assert.deepEqual(config.multiplayer_modes, [1, 2, 3]);
    assert.equal(config.battle_royale_preview, true);
    for (const channelno of [1, 2]) {
      const { socket, request } = await matchClient(app, `Team${channelno}`, channelno);
      socket.emit('MATCH_REQUEST', request);
      assert.equal((await nextEvent(socket, 'MATCH_WAITING')).capacity, 6);
      socket.emit('MATCH_REQUEST', { ...request, channelno: 3 });
      assert.equal((await nextEvent(socket, 'MATCH_ERROR')).code, '4003');
    }
    const clients = await Promise.all(Array.from({ length: 8 }, (_, i) => matchClient(app, `Solo${i}`, 3)));
    const first = clients[0];
    const lobby = async () => success(await app.post(authenticated(first.login, 'check_lobby'))).user_info;
    const before = await lobby();
    first.socket.emit('MATCH_REQUEST', { ...first.request, char_selection: 999999 });
    assert.equal((await nextEvent(first.socket, 'MATCH_ERROR')).code, '4004');
    const matches = Promise.all(clients.map(c => nextEvent(c.socket, 'MATCH_INFO')));
    for (const [i, { socket, request }] of clients.entries()) {
      socket.emit('MATCH_REQUEST', request);
      if (i === 7) break;
      const waiting = await nextEvent(socket, 'MATCH_WAITING');
      assert.equal(waiting.capacity, 8);
      assert.equal(waiting.count, i + 1);
    }
    const [room, ...others] = await matches;
    for (const other of others) assert.deepEqual(other, room);
    assert.equal(room.channelno, 3);
    assert.ok([0, 1, 2].includes(room.map_idx));
    assert.deepEqual(room.userlist.map(p => p.gsn), clients.map(c => c.request.gsn));
    for (const invalid of [{ channelno: 1 }, { map_idx: -1 }, { gsn: clients[1].request.gsn }]) {
      first.socket.emit('JOIN_ROOM', { ...first.request, roomid: room.roomid, map_idx: room.map_idx, ...invalid });
      assert.equal((await nextEvent(first.socket, 'MATCH_ERROR')).code, '4003');
    }
    t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
    const startMs = await startRoyaleRoom(room, clients);
    t.mock.timers.setTime(startMs + 50);
    for (const event of ['HIPASS', 'HISYNC']) {
      first.socket.emit(event, { roomid: room.roomid, tag: 'HIT', actor: 'unknown' });
      await nextEvent(first.socket, `${event}_ERROR`);
    }
    const closed = Promise.all(clients.map(c => nextEvent(c.socket, 'LEAVE_ROOM')));
    t.mock.timers.setTime(startMs + 150000);
    for (const event of await closed) checkRoyaleReceipt(event, room.roomid, 'timeout', 8, 0);
    assert.equal(Number((await lobby()).jewel), Number(before.jewel) - 1);
  });

test('Production restart refunds only interrupted online Royale entries once, even in bot fallback',
  { timeout: 10000 }, async t => {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'royale-restart-'));
    const live = path.join(dir, 'live.sqlite');
    const snapshot = path.join(dir, 'snapshot.sqlite');
    const online = productionOptions({ NODE_ENV: 'production', MULTIPLAYER_ENABLED: 'true' });
    let app = await start(live, online);
    t.after(async () => {
      await app.close();
      fs.rmSync(dir, { recursive: true, force: true });
    });
    const clients = [];
    for (let i = 0; i < 8; i++) {
      clients.push(await matchClient(app, `Hero${i}`, 3, guest(undefined, { app_version: '1.1.12' })));
    }
    const [eliminated, quitter, survivor] = clients;
    const offline = battleFields(3);
    success(await app.post(authenticated(survivor.login, 'game_entryfee', offline)));
    const matched = nextEvent(survivor.socket, 'MATCH_INFO');
    for (const c of clients) c.socket.emit('MATCH_REQUEST', c.request);
    const room = await matched;
    const { roomid } = room;
    t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
    const startMs = await startRoyaleRoom(room, clients);
    t.mock.timers.setTime(startMs + 1000);
    for (const c of clients) {
      const peer = c === survivor ? quitter : survivor;
      c.socket.emit('HIPASS', { roomid, tag: 'MOVE', gsn: c.request.gsn,
        cPos: { x: c === eliminated ? 19 : 0, y: 0, z: 1000 } });
      await nextEvent(peer.socket, 'HIPASS');
    }
    const paid = nextEvent(eliminated.socket, 'LEAVE_ROOM');
    t.mock.timers.setTime(startMs + 19100);
    checkRoyaleReceipt(await paid, roomid, 'eliminated', 8, 0);
    quitter.socket.emit('LEAVE_ROOM', { roomid });
    assert.equal((await nextEvent(quitter.socket, 'LEAVE_ROOM')).reason, 'left');
    t.mock.timers.reset();

    // Capture committed data before normal socket shutdown can settle the survivors.
    const db = new DatabaseSync(live);
    try {
      db.prepare('VACUUM INTO ?').run(snapshot);
    } finally {
      db.close();
    }
    await app.close();
    function entries() {
      const copy = new DatabaseSync(snapshot, { readOnly: true });
      try {
        return copy.prepare(`SELECT gsn, room_id, result_json,
          json_extract(state_json, '$.user_info.jewel') AS jewel
          FROM battles JOIN accounts USING (gsn) ORDER BY gsn, room_id`).all();
      } finally {
        copy.close();
      }
    }
    const expected = entries();
    const pending = expected.filter(row => row.room_id === roomid && row.result_json === null);
    assert.equal(pending.length, 6);
    assert.equal(expected.find(row => row.room_id === offline.room_id).result_json, null);
    for (const row of pending) {
      row.result_json = JSON.stringify({ reason: 'refunded' });
      for (const same of expected.filter(other => other.gsn === row.gsn)) {
        same.jewel = String(Number(same.jewel) + 1);
      }
    }
    app = await start(snapshot, productionOptions({ NODE_ENV: 'production', MULTIPLAYER_ENABLED: 'false' }));
    assert.deepEqual(entries(), expected);
    await app.close();
    app = await start(snapshot, online);
    assert.deepEqual(entries(), expected);
  });

test('Battle Royale duel charges once and pays server ranks after authoritative elimination',
  { timeout: 5000 }, async t => {
    const app = await paidRoyaleDuel(t);
    const a = await matchClient(app, 'DuelA', 3);
    const b = await matchClient(app, 'DuelB', 3);
    const lobby = async () => success(await app.post(authenticated(a.login, 'check_lobby'))).user_info;
    const before = await lobby();
    const matched = nextEvent(a.socket, 'MATCH_INFO');
    for (const c of [a, b]) c.socket.emit('MATCH_REQUEST', c.request);
    const room = await matched;
    const { roomid } = room;
    t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
    const startMs = await startRoyaleRoom(room, [a, b]);
    assert.equal(Number((await lobby()).jewel), Number(before.jewel) - 1);
    const forged = battleFields(3, { room_id: roomid, map_idx: String(room.map_idx) });
    error(await app.post(authenticated(a.login, 'game_singleresult', forged)), '4003');
    const move = { roomid, tag: 'MOVE', gsn: b.request.gsn, cPos: { x: 18, y: 0, z: 1000 } };
    b.socket.emit('HIPASS', move);
    await nextEvent(b.socket, 'HIPASS_ERROR');
    t.mock.timers.setTime(startMs + 5000);
    a.socket.emit('HIPASS', move);
    await nextEvent(a.socket, 'HIPASS_ERROR');
    b.socket.emit('HIPASS', move);
    assert.deepEqual(await nextEvent(a.socket, 'HIPASS'), { ...move, sender: b.request.gsn });
    const closed = Promise.all([a, b].map(c => nextEvent(c.socket, 'LEAVE_ROOM')));
    const states = [[], []];
    [a, b].forEach((c, i) => c.socket.on('HISYNC', data => states[i].push(data)));
    for (const idx of [1, 4, 7]) {
      const fire = { roomid, tag: 'FIRE', gsn: a.request.gsn, idx, wID: 0,
        cPos: { x: 17, y: 0, z: 0 }, dPos: { x: 18, y: 0, z: 0 } };
      a.socket.emit('HIPASS', fire);
      assert.deepEqual(await nextEvent(b.socket, 'HIPASS'), { ...fire, sender: a.request.gsn });
      for (let i = 0; i < 3; i++) {
        a.socket.emit('HISYNC', { roomid, tag: 'HIT', gsn: b.request.gsn, idx: idx + i, wID: 0 });
      }
    }
    const [winner, runnerUp] = await closed;
    checkRoyaleReceipt(winner, roomid, 'last_survivor', 1, 1);
    checkRoyaleReceipt(runnerUp, roomid, 'last_survivor', 2, 0);
    assert.deepEqual(states[0], states[1]);
    assert.deepEqual(states[0].filter(e => e.tag === 'LIFE').map(e => e.hp), [1150, 1000, 850, 700, 550, 400, 250, 100, 0]);
    assert.deepEqual(states[0].filter(e => e.tag === 'DROP_POTION'), [{ roomid, tag: 'DROP_POTION', objID: 101, x: 18, y: 0 }]);
    assert.deepEqual(states[0].at(-1), { roomid, tag: 'ELIMINATED', gsn: b.request.gsn, rank: 2, remaining: 1 });
    error(await app.post(authenticated(a.login, 'game_entryfee', forged)), '4003');
    const after = await lobby();
    assert.equal(Number(after.jewel), Number(before.jewel) + 1);
    assert.equal(after.trophy_sum, winner.reward.trophy);
    assert.equal(after.exp, winner.reward.accExp);
    assert.equal(after.win_sum, '1');
    const achievements = success(await app.post(authenticated(a.login, 'achievement_list'))).list;
    for (const id of ['20400001', '20610001', '20620001', '20910001']) {
      assert.equal(achievements.find(row => row.id === id)?.progressCnt, '1', id);
    }
    assert.equal(success(await app.post(authenticated(a.login, 'ranking_weekly'))).my_score, winner.reward.trophy);
    assert.equal(success(await app.post(authenticated(b.login, 'check_lobby'))).user_info.jewel, before.jewel);
  });

test('Battle Royale poison ends a duel on both clients without crediting a kill', { timeout: 5000 }, async t => {
  const app = await start(':memory:', developmentOptions({
    MULTIPLAYER_ENABLED: 'true', BATTLE_ROYALE_PREVIEW: 'true', MAX_REAL_PLAYER: '2',
  }));
  t.after(() => app.close());
  const a = await matchClient(app, 'Center', 3);
  const b = await matchClient(app, 'Edge', 3);
  const matched = nextEvent(a.socket, 'MATCH_INFO');
  for (const c of [a, b]) c.socket.emit('MATCH_REQUEST', c.request);
  const room = await matched;
  const { roomid } = room;
  t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
  const startMs = await startRoyaleRoom(room, [a, b]);
  t.mock.timers.setTime(startMs + 1000);
  for (const [sender, peer, x] of [[a, b, 0], [b, a, 19]]) {
    sender.socket.emit('HIPASS', { roomid, tag: 'MOVE', gsn: sender.request.gsn, cPos: { x, y: 0, z: 1000 } });
    await nextEvent(peer.socket, 'HIPASS');
  }
  const events = [[], []];
  [a, b].forEach((c, i) => c.socket.on('HISYNC', data => events[i].push(data)));
  const warning = nextEvent(a.socket, 'HISYNC');
  t.mock.timers.setTime(startMs + 14375);
  assert.deepEqual(await warning, { roomid, tag: 'POISON', gsn: b.request.gsn, exposed: true });
  const first = nextEvent(a.socket, 'HISYNC');
  t.mock.timers.setTime(startMs + 16376);
  assert.deepEqual(await first, { roomid, tag: 'LIFE', gsn: b.request.gsn, hp: 500, cause: 'poison' });
  const closed = Promise.all([a, b].map(c => nextEvent(c.socket, 'LEAVE_ROOM')));
  t.mock.timers.setTime(startMs + 18376);
  for (const [i, event] of (await closed).entries()) checkRoyaleReceipt(event, roomid, 'last_survivor', i + 1, 0);
  assert.deepEqual(events[0], events[1]);
  assert.deepEqual(events[0].map(e => e.tag), ['POISON', 'LIFE', 'LIFE', 'DROP_POTION', 'ELIMINATED']);
  assert.deepEqual(events[0][2], { roomid, tag: 'LIFE', gsn: b.request.gsn, hp: 0, cause: 'poison' });
});

test('Battle Royale duel reserves only two humans and releases both slots on disconnect',
  { timeout: 5000 }, async t => {
    const app = await start(':memory:', developmentOptions({
      MULTIPLAYER_ENABLED: 'true', BATTLE_ROYALE_PREVIEW: 'true', MAX_REAL_PLAYER: '2',
    }));
    t.after(() => app.close());
    const config = await (await fetch(`${app.baseUrl}/mph_config.json`)).json();
    assert.deepEqual(config.multiplayer_modes, [1, 3]);
    const a = await matchClient(app, 'SoloA', 3);
    const b = await matchClient(app, 'SoloB', 3);
    a.socket.emit('MATCH_REQUEST', a.request);
    assert.equal((await nextEvent(a.socket, 'MATCH_WAITING')).capacity, 2);
    const matched = nextEvent(a.socket, 'MATCH_INFO');
    b.socket.emit('MATCH_REQUEST', b.request);
    const room = await matched;
    assert.deepEqual(room.userlist.map(p => p.gsn), [a.request.gsn, b.request.gsn]);
    const released = Promise.all([a, b].map(c => nextEvent(c.socket, 'MATCH_CANCEL')));
    a.socket.emit('MATCH_CANCEL', {});
    for (const event of await released) assert.deepEqual(event, { reason: 'cancelled', roomid: room.roomid });
    const rematch = nextEvent(a.socket, 'MATCH_INFO');
    a.socket.emit('MATCH_REQUEST', a.request);
    b.socket.emit('MATCH_REQUEST', b.request);
    const active = await rematch;
    t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
    const startMs = await startRoyaleRoom(active, [a, b]);
    t.mock.timers.setTime(startMs + 5000);
    const cancelled = nextEvent(a.socket, 'LEAVE_ROOM');
    b.socket.disconnect();
    assert.deepEqual(await cancelled, { roomid: active.roomid, reason: 'peer_disconnected' });
    for (const client of [a, b]) {
      const user = success(await app.post(authenticated(client.login, 'check_lobby'))).user_info;
      assert.equal(user.jewel, String(table('Common')[0].TutoReward_Jewel));
      assert.equal(user.exp, '0');
    }
    a.socket.emit('MATCH_REQUEST', a.request);
    assert.equal((await nextEvent(a.socket, 'MATCH_WAITING')).count, 1);
  });

test('Battle Royale rechecks funds at readiness and rolls back every debit if one guest cannot pay',
  { timeout: 5000 }, async t => {
    const app = await paidRoyaleDuel(t);
    const a = await matchClient(app, 'ReadyA', 3);
    const b = await matchClient(app, 'ReadyB', 3);
    const match = nextEvent(a.socket, 'MATCH_INFO');
    a.socket.emit('MATCH_REQUEST', a.request);
    await nextEvent(a.socket, 'MATCH_WAITING');
    b.socket.emit('MATCH_REQUEST', b.request);
    const { roomid, map_idx } = await match;
    for (let i = 0; i < table('Common')[0].TutoReward_Jewel; i++) {
      success(await app.post(authenticated(b.login, 'game_entryfee', battleFields(3))));
    }
    const cancelled = Promise.all([a, b].map(c => nextEvent(c.socket, 'MATCH_CANCEL')));
    for (const c of [a, b]) c.socket.emit('JOIN_ROOM', { ...c.request, roomid, map_idx });
    for (const event of await cancelled) assert.equal(event.reason, 'registration_failed');
    assert.equal(success(await app.post(authenticated(a.login, 'check_lobby'))).user_info.jewel, '5');
    b.socket.emit('MATCH_REQUEST', b.request);
    assert.equal((await nextEvent(b.socket, 'MATCH_ERROR')).code, '4003');
  });

test('Battle Royale refunds both entries and rolls back the first reward if the second payout fails',
  { timeout: 5000 }, async t => {
    const app = await paidRoyaleDuel(t);
    const clients = [await matchClient(app, 'RefundA', 3), await matchClient(app, 'RefundB', 3)];
    const lobby = c => app.post(authenticated(c.login, 'check_lobby')).then(success);
    const before = await Promise.all(clients.map(lobby));
    const match = nextEvent(clients[0].socket, 'MATCH_INFO');
    for (const c of clients) c.socket.emit('MATCH_REQUEST', c.request);
    const room = await match;
    t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
    const startMs = await startRoyaleRoom(room, clients);
    let rolls = 0;
    const randomInt = crypto.randomInt;
    t.mock.method(crypto, 'randomInt', (...args) => {
      if (args[0] === 10000 && ++rolls === 2) throw new Error('Simulated second BR reward failure');
      return randomInt(...args);
    });
    const closed = Promise.all(clients.map(c => nextEvent(c.socket, 'LEAVE_ROOM')));
    t.mock.timers.setTime(startMs + 150000);
    for (const event of await closed) assert.deepEqual(event, { roomid: room.roomid, reason: 'settlement_failed' });
    assert.equal(rolls, 2);
    assert.deepEqual(await Promise.all(clients.map(lobby)), before);
  });

test('MOVE_BATCH relays a single validated snapshot per sample and follows Royale bot ownership', { timeout: 10000 }, async t => {
  const app = await start(':memory:', developmentOptions({
    MULTIPLAYER_ENABLED: 'true', BATTLE_ROYALE_PREVIEW: 'true', MAX_REAL_PLAYERS: '3',
  }));
  t.after(() => app.close());
  const clients = [];
  for (const name of ['Master', 'Next', 'Peer']) {
    const client = await matchClient(app, name, 3);
    client.request.move_batch = true;
    clients.push(client);
  }
  const [a, b, c] = clients.map(client => client.socket);
  const [owner, next, peer] = clients.map(client => client.request.gsn);
  const matched = nextEvent(a, 'MATCH_INFO');
  for (const client of clients) {
    client.socket.emit('MATCH_REQUEST', client.request);
    if (client.socket !== c) await nextEvent(client.socket, 'MATCH_WAITING');
  }
  const room = await matched;
  t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
  const startMs = await startRoyaleRoom(room, clients);
  const batch = { tag: 'MOVE_BATCH', roomid: room.roomid };
  const received = [[], [], []];
  clients.forEach(({ socket }, i) => socket.on('HIPASS', data => received[i].push(data)));
  const move = (gsn, x) => ({ gsn, cPos: { x, y: 0, z: x === 0 ? 1000 : 90 } });
  const bot = move('bot-3', 0);
  a.emit('HIPASS', { ...batch, moves: [bot] });
  assert.equal((await nextEvent(a, 'HIPASS_ERROR')).code, '4003');
  for (let i = 0; i < 20; i++) {
    t.mock.timers.setTime(startMs + 5000 + i * 50);
    const moves = [move(owner, 0), ...room.userlist.slice(3).map(p => move(p.gsn, i / 10))];
    const relays = Promise.all([b, c].map(socket => nextEvent(socket, 'HIPASS')));
    a.emit('HIPASS', { ...batch, sender: peer, moves });
    for (const packet of await relays) assert.deepEqual(packet, { ...batch, sender: owner, moves });
  }
  b.emit('HIPASS', { ...batch, moves: [bot] });
  await nextEvent(b, 'HIPASS_ERROR');
  for (const moves of [null, [], [null], [bot, bot], [bot, move(peer, 1)], [bot, move(owner, 22)],
    [bot, { gsn: owner, cPos: { x: 0, y: 1, z: 361 } }], Array(9).fill(bot)]) {
    a.emit('HIPASS', { ...batch, moves });
    assert.equal((await nextEvent(a, 'HIPASS_ERROR')).code, '4000');
  }
  const transfer = nextEvent(b, 'HISYNC');
  a.disconnect();
  const handoff = await transfer;
  assert.equal(handoff.master, next);
  assert.equal(handoff.actors.find(p => p.gsn === bot.gsn).x, 1.9);
  const moves = [move(next, 0), move(owner, 1), bot, ...room.userlist.slice(4).map(p => move(p.gsn, 2))];
  b.emit('HIPASS', { ...batch, moves });
  assert.deepEqual(await nextEvent(c, 'HIPASS'), { ...batch, sender: next, moves });
  assert.deepEqual(received.map(list => list.length), [0, 20, 21]);
});

test('Battle Royale transfers five bots and two departed heroes without resetting combat', { timeout: 10000 }, async t => {
  const app = await start(':memory:', developmentOptions({
    MULTIPLAYER_ENABLED: 'true', BATTLE_ROYALE_PREVIEW: 'true', MAX_REAL_PLAYER: '3',
  }));
  t.after(() => app.close());
  const a = await matchClient(app, 'Master', 3);
  const b = await matchClient(app, 'Next', 3);
  const c = await matchClient(app, 'Last', 3);
  const clients = [a, b, c];
  a.request.local_bots = true;
  b.request.local_bots = true;
  a.request.move_batch = true;
  b.request.move_batch = true;
  const matched = nextEvent(a.socket, 'MATCH_INFO');
  for (const client of clients) {
    client.socket.emit('MATCH_REQUEST', client.request);
    if (client !== c) await nextEvent(client.socket, 'MATCH_WAITING');
  }
  const room = await matched;
  const { roomid } = room;
  const [owner, next, last] = clients.map(client => client.request.gsn);
  t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
  const startMs = await startRoyaleRoom(room, clients);
  t.mock.timers.setTime(startMs + 5000);
  const cPos = { x: 4, y: 0, z: 1000 };
  const move = { roomid, tag: 'MOVE', gsn: 'bot-3', cPos };
  a.socket.emit('HIPASS', { roomid, tag: 'MOVE_BATCH', moves: [{ gsn: move.gsn, cPos }] });
  assert.equal((await nextEvent(a.socket, 'HIPASS_ERROR')).code, '4000');
  b.socket.emit('HIPASS', move);
  await nextEvent(b.socket, 'HIPASS_ERROR');
  a.socket.emit('HIPASS', { ...move, gsn: last });
  await nextEvent(a.socket, 'HIPASS_ERROR');
  a.socket.emit('HIPASS', move);
  assert.deepEqual(await nextEvent(c.socket, 'HIPASS'), { ...move, sender: owner });
  const fire = { roomid, tag: 'FIRE', gsn: owner, cPos: { ...cPos, z: 0 }, dPos: cPos, wID: 0, idx: 1 };
  a.socket.emit('HIPASS', fire);
  await nextEvent(b.socket, 'HIPASS');
  const hit = { roomid, tag: 'HIT', actor: owner, gsn: move.gsn, wID: 0, idx: 1 };
  const damageUpdates = Promise.all([b, c].map(client => nextEvent(client.socket, 'HISYNC')));
  a.socket.emit('HISYNC', hit);
  const [damaged, peerDamage] = await damageUpdates;
  assert.deepEqual(peerDamage, damaged);
  assert.equal(damaged.tag, 'LIFE');
  const transfer = Promise.all([b, c].map(client => nextEvent(client.socket, 'HISYNC')));
  a.socket.disconnect();
  const [handoff, other] = await transfer;
  assert.deepEqual(handoff, other);
  assert.equal(handoff.tag, 'BOT_TAKEOVER');
  assert.equal(handoff.master, next);
  assert.equal(handoff.actors.length, 6);
  assert.deepEqual(handoff.actors[0], { gsn: owner, idx: 3, x: 4, y: 0 });
  assert.deepEqual(handoff.actors[1], { gsn: 'bot-3', idx: 0, x: 4, y: 0 });
  b.socket.emit('HIPASS', fire);
  await nextEvent(b.socket, 'HIPASS_ERROR');
  b.socket.emit('HIPASS', { ...fire, idx: 4 });
  assert.equal((await nextEvent(c.socket, 'HIPASS')).sender, next);
  c.socket.emit('HISYNC', { ...hit, idx: 4 });
  await nextEvent(c.socket, 'HISYNC_ERROR');
  b.socket.emit('HISYNC', { ...hit, idx: 4 });
  assert.equal((await nextEvent(c.socket, 'HISYNC')).hp, damaged.hp - 150);
  const finalTransfer = nextEvent(c.socket, 'HISYNC');
  b.socket.emit('LEAVE_ROOM', { roomid });
  assert.equal((await nextEvent(b.socket, 'LEAVE_ROOM')).reason, 'left');
  const final = await finalTransfer;
  assert.equal(final.master, last);
  assert.equal(final.actors.length, 7);
  assert.equal(final.actors[0].idx, 6);
  assert.equal(final.actors[1].gsn, next);
  c.socket.emit('HIPASS', { ...fire, idx: 7 });
  c.socket.emit('HISYNC', { ...hit, idx: 7 });
  assert.equal((await nextEvent(c.socket, 'HISYNC')).hp, damaged.hp - 300);
  b.socket.emit('MATCH_REQUEST', b.request);
  assert.equal((await nextEvent(b.socket, 'MATCH_WAITING')).count, 1);
  const finished = nextEvent(c.socket, 'LEAVE_ROOM');
  t.mock.timers.setTime(startMs + 150000);
  checkRoyaleReceipt(await finished, roomid, 'timeout', 8, 0);
  for (const client of [a, b]) {
    const user = success(await app.post(authenticated(client.login, 'check_lobby'))).user_info;
    assert.equal(user.jewel, '4');
    assert.equal(user.exp, '0');
  }
});

test('Battle Royale pays an eliminated host immediately and transfers only existing bots while survivors continue', { timeout: 10000 }, async t => {
  const app = await start(':memory:', developmentOptions({
    MULTIPLAYER_ENABLED: 'true', BATTLE_ROYALE_PREVIEW: 'true', MAX_REAL_PLAYER: '3',
  }));
  t.after(() => app.close());
  const a = await matchClient(app, 'WatchA', 3);
  const b = await matchClient(app, 'WatchB', 3);
  const c = await matchClient(app, 'WatchC', 3);
  const clients = [a, b, c];
  const matched = nextEvent(a.socket, 'MATCH_INFO');
  for (const client of clients) {
    client.socket.emit('MATCH_REQUEST', client.request);
    if (client !== c) await nextEvent(client.socket, 'MATCH_WAITING');
  }
  const room = await matched;
  const { roomid } = room;
  t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
  const startMs = await startRoyaleRoom(room, clients);
  t.mock.timers.setTime(startMs + 5000);
  const move = { roomid, tag: 'MOVE', gsn: a.request.gsn, cPos: { x: 1, y: 0, z: 1000 } };
  a.socket.emit('HIPASS', move);
  await nextEvent(b.socket, 'HIPASS');
  const receipt = nextEvent(a.socket, 'LEAVE_ROOM');
  const transfers = Promise.all([b, c].map(({ socket }) => new Promise(resolve => {
    function onState(event) {
      if (event.tag !== 'MASTER_CHANGED') return;
      socket.off('HISYNC', onState);
      resolve(event);
    }
    socket.on('HISYNC', onState);
  })));
  for (const idx of [1, 4, 7]) {
    b.socket.emit('HIPASS', { roomid, tag: 'FIRE', gsn: b.request.gsn, idx, wID: 0,
      cPos: { x: 0, y: 0, z: 0 }, dPos: move.cPos });
    for (let i = 0; i < 3; i++) b.socket.emit('HISYNC', { roomid, tag: 'HIT', gsn: move.gsn, idx: idx + i, wID: 0 });
  }
  checkRoyaleReceipt(await receipt, roomid, 'eliminated', 8, 0);
  const lobby = async () => success(await app.post(authenticated(a.login, 'check_lobby')));
  const paid = await lobby();
  assert.equal(paid.user_info.exp, '1');
  assert.equal(paid.user_info.jewel, '4');
  for (const event of await transfers) {
    assert.equal(event.master, b.request.gsn);
    assert.deepEqual(event.actors.map(actor => actor.gsn), room.userlist.slice(3).map(p => p.gsn));
  }
  const botMove = { ...move, gsn: 'bot-3' };
  a.socket.emit('HIPASS', botMove);
  await nextEvent(a.socket, 'HIPASS_ERROR');
  a.socket.emit('MATCH_REQUEST', a.request);
  assert.equal((await nextEvent(a.socket, 'MATCH_WAITING')).count, 1);
  b.socket.emit('HIPASS', move);
  await nextEvent(b.socket, 'HIPASS_ERROR');
  b.socket.emit('HIPASS', botMove);
  assert.deepEqual(await nextEvent(c.socket, 'HIPASS'), { ...botMove, sender: b.request.gsn });
  const finished = Promise.all([b, c].map(client => nextEvent(client.socket, 'LEAVE_ROOM')));
  t.mock.timers.setTime(startMs + 150000);
  const [killer, survivor] = await finished;
  checkRoyaleReceipt(killer, roomid, 'timeout', 7, 1);
  checkRoyaleReceipt(survivor, roomid, 'timeout', 7, 0);
  assert.deepEqual(await lobby(), paid);
});

test('Battle Royale pays the last human on poison elimination without waiting for bots', { timeout: 5000 }, async t => {
  const app = await start(':memory:', developmentOptions({
    MULTIPLAYER_ENABLED: 'true', BATTLE_ROYALE_PREVIEW: 'true', MAX_REAL_PLAYER: '1',
  }));
  t.after(() => app.close());
  const client = await matchClient(app, 'SoloEdge', 3);
  const { socket, request } = client;
  socket.emit('MATCH_REQUEST', request);
  const room = await nextEvent(socket, 'MATCH_INFO');
  t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
  const startMs = await startRoyaleRoom(room, [client]);
  t.mock.timers.setTime(startMs + 1000);
  for (const { gsn } of room.userlist) {
    socket.emit('HIPASS', { roomid: room.roomid, tag: 'MOVE', gsn,
      cPos: { x: gsn === request.gsn ? 19 : 0, y: 0, z: 1000 } });
  }
  socket.emit('JOIN_ROOM', { ...request, roomid: room.roomid, map_idx: room.map_idx });
  await nextEvent(socket, 'JOIN_ROOM');
  const paid = nextEvent(socket, 'LEAVE_ROOM');
  t.mock.timers.setTime(startMs + 19100);
  checkRoyaleReceipt(await paid, room.roomid, 'eliminated', 8, 0);
  socket.emit('MATCH_REQUEST', request);
  const rematch = await nextEvent(socket, 'MATCH_INFO');
  assert.notEqual(rematch.roomid, room.roomid);
  const nextStart = await startRoyaleRoom(rematch, [client]);
  t.mock.timers.setTime(nextStart + 1000);
  socket.emit('LEAVE_ROOM', { roomid: rematch.roomid });
  assert.deepEqual(await nextEvent(socket, 'LEAVE_ROOM'), { roomid: rematch.roomid, reason: 'left' });
  const user = success(await app.post(authenticated(client.login, 'check_lobby'))).user_info;
  assert.equal(user.jewel, '3');
  assert.equal(user.exp, '1');
});

test('Hybrid matchmaking offers solo in all modes without a combat room and settles once', { timeout: 20000 }, async t => {
  const app = await start(':memory:', productionOptions({ NODE_ENV: 'production', MULTIPLAYER_ENABLED: 'true' }));
  t.after(() => app.close());
  const clients = await Promise.all([1, 2, 3].map(async mode => {
    const { socket, login, request } = await matchClient(app, `Hybrid${mode}`, mode,
      guest(undefined, { app_version: '1.1.14' }));
    socket.emit('MATCH_REQUEST', { ...request, local_bots: true });
    assert.equal((await nextEvent(socket, 'MATCH_WAITING')).count, 1);
    const room = await nextEvent(socket, 'MATCH_SOLO');
    assert.equal(room.channelno, mode);
    assert.match(room.roomid, /^solo-[0-9a-f-]{36}$/);
    assert.ok([0, 1, 2].includes(room.map_idx));
    assert.equal(app.io.of('/').adapter.rooms.has(room.roomid), false);
    const fields = battleFields(mode, { room_id: room.roomid, map_idx: String(room.map_idx) });
    const post = (pg, extra) => app.post(authenticated(login, pg, { ...fields, ...extra }));
    return { socket, request, post, fields, mode, login };
  }));
  const [first, friend] = clients;
  const sent = success(await app.post(authenticated(first.login, 'friend_request', {
    action: 'send', target_gsn: friend.request.gsn, request_id: 'hybrid-send',
  })));
  const added = nextEvent(friend.socket, 'FRIEND_PRESENCE');
  success(await app.post(authenticated(friend.login, 'friend_request', {
    action: 'accept', target_gsn: first.request.gsn, requested_at: sent.requested_at, request_id: 'hybrid-accept',
  })));
  assert.equal((await added).status, 'online');
  const playing = nextEvent(friend.socket, 'FRIEND_PRESENCE');
  const now = Date.now();
  t.mock.timers.enable({ apis: ['Date'], now });
  error(await clients[0].post('game_entryfee', clients[1].fields), '4003');
  for (const { post, fields, mode } of clients) {
    const lobby = async () => success(await post('check_lobby')).user_info;
    const before = Number((await lobby()).jewel);
    error(await post('game_entryfee', { map_idx: String((Number(fields.map_idx) + 1) % 3) }), '4003');
    const entry = success(await post('game_entryfee'));
    assert.deepEqual(success(await post('game_entryfee')), entry);
    assert.equal(Number((await lobby()).jewel), before - (mode === 3 ? 1 : 0));
    error(await post('game_singleresult'), '4003');
  }
  assert.deepEqual(await playing, { gsn: first.request.gsn, status: 'in_battle' });
  const ended = nextEvent(friend.socket, 'FRIEND_PRESENCE');
  t.mock.timers.setTime(now + 10000);
  error(await clients[2].post('game_singleresult', { total_kill: '8' }), '4000');
  for (const { post } of clients) {
    const receipt = success(await post('game_singleresult'));
    assert.deepEqual(success(await post('game_singleresult')), receipt);
    error(await post('game_singleresult', { total_kill: '1' }), '4003');
  }
  assert.deepEqual(await ended, { gsn: first.request.gsn, status: 'online' });
  const { socket, request } = clients[0];
  t.mock.timers.reset();
  socket.emit('MATCH_REQUEST', { ...request, local_bots: true });
  assert.equal((await nextEvent(socket, 'MATCH_WAITING')).count, 1);
  socket.emit('MATCH_CANCEL', {});
  await nextEvent(socket, 'MATCH_CANCEL');
});

test('Battle Royale timeout fills seven bot profiles except in strict duels', { timeout: 15000 }, async t => {
  const log = t.mock.method(console, 'log');
  await Promise.all(['2', '8'].map(async limit => {
    const app = await start(':memory:', developmentOptions({
      MULTIPLAYER_ENABLED: 'true', BATTLE_ROYALE_PREVIEW: 'true', MAX_REAL_PLAYERS: limit,
    }));
    t.after(() => app.close());
    const { socket, request } = await matchClient(app, 'SoloGuest', 3);
    if (limit === '2') request.local_bots = true;
    socket.emit('MATCH_REQUEST', request);
    assert.deepEqual(await nextEvent(socket, 'MATCH_WAITING'), { count: 1, capacity: Number(limit), timeout: 10 });
    if (limit === '2') {
      assert.deepEqual(await nextEvent(socket, 'MATCH_TIMEOUT'), {});
      return;
    }
    const room = await nextEvent(socket, 'MATCH_INFO');
    const { userlist } = room;
    assert.equal(userlist.length, 8);
    assert.equal(userlist[0].gsn, request.gsn);
    assert.ok(userlist.slice(1).every((player, i) => player.gsn === `bot-${i + 1}`));
    assert.equal(new Set(userlist.map(p => p.char_id)).size, 8);
    checkBotNames(userlist);
    await startRoyaleRoom(room, [{ socket, request }]);
    socket.emit('LEAVE_ROOM', { roomid: room.roomid });
    await nextEvent(socket, 'LEAVE_ROOM');
    const lines = log.mock.calls.map(call => call.arguments[0]);
    assert.ok(lines.some(line => line.startsWith('[Match] Battle Royale QUEUE waiting=1/8 ')));
    assert.ok(lines.includes('[Match] Battle Royale QUEUE waiting=0/8 remaining=0s reason=matched'));
    const joins = lines.filter(line => line.startsWith(`[Match] Battle Royale JOIN: ${room.roomid} `));
    assert.deepEqual(joins, [`[Match] Battle Royale JOIN: ${room.roomid} humans=1 bots=7 ready=1/1`]);
    assert.ok(lines.includes(`[Match] Battle Royale CLOSED: ${room.roomid} humans=1 bots=7 reason=left`));
  }));
});

test('Dev Socket.IO isolates Defense reservations from Team Jam and prevents cross-mode joins', {
  timeout: 10000,
}, async (t) => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true', MAX_REAL_PLAYERS: '2' }));
  t.after(() => app.close());
  const jam = await matchClient(app, 'JamOne', 1);
  const defense = await matchClient(app, 'TowerOne', 2);
  const peer = await matchClient(app, 'TowerTwo', 2);
  defense.request.local_bots = true;
  peer.request.local_bots = true;
  for (const { socket, request } of [jam, defense]) {
    socket.emit('MATCH_REQUEST', request);
    assert.equal((await nextEvent(socket, 'MATCH_WAITING')).count, 1);
  }
  defense.socket.emit('MATCH_REQUEST', { ...defense.request, channelno: 1 });
  assert.equal((await nextEvent(defense.socket, 'MATCH_ERROR')).code, '4003');
  const matches = Promise.all([defense, peer].map(({ socket }) => nextEvent(socket, 'MATCH_INFO')));
  peer.socket.emit('MATCH_REQUEST', peer.request);
  const [room, other] = await matches;
  assert.deepEqual(room, other);
  assert.equal(room.channelno, 2);
  assert.ok([0, 1, 2].includes(room.map_idx));
  assert.deepEqual(room.userlist.map((p) => p.gsn),
    [defense.request.gsn, peer.request.gsn]);
  for (const channelno of [1, 2]) {
    defense.socket.emit('JOIN_ROOM', {
      roomid: room.roomid, map_idx: room.map_idx, gsn: defense.request.gsn, channelno,
    });
    assert.equal((await nextEvent(defense.socket, 'MATCH_ERROR')).code, '4003');
  }
  const cancelled = nextEvent(peer.socket, 'MATCH_CANCEL');
  defense.socket.emit('MATCH_CANCEL', {});
  assert.deepEqual(await cancelled, { roomid: room.roomid, reason: 'cancelled' });
  peer.socket.emit('MATCH_REQUEST', { ...peer.request, channelno: 1 });
  const rematch = await nextEvent(jam.socket, 'MATCH_INFO');
  assert.equal(rematch.channelno, 1);
  assert.notEqual(rematch.roomid, room.roomid);
  assert.deepEqual(rematch.userlist.slice(0, 2).map((p) => p.gsn), [jam.request.gsn, peer.request.gsn]);
});

async function defenseRoom(t, capacity = 2) {
  t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
  const app = await start(':memory:', developmentOptions({
    MULTIPLAYER_ENABLED: 'true', DEFENSE_PREVIEW: 'true', MAX_REAL_PLAYER: String(capacity),
  }));
  t.after(() => app.close());
  const config = await (await fetch(`${app.baseUrl}/mph_config.json`)).json();
  assert.deepEqual(config.multiplayer_modes, [1, 2]);
  assert.equal(config.allow_bot_fill, capacity !== 2);
  const first = await battleGuest(app);
  const second = await app.post(guest());
  success(await app.post(authenticated(second, 'user_nickupdate', { nickname: 'SecondHero' })));
  const a = loginSocket(app, first.data);
  const b = loginSocket(app, second.data);
  await Promise.all([nextEvent(a, 'LOGIN'), nextEvent(b, 'LOGIN')]);
  const request = { channelno: 2, char_selection: 201001, gsn: first.data.gsn };
  a.emit('MATCH_REQUEST', request);
  await nextEvent(a, 'MATCH_WAITING');
  b.emit('MATCH_REQUEST', { ...request, gsn: second.data.gsn });
  const { roomid, map_idx, userlist } = await nextEvent(a, 'MATCH_INFO');
  const join = { roomid, map_idx, channelno: 2, gsn: first.data.gsn };
  if (capacity === 2) assert.deepEqual(userlist.map(p => p.gsn), [first.data.gsn, second.data.gsn]);
  const events = [];
  a.on('MATCH_READY', () => events.push('ready'));
  a.on('START', () => events.push('start'));
  a.emit('JOIN_ROOM', { ...join, map_idx: (map_idx + 1) % 3 });
  assert.equal((await nextEvent(a, 'MATCH_ERROR')).code, '4003');
  for (let i = 0; i < 2; i++) {
    a.emit('JOIN_ROOM', join);
    assert.equal((await nextEvent(a, 'JOIN_ROOM')).ready, 1);
  }
  assert.deepEqual(events, []);
  const ready = Promise.all([nextEvent(a, 'START'), nextEvent(b, 'START')]);
  b.emit('JOIN_ROOM', { ...join, gsn: second.data.gsn });
  const [match, other] = await ready;
  assert.deepEqual(match, other);
  assert.equal(match.roomid, roomid);
  assert.equal(match.map_idx, map_idx);
  assert.equal(match.channelno, 2);
  assert.deepEqual(match.userlist, userlist.map((p) => p.gsn));
  assert.equal(match.play_seconds, table('BattleMode').find((mode) => mode.ModeID === 2).PlayTime);
  a.emit('JOIN_ROOM', join);
  assert.equal((await nextEvent(a, 'JOIN_ROOM')).ready, 2);
  const startMs = Number(match.start_ms);
  return { app, a, b, first, second, roomid, match, startMs, events };
}

test('Dev Socket.IO Defense starts once, synchronizes combat and respawn, and settles a draw', {
  timeout: 10000,
}, async (t) => {
  const { a, b, first, second, roomid, match, startMs, events } = await defenseRoom(t);
  const move = { roomid, tag: 'MOVE', gsn: second.data.gsn, cPos: { x: 1, y: 0, z: 1000 } };
  b.emit('HIPASS', move);
  await nextEvent(b, 'HIPASS_ERROR');
  t.mock.timers.setTime(startMs + 5000);
  b.emit('HIPASS', move);
  assert.deepEqual(await nextEvent(a, 'HIPASS'), { ...move, sender: second.data.gsn });
  const states = [[], []];
  [a, b].forEach((socket, i) => socket.on('HISYNC', (event) => states[i].push(event)));
  const drops = Promise.all([a, b].map((socket) => new Promise((resolve) => {
    function onDrop(event) {
      if (event.tag !== 'DROP_POTION') return;
      socket.off('HISYNC', onDrop);
      resolve(event);
    }
    socket.on('HISYNC', onDrop);
  })));
  for (const idx of [1, 4, 7]) {
    const fire = { roomid, gsn: first.data.gsn, tag: 'FIRE', idx, wID: 0,
      cPos: { x: 0, y: 0, z: 0 }, dPos: { x: 1, y: 0, z: 0 } };
    a.emit('HIPASS', fire);
    assert.deepEqual(await nextEvent(b, 'HIPASS'), { ...fire, sender: first.data.gsn });
    for (let i = 0; i < 3; i++) {
      const life = Promise.all([nextEvent(a, 'HISYNC'), nextEvent(b, 'HISYNC')]);
      a.emit('HISYNC', { roomid, tag: 'HIT', gsn: second.data.gsn, idx: idx + i, wID: 0 });
      const [left, right] = await life;
      assert.deepEqual(left, right);
      assert.equal(left.tag, 'LIFE');
      assert.equal(left.hp, Math.max(0, 1300 - 150 * (idx + i)));
    }
  }
  const [drop, copy] = await drops;
  assert.deepEqual(drop, copy);
  assert.ok(drop.objID > 100);
  assert.equal(drop.x, move.cPos.x);
  assert.equal(drop.y, move.cPos.y);
  t.mock.timers.setTime(startMs + 5199);
  a.emit('HIPASS', { ...move, gsn: first.data.gsn, cPos: { x: -4, y: 0, z: 1000 } });
  await nextEvent(b, 'HIPASS');
  assert.equal(states[0].at(-1).tag, 'DROP_POTION');
  t.mock.timers.setTime(startMs + 5200);
  a.emit('HIPASS', { ...move, gsn: first.data.gsn });
  const pickups = await Promise.all([nextEvent(a, 'HISYNC'), nextEvent(b, 'HISYNC')]);
  for (const event of pickups) {
    assert.deepEqual(event, { roomid, tag: 'POTION', objID: drop.objID, gsn: first.data.gsn, cCnt: 1 });
  }
  t.mock.timers.setTime(startMs + 9999);
  b.emit('HIPASS', move);
  await nextEvent(b, 'HIPASS_ERROR');
  const revived = Promise.all([nextEvent(a, 'HISYNC'), nextEvent(b, 'HISYNC')]);
  t.mock.timers.setTime(startMs + 10000);
  for (const event of await revived) {
    assert.deepEqual(event, { tag: 'RESPAWN', roomid, gsn: second.data.gsn, spawn: 1 });
  }
  b.emit('HIPASS', move);
  await nextEvent(a, 'HIPASS');
  const closed = Promise.all([nextEvent(a, 'LEAVE_ROOM'), nextEvent(b, 'LEAVE_ROOM')]);
  t.mock.timers.setTime(startMs + match.play_seconds * 1000);
  for (const [i, { reward, ...event }] of (await closed).entries()) {
    assert.deepEqual(event, {
      roomid, reason: 'finished', scoreA: match.tower_hp, scoreB: match.tower_hp, win: 3, mvp: first.data.gsn,
    });
    assert.deepEqual([reward.winGold, reward.mvpGold, reward.trophy], ['4', i === 0 ? '3' : '0', '0']);
  }
  assert.deepEqual(states[0], states[1]);
  assert.equal(states[0].filter((event) => event.tag === 'DROP_POTION').length, 1);
  assert.equal(states[0].filter((event) => event.tag === 'POTION').length, 1);
  assert.deepEqual(events, ['start']);
});

async function checkBoxPickup(t, { a, b, first, second, roomid, match, startMs }) {
  const clock = (ms) => t.mock.timers.setTime(startMs + ms);
  // Use an inner BR box so the second poison wave does not suppress its respawn.
  const objID = match.channelno === 3 ? 12 : 1;
  const positions = match.channelno === 3 ? [[3.5, 3.5], [3.5, 3.5], [5.5, 0]]
    : [[7.7, -5.4], [9, -1.5], [2.8, -8.4]];
  const [x, y] = positions[match.map_idx];
  const cPos = { x, y, z: 0 };
  const fire = { roomid, tag: 'FIRE', gsn: first.data.gsn, cPos, dPos: cPos, wID: 0 };
  const hit = { roomid, tag: 'HIT', gsn: `box-${objID}`, wID: 0 };
  const both = () => Promise.all([a, b].map(socket => new Promise(resolve => {
    function receive(event) {
      if (event.tag === 'BOX_HIDE') return;
      socket.off('HISYNC', receive);
      resolve(event);
    }
    socket.on('HISYNC', receive);
  })));
  const updates = [];
  a.on('HISYNC', (event) => updates.push(event.tag));
  clock(5000);
  b.emit('HIPASS', { roomid, tag: 'MOVE', gsn: second.data.gsn, cPos });
  await nextEvent(a, 'HIPASS');
  for (let idx = 1; idx <= 10; idx++) {
    if (idx % 3 === 1) {
      a.emit('HIPASS', { ...fire, idx });
      await nextEvent(b, 'HIPASS');
    }
    const state = both();
    a.emit('HISYNC', { ...hit, idx });
    for (const event of await state) {
      assert.deepEqual(event, { roomid, tag: 'BOX_HP', objID, hp: Math.max(0, 1400 - idx * 150) });
    }
  }
  clock(5499);
  a.emit('HISYNC', { ...hit, idx: 11 });
  await nextEvent(a, 'HISYNC_ERROR');
  assert.equal(updates.length, 10);
  const pickup = both();
  clock(5500);
  for (const event of await pickup) {
    assert.deepEqual(event, { roomid, tag: 'POTION', objID, gsn: first.data.gsn, cCnt: 1 });
  }
  b.emit('HIPASS', { ...fire, gsn: second.data.gsn, idx: 1 });
  await nextEvent(a, 'HIPASS');
  const health = both();
  b.emit('HISYNC', { ...hit, gsn: first.data.gsn, idx: 1 });
  for (const event of await health) assert.equal(event.hp, 1350);
  const recovered = both();
  clock(30499);
  for (const event of await recovered) assert.equal(event.hp, 1500);
  assert.equal(updates.filter((tag) => tag === 'POTION').length, 1);
  const restored = both();
  clock(30500);
  for (const event of await restored) assert.deepEqual(event, { roomid, tag: 'BOX_RESPAWN', objID });
  a.emit('HIPASS', { ...fire, idx: 13 });
  await nextEvent(b, 'HIPASS');
  const fresh = both();
  a.emit('HISYNC', { ...hit, idx: 13 });
  for (const event of await fresh) assert.equal(event.hp, 1250);
  const finished = nextEvent(a, 'LEAVE_ROOM');
  clock(match.play_seconds * 1000);
  return finished;
}

test('Battle Royale shares box damage, awards one pickup to competing heroes and restores the box', {
  timeout: 10000,
}, async t => {
  const app = await paidRoyaleDuel(t);
  const first = await matchClient(app, 'PotionA', 3);
  const second = await matchClient(app, 'PotionB', 3);
  first.socket.emit('MATCH_REQUEST', first.request);
  await nextEvent(first.socket, 'MATCH_WAITING');
  const matched = nextEvent(first.socket, 'MATCH_INFO');
  second.socket.emit('MATCH_REQUEST', second.request);
  const room = await matched;
  t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
  const startMs = await startRoyaleRoom(room, [first, second]);
  const result = await checkBoxPickup(t, {
    a: first.socket, b: second.socket, first: first.login, second: second.login,
    roomid: room.roomid, match: { ...room, play_seconds: 150 }, startMs,
  });
  checkRoyaleReceipt(result, room.roomid, 'timeout', 2, 0);
  for (const player of [first, second]) {
    const achievements = success(await app.post(authenticated(player.login, 'achievement_list'))).list;
    assert.equal(achievements.find(row => row.id === '20600001').progressCnt, player === first ? '1' : '0');
  }
});

test('Dev Defense shares box HP, awards one potion and restores the box 25 seconds after pickup', {
  timeout: 10000,
}, async (t) => {
  const room = await defenseRoom(t);
  const { app, first } = room;
  assert.equal((await checkBoxPickup(t, room)).reason, 'finished');
  const achievements = success(await app.post(authenticated(first, 'achievement_list'))).list;
  assert.equal(achievements.find(row => row.id === '20600001').progressCnt, '1');
});

test('Dev Defense 1v1 closes on disconnect without takeover or rewards', { timeout: 5000 }, async (t) => {
  const { app, a, b, first, second, roomid, startMs } = await defenseRoom(t);
  const lobby = async login => success(await app.post(authenticated(login, 'check_lobby'))).user_info;
  const before = await Promise.all([lobby(first), lobby(second)]);
  t.mock.timers.setTime(startMs + 5000);
  const closed = nextEvent(a, 'LEAVE_ROOM');
  b.disconnect();
  assert.deepEqual(await closed, { roomid, reason: 'peer_disconnected' });
  assert.deepEqual(await Promise.all([lobby(first), lobby(second)]), before);
});

test('Dev Defense transfers active bots and turrets to the surviving player without resetting combat', {
  timeout: 15000,
}, async (t) => {
  const { a, b, first, second, roomid, match, startMs } = await defenseRoom(t, 6);
  t.mock.timers.setTime(startMs + 5000);
  const cPos = { x: 4, y: -11, z: 0 };
  const bot = match.userlist[2];
  const move = { tag: 'MOVE', roomid, gsn: bot, cPos };
  b.emit('HIPASS', move);
  await nextEvent(b, 'HIPASS_ERROR');
  a.emit('HIPASS', move);
  assert.deepEqual(await nextEvent(b, 'HIPASS'), { ...move, sender: first.data.gsn });
  b.emit('HIPASS', { ...move, gsn: second.data.gsn });
  await nextEvent(a, 'HIPASS');
  const fire = { tag: 'FIRE', roomid, gsn: first.data.gsn, cPos, dPos: cPos, wID: 0, idx: 1 };
  a.emit('HIPASS', fire);
  await nextEvent(b, 'HIPASS');
  const hit = { tag: 'HIT', roomid, gsn: second.data.gsn, idx: 1, wID: 0 };
  a.emit('HISYNC', hit);
  assert.equal((await nextEvent(b, 'HISYNC')).hp, 1150);
  const origin = [{ x: 5, y: -13 }, { x: 4, y: -12 }, { x: 5, y: -12 }][match.map_idx];
  const turret = { ...fire, gsn: 'TurretAi_00', cPos: { ...origin, z: 0 } };
  a.emit('HIPASS', turret);
  await nextEvent(b, 'HIPASS');
  const transfer = nextEvent(b, 'HISYNC');
  a.disconnect();
  const event = await transfer;
  assert.equal(event.tag, 'BOT_TAKEOVER');
  assert.equal(event.master, second.data.gsn);
  assert.deepEqual(event.actors.map((p) => p.gsn), [first.data.gsn, ...match.userlist.slice(2)]);
  assert.equal(event.actors[0].idx, 3);
  assert.equal(event.turrets.length, 8);
  assert.deepEqual(event.turrets[0], { gsn: turret.gsn, idx: 1 });
  t.mock.timers.setTime(startMs + 7000);
  b.emit('HIPASS', { ...fire, idx: 4 });
  b.emit('HISYNC', { ...hit, actor: first.data.gsn, idx: 4 });
  assert.equal((await nextEvent(b, 'HISYNC')).hp, 1000);
  b.emit('HIPASS', { ...turret, idx: 2 });
  b.emit('HISYNC', { ...hit, actor: turret.gsn, idx: 2 });
  assert.equal((await nextEvent(b, 'HISYNC')).hp, 400);
});

test('Dev Defense synchronizes turret fire, destruction and the final tower hit for both teams', {
  timeout: 10000,
}, async (t) => {
  const { app, a, b, second, roomid, match, startMs } = await defenseRoom(t);
  const fields = battleFields(2, { room_id: roomid, map_idx: String(match.map_idx) });
  error(await app.post(authenticated(second, 'game_singleresult', fields)), '4003');
  t.mock.timers.setTime(startMs + 5000);
  const gsn = second.data.gsn;
  const turret = 'TurretAi_00';
  const cPos = { x: 4, y: -11, z: 0 };
  const origin = [{ x: 5, y: -13 }, { x: 4, y: -12 }, { x: 5, y: -12 }][match.map_idx];
  const fire = { tag: 'FIRE', roomid, gsn: turret, cPos: { ...origin, z: 0 }, dPos: cPos, wID: 0, idx: 1 };
  b.emit('HIPASS', { roomid, gsn, tag: 'MOVE', cPos });
  await nextEvent(a, 'HIPASS');
  b.emit('HIPASS', fire);
  await nextEvent(b, 'HIPASS_ERROR');
  a.emit('HIPASS', fire);
  assert.equal((await nextEvent(b, 'HIPASS')).gsn, turret);
  async function hit(socket, actor, target, idx) {
    const received = Promise.all([nextEvent(a, 'HISYNC'), nextEvent(b, 'HISYNC')]);
    socket.emit('HISYNC', { roomid, tag: 'HIT', actor, gsn: target, wID: 0, idx });
    const [one, two] = await received;
    assert.deepEqual(one, two);
    return one;
  }
  assert.deepEqual(await hit(a, turret, gsn, 1), { roomid, tag: 'LIFE', gsn, hp: 700, sGsn: turret });
  async function destroy(target, hp, position) {
    let last;
    for (let i = 0; hp > 0; i++) {
      const idx = (target === turret ? 1 : 22) + i;
      if (i % 3 === 0) {
        b.emit('HIPASS', { ...fire, gsn, idx, cPos: position });
        await nextEvent(a, 'HIPASS');
      }
      last = await hit(b, gsn, target, idx);
      hp = Math.max(0, hp - 150);
      assert.equal(last.hp, hp);
    }
    return last;
  }
  assert.equal((await destroy(turret, 3000, cPos)).gsn, turret);
  t.mock.timers.setTime(startMs + 10000);
  a.emit('HIPASS', { ...fire, idx: 2 });
  await nextEvent(a, 'HIPASS_ERROR');
  const closed = Promise.all([nextEvent(a, 'LEAVE_ROOM'), nextEvent(b, 'LEAVE_ROOM')]);
  const final = await destroy('tower-0', match.tower_hp, { x: 0, y: -14, z: 0 });
  assert.deepEqual(final, { roomid, tag: 'TOWER', side: 0, hp: 0, sGsn: gsn });
  const result = { roomid, reason: 'finished', scoreA: 0, scoreB: match.tower_hp, mvp: gsn };
  const [{ reward: loss, ...loser }, { reward: win, ...winner }] = await closed;
  assert.deepEqual([loser, winner], [{ ...result, win: 2 }, { ...result, win: 1 }]);
  assert.deepEqual([win.winGold, win.mvpGold, win.trophy, win.chestReceive], ['6', '5', '5', '1']);
  assert.deepEqual([loss.winGold, loss.mvpGold, loss.trophy], ['2', '0', '0']);
  const lobby = async () => success(await app.post(authenticated(second, 'check_lobby')));
  const after = await lobby();
  assert.equal(after.user_info.trophy_sum, '5');
  assert.equal(after.user_info.exp, win.accExp);
  assert.equal(after.battle_mode.find(row => row.modeId === '2').bonusGold, '11');
  const achievements = success(await app.post(authenticated(second, 'achievement_list'))).list;
  for (const id of ['20300001', '20310001', '20630001']) {
    assert.equal(achievements.find(row => row.id === id).progressCnt, '1');
  }
  error(await app.post(authenticated(second, 'game_singleresult', fields)), '4003');
  assert.deepEqual(await lobby(), after);
});

test('Dev Socket.IO starts once after both scene joins, then releases both players on leave', {
  timeout: 10000,
}, async (t) => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true', MAX_REAL_PLAYERS: '2' }));
  t.after(() => app.close());
  const first = await battleGuest(app);
  const second = await app.post(guest());
  success(await app.post(authenticated(second, 'user_nickupdate', { nickname: 'SecondHero' })));
  const a = loginSocket(app, first.data);
  const b = loginSocket(app, second.data);
  await Promise.all([nextEvent(a, 'LOGIN'), nextEvent(b, 'LOGIN')]);
  const request = { channelno: 1, char_selection: 201001, gsn: first.data.gsn };
  a.emit('MATCH_REQUEST', request);
  await nextEvent(a, 'MATCH_WAITING');
  b.emit('MATCH_REQUEST', { ...request, gsn: second.data.gsn });
  const { roomid, map_idx, userlist } = await nextEvent(a, 'MATCH_INFO');
  const join = { roomid, map_idx, channelno: 1, gsn: first.data.gsn };
  const starts = [];
  a.on('START', (event) => starts.push(event));
  for (const invalid of [{ ...join, roomid: 'old' }, { ...join, map_idx: -1 }, { ...join, gsn: second.data.gsn }]) {
    a.emit('JOIN_ROOM', invalid);
    assert.equal((await nextEvent(a, 'MATCH_ERROR')).code, '4003');
  }
  for (let i = 0; i < 2; i++) {
    a.emit('JOIN_ROOM', join);
    const ack = await nextEvent(a, 'JOIN_ROOM');
    assert.equal(ack.ready, 1);
    assert.equal(ack.roomid, roomid);
    assert.match(ack.server_ms, /^\d+$/);
  }
  assert.equal(starts.length, 0);
  const both = Promise.all([nextEvent(a, 'START'), nextEvent(b, 'START'), nextEvent(b, 'JOIN_ROOM')]);
  b.emit('JOIN_ROOM', { ...join, gsn: second.data.gsn });
  const [left, right, ack] = await both;
  assert.equal(ack.ready, 2);
  assert.deepEqual(left, right);
  assert.equal(left.roomid, roomid);
  assert.equal(left.map_idx, map_idx);
  assert.deepEqual(left.userlist, userlist.map((user) => user.gsn));
  assert.equal(left.master, first.data.gsn);
  assert.equal(left.play_seconds, table('BattleMode').find((mode) => mode.ModeID === 1).PlayTime);
  assert.ok(Number(left.start_ms) >= Number(ack.server_ms) + 1500);
  a.emit('JOIN_ROOM', join);
  await nextEvent(a, 'JOIN_ROOM');
  const leftRoom = Promise.all([nextEvent(a, 'LEAVE_ROOM'), nextEvent(b, 'LEAVE_ROOM')]);
  b.emit('LEAVE_ROOM', { roomid });
  for (const event of await leftRoom) assert.deepEqual(event, { roomid, reason: 'left' });
  assert.equal(starts.length, 1);
  a.emit('MATCH_REQUEST', request);
  await nextEvent(a, 'MATCH_WAITING');
});

test('Dev Socket.IO relays actions and shares HP and gems only inside the active room', { timeout: 15000 }, async (t) => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true', MAX_REAL_PLAYERS: '3' }));
  t.after(() => app.close());
  async function pair(prefix) {
    const players = [];
    for (const suffix of ['A', 'B', 'C']) {
      const login = await app.post(guest());
      success(await app.post(authenticated(login, 'user_nickupdate', { nickname: prefix + suffix })));
      const socket = loginSocket(app, login.data);
      await nextEvent(socket, 'LOGIN');
      const received = [];
      socket.on('HIPASS', (event) => received.push(event));
      players.push({ socket, received, gsn: login.data.gsn });
    }
    const [a, b, c] = players;
    a.socket.emit('MATCH_REQUEST', { channelno: 1, char_selection: 201001, gsn: a.gsn });
    await nextEvent(a.socket, 'MATCH_WAITING');
    b.socket.emit('MATCH_REQUEST', { channelno: 1, char_selection: 201001, gsn: b.gsn });
    await nextEvent(b.socket, 'MATCH_WAITING');
    c.socket.emit('MATCH_REQUEST', { channelno: 1, char_selection: 201001, gsn: c.gsn });
    const { roomid, map_idx } = await nextEvent(a.socket, 'MATCH_INFO');
    const ready = nextEvent(a.socket, 'START');
    for (const { socket, gsn } of players) socket.emit('JOIN_ROOM', { roomid, map_idx, channelno: 1, gsn });
    const match = await ready;
    return { a, b, roomid, startMs: Number(match.start_ms), roster: match.userlist };
  }
  const { a, b, roomid, roster } = await pair('Alpha');
  const states = [[], []];
  [a, b].forEach((p, i) => p.socket.on('HISYNC', (event) => states[i].push(event)));
  const cPos = { x: -1.25, y: 3.5, z: 45.5 };
  const move = { tag: 'MOVE', roomid, gsn: a.gsn, cPos };
  a.socket.emit('HIPASS', move);
  assert.equal((await nextEvent(a.socket, 'HIPASS_ERROR')).code, '4003');
  const other = await pair('Bravo');
  const foreign = [];
  other.a.socket.on('HISYNC', (event) => foreign.push(event));
  await new Promise((resolve) => setTimeout(resolve, other.startMs - Date.now() + 20));
  const botMove = { ...move, gsn: roster[4] };
  b.socket.emit('HIPASS', botMove);
  await nextEvent(b.socket, 'HIPASS_ERROR');
  a.socket.emit('HIPASS', botMove);
  assert.deepEqual(await nextEvent(b.socket, 'HIPASS'), { ...botMove, sender: a.gsn });
  for (const invalid of [{ roomid: other.roomid }, { gsn: b.gsn }, { cPos: { ...cPos, z: 500 } },
    { tag: 'FIRE', idx: 1, wID: 1 }, { tag: 'LIFE' }]) {
    a.socket.emit('HIPASS', { ...move, ...invalid });
    await nextEvent(a.socket, 'HIPASS_ERROR');
  }
  const fire = { ...move, tag: 'FIRE', idx: 1, wID: 0, dPos: { x: 2, y: -3, z: 0 } };
  const end = { tag: 'FIRE_END', roomid, gsn: a.gsn, idx: 1, wID: 0 };
  for (const action of [move, { ...move, cPos: { ...cPos, z: 1000 } }, fire, end]) {
    a.socket.emit('HIPASS', { ...action, sender: b.gsn });
    assert.deepEqual(await nextEvent(b.socket, 'HIPASS'), { ...action, sender: a.gsn });
  }
  const skill = { ...fire, gsn: b.gsn, wID: 1 };
  b.socket.emit('HIPASS', skill);
  assert.deepEqual(await nextEvent(a.socket, 'HIPASS'), { ...skill, sender: b.gsn });
  await new Promise((resolve) => setTimeout(resolve, other.startMs + 5050 - Date.now()));
  const gem = states[0].find((e) => e.tag === 'SPAWNJAM');
  assert.equal(gem.roomid, roomid);
  const position = { x: gem.x, y: gem.y, z: 1000 };
  a.socket.emit('HIPASS', { ...move, cPos: position });
  await nextEvent(b.socket, 'HIPASS');
  const shot = { ...skill, idx: 5, cPos: { ...position, z: 0 } };
  b.socket.emit('HIPASS', shot);
  await nextEvent(a.socket, 'HIPASS');
  const hit = { roomid, tag: 'HIT', gsn: a.gsn, idx: 5, wID: 1, cLife: -99999 };
  b.socket.emit('HISYNC', { ...hit, roomid: other.roomid });
  await nextEvent(b.socket, 'HISYNC_ERROR');
  b.socket.emit('HISYNC', hit);
  b.socket.emit('HISYNC', hit);
  await nextEvent(b.socket, 'HISYNC_ERROR');
  const botHit = { ...hit, actor: roster[4], gsn: b.gsn, wID: 0, idx: 1 };
  a.socket.emit('HIPASS', { ...fire, gsn: roster[4], cPos: shot.cPos });
  await nextEvent(b.socket, 'HIPASS');
  b.socket.emit('HISYNC', botHit);
  await nextEvent(b.socket, 'HISYNC_ERROR');
  const damages = Promise.all([nextEvent(a.socket, 'HISYNC'), nextEvent(b.socket, 'HISYNC')]);
  a.socket.emit('HISYNC', botHit);
  const [damage, copy] = await damages;
  assert.deepEqual(damage, copy);
  assert.equal(damage.sGsn, roster[4]);
  assert.equal(damage.gsn, b.gsn);
  assert.ok(damage.hp < 1300 && damage.hp > 0);
  assert.deepEqual(states[0], states[1]);
  assert.deepEqual(states[0].filter((e) => e.tag === 'LIFE').map((e) => e.hp), [1120, damage.hp]);
  assert.deepEqual(states[0].filter((e) => e.tag === 'GETJAM').map((e) => e.gsn), [a.gsn]);
  assert.ok(foreign.length > 0 && foreign.every((e) => e.roomid === other.roomid));
  assert.deepEqual([a, b, other.a, other.b].map((p) => p.received.length), [2, 7, 0, 0]);

  // Exercise loss of the AI host and loss of the non-host in independent rooms.
  for (const [lost, survivor, id] of [[a, b, roomid], [other.b, other.a, other.roomid]]) {
    const handoff = nextEvent(survivor.socket, 'HISYNC');
    lost.socket.disconnect();
    const takeover = await handoff;
    assert.equal(takeover.tag, 'BOT_TAKEOVER');
    assert.equal(takeover.master, survivor.gsn);
    assert.equal(takeover.roomid, id);
    assert.deepEqual(takeover.actors.map((p) => p.gsn), [lost.gsn, ...roster.slice(3)]);
    if (lost === a) assert.equal(takeover.actors[0].idx, 3);
    const result = nextEvent(survivor.socket, 'HISYNC');
    survivor.socket.emit('HIPASS', { ...move, roomid: id, gsn: survivor.gsn });
    survivor.socket.emit('HIPASS', { ...fire, roomid: id, gsn: lost.gsn, idx: 4 });
    survivor.socket.emit('HISYNC', { ...hit, roomid: id, actor: lost.gsn, gsn: survivor.gsn, wID: 0, idx: 4 });
    const after = await result;
    assert.equal(after.sGsn, lost.gsn);
    assert.equal(after.hp, (lost === a ? damage.hp : 1300) - 150);
    survivor.socket.emit('LEAVE_ROOM', { roomid: id });
    await nextEvent(survivor.socket, 'LEAVE_ROOM');
  }
  b.socket.emit('HIPASS', skill);
  await nextEvent(b.socket, 'HIPASS_ERROR');
});

function skillGame(id, defense = false, opponent = 201001, royale = false) {
  const { createTeamJam, createDefenseCombat, createRoyaleCombat } = require('./multiplayer/team-jam.cjs');
  const tables = new Map(['Character', 'CharacterUpgrade', 'ShotType', 'BulletType', 'BattleMode'].map(name =>
    [`${name}Table`, table(name)]));
  const profiles = (royale ? [id, opponent, opponent] : [id, opponent]).map((char_id, i) => ({
    char_id, gsn: i ? `bot-${i}` : 'A', spawn_idx: i, health_lv: 0, primary_lv: 0, super_lv: 0,
  }));
  const events = [];
  const game = (royale ? createRoyaleCombat : defense ? createDefenseCombat : createTeamJam)(profiles, tables, 0,
    royale ? 150000 : defense ? 300000 : 180000, event => events.push(event), 0);
  const cPos = { x: 0, y: 0 };
  game.action({ tag: 'MOVE', gsn: 'bot-1', cPos }, 0);
  const fire = { tag: 'FIRE', gsn: 'A', wID: 1, idx: 1, cPos, dPos: cPos };
  return { game, events, fire };
}

for (const royale of [false, true]) test(`${royale ? 'Battle Royale' : 'Dev'} combat resolves primary and super contacts for all 21 heroes`, () => {
  for (const hero of table('Character').filter(row => row.Type === 0)) {
    const { game, fire, events } = skillGame(hero.CharacterID, false, 201001, royale);
    for (const wID of [0, 1]) {
      const idx = wID ? 20 : 1;
      assert.ok(game.action({ ...fire, wID, idx }, 6000), hero.PrefabID);
      if (game.summonOwner(`A_${idx}`)) continue;
      if (wID && hero.CharacterID === 204002) {
        const before = events.findLast(e => e.gsn === 'bot-1').hp;
        game.tick(6001);
        assert.equal(events.findLast(e => e.gsn === 'bot-1').hp, before - 210);
        continue;
      }
      if (wID && hero.CharacterID === 202004) {
        game.tick(7000);
        assert.equal(events.findLast(e => e.gsn === 'bot-1').hp, 700);
        continue;
      }
      const heal = wID && hero.CharacterID === 201002;
      assert.ok(game.contact('A', { gsn: heal ? 'A' : 'bot-1', wID, idx }, 6001), hero.PrefabID);
      assert.ok(events.some(e => e.tag === 'LIFE' && Number.isFinite(e.hp)));
    }
  }
});

test('Battle Royale treats even slots as opponents and removes summons permanently with their owner', () => {
  const { game, fire, events } = skillGame(201006, false, 201001, true);
  const cPos = { x: 18, y: 0 };
  const victim = 'bot-2';
  assert.ok(game.action({ ...fire, cPos, dPos: cPos }, 5000));
  assert.ok(game.action({ tag: 'MOVE', gsn: victim, cPos }, 5000));
  const shot = { ...fire, gsn: 'A_1', wID: 0, cPos };
  for (let idx = 1; idx <= 6; idx++) {
    const now = 5000 + idx * 1000;
    assert.ok(game.action({ ...shot, idx }, now));
    assert.equal(game.contact('A_1', { idx, gsn: 'A', wID: 0 }, now), false);
    assert.ok(game.contact('A_1', { idx, gsn: victim, wID: 0 }, now));
  }
  game.tick(11199);
  assert.deepEqual(events.filter(e => e.tag === 'DROP_POTION'), [{ tag: 'DROP_POTION', objID: 101, x: 18, y: 0 }]);
  assert.ok(!events.some(e => e.tag === 'POTION'));
  game.tick(11200);
  game.tick(18000);
  assert.equal(game.standings().rows[0].kills, 1);
  assert.equal(game.standings().rows[2].rank, 3);
  assert.equal(game.action({ tag: 'MOVE', gsn: victim, cPos }, 18000), false);
  assert.deepEqual(events.filter(e => e.tag === 'POTION'), [{ tag: 'POTION', objID: 101, gsn: 'A', cCnt: 1 }]);
  assert.ok(events.every(e => ['LIFE', 'ELIMINATED', 'POTION', 'DROP_POTION'].includes(e.tag)));
  assert.ok(game.action({ tag: 'MOVE', gsn: 'bot-1', cPos }, 18000));
  for (let idx = 1; idx <= 30 && !game.tick(18000); idx += 3) {
    assert.ok(game.action({ ...shot, gsn: 'bot-1', idx }, 18000));
    for (let i = 0; i < 3 && !game.tick(18000); i++)
      assert.ok(game.contact('bot-1', { idx: idx + i, gsn: 'A', wID: 0 }, 18000));
  }
  assert.equal(game.summonOwner('A_1'), undefined);
  assert.deepEqual(events.filter(e => e.tag === 'DROP_POTION').map(e => e.objID), [101, 102]);
  assert.deepEqual(game.tick(18000).rows.map(p => p.rank), [2, 1, 3]);
});

test('MOVE skips ordinary scans but resolves overdue poison before the player escapes', () => {
  const { game, events } = skillGame(201001, false, 201001, true);
  const move = (x, now) => {
    if (game.movementNeedsTick(now)) game.tick(now);
    assert.ok(game.action({ tag: 'MOVE', gsn: 'A', cPos: { x, y: 0, z: 1000 } }, now));
  };
  move(19, 1000);
  game.tick(16350);
  assert.equal(game.movementNeedsTick(16375), false);
  move(0, 16376);
  assert.deepEqual(events.filter(e => e.tag === 'LIFE').map(e => [e.gsn, e.hp]), [['A', 500]]);
  game.tick(16400);
  assert.deepEqual(events.at(-1), { tag: 'POISON', gsn: 'A', exposed: false });
});

test('Battle Royale poison resets on escape but not across corners or active rings', () => {
  const { game, events } = skillGame(201001, false, 201001, true);
  const move = (x, y, now) => assert.ok(game.action({ tag: 'MOVE', gsn: 'A', cPos: { x, y } }, now));
  move(19, 19, 1000);
  game.tick(16375);
  assert.deepEqual(events, [{ tag: 'POISON', gsn: 'A', exposed: true }]);
  move(18.59, 0, 16375);
  game.tick(16500);
  assert.deepEqual(events.at(-1), { tag: 'POISON', gsn: 'A', exposed: false });
  move(18.6, 0, 22750);
  move(17, 17, 24000);
  game.tick(24750);
  assert.ok(!events.some(e => e.tag === 'LIFE'));
  game.tick(24751);
  assert.deepEqual(events.filter(e => e.tag === 'LIFE').map(e => [e.gsn, e.hp]), [['A', 500]]);
  move(0, 0, 25000);
  game.tick(27751);
  assert.equal(game.standings().rows[0].alive, true);
  assert.equal(game.standings().rows[2].rank, 3);
  assert.ok(game.standings().rows.every(p => !p.firstKill && !p.kills));
});

test('Battle Royale final wave covers the center and permanently hides exposed boxes', () => {
  const { game, events } = skillGame(201001, false, 201001, true);
  for (const gsn of ['A', 'bot-2']) game.action({ tag: 'MOVE', gsn, cPos: { x: 0, y: 0 } }, 0);
  const hidden = () => events.filter(e => e.tag === 'BOX_HIDE').map(e => e.objID);
  game.tick(38124);
  assert.deepEqual(hidden(), []);
  game.tick(38125);
  assert.deepEqual(hidden(), [5, 6, 7, 8]);
  game.tick(100750);
  assert.equal(new Set(hidden()).size, 12);
  assert.equal(hidden().length, 12);
  assert.ok(!events.some(e => e.tag === 'LIFE' || e.tag === 'BOX_RESPAWN'));
  game.tick(100751);
  assert.deepEqual(events.filter(e => e.tag === 'LIFE').map(e => e.hp), [500, 500, 500]);
  const result = game.tick(102751);
  assert.equal(result.reason, 'last_survivor');
  assert.deepEqual(result.rows.map(p => p.rank), [3, 2, 1]);
});

test('Battle Royale poison destroys a summon without hero elimination or potion', () => {
  const { game, fire, events } = skillGame(201006, false, 201001, true);
  assert.ok(game.action({ ...fire, cPos: { x: 16, y: 0 }, dPos: { x: 19, y: 0 } }, 10000));
  game.tick(18376);
  assert.deepEqual(events.map(e => [e.tag, e.gsn, e.hp]), [['LIFE', 'A_1', 300], ['LIFE', 'A_1', 0]]);
  assert.equal(game.summonOwner('A_1'), undefined);
  assert.equal(game.standings().remaining, 3);
});

test('Battle Royale area hits stationary spawn targets and stops at the final elimination', () => {
  const { game, fire, events } = skillGame(204002, false, 201001, true);
  const cPos = { x: 9, y: 18 };
  assert.ok(game.action({ tag: 'MOVE', gsn: 'bot-1', cPos }, 5000));
  assert.ok(game.action({ ...fire, cPos }, 5000));
  for (let i = 0; i < 6; i++) {
    const now = 5000 + i * 400;
    assert.ok(game.movementNeedsTick(now));
    assert.equal(game.tick(now), undefined);
    assert.equal(game.movementNeedsTick(now + 399), false);
  }
  const result = game.tick(7400);
  assert.equal(result.reason, 'last_survivor');
  assert.deepEqual(result.rows.map(p => [p.rank, p.kills]), [[1, 2], [3, 0], [2, 0]]);
  assert.deepEqual(events.filter(e => e.tag === 'ELIMINATED').map(e => e.remaining), [2, 1]);
  assert.equal(game.action({ ...fire, idx: 22 }, 7500), false);
  assert.equal(game.tick(150000), result);
});

test('Battle Royale clears placed mines on elimination and never respawns the owner', () => {
  const { game, fire, events } = skillGame(201005, false, 201001, true);
  assert.ok(game.action(fire, 5000));
  for (let idx = 1; idx <= 30 && game.standings().remaining === 3; idx += 3) {
    assert.ok(game.action({ ...fire, gsn: 'bot-1', idx, wID: 0 }, 6000));
    for (let i = 0; i < 3 && game.standings().remaining === 3; i++)
      assert.ok(game.contact('bot-1', { idx: idx + i, gsn: 'A', wID: 0 }, 6000));
  }
  game.tick(15000);
  assert.equal(game.standings().remaining, 2);
  assert.equal(game.contact('A', { gsn: 'bot-1', idx: 1, wID: 1 }, 15000), false);
  assert.equal(game.action({ ...fire, idx: 2 }, 15000), false);
  assert.ok(!events.some(e => e.tag === 'RESPAWN'));
});

test('Dev Pharaoh follows the caster for ten pulses without duplicate client damage', () => {
  for (const defense of [true, false]) {
    const { game, fire, events } = skillGame(204002, defense, 204003);
    const hp = () => events.filter(e => e.tag === 'LIFE').map(e => [e.gsn, e.hp]);
    assert.ok(game.action({ ...fire, cPos: { x: 2.6, y: 0 } }, 6000));
    game.tick(6000);
    assert.deepEqual(hp(), [['bot-1', 2290]]);
    assert.equal(game.contact('A', { gsn: 'bot-1', idx: 1, wID: 1 }, 6001), false);
    game.tick(6399);
    assert.equal(hp().length, 1);
    for (let now = 6400; now <= 10400; now += 400) game.tick(now);
    assert.deepEqual(hp(), Array.from({ length: 10 }, (_, i) => ['bot-1', 2500 - 210 * (i + 1)]));
  }
});

test('Dev Pharaoh respects shields, moving range and early skill cancellation', () => {
  const { game, fire, events } = skillGame(204002, true);
  game.action(fire, 4600);
  game.tick(4600);
  game.action({ tag: 'MOVE', gsn: 'A', cPos: { x: 8, y: 0 } }, 4900);
  game.tick(5000);
  assert.deepEqual(events, []);
  game.action({ tag: 'MOVE', gsn: 'bot-1', cPos: { x: 5.4, y: 0 } }, 5300);
  game.tick(5400);
  game.action({ ...fire, tag: 'FIRE_END' }, 5500);
  game.tick(5800);
  assert.deepEqual(events, [{ tag: 'LIFE', gsn: 'bot-1', hp: 1090, sGsn: 'A' }]);
});

test('Dev Rockstar damages enemies and heals allies for seven pulses without client hits', () => {
  for (const defense of [false, true]) {
    const { game, fire, events } = skillGame(202004, defense);
    game.action({ tag: 'MOVE', gsn: 'A', cPos: fire.cPos }, 5400);
    assert.ok(game.action({ ...fire, gsn: 'bot-1', wID: 0 }, 5500));
    for (const idx of [1, 2]) assert.ok(game.contact('bot-1', { gsn: 'A', wID: 0, idx }, 5500));
    const cast = { ...fire, dPos: { x: 1, y: 0 } };
    assert.ok(game.action(cast, 6000));
    const hp = gsn => events.filter(e => e.tag === 'LIFE' && e.gsn === gsn).map(e => e.hp);
    game.tick(6999);
    assert.deepEqual(hp('bot-1'), []);
    game.tick(7000);
    assert.deepEqual(hp('A'), [1250, 1100, 1260]);
    assert.deepEqual(hp('bot-1'), [1100]);
    assert.equal(game.contact('A', { gsn: 'bot-1', wID: 1, idx: 1 }, 7001), false);
    game.tick(7050);
    const move = (x, now) => game.action({ tag: 'MOVE', gsn: 'bot-1', cPos: { x, y: 0 } }, now);
    move(4, 7051);
    game.tick(8000);
    assert.equal(hp('A').at(-1), 1400);
    assert.deepEqual(hp('bot-1'), [1100]);
    move(0, 8050);
    for (let now = 9000; now <= 15000; now += 1000) game.tick(now);
    assert.deepEqual(hp('bot-1'), [1100, 900, 700, 500, 300, 100]);
  }
});

test('Dev Rockstar range is clamped and spawn protection blocks early pulses', () => {
  const { game, fire, events } = skillGame(202004, true);
  game.action({ tag: 'MOVE', gsn: 'bot-1', cPos: { x: 5, y: 0 } }, 3000);
  game.action({ ...fire, dPos: { x: 10, y: 0 } }, 3000);
  game.tick(4000);
  assert.deepEqual(events, []);
  game.tick(5000);
  assert.deepEqual(events, [{ tag: 'LIFE', gsn: 'bot-1', hp: 1100, sGsn: 'A' }]);
});

test('Dev Soldier mines remain armed after two seconds, hit once and retire on FIRE_END', () => {
  for (const defense of [true, false]) {
    const { game, fire, events } = skillGame(201005, defense);
    const hit = { gsn: 'bot-1', wID: 1, idx: 1 };
    assert.ok(game.action(fire, 6000));
    assert.ok(game.action({ ...fire, idx: 2 }, 12000));
    assert.ok(game.action({ tag: 'MOVE', gsn: 'A', cPos: { x: 9, y: 0 } }, 12500));
    game.tick(20000);
    assert.ok(game.contact('A', hit, 20001));
    assert.deepEqual(events.at(-1), { tag: 'LIFE', gsn: 'bot-1', hp: 820, sGsn: 'A' });
    assert.equal(game.contact('A', hit, 20002), false);
    assert.ok(game.action({ ...fire, tag: 'FIRE_END', idx: 2 }, 20003));
    assert.equal(game.contact('A', { ...hit, idx: 2 }, 20004), false);
  }
});

test('Dev Soldier mine still works during respawn but ordinary shots are cleared', () => {
  const { game, fire, events } = skillGame(201005, true);
  assert.ok(game.action(fire, 6000));
  assert.ok(game.action({ ...fire, idx: 2, wID: 0 }, 6100));
  for (let idx = 1; idx <= 10; idx++) {
    if (idx % 3 === 1) assert.ok(game.action({ ...fire, gsn: 'bot-1', idx, wID: 0 }, 6200));
    assert.ok(game.contact('bot-1', { gsn: 'A', idx, wID: 0 }, 6200));
  }
  assert.equal(events.at(-1).tag, 'DROP_POTION');
  assert.equal(game.contact('A', { gsn: 'bot-1', idx: 2, wID: 0 }, 6300), false);
  assert.ok(game.contact('A', { gsn: 'bot-1', idx: 1, wID: 1 }, 6400));
  assert.equal(events.at(-1).hp, 820);
  assert.ok(game.action({ ...fire, tag: 'FIRE_END' }, 9400));
});

test('Dev Medusa and Spider effects require an unshielded hit and obey repeat timing', () => {
  for (const [id, rate, time] of [[202007, 0.5, 3], [203001, 0, 1.8]]) {
    for (const defense of [true, false]) {
      const { game, events, fire } = skillGame(id, defense);
      const hit = { gsn: 'bot-1', wID: 1, idx: 1 };
      assert.ok(game.action(fire, 4900));
      assert.equal(game.contact('A', hit, 4999), false);
      assert.equal(events.length, 0);
      assert.ok(game.contact('A', hit, 5100));
      assert.deepEqual(events.at(-1), { tag: 'SPEED', gsn: 'bot-1', rate, time });
      assert.equal(game.contact('A', hit, 5200), false);
      assert.equal(game.contact('A', hit, 5800), id === 202007);
    }
  }
});

test('Dev Pirate and Clown replace the oldest summon and credit the hero for kills', () => {
  for (const [id, damage] of [[201006, 220], [204003, 240]]) {
    const { game, events, fire } = skillGame(id);
    for (let idx = 1; idx <= 4; idx++) assert.ok(game.action({ ...fire, idx }, 5000));
    const shot = { ...fire, wID: 0, gsn: 'A_4' };
    assert.equal(game.action({ ...shot, gsn: 'A_1' }, 6000), false);
    assert.equal(game.summonOwner('A_2'), 'A');
    for (let idx = 1; idx <= 6; idx++) {
      const now = 5000 + idx * 1000;
      assert.ok(game.action({ ...shot, idx }, now));
      assert.ok(game.contact('A_4', { idx, gsn: 'bot-1', wID: 0 }, now));
      assert.equal(events.findLast(e => e.tag === 'LIFE').hp, Math.max(0, 1300 - idx * damage));
    }
    assert.deepEqual(game.standings().rows.map(p => p.kills), [1, 0]);
  }
});

test('Dev Defense summons damage objectives and die without a hero potion or respawn', () => {
  const { game, fire, events } = skillGame(201006, true);
  const cPos = { x: 0, y: 14 };
  assert.ok(game.action({ ...fire, cPos, dPos: cPos }, 6000));
  assert.ok(game.action({ ...fire, cPos, gsn: 'A_1', wID: 0 }, 6100));
  assert.ok(game.contact('A_1', { gsn: 'tower-1', wID: 0, idx: 1 }, 6200));
  assert.deepEqual(events.pop(), { tag: 'TOWER', side: 1, hp: 4780, sGsn: 'A' });
  for (let idx = 1; idx <= 8; idx++) {
    if (idx % 3 === 1) assert.ok(game.action({ ...fire, gsn: 'bot-1', idx, cPos, wID: 0 }, 6500));
    assert.ok(game.contact('bot-1', { gsn: 'A_1', idx, wID: 0 }, 6500));
  }
  assert.equal(game.summonOwner('A_1'), undefined);
  game.tick(13000);
  assert.ok(events.every(e => e.tag === 'LIFE'));
  assert.equal(events.at(-1).hp, 0);
});

function teamJam(ids = ['A', 'B']) {
  const { createTeamJam } = require('./multiplayer/team-jam.cjs');
  const tables = new Map(['Character', 'CharacterUpgrade', 'ShotType', 'BulletType'].map((name) =>
    [`${name}Table`, table(name)]));
  const profiles = ids.map((gsn) => ({
    gsn, char_id: 201001, health_lv: 0, primary_lv: 0, super_lv: 0,
  }));
  const events = [];
  const game = createTeamJam(profiles, tables, 0, 180000, (event) => events.push(event));
  function collectTen(collector) {
    for (let i = 0; i < 10; i++) {
      const time = 100 + i * 10000;
      game.tick(time);
      const gem = events.findLast((event) => event.tag === 'SPAWNJAM');
      const gsn = collector ?? ids[(i * 2) % ids.length];
      for (const actor of ids) {
        game.action({ tag: 'MOVE', sender: 'A', gsn: actor, cPos: actor === gsn ? gem : { x: 6, y: 0 } }, time);
      }
      game.tick(time + 250);
    }
    assert.equal(events.findLast((e) => e.tag === 'SCORE').scoreA, 10);
  }
  return { game, events, collectTen };
}

function woundJamBot(game, hits, now = 6000, map = 0) {
  game.action({ tag: 'MOVE', gsn: 'A', cPos: { x: 0, y: 0 } }, now);
  for (let i = 1; i <= hits; i++) {
    const idx = i * 10;
    assert.ok(game.action({ tag: 'FIRE', gsn: 'B', idx, wID: 0, cPos: { x: 0, y: 4 } }, now));
    assert.ok(game.contact('B', { gsn: 'A', idx, wID: 0 }, now));
  }
  const packets = [];
  game.enableJamBots(new Set(['A']), map, packet => packets.push(packet));
  return packets;
}

test('Staging Team Jam bots seek cover and preserve passive healing until 75% HP', () => {
  const { game, events } = teamJam();
  const packets = woundJamBot(game, 7);
  game.action({ tag: 'MOVE', gsn: 'B', cPos: { x: 0, y: 18 } }, 6000);
  for (let now = 6050; now <= 11500; now += 50) game.stepBots(now);
  const cover = packets.findLast(p => p.tag === 'MOVE_BATCH').moves[0].cPos;
  assert.ok(cover.y < -5.5);
  game.action({ tag: 'MOVE', gsn: 'B', cPos: { x: cover.x + 4, y: cover.y } }, 11600);
  for (const now of [12000, 13500, 15000]) {
    game.tick(now);
    game.stepBots(now);
    const hp = events.findLast(e => e.tag === 'LIFE' && e.gsn === 'A').hp;
    assert.equal(packets.some(p => p.tag === 'FIRE'), hp >= 975);
  }
  assert.equal(events.findLast(e => e.tag === 'LIFE' && e.gsn === 'A').hp, 1030);
});

test('Staging Team Jam wounded bots keep distance and defend against close pursuers', () => {
  for (const hits of [5, 7]) {
    const { game } = teamJam();
    const packets = woundJamBot(game, hits);
    game.action({ tag: 'MOVE', gsn: 'B', cPos: { x: 0, y: 2 } }, 6000);
    game.stepBots(6050);
    assert.ok(packets.find(p => p.tag === 'MOVE_BATCH').moves[0].cPos.y < 0);
    assert.ok(packets.some(p => p.tag === 'FIRE'));
  }
});

test('Staging Team Jam wounded hunters still contest the opposing countdown', () => {
  const { game, collectTen } = teamJam(['B', 'A']);
  collectTen('B');
  const packets = woundJamBot(game, 7, 90400);
  game.action({ tag: 'MOVE', gsn: 'B', cPos: { x: 0, y: -4 } }, 90400);
  game.stepBots(90500);
  assert.ok(packets.find(p => p.tag === 'MOVE_BATCH').moves[0].cPos.y < 0);
  assert.ok(packets.some(p => p.tag === 'FIRE'));
});

test('Staging Team Jam bots resume movement after a lethal burst on each map', () => {
  for (let map = 0; map < 3; map++) {
    const { game, events } = teamJam();
    const packets = woundJamBot(game, 9, 6000, map);
    game.stepBots(6050);
    game.tick(10999);
    assert.ok(!events.some(e => e.tag === 'RESPAWN'));
    game.tick(11000);
    game.stepBots(11000);
    assert.ok(events.some(e => e.tag === 'RESPAWN' && e.gsn === 'A'));
    assert.ok(packets.some(p => p.moves?.some(m => m.gsn === 'A' && m.cPos.z !== 1000)));
  }
});

test('Staging Team Jam healthy bots patrol instead of stopping at the empty center', t => {
  t.mock.method(Math, 'random', () => 0.25);
  const { game } = teamJam();
  const packets = [];
  game.action({ tag: 'MOVE', gsn: 'A', cPos: { x: 0, y: 0 } }, 6000);
  game.enableJamBots(new Set(['A']), 0, packet => packets.push(packet));
  game.stepBots(6050);
  assert.ok(packets.find(p => p.tag === 'MOVE_BATCH').moves[0].cPos.y > 0);
});

test('Staging Team Jam teammates separate even when stacked and chasing the same opponent', t => {
  t.mock.method(Math, 'random', () => 0.5);
  for (let map = 0; map < 3; map++) {
    const { game } = teamJam(['A', 'B', 'C']);
    const positions = new Map();
    for (const gsn of ['A', 'B', 'C']) {
      const cPos = { x: 0, y: gsn === 'B' ? 3 : -3 };
      game.action({ tag: 'MOVE', gsn, cPos }, 6000);
      positions.set(gsn, cPos);
    }
    game.enableJamBots(new Set(['A', 'C']), map, packet => {
      for (const { gsn, cPos } of packet.moves ?? []) {
        const last = positions.get(gsn);
        assert.ok(Math.hypot(cPos.x - last.x, cPos.y - last.y) <= 0.116);
        positions.set(gsn, cPos);
      }
    });
    for (let now = 6050; now <= 8000; now += 50) {
      game.stepBots(now);
      const a = positions.get('A'), c = positions.get('C');
      if (now >= 6500) assert.ok(Math.hypot(a.x - c.x, a.y - c.y) > 1, `map ${map} at ${now}`);
    }
    assert.ok(positions.get('A').y > -1 && positions.get('C').y > -1);
  }
});

test('Staging Team Jam patrols spread out even with identical random draws', t => {
  t.mock.method(Math, 'random', () => 0.5);
  const { game } = teamJam(['A', 'B', 'C']);
  const positions = new Map();
  for (const gsn of ['A', 'C']) {
    game.action({ tag: 'MOVE', gsn, cPos: { x: 0, y: gsn === 'A' ? 1 : -1 } }, 6000);
  }
  game.enableJamBots(new Set(['A', 'C']), 0, packet => {
    for (const move of packet.moves ?? []) positions.set(move.gsn, move.cPos);
  });
  for (let now = 6050; now <= 8000; now += 50) game.stepBots(now);
  assert.ok(positions.get('A').x < -1 && positions.get('C').x > 1);
});

test('Staging Team Jam carrier retreats toward home while firing at a pursuer', () => {
  const { game, collectTen } = teamJam();
  collectTen();
  const packets = [];
  game.action({ tag: 'MOVE', gsn: 'A', cPos: { x: -6, y: -17 } }, 90400);
  game.action({ tag: 'MOVE', gsn: 'B', cPos: { x: -2, y: -17 } }, 90400);
  game.enableJamBots(new Set(['A']), 0, packet => packets.push(packet));
  game.stepBots(90500);
  assert.ok(packets.find(p => p.tag === 'MOVE_BATCH').moves[0].cPos.y < -17);
  assert.equal(packets.find(p => p.tag === 'FIRE').dPos.x, -2);
});

test('Staging Team Jam hunter prioritizes the countdown carrier over a nearer enemy', () => {
  const { game, collectTen } = teamJam(['A', 'B', 'C']);
  collectTen('A');
  const packets = [];
  for (const [gsn, x, y] of [['A', 3, 0], ['B', -2.6, 0], ['C', -2.6, 4.3]]) {
    game.action({ tag: 'MOVE', gsn, cPos: { x, y } }, 90400);
  }
  game.enableJamBots(new Set(['B']), 0, packet => packets.push(packet));
  game.stepBots(90500);
  assert.equal(packets.find(p => p.tag === 'FIRE').dPos.x, 3);
  assert.ok(packets.find(p => p.tag === 'MOVE_BATCH').moves[0].cPos.x > -2.6);
});

test('Staging Team Jam bots sidestep in close combat and shoot past an obstructed target', () => {
  const { game } = teamJam(['A', 'B', 'C']);
  const packets = [];
  for (const [gsn, x, y] of [['A', 4, 0], ['B', 4, 2], ['C', 7, 2]]) {
    game.action({ tag: 'MOVE', gsn, cPos: { x, y } }, 6000);
  }
  game.enableJamBots(new Set(['B']), 0, packet => packets.push(packet));
  game.stepBots(6100);
  assert.notEqual(packets.find(p => p.tag === 'MOVE_BATCH').moves[0].cPos.x, 4);
  game.action({ tag: 'MOVE', gsn: 'B', cPos: { x: 4, y: 0 } }, 8000);
  game.action({ tag: 'MOVE', gsn: 'A', cPos: { x: 6.5, y: 0 } }, 8000);
  game.action({ tag: 'MOVE', gsn: 'C', cPos: { x: 0, y: 0 } }, 8000);
  game.stepBots(8100);
  assert.equal(packets.findLast(p => p.tag === 'FIRE').dPos.x, 0);
});

test('Staging Team Jam bots navigate all maps, take gems and resolve shots without client contacts', t => {
  t.mock.method(Math, 'random', () => 0.5);
  const ids = ['A', 'B', 'bot-2', 'bot-3', 'bot-4', 'bot-5'];
  for (let map = 0; map < 3; map++) {
    const { game, events } = teamJam(ids);
    const bots = new Set(ids.slice(2));
    const moved = new Set();
    const fired = new Set();
    game.enableJamBots(bots, map, packet => {
      if (packet.tag === 'FIRE') fired.add(packet.gsn);
      for (const { gsn, cPos } of packet.moves ?? []) {
        assert.ok(bots.has(gsn) && game.inBounds(cPos));
        if (Math.abs(cPos.y) < 4) moved.add(gsn);
      }
    });
    for (let now = 50; now <= 30000; now += 50) {
      game.tick(now);
      game.stepBots(now);
    }
    assert.deepEqual(moved, bots);
    assert.deepEqual(fired, bots);
    assert.ok(events.some(e => e.tag === 'GETJAM' && bots.has(e.gsn)));
    assert.ok(events.some(e => e.tag === 'LIFE' && bots.has(e.sGsn)));
  }
});

const { createBattleRoyaleRules } = require('./multiplayer/battle-royale.cjs');

function royale(ids) {
  return createBattleRoyaleRules(ids.map(gsn => ({ gsn })), new Map([['BattleModeTable', table('BattleMode')]]), 1000);
}

test('Battle Royale ranks eight heroes in elimination order and stops at the last survivor', () => {
  const ids = ['A', 'B', 'bot-2', 'bot-3', 'bot-4', 'bot-5', 'bot-6', 'bot-7'];
  const game = royale(ids);
  assert.ok(game.eliminate('bot-7', null, 1000));
  assert.equal(game.isAlive('bot-7'), false);
  assert.equal(game.eliminate('bot-7', 'A', 1001), false);
  assert.equal(game.eliminate('A', 'bot-7', 1002), false);
  assert.ok(game.eliminate('B', 'bot-3', 1100));
  for (const id of ids.slice(2, 7)) assert.ok(game.eliminate(id, 'A', 1200));
  const result = game.tick(1200);
  assert.equal(result.reason, 'last_survivor');
  assert.equal(result.remaining, 1);
  assert.deepEqual(result.rows.map(row => row.rank), [1, 7, 6, 5, 4, 3, 2, 8]);
  assert.deepEqual(result.rows.map(row => row.kills), [5, 0, 0, 1, 0, 0, 0, 0]);
  assert.deepEqual(result.rows.filter(row => row.firstKill).map(row => row.gsn), ['bot-3']);
  assert.equal(game.eliminate('A', null, 1201), false);
  assert.deepEqual(game.tick(151000), result);
});

test('Battle Royale deadline preserves eliminated ranks and ties survivors without awarding first place', () => {
  const game = royale(['A', 'B', 'C', 'D']);
  assert.ok(game.eliminate('C', 'A', 150999));
  assert.equal(game.tick(150999), undefined);
  assert.equal(game.eliminate('D', 'A', 151000), false);
  const result = game.tick(151000);
  assert.equal(result.reason, 'timeout');
  assert.deepEqual(result.rows.map(row => row.rank), [3, 3, 4, 3]);
  assert.deepEqual(result.rows.map(row => row.deaths), [0, 0, 1, 0]);
});

test('Battle Royale duel ignores early deaths, unknown actors, summons and self kills', () => {
  const game = royale(['A', 'B']);
  assert.equal(game.eliminate('B', 'A', 999), false);
  assert.equal(game.eliminate('A_1', 'B', 1000), false);
  assert.equal(game.eliminate('B', 'unknown', 1000), false);
  assert.equal(game.eliminate('A', 'A', 1000), false);
  assert.equal(game.standings().remaining, 2);
  assert.ok(game.eliminate('A', null, 1001));
  assert.deepEqual(game.tick(1001).rows.map(row => [row.rank, row.kills]), [[2, 0], [1, 0]]);
});

test('Battle Royale rejects invalid rosters and timestamps', () => {
  for (const ids of [['A'], ['A', 'A'], ['A', ''], Array.from('123456789')]) {
    assert.throws(() => royale(ids), RangeError);
  }
  assert.throws(() => royale(['A', 'B']).tick(NaN), RangeError);
});

const { createDefenseTowers } = require('./multiplayer/team-defense.cjs');

test('Defense stops at the first destroyed tower and credits only remaining HP', () => {
  const towers = createDefenseTowers(5000, 100, 200);
  assert.equal(towers.hit(0, 1000, 99), 0);
  assert.equal(towers.hit(0, 1200, 100), 1200);
  assert.equal(towers.tick(101), undefined);
  assert.equal(towers.hit(0, 4000, 102), 3800);
  assert.equal(towers.hit(1, 5000, 102), 0);
  assert.deepEqual(towers.tick(102), { scoreA: 5000, scoreB: 0 });
});

test('Defense compares remaining HP at timeout and preserves ties', () => {
  for (const damage of [0, 125]) {
    const towers = createDefenseTowers(5000, 100, 200);
    if (damage) towers.hit(1, damage, 199);
    assert.equal(towers.hit(0, 5000, 200), 0);
    assert.deepEqual(towers.tick(200), { scoreA: 5000 - damage, scoreB: 5000 });
  }
});

test('Defense rejects invalid tower hits without changing HP', () => {
  const towers = createDefenseTowers(5000, 100, 200);
  for (const args of [[2, 10, 100], [1, -10, 100], [0, NaN, 100], [0, 10, NaN]]) {
    assert.throws(() => towers.hit(...args), RangeError);
  }
  assert.deepEqual(towers.score(), { scoreA: 5000, scoreB: 5000 });
});

test('Dev Team Jam drops gems on death, cancels victory and respawns with protection', () => {
  const { game, events, collectTen } = teamJam();
  collectTen();
  function volley(idx, now) {
    const fire = { tag: 'FIRE', sender: 'B', gsn: 'B', cPos: { x: 4, y: 0 }, wID: 0, idx };
    assert.ok(game.action(fire, now));
    return [0, 1, 2].map((i) => game.contact('B', { gsn: 'A', idx: idx + i, wID: 0 }, now));
  }
  volley(1, 91000);
  volley(4, 91500);
  volley(7, 92000);
  assert.equal(events.findLast((e) => e.tag === 'LIFE').hp, 0);
  assert.equal(events.filter((e) => e.tag === 'SPAWNJAM').length, 20);
  assert.deepEqual(events.at(-1), { tag: 'SCORE', scoreA: 0, scoreB: 0, countdown_ms: '0' });
  assert.equal(game.action({ tag: 'MOVE', sender: 'A', gsn: 'A' }, 96999), false);
  assert.equal(game.movementNeedsTick(96999), false);
  assert.ok(game.movementNeedsTick(97000));
  game.tick(97000);
  assert.deepEqual(events.at(-1), { tag: 'RESPAWN', gsn: 'A', spawn: 0 });
  game.action({ tag: 'MOVE', sender: 'A', gsn: 'A', cPos: { x: 3, y: 0 } }, 97000);
  assert.deepEqual(volley(10, 98000), [false, false, false]);
  assert.deepEqual(volley(13, 102000), [true, true, true]);
  assert.equal(events.at(-1).hp, 850);
  assert.equal(game.tick(105350), undefined);
  game.tick(108000);
  assert.equal(events.at(-1).hp, 1110);
  game.tick(109500);
  assert.equal(events.at(-1).hp, 1300);
  assert.deepEqual(game.tick(180000), { scoreA: 0, scoreB: 0 });
});

test('Dev Team Jam counts gems across three teammates and ends after fifteen seconds', () => {
  const { game, collectTen, events } = teamJam(['A', 'B', 'bot-2', 'bot-3', 'bot-4', 'bot-5']);
  collectTen();
  assert.deepEqual([...new Set(events.filter((e) => e.tag === 'GETJAM').map((e) => e.gsn))], ['A', 'bot-2', 'bot-4']);
  assert.equal(game.tick(105349), undefined);
  assert.equal(game.movementNeedsTick(105349), false);
  assert.ok(game.movementNeedsTick(105350));
  assert.deepEqual(game.tick(105350), { scoreA: 10, scoreB: 0 });
});

test('Dev Team Jam protects teammates and respawns a bot in its original slot without resetting allies', () => {
  const { game, collectTen, events } = teamJam(['A', 'B', 'bot-2', 'bot-3', 'bot-4', 'bot-5']);
  collectTen();
  const cPos = { x: 4, y: 0 };
  const fire = { tag: 'FIRE', sender: 'A', gsn: 'bot-5', cPos, wID: 0 };
  const hit = { gsn: 'bot-4', wID: 0 };
  assert.ok(game.action({ ...fire, gsn: 'A', idx: 1 }, 91000));
  assert.equal(game.contact('A', { ...hit, idx: 1 }, 91000), false);
  for (let i = 0; i < 3; i++) {
    const now = 91000 + i * 500;
    const idx = i * 3 + 1;
    assert.ok(game.action({ ...fire, idx }, now));
    for (let j = 0; j < 3; j++) assert.ok(game.contact('bot-5', { ...hit, idx: idx + j }, now));
  }
  assert.deepEqual(events.at(-1), { tag: 'SCORE', scoreA: 7, scoreB: 0, countdown_ms: '0' });
  game.tick(97000);
  assert.deepEqual(events.at(-1), { tag: 'RESPAWN', gsn: 'bot-4', spawn: 4 });
});

test('Dev Socket.IO removes disconnected waiters and times out a lone guest after ten seconds', {
  timeout: 15000,
}, async (t) => {
  const app = await start(':memory:', developmentOptions({ MULTIPLAYER_ENABLED: 'true', MAX_REAL_PLAYERS: '2' }));
  t.after(() => app.close());
  const guest = await battleGuest(app);
  const request = { channelno: 1, char_selection: 201001, gsn: guest.data.gsn };
  const a = loginSocket(app, guest.data);
  await nextEvent(a, 'LOGIN');
  a.emit('MATCH_REQUEST', request);
  await nextEvent(a, 'MATCH_WAITING');
  const disconnected = nextEvent(app.io.of('/').sockets.get(a.id), 'disconnect');
  a.disconnect();
  await disconnected;
  const b = loginSocket(app, guest.data);
  await nextEvent(b, 'LOGIN');
  const started = performance.now();
  b.emit('MATCH_REQUEST', request);
  assert.deepEqual(await nextEvent(b, 'MATCH_WAITING'), { timeout: 10, count: 1, capacity: 2 });
  assert.deepEqual(await nextEvent(b, 'MATCH_TIMEOUT'), {});
  assert.ok(performance.now() - started >= 9990);
  b.emit('MATCH_REQUEST', request);
  await nextEvent(b, 'MATCH_WAITING');
});

test('Dev Team Jam balances upgrade strength while keeping human counts within one', () => {
  const { balanceTeams } = require('./multiplayer/matchmaking.cjs');
  const tables = new Map([['CharacterTable', table('Character')]]);
  const entries = [7, 1, 6, 2].map((health_lv) => ({
    player: { char_id: 201001, health_lv, primary_lv: 0, super_lv: 0 },
  }));
  const levels = balanceTeams(entries, tables).map((entry) => entry.player.health_lv);
  assert.equal(levels[0] + levels[2], levels[1] + levels[3]);
  assert.equal(balanceTeams(entries.slice(0, 3), tables)[1].player.health_lv, 7);
});

for (const [channelno, name] of [[1, 'Team Jam'], [2, 'Defense']]) {
test(`Dev Socket.IO ${name} fills 1-6 human rosters and transfers bots through successive disconnects`,
  { timeout: 20000 }, async (t) => {
    await Promise.all([1, 2, 3, 4, 5, 6].map(async (count) => {
      const app = await start(':memory:', developmentOptions({
        MULTIPLAYER_ENABLED: 'true', DEFENSE_PREVIEW: String(channelno === 2),
      }));
      t.after(() => app.close());
      const clients = [];
      for (let i = 0; i < count; i++) {
        const login = await app.post(guest());
        success(await app.post(authenticated(login, 'user_nickupdate', { nickname: `Guest${i}` })));
        const socket = loginSocket(app, login.data);
        await nextEvent(socket, 'LOGIN');
        clients.push({ socket, gsn: login.data.gsn });
      }
      const matching = Promise.all(clients.map(({ socket }) => nextEvent(socket, 'MATCH_INFO')));
      const started = performance.now();
      for (const [i, { socket, gsn }] of clients.entries()) {
        const request = { gsn, channelno, char_selection: 201001 };
        socket.emit('MATCH_REQUEST', request);
        if (i === 5) break;
        const queue = await nextEvent(clients[0].socket, 'MATCH_WAITING');
        assert.equal(queue.count, i + 1);
        assert.equal(queue.capacity, 6);
        if (count === 4 && i === 2) {
          socket.emit('MATCH_CANCEL', {});
          assert.equal((await nextEvent(clients[0].socket, 'MATCH_WAITING')).count, 2);
          await new Promise((resolve) => setTimeout(resolve, 1200));
          socket.emit('MATCH_REQUEST', request);
          assert.ok((await nextEvent(clients[0].socket, 'MATCH_WAITING')).timeout <= 9);
        }
      }
      const matches = await matching;
      const elapsed = performance.now() - started;
      assert.ok(count === 6 ? elapsed < 3000 : elapsed >= 9990 && elapsed < 11000, `${count}: ${elapsed} ms`);
      const { roomid, map_idx, userlist } = matches[0];
      for (const match of matches) assert.deepEqual(match, matches[0]);
      assert.equal(userlist.length, 6);
      checkBotNames(userlist);
      const bots = userlist.slice(count);
      assert.equal(new Set(bots.map(p => p.char_id)).size, bots.length);
      assert.ok(bots.every(p => p.char_id !== 201001));
      assert.deepEqual(userlist.slice(0, count).map((p) => p.gsn), clients.map((p) => p.gsn));
      assert.equal(userlist.filter((p) => p.gsn.startsWith('bot-')).length, 6 - count);
      const starts = Promise.all(clients.map(({ socket }) => nextEvent(socket, 'START')));
      for (const { socket, gsn } of clients) socket.emit('JOIN_ROOM', { roomid, gsn, map_idx, channelno });
      const results = await starts;
      for (const result of results) assert.deepEqual(result, results[0]);
      if (count !== 4) return;
      await new Promise((resolve) => setTimeout(resolve, Number(results[0].start_ms) - Date.now() + 25));
      for (const index of [2, 0, 1]) {
        const remaining = clients.filter((player, i) => i !== index && player.socket.connected);
        const updates = Promise.all(remaining.map(({ socket }) => new Promise((resolve) => {
          function onState(event) {
            if (event.tag !== 'BOT_TAKEOVER') return;
            socket.off('HISYNC', onState);
            resolve(event);
          }
          socket.on('HISYNC', onState);
        })));
        clients[index].socket.disconnect();
        const events = await updates;
        for (const event of events) {
          assert.equal(event.tag, 'BOT_TAKEOVER');
          assert.equal(event.master, remaining[0].gsn);
          assert.equal(event.gsn, clients[index].gsn);
          assert.equal(event.actors.length, 6 - remaining.length);
          assert.ok(event.actors.every((bot) => !remaining.some((human) => human.gsn === bot.gsn)));
        }
        if (remaining.length > 1) {
          const move = { tag: 'MOVE', roomid, gsn: clients[index].gsn, cPos: { x: 1, y: 5, z: 0 } };
          remaining[0].socket.emit('HIPASS', move);
          assert.equal((await nextEvent(remaining[1].socket, 'HIPASS')).sender, remaining[0].gsn);
        }
      }
      clients[3].socket.disconnect();
    }));
  });
}

async function rewardRoom(t, count) {
  t.mock.timers.enable({ apis: ['Date'], now: Date.now() });
  const app = await start(':memory:', developmentOptions({
    MULTIPLAYER_ENABLED: 'true', MAX_REAL_PLAYERS: String(count),
  }));
  t.after(() => app.close());
  const players = [];
  for (let i = 0; i < count; i++) {
    const login = await app.post(guest());
    success(await app.post(authenticated(login, 'user_nickupdate', { nickname: `Reward${i}` })));
    const socket = loginSocket(app, login.data);
    await nextEvent(socket, 'LOGIN');
    const lobby = async () => success(await app.post(authenticated(login, 'check_lobby')));
    players.push({ login, gsn: login.data.gsn, socket, lobby, before: await lobby() });
  }
  const match = nextEvent(players[0].socket, 'MATCH_INFO');
  for (const { socket, gsn } of players) {
    socket.emit('MATCH_REQUEST', { gsn, channelno: 1, char_selection: 201001 });
    if (socket !== players.at(-1).socket) await nextEvent(socket, 'MATCH_WAITING');
  }
  const { roomid, map_idx } = await match;
  const starts = Promise.all(players.map(({ socket }) => nextEvent(socket, 'START')));
  for (const { socket, gsn } of players) socket.emit('JOIN_ROOM', { gsn, roomid, map_idx, channelno: 1 });
  const [clock] = await starts;
  const finish = async () => {
    const results = Promise.all(players.filter((p) => p.socket.connected).map((p) => nextEvent(p.socket, 'LEAVE_ROOM')));
    t.mock.timers.setTime(Number(clock.start_ms) + clock.play_seconds * 1000);
    return results;
  };
  return { app, roomid, map_idx, players, finish, startMs: Number(clock.start_ms) };
}

test('Dev rewards: server settles win and loss once, excludes a takeover and rejects solo API claims',
  { timeout: 10000 }, async (t) => {
    const { app, roomid, map_idx, players: [a, b, c], finish, startMs } = await rewardRoom(t, 3);
    const fields = battleFields(1, { room_id: roomid, map_idx: String(map_idx) });
    error(await app.post(authenticated(a.login, 'game_entryfee', fields)), '4003');
    error(await app.post(authenticated(a.login, 'game_singleresult', fields)), '4003');
    const spawn = nextEvent(a.socket, 'HISYNC');
    t.mock.timers.setTime(startMs + 100);
    const gem = await spawn;
    const pickup = nextEvent(a.socket, 'HISYNC');
    t.mock.timers.setTime(startMs + 500);
    a.socket.emit('HIPASS', { roomid, gsn: a.gsn, tag: 'MOVE', cPos: { x: gem.x, y: gem.y, z: 1000 } });
    assert.equal((await pickup).tag, 'GETJAM');
    const disconnected = nextEvent(app.io.of('/').sockets.get(c.socket.id), 'disconnect');
    c.socket.disconnect();
    await disconnected;
    const [win, loss] = await finish();
    assert.equal(win.reason, 'finished');
    assert.deepEqual([win.win, loss.win, win.mvp, loss.mvp, win.scoreA, win.scoreB], [1, 2, a.gsn, a.gsn, 1, 0]);
    assert.deepEqual([win.reward.winGold, win.reward.mvpGold, win.reward.trophy, win.reward.chestReceive],
      ['6', '5', '5', '1']);
    assert.deepEqual([loss.reward.winGold, loss.reward.mvpGold, loss.reward.trophy], ['2', '0', '0']);
    assert.equal(Number(win.reward.accExp), Number(a.before.user_info.exp) + 8);
    assert.equal(Number(loss.reward.accExp), Number(b.before.user_info.exp) + 3);
    assert.deepEqual((await c.lobby()).user_info, c.before.user_info);
    const after = await a.lobby();
    assert.equal(Number(after.user_info.win_sum), Number(a.before.user_info.win_sum) + 1);
    assert.equal(after.user_info.exp, win.reward.accExp);
    assert.equal((await b.lobby()).user_info.exp, loss.reward.accExp);
    error(await app.post(authenticated(a.login, 'game_singleresult', fields)), '4003');
    a.socket.emit('LEAVE_ROOM', { roomid });
    assert.deepEqual(await a.lobby(), after);
  });

test('Dev rewards: one human and five bots receive only one personal draw receipt', { timeout: 5000 }, async (t) => {
  const { players: [player], finish } = await rewardRoom(t, 1);
  const [receipt] = await finish();
  assert.equal(receipt.win, 3);
  assert.equal(receipt.reward.trophy, '0');
  assert.equal(receipt.reward.winGold, '4');
  assert.equal(Number((await player.lobby()).user_info.exp), Number(player.before.user_info.exp) + 5);
});

test('Dev rewards: a failed second payout rolls back the whole room', { timeout: 5000 }, async (t) => {
  const { players, finish } = await rewardRoom(t, 2);
  let rolls = 0;
  const randomInt = crypto.randomInt;
  t.mock.method(crypto, 'randomInt', (...args) => {
    if (args[0] === 10000 && ++rolls === 2) throw new Error('Simulated second reward failure');
    return randomInt(...args);
  });
  const results = await finish();
  assert.equal(rolls, 2);
  for (const [i, player] of players.entries()) {
    assert.equal(results[i].reason, 'settlement_failed');
    assert.equal(results[i].reward, undefined);
    assert.deepEqual(await player.lobby(), player.before);
  }
});

async function progressionFixture(t) {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'hero-pocket-progression-'));
  const databasePath = path.join(directory, 'game.sqlite');
  let app = await start(databasePath);
  const login = await battleGuest(app);
  const db = new DatabaseSync(databasePath);
  t.after(async () => {
    db.close();
    await app.close();
    fs.rmSync(directory, { recursive: true });
  });
  const read = () => JSON.parse(db.prepare('SELECT state_json FROM accounts WHERE gsn = ?')
    .get(Number(login.data.gsn)).state_json);
  return {
    login, db, read,
    async post(pg, fields = {}) {
      return app.post(authenticated(login, pg, fields));
    },
    async restart() {
      await app.close();
      app = await start(databasePath);
    },
    async raw(fields) {
      return fetch(`${app.baseUrl}/mph`, {
        method: 'POST', body: new URLSearchParams(authenticated(login, fields.pg, fields)),
      });
    },
    edit(action) {
      const state = read();
      action(state);
      db.prepare('UPDATE accounts SET state_json = ? WHERE gsn = ?')
        .run(JSON.stringify(state), Number(login.data.gsn));
    },
    chest(slot, extra = {}) {
      const chest = read().chest_info[slot - 1];
      return {
        slot_id: chest.slot_id, chest_id: chest.chest_id, chest_instance: chest.chest_instance,
        nowYN: 'N', request_id: crypto.randomUUID(), ...extra,
      };
    },
  };
}

function mailFields(post, extra = {}) {
  return { post_seq: post.post_seq, request_id: crypto.randomUUID(), ...extra };
}

async function inbox(f, extra = {}) {
  return success(await f.post('post_getpostlist', { cur_page: '1', list_item_cnt: '100', ...extra }));
}

function seedMail(f, items = [], overrides = {}) {
  const row = {
    gsn: Number(f.login.data.gsn), title: 'Server notice', contents: 'Mailbox test',
    sent: Date.now(), expires: Date.now() + 7 * 86400000, ...overrides,
  };
  const inserted = f.db.prepare(`INSERT INTO mailbox
    (gsn, delivery_key, title, contents, sent_at, expires_at, attachments_json)
    VALUES (?, ?, ?, ?, ?, ?, ?)`).run(row.gsn, crypto.randomUUID(), row.title, row.contents,
    row.sent, row.expires, JSON.stringify(items));
  return { post_seq: String(inserted.lastInsertRowid) };
}

test('mailbox sends one English welcome after tutorial, uses exact legacy DTO and survives restart/read', async (t) => {
  const f = await progressionFixture(t);
  const before = f.read();
  const list = await inbox(f);
  assert.equal(list.total_cnt, '1');
  assert.equal(list.post_cnt, '1');
  assert.equal(list.post.length, 1);
  const mail = list.post[0];
  assert.deepEqual(Object.keys(mail).sort(), [
    'post_seq', 'locale_id', 'title', 'contents', 'send_date', 'expire_date', 'state', 'attachlist',
  ].sort());
  assert.equal(mail.locale_id, '0');
  assert.equal(mail.title, 'Welcome to Hero Pocket!');
  assert.equal(mail.contents, 'Welcome to Hero Pocket! Thank you for joining us. Please claim your gift within 7 days.');
  assert.equal(mail.state, '0');
  assert.deepEqual(mail.attachlist, [
    { item_type: '5', item_id: '0', item_cnt: '100' },
    { item_type: '3', item_id: '304001', item_cnt: '1' },
  ]);
  assert.match(mail.send_date, /^\d{14}$/);
  assert.match(mail.expire_date, /^\d{14}$/);
  const stored = f.db.prepare('SELECT * FROM mailbox').get();
  assert.equal(stored.expires_at - stored.sent_at, 7 * 86400000);
  assert.deepEqual(f.read(), before, 'Delivery/list do not grant currency, cards or quest progress');
  assert.equal(success(await f.post('check_lobby')).user_info.post_cnt, '1');
  const read = mailFields(mail);
  assert.deepEqual(success(await f.post('post_read', read)), { state: '1', post_cnt: '1' });
  assert.deepEqual(success(await f.post('post_read', read)), { state: '1', post_cnt: '1' });
  success(await f.post('post_read', mailFields(mail)));
  assert.equal((await inbox(f)).post[0].state, '1');
  assert.equal((await inbox(f)).post_cnt, '1', 'Read mail with gifts remains actionable and counted');
  await f.restart();
  assert.equal((await inbox(f)).post[0].state, '1');
  assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM mailbox').get().n, 1);
  assert.equal(f.db.prepare("SELECT seq FROM sqlite_sequence WHERE name = 'mailbox'").get().seq, 1,
    'Repeated welcome checks must not consume new sequence IDs');
});

test('welcome claim grants 100 gold plus original chest jewel roll without slots or double rewards', async (t) => {
  const f = await progressionFixture(t);
  const mail = (await inbox(f)).post[0];
  const fields = mailFields(mail);
  error(await f.post('post_postdelete', mailFields(mail)), '4003');
  const before = f.read();
  const chest = table('Chest').find((row) => row.ChestID === 304001);
  t.mock.method(crypto, 'randomInt', (min, max) => max === undefined ? 0 : max - 1);
  const received = success(await f.post('post_receive', { ...fields, item_cnt: '999999', gold: '999999' }));
  assert.equal(received.post_cnt, '0');
  assert.equal(received.curGold, String(Number(before.user_info.gold) + 100 + chest.Gold_Max));
  assert.equal(received.curJewel, String(Number(before.user_info.jewel) + chest.Jewel_Max));
  const gift = received.receiveList.find((row) => row.item_type === '5');
  const box = received.receiveList.find((row) => row.item_type === '3');
  assert.equal(gift.item_cnt, '100', 'Client cannot choose reward amount');
  assert.equal(gift.item_curCnt, received.curGold);
  assert.equal(box.item_id, '304001');
  assert.equal(box.item_chest.gold, String(chest.Gold_Max));
  assert.equal(box.item_chest.curGold, received.curGold);
  assert.equal(box.item_chest.jewel, String(chest.Jewel_Max));
  assert.equal(box.item_chest.curJewel, received.curJewel);
  assert.deepEqual(box.item_chest.card.map((row) => ({ id: row.id, count: row.count })),
    [{ id: '201001', count: String(chest.CommonCard_Max) }]);
  assert.deepEqual(f.read().heroes.map((hero) => hero.char_id), before.heroes.map((hero) => hero.char_id),
    'Welcome chest cannot unlock any hero or roll Rare cards');
  assert.deepEqual(f.read().chest_info, before.chest_info, 'Full tutorial chest slot does not block mailbox rewards');
  assert.equal(f.read().progress.totals[1000], 1);
  const after = f.read();
  assert.deepEqual(success(await f.post('post_receive', fields)), received);
  error(await f.post('post_receive', mailFields(mail)), '4003');
  error(await f.post('post_receive', { ...fields, post_seq: '99999' }), '4003');
  assert.deepEqual(f.read(), after);
  assert.deepEqual((await inbox(f)).post, []);
  assert.equal(success(await f.post('check_lobby')).user_info.post_cnt, '0');
  await f.restart();
  assert.deepEqual(success(await f.post('post_receive', fields)), received);
  assert.deepEqual(f.read(), after);
  assert.equal((await inbox(f)).total_cnt, '0');
  assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM mailbox').get().n, 1, 'Claimed delivery key remains a tombstone');
});

test('welcome chest uses original jewel probability instead of a fixed five-jewel bonus and preserves old receipts', async (t) => {
  const f = await progressionFixture(t);
  f.edit((state) => { state.user_info.jewel = '67'; });
  const mail = (await inbox(f)).post[0];
  const fields = mailFields(mail);
  t.mock.method(crypto, 'randomInt', (min, max) => max === undefined ? (min === 10000 ? 200 : 0) : min);
  const response = success(await f.post('post_receive', fields));
  assert.equal(response.curJewel, '67');
  assert.equal(response.receiveList.find((item) => item.item_type === '3').item_chest.jewel, '0');
  assert.equal(f.read().user_info.jewel, '67');
  const historical = structuredClone(response);
  historical.curJewel = '67';
  const chest = historical.receiveList.find((item) => item.item_type === '3').item_chest;
  chest.jewel = '0';
  chest.curJewel = '67';
  f.db.prepare('UPDATE mutations SET response_json = ? WHERE request_id = ? AND gsn = ?')
    .run(JSON.stringify(historical), fields.request_id, Number(f.login.data.gsn));
  f.edit((state) => { state.user_info.jewel = '67'; });
  await f.restart();
  const before = f.read();
  assert.deepEqual(success(await f.post('post_receive', fields)), historical);
  error(await f.post('post_receive', mailFields(mail)), '4003');
  assert.deepEqual(f.read(), before, 'Already claimed welcome mail is not reopened or topped up');
});

test('welcome chest renormalizes weights to owned Common heroes and never rolls other rarities even when owned', async (t) => {
  let roll = 0;
  t.mock.method(crypto, 'randomInt', (min, max) => {
    if (max !== undefined) return max - 1;
    return min === 10000 ? 0 : roll;
  });
  for (const [value, expected] of [[0, '201002'], [2999, '201002'], [3000, '201006'], [3799, '201006']]) {
    roll = 0;
    const f = await progressionFixture(t);
    f.edit((state) => {
      const starter = state.heroes[0];
      state.heroes = [state.heroes[1], ...['201006', '201004'].map((id) => ({ ...starter, char_id: id }))];
    });
    const before = f.read();
    roll = value;
    const mail = (await inbox(f)).post[0];
    const result = success(await f.post('post_receive', mailFields(mail)));
    const cards = result.receiveList.find((item) => item.item_type === '3').item_chest.card;
    assert.equal(cards.length, 1);
    assert.equal(cards[0].id, expected);
    assert.equal(cards[0].count, '5');
    assert.deepEqual(f.read().heroes.map((hero) => hero.char_id), before.heroes.map((hero) => hero.char_id));
    assert.equal(f.read().heroes.find((hero) => hero.char_id === '201004').stone, '0',
      'Even an already-owned Rare hero cannot receive welcome chest cards');
  }
});

test('mailbox notice reading/deletion is persistent and gifts cannot be deleted or received from a notice', async (t) => {
  const f = await progressionFixture(t);
  const notice = seedMail(f);
  const readFields = mailFields(notice);
  const read = success(await f.post('post_read', readFields));
  assert.equal(read.state, '1');
  assert.equal(read.post_cnt, '2');
  error(await f.post('post_receive', mailFields(notice)), '4003');
  const remove = mailFields(notice);
  const response = success(await f.post('post_postdelete', remove));
  assert.deepEqual(response, { post_cnt: '1' });
  assert.deepEqual(success(await f.post('post_postdelete', remove)), response);
  error(await f.post('post_postdelete', mailFields(notice)), '4003');
  error(await f.post('post_read', mailFields(notice)), '4003');
  error(await f.post('post_read', { ...remove }), '4003', 'Request ID is also scoped by API');
  assert.deepEqual(success(await f.post('post_read', readFields)), read, 'Historical read replay does not resurrect deleted mail');
  await f.restart();
  assert.deepEqual(success(await f.post('post_postdelete', remove)), response);
  assert.equal((await inbox(f)).total_cnt, '1');
});

test('mailbox expiry uses exact seven-day boundary, blocks every action and never resends welcome', async (t) => {
  const f = await progressionFixture(t);
  const mail = (await inbox(f)).post[0];
  const stored = f.db.prepare('SELECT * FROM mailbox').get();
  t.mock.timers.enable({ apis: ['Date'], now: stored.expires_at - 1 });
  f.db.prepare('UPDATE sessions SET expires_at = ?').run(stored.expires_at + 30 * 86400000);
  assert.equal((await inbox(f)).total_cnt, '1');
  assert.equal(success(await f.post('check_lobby')).user_info.post_cnt, '1');
  t.mock.timers.setTime(stored.expires_at);
  assert.deepEqual(await inbox(f), { total_cnt: '0', post_cnt: '0', post: [] });
  const before = f.read();
  for (const pg of ['post_read', 'post_receive', 'post_postdelete']) {
    error(await f.post(pg, mailFields(mail)), '4003');
  }
  assert.deepEqual(f.read(), before);
  assert.equal(success(await f.post('check_lobby')).user_info.post_cnt, '0');
  await f.restart();
  assert.equal((await inbox(f)).total_cnt, '0');
  assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM mailbox').get().n, 1);
  assert.equal(f.read().progress.totals[1000] || 0, 0);
});

test('mailbox paginates newest first, counts all live mail and rejects malformed or unauthorized operations', async (t) => {
  const f = await progressionFixture(t);
  const ids = Array.from({ length: 105 }, () => seedMail(f).post_seq).reverse();
  seedMail(f, [], { expires: Date.now() - 1 });
  const page = await inbox(f);
  assert.equal(page.total_cnt, '106');
  assert.equal(page.post_cnt, '106');
  assert.equal(page.post.length, 100);
  assert.deepEqual(page.post.map((row) => row.post_seq), ids.slice(0, 100));
  const second = await inbox(f, { cur_page: '2' });
  assert.equal(second.post.length, 6);
  assert.deepEqual(second.post.slice(0, 5).map((row) => row.post_seq), ids.slice(100));
  assert.deepEqual((await inbox(f, { cur_page: '3' })).post, []);
  for (const fields of [{ cur_page: '0' }, { list_item_cnt: '101' }, { list_item_cnt: '-1' }, { cur_page: '1.5' }]) {
    error(await f.post('post_getpostlist', { cur_page: '1', list_item_cnt: '100', ...fields }), '4000');
  }
  error(await f.post('post_getpostlist', { cur_page: '1', list_item_cnt: '100', sessionid: 'invalid' }), '4001');
  const other = success(await (await f.raw(guest())).json());
  const identity = { gsn: other.gsn, sessionid: other.sessionid };
  for (const pg of ['post_getpostlist', 'post_read', 'post_receive', 'post_postdelete']) {
    error(await f.post(pg, { ...identity, ...mailFields({ post_seq: ids[0] }), cur_page: '1', list_item_cnt: '100' }), '4003');
  }
  success(await f.post('user_nickupdate', { ...identity, nickname: 'MailOther' }));
  for (const pg of ['post_read', 'post_receive', 'post_postdelete']) {
    error(await f.post(pg, { ...identity, ...mailFields({ post_seq: ids[0] }) }), '4003');
    error(await f.post(pg, { post_seq: '0', request_id: crypto.randomUUID() }), '4000');
    error(await f.post(pg, { post_seq: ids[0] }), '4000');
  }
  const otherInbox = success(await f.post('post_getpostlist', { ...identity, cur_page: '1', list_item_cnt: '100' }));
  assert.equal(otherInbox.total_cnt, '1');
  assert.notEqual(otherInbox.post[0].post_seq, ids[0]);
});

test('mailbox grants gold/cards/chest with final authoritative counts regardless of attachment order', async (t) => {
  const f = await progressionFixture(t);
  t.mock.method(crypto, 'randomInt', (min, max) => max === undefined ? 0 : min);
  const items = [
    { item_type: '3', item_id: '304001', item_cnt: '1' },
    { item_type: '2', item_id: '201004', item_cnt: '7' },
    { item_type: '5', item_id: '0', item_cnt: '123' },
  ];
  const mail = seedMail(f, items);
  const response = success(await f.post('post_receive', mailFields(mail)));
  const hero = f.read().heroes.find((row) => row.char_id === '201004');
  assert.equal(hero.char_lv, '1');
  assert.equal(hero.health_lv, '0');
  assert.equal(hero.stone, '8', 'Seven direct rare cards plus one card from the chest');
  assert.equal(response.receiveList[1].item_curCnt, '8');
  assert.equal(response.receiveList[0].item_chest.card.find((row) => row.id === '201004').curCount, '8');
  assert.equal(response.curGold, '248', '100 starter + 123 direct + 25 chest');
  assert.equal(response.receiveList[2].item_curCnt, response.curGold);
  assert.equal(response.receiveList[0].item_chest.curGold, response.curGold);
  assert.equal(response.post_cnt, '1', 'Unclaimed welcome remains');
  assert.equal(f.read().progress.totals[1000], 1);
});

test('mailbox receipt or claim database errors roll back mail, currency/cards, quest counters and receipts', async (t) => {
  const f = await progressionFixture(t);
  const mail = (await inbox(f)).post[0];
  const fields = mailFields(mail);
  const before = f.read();
  for (const [name, sql] of [
    ['reject_mail_claim', `BEFORE UPDATE OF claimed_at ON mailbox`],
    ['reject_mail_receipt', `BEFORE UPDATE OF response_json ON mutations`],
  ]) {
    f.db.exec(`CREATE TRIGGER ${name} ${sql} BEGIN SELECT RAISE(ABORT, 'Test-only mailbox failure'); END`);
    const response = await f.raw({ pg: 'post_receive', ...fields });
    assert.equal(response.status, 500);
    error(await response.json(), '5000');
    assert.deepEqual(f.read(), before);
    const row = f.db.prepare('SELECT * FROM mailbox').get();
    assert.equal(row.claimed_at, null);
    assert.equal(row.read_at, null);
    assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM mutations WHERE request_id = ?').get(fields.request_id).n, 0);
    f.db.exec(`DROP TRIGGER ${name}`);
  }
  success(await f.post('post_receive', fields));
  assert.equal(f.read().progress.totals[1000], 1);
});

test('mailbox upgrade gives an existing tutorial-complete account one welcome without resetting state or resending after expiry', async (t) => {
  const f = await progressionFixture(t);
  f.db.exec('DROP TABLE mailbox');
  const before = f.read();
  await f.restart();
  assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM mailbox').get().n, 0);
  assert.equal((await inbox(f)).total_cnt, '1');
  assert.deepEqual(f.read(), before, 'Lazy delivery does not touch balances or progress');
  const expiry = f.db.prepare('SELECT expires_at FROM mailbox').get().expires_at;
  await f.restart();
  assert.equal((await inbox(f)).total_cnt, '1');
  assert.equal(f.db.prepare('SELECT expires_at FROM mailbox').get().expires_at, expiry);
});

test('concurrent mailbox claims return one saved reward and an expired receipt can only replay, never grant again', async (t) => {
  const f = await progressionFixture(t);
  const mail = (await inbox(f)).post[0];
  const fields = mailFields(mail);
  const results = await Promise.all([1, 2, 3].map(() => f.post('post_receive', fields)));
  const received = success(results[0]);
  results.forEach((result) => assert.deepEqual(success(result), received));
  assert.equal(f.read().progress.totals[1000], 1);
  const after = f.read();
  const expiry = f.db.prepare('SELECT expires_at FROM mailbox').get().expires_at;
  t.mock.timers.enable({ apis: ['Date'], now: expiry });
  f.db.prepare('UPDATE sessions SET expires_at = ?').run(expiry + 86400000);
  assert.deepEqual(success(await f.post('post_receive', fields)), received);
  error(await f.post('post_receive', mailFields(mail)), '4003');
  assert.deepEqual(f.read(), after);
});

test('mailbox read and notice deletion roll back if their final receipt cannot commit', async (t) => {
  const f = await progressionFixture(t);
  const notice = seedMail(f);
  const before = f.read();
  f.db.exec(`CREATE TRIGGER reject_mail_read_delete BEFORE UPDATE OF response_json ON mutations
    BEGIN SELECT RAISE(ABORT, 'Test-only mail action failure'); END`);
  const fields = mailFields(notice);
  for (const pg of ['post_read', 'post_postdelete']) {
    const response = await f.raw({ pg, ...fields });
    assert.equal(response.status, 500);
    error(await response.json(), '5000');
    const stored = f.db.prepare('SELECT read_at, deleted_at FROM mailbox WHERE post_seq = ?').get(Number(notice.post_seq));
    assert.equal(stored.read_at, null);
    assert.equal(stored.deleted_at, null);
    assert.deepEqual(f.read(), before);
    assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM mutations WHERE request_id = ?').get(fields.request_id).n, 0);
  }
  f.db.exec('DROP TRIGGER reject_mail_read_delete');
  success(await f.post('post_read', fields));
  success(await f.post('post_postdelete', mailFields(notice)));
});

test('unsupported or malformed stored mailbox attachments fail explicitly without granting any gifts', async (t) => {
  const f = await progressionFixture(t);
  for (const items of [
    [null],
    [{ item_type: '5', item_id: '0', item_cnt: 100 }],
    [{ item_type: '6', item_id: '0', item_cnt: '5' }],
    [{ item_type: '2', item_id: '999999', item_cnt: '5' }],
    [{ item_type: '5', item_id: '0', item_cnt: '-1' }],
    [{ item_type: '3', item_id: '304001', item_cnt: '2' }],
    [{ item_type: '3', item_id: '304001', item_cnt: '1' },
      { item_type: '3', item_id: '304002', item_cnt: '1' }],
  ]) {
    const mail = seedMail(f, items);
    const before = f.read();
    const response = await f.raw({ pg: 'post_receive', ...mailFields(mail) });
    assert.equal(response.status, 500);
    error(await response.json(), '5000');
    assert.deepEqual(f.read(), before);
    assert.equal(f.db.prepare('SELECT claimed_at FROM mailbox WHERE post_seq = ?').get(Number(mail.post_seq)).claimed_at, null);
  }
});

test('welcome delivery failure rolls back tutorial gifts and completion so a safe retry sends exactly once', async (t) => {
  const f = await progressionFixture(t);
  const pending = success(await (await f.raw(guest())).json());
  const identity = { gsn: pending.gsn, sessionid: pending.sessionid, nickname: 'MailRetry' };
  const before = f.db.prepare('SELECT * FROM accounts WHERE gsn = ?').get(Number(pending.gsn));
  f.db.exec(`CREATE TRIGGER reject_welcome BEFORE INSERT ON mailbox
    BEGIN SELECT RAISE(ABORT, 'Test-only welcome failure'); END`);
  const response = await f.raw({ pg: 'user_nickupdate', ...identity });
  assert.equal(response.status, 500);
  error(await response.json(), '5000');
  assert.deepEqual(f.db.prepare('SELECT * FROM accounts WHERE gsn = ?').get(Number(pending.gsn)), before);
  assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM mailbox WHERE gsn = ?').get(Number(pending.gsn)).n, 0);
  f.db.exec('DROP TRIGGER reject_welcome');
  success(await f.post('user_nickupdate', identity));
  success(await f.post('user_nickupdate', identity));
  assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM mailbox WHERE gsn = ?').get(Number(pending.gsn)).n, 1);
  assert.equal(success(await f.post('check_lobby', identity)).user_info.gold, '100');
});

test('ranking returns exact client DTOs, deterministic ties, top 100 and a personal rank outside the list', async (t) => {
  const f = await progressionFixture(t);
  const fresh = success(await f.post('ranking_list'));
  assert.deepEqual(fresh, {
    my_icon: '201001', my_nickname: 'BattleHero', my_rank: '1', my_score: '0',
    rank: [{ rank: '1', gsn: f.login.data.gsn, icon: '201001', nickname: 'BattleHero', score: '0' }],
  });
  const pending = success(await (await f.raw(guest())).json());
  const pendingIdentity = { gsn: pending.gsn, sessionid: pending.sessionid };
  const pendingRank = success(await f.post('ranking_list', pendingIdentity));
  assert.equal(pendingRank.my_rank, '0');
  assert.equal(pendingRank.rank.length, 1, 'Unfinished tutorials are not ranked');
  const state = f.read();
  const insert = f.db.prepare('INSERT INTO accounts (member_id, tutorial_completed, state_json) VALUES (?, 1, ?)');
  for (let i = 0; i < 102; i++) {
    const score = i < 2 ? 1000 : 200 - i;
    const other = structuredClone(state);
    other.user_info.nickname = `Rank${i}`;
    other.user_info.rep_hero = '201002';
    other.user_info.trophy_sum = String(score);
    other.heroes[0].trophy = String(score);
    insert.run(`rank-fixture-${i}`, JSON.stringify(other));
  }
  const ranked = success(await f.post('ranking_list'));
  assert.equal(ranked.rank.length, 100);
  assert.equal(ranked.my_rank, '103');
  assert.equal(ranked.my_score, '0');
  assert.deepEqual(ranked.rank.slice(0, 2).map((row) => row.nickname), ['Rank0', 'Rank1']);
  assert.deepEqual(ranked.rank.slice(0, 2).map((row) => row.rank), ['1', '2']);
  assert.equal(ranked.rank[99].rank, '100');
  assert.ok(!ranked.rank.some((row) => row.gsn === f.login.data.gsn));
  for (const row of ranked.rank) {
    assert.deepEqual(Object.keys(row).sort(), ['gsn', 'icon', 'nickname', 'rank', 'score']);
    for (const key of ['gsn', 'icon', 'rank', 'score']) {
      assert.match(row[key], /^\d+$/);
    }
  }
  await f.restart();
  assert.deepEqual(success(await f.post('ranking_list')), ranked);
  error(await f.post('ranking_list', { sessionid: 'bad-session' }), '4001');
  error(await f.post('ranking_weekly', { ...pendingIdentity, sessionid: f.login.data.sessionid }), '4001');
});

test('weekly ranking counts only positive actual trophy deltas once and persists without backfilling totals', async (t) => {
  const f = await progressionFixture(t);
  f.edit((state) => {
    state.heroes[0].trophy = '100';
    state.user_info.trophy_sum = '100';
    state.user_info.trophy_max = '100';
  });
  assert.equal(success(await f.post('ranking_list')).my_score, '100');
  assert.equal(success(await f.post('ranking_weekly')).my_score, '0', 'Do not backfill previous battles');
  const win = battleFields(1);
  success(await f.post('game_entryfee', win));
  success(await f.post('game_singleresult', win));
  assert.equal(success(await f.post('ranking_weekly')).my_score, '5');
  assert.equal(success(await f.post('ranking_list')).my_score, '105');
  success(await f.post('game_singleresult', win));
  assert.equal(success(await f.post('ranking_weekly')).my_score, '5');
  const lose = battleFields(1, { win: '2' });
  success(await f.post('game_entryfee', lose));
  success(await f.post('game_singleresult', lose));
  assert.equal(success(await f.post('ranking_weekly')).my_score, '5');
  assert.equal(success(await f.post('ranking_list')).my_score, '102');
  const draw = battleFields(1, { win: '3' });
  success(await f.post('game_entryfee', draw));
  success(await f.post('game_singleresult', draw));
  const gain = table('IngameReward').find((row) => row.IngameModeID === 1 && row.IngameResult === 3).GetTrophy;
  const expected = String(5 + Math.max(0, gain));
  assert.equal(success(await f.post('ranking_weekly')).my_score, expected);
  const other = success(await (await f.raw(guest())).json());
  const identity = { gsn: other.gsn, sessionid: other.sessionid };
  success(await f.post('user_nickupdate', { ...identity, nickname: 'OtherRank' }));
  const otherWin = battleFields(2);
  success(await f.post('game_entryfee', { ...otherWin, ...identity }));
  success(await f.post('game_singleresult', { ...otherWin, ...identity }));
  const weekly = success(await f.post('ranking_weekly'));
  assert.equal(weekly.rank.length, 2);
  assert.equal(weekly.rank[0].gsn, f.login.data.gsn, 'Stable GSN tie break');
  assert.equal(success(await f.post('ranking_weekly', identity)).my_score, '5');
  await f.restart();
  assert.deepEqual(success(await f.post('ranking_weekly')), weekly);
  f.edit((state) => { state.user_info.jewel = '5'; });
  const royale = battleFields(3);
  success(await f.post('game_entryfee', royale));
  const royaleResult = success(await f.post('game_singleresult', royale));
  assert.equal(success(await f.post('ranking_weekly')).my_score,
    String(Number(expected) + Math.max(0, Number(royaleResult.trophy))),
    'Battle Royale uses its actual trophy gain too');
});

test('weekly boundary is Monday 00:00 UTC+7, delayed results belong to completion week and replays do not migrate', async (t) => {
  const f = await progressionFixture(t);
  const boundary = Date.parse('2030-01-06T17:00:00Z');
  t.mock.timers.enable({ apis: ['Date'], now: boundary - 1 });
  f.db.prepare('UPDATE sessions SET expires_at = ?').run(boundary + 30 * 86400000);
  const first = battleFields(1);
  success(await f.post('game_entryfee', first));
  success(await f.post('game_singleresult', first));
  const before = success(await f.post('ranking_weekly'));
  assert.equal(before.next_ranking, '20300106170000');
  assert.equal(before.my_score, '5');
  const delayed = battleFields(1);
  success(await f.post('game_entryfee', delayed));
  t.mock.timers.setTime(boundary);
  const after = success(await f.post('ranking_weekly'));
  assert.equal(after.next_ranking, '20300113170000');
  assert.equal(after.my_score, '0');
  assert.equal(after.rank[0].score, '0');
  assert.equal(success(await f.post('ranking_list')).my_score, '5', 'Weekly reset never resets hero trophies');
  success(await f.post('game_singleresult', first));
  assert.equal(success(await f.post('ranking_weekly')).my_score, '0');
  success(await f.post('game_singleresult', delayed));
  assert.equal(success(await f.post('ranking_weekly')).my_score, '5');
  const rows = f.db.prepare('SELECT score FROM weekly_scores ORDER BY week_start').all();
  assert.deepEqual(rows.map((row) => row.score), [5, 5]);
  t.mock.timers.setTime(Date.parse('2030-01-13T17:00:00Z'));
  assert.equal(success(await f.post('ranking_weekly')).next_ranking, '20300120170000');
  assert.equal(success(await f.post('ranking_weekly')).my_score, '0');
});

test('weekly score rolls back atomically when battle result storage fails', async (t) => {
  const f = await progressionFixture(t);
  const fields = battleFields(1);
  success(await f.post('game_entryfee', fields));
  const before = f.read();
  f.db.exec(`CREATE TRIGGER reject_ranking_result BEFORE UPDATE OF result_json ON battles
    BEGIN SELECT RAISE(ABORT, 'Test-only ranking rollback'); END`);
  const response = await f.raw({ pg: 'game_singleresult', ...fields });
  assert.equal(response.status, 500);
  error(await response.json(), '5000');
  assert.deepEqual(f.read(), before);
  assert.equal(f.db.prepare('SELECT COUNT(*) AS total FROM weekly_scores').get().total, 0);
  f.db.exec('DROP TRIGGER reject_ranking_result');
  success(await f.post('game_singleresult', fields));
  assert.equal(success(await f.post('ranking_weekly')).my_score, '5');
});

test('shop initializes five released unique offers with exact string DTOs and survives restart', async (t) => {
  const f = await progressionFixture(t);
  const info = success(await f.post('shop_getshopinfo'));
  assert.equal(info.booster_gold_max, '0');
  assert.equal(info.booster_gold, '0');
  assert.equal(info.curGold, '100');
  assert.equal(info.curJewel, '5');
  const shop = info.shop_info;
  assert.equal(shop.shop_day, new Date().toISOString().slice(0, 10));
  assert.match(shop.shop_instance, /^[a-f0-9-]{36}$/);
  assert.match(shop.next_refresh, /^\d{8}000000$/);
  assert.equal(shop.next_free, '20000101000000');
  assert.equal(shop.items.length, 5);
  assert.equal(new Set(shop.items.map((row) => row.product_id)).size, 5);
  const products = table('Shop');
  const heroes = table('Character');
  const tiers = shop.items.map((row) => {
    assert.equal(row.bought, '0');
    const product = products.find((product) => String(product.ProductID) === row.product_id);
    assert.equal(product.IsActive, 1);
    assert.equal(product.Category, 2);
    const hero = heroes.find((hero) => hero.CharacterID === product.ItemID);
    assert.equal(hero.Type, 0);
    assert.equal(hero.ViewType, 1);
    return hero.Tier;
  });
  assert.ok(tiers.filter((tier) => tier === 1).length >= 2);
  assert.deepEqual(success(await f.post('shop_getshopinfo')), info, 'Reopening must not reroll');
  await f.restart();
  assert.deepEqual(success(await f.post('shop_getshopinfo')), info);
  error(await f.post('shop_getshopinfo', { sessionid: 'bad-session' }), '4001');
  const pending = success(await (await f.raw(guest())).json());
  for (const pg of ['shop_getshopinfo', 'shop_buyitem', 'shop_freechest']) {
    error(await f.post(pg, { gsn: pending.gsn, sessionid: pending.sessionid }), '4003');
  }
});

test('gold purchases follow all table prices including 500001, never trust submitted prices, and replay once', async (t) => {
  const f = await progressionFixture(t);
  const shop = success(await f.post('shop_getshopinfo')).shop_info;
  for (const product of table('Shop').filter((row) => row.IsActive === 1 && row.Category === 5 && row.StoreType === 0)) {
    f.edit((state) => { state.user_info.jewel = String(product.Price); });
    const before = f.read();
    const fields = {
      product_id: String(product.ProductID), shop_instance: shop.shop_instance,
      request_id: crypto.randomUUID(), price: '0', item_count: '999999', MoneyType: '3',
    };
    const result = success(await f.post('shop_buyitem', fields));
    assert.equal(result.remain_value, '0');
    assert.equal(result.curJewel, '0');
    assert.equal(result.curGold, String(Number(before.user_info.gold) + product.ItemCount));
    assert.equal(result.item_count, String(product.ItemCount));
    assert.deepEqual(f.read().heroes, before.heroes);
    const after = f.read();
    assert.deepEqual(success(await f.post('shop_buyitem', fields)), result);
    assert.deepEqual(f.read(), after);
    await f.restart();
    assert.deepEqual(success(await f.post('shop_buyitem', fields)), result);
    error(await f.post('shop_buyitem', { ...fields, product_id: '600001' }), '4003');
    error(await f.post('shop_buyitem', { ...fields, request_id: crypto.randomUUID() }), '4003');
  }
  for (const id of ['110001', '400001', '999999']) {
    error(await f.post('shop_buyitem', {
      product_id: id, shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
    }), '4003');
  }
  error(await f.post('shop_buyitem', { product_id: '500001', request_id: crypto.randomUUID() }), '4000');
  error(await f.post('shop_buyitem', {
    product_id: 'invalid', shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
  }), '4000');
});

test('daily cards can only be bought once from the current server offers and create new heroes at level one', async (t) => {
  const f = await progressionFixture(t);
  const shop = success(await f.post('shop_getshopinfo')).shop_info;
  const product = table('Shop').find((row) => shop.items.some((item) => item.product_id === String(row.ProductID))
    && !f.read().heroes.some((hero) => hero.char_id === String(row.ItemID)));
  assert.ok(product);
  const fields = {
    product_id: String(product.ProductID), shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
  };
  const before = f.read();
  error(await f.post('shop_buyitem', fields), '4003');
  assert.deepEqual(f.read(), before, 'Failed purchase must not mark sold out');
  f.edit((state) => { state.user_info.gold = String(product.Price); });
  const result = success(await f.post('shop_buyitem', fields));
  assert.equal(result.curGold, '0');
  assert.equal(result.remain_value, '0');
  assert.equal(result.curJewel, '5');
  assert.equal(result.curCount, String(product.ItemCount));
  assert.equal(result.item_id, String(product.ItemID));
  const hero = f.read().heroes.find((row) => row.char_id === result.item_id);
  assert.equal(hero.char_lv, '1');
  assert.equal(hero.stone, result.curCount);
  assert.deepEqual([hero.health_lv, hero.primary_lv, hero.super_lv], ['0', '0', '0']);
  assert.equal(result.shop_info.items.find((row) => row.product_id === fields.product_id).bought, '1');
  assert.deepEqual(success(await f.post('shop_buyitem', fields)), result);
  error(await f.post('shop_buyitem', { ...fields, request_id: crypto.randomUUID() }), '4003');
  const unavailable = table('Shop').find((row) => row.Category === 2 && row.IsActive === 1
    && !shop.items.some((item) => item.product_id === String(row.ProductID)));
  error(await f.post('shop_buyitem', {
    ...fields, product_id: String(unavailable.ProductID), request_id: crypto.randomUUID(),
  }), '4003');
});

test('shop chests grant immediate table rewards without consuming slots and receipts prevent rerolls', async (t) => {
  const f = await progressionFixture(t);
  const shop = success(await f.post('shop_getshopinfo')).shop_info;
  t.mock.method(crypto, 'randomInt', (min, max) => max === undefined ? 0 : max - 1);
  for (const product of table('Shop').filter((row) => row.IsActive === 1 && row.Category === 3 && row.StoreType === 0)) {
    f.edit((state) => { state.user_info.jewel = String(product.Price); });
    const before = f.read();
    const chest = table('Chest').find((row) => row.ChestID === product.ItemID);
    const fields = {
      product_id: String(product.ProductID), shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
    };
    const result = success(await f.post('shop_buyitem', fields));
    assert.equal(result.gold, String(chest.Gold_Max));
    assert.equal(result.curGold, String(Number(before.user_info.gold) + chest.Gold_Max));
    assert.equal(result.curJewel, '0');
    assert.equal(result.remain_value, '0');
    const prefixes = ['CommonCard', 'RareCard', 'EpicCard', 'LegendCard'];
    assert.deepEqual(result.card.map((row) => row.count),
      prefixes.filter((prefix) => chest[`${prefix}_Rate`] > 0 && chest[`${prefix}_Max`] > 0)
        .map((prefix) => String(chest[`${prefix}_Max`])));
    for (const card of result.card) {
      assert.equal(typeof card.cSeq, 'string');
      assert.equal(f.read().heroes.find((row) => row.char_id === card.id).stone, card.curCount);
    }
    assert.deepEqual(f.read().chest_info, before.chest_info);
    const after = f.read();
    assert.deepEqual(success(await f.post('shop_buyitem', fields)), result);
    assert.deepEqual(f.read(), after);
    error(await f.post('shop_buyitem', { ...fields, request_id: crypto.randomUUID() }), '4003');
  }
});

test('daily gift is once per UTC day, paid refresh changes offers not free eligibility and stale requests fail', async (t) => {
  const f = await progressionFixture(t);
  const now = Date.now();
  t.mock.timers.enable({ apis: ['Date'], now });
  const shop = success(await f.post('shop_getshopinfo')).shop_info;
  f.edit((state) => { state.user_info.jewel = '100'; });
  const free = { shop_day: shop.shop_day, request_id: crypto.randomUUID() };
  const gift = success(await f.post('shop_freechest', free));
  assert.equal(gift.curJewel, '100', 'Free chest must preserve all jewels');
  assert.equal(gift.shop_info.next_free, shop.next_refresh);
  assert.ok(Number(gift.gold) >= 15 && Number(gift.gold) <= 30);
  assert.deepEqual(success(await f.post('shop_freechest', free)), gift);
  error(await f.post('shop_freechest', { ...free, request_id: crypto.randomUUID() }), '4003');
  const refresh = {
    product_id: '600001', shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
  };
  const reset = success(await f.post('shop_buyitem', refresh));
  assert.equal(reset.curJewel, '80');
  assert.notEqual(reset.shop_info.shop_instance, shop.shop_instance);
  assert.equal(reset.shop_info.shop_day, shop.shop_day);
  assert.equal(reset.shop_info.next_refresh, shop.next_refresh);
  assert.equal(reset.shop_info.next_free, shop.next_refresh);
  assert.ok(reset.shop_info.items.every((row) => row.bought === '0'));
  assert.deepEqual(success(await f.post('shop_buyitem', refresh)), reset);
  error(await f.post('shop_buyitem', { ...refresh, request_id: crypto.randomUUID() }), '4003');
  error(await f.post('shop_freechest', { ...free, request_id: crypto.randomUUID() }), '4003');
  await f.restart();
  assert.deepEqual(success(await f.post('shop_getshopinfo')).shop_info, reset.shop_info);
  const nextMidnight = Date.parse(`${shop.shop_day}T00:00:00Z`) + 86400000;
  t.mock.timers.setTime(nextMidnight - 1);
  assert.equal(success(await f.post('shop_getshopinfo')).shop_info.shop_day, shop.shop_day);
  t.mock.timers.setTime(nextMidnight);
  const newDay = success(await f.post('shop_getshopinfo')).shop_info;
  assert.notEqual(newDay.shop_day, shop.shop_day);
  assert.notEqual(newDay.shop_instance, reset.shop_info.shop_instance);
  assert.equal(newDay.next_free, '20000101000000');
  assert.deepEqual(success(await f.post('shop_freechest', free)), gift, 'Old receipt must not consume the new day gift');
  assert.equal(success(await f.post('shop_getshopinfo')).shop_info.next_free, '20000101000000');
  error(await f.post('shop_freechest', { ...free, request_id: crypto.randomUUID() }), '4003');
  error(await f.post('shop_buyitem', {
    product_id: '500001', shop_instance: reset.shop_info.shop_instance, request_id: crypto.randomUUID(),
  }), '4003');
  success(await f.post('shop_freechest', { shop_day: newDay.shop_day, request_id: crypto.randomUUID() }));
  error(await f.post('shop_freechest', { shop_day: newDay.shop_day, request_id: crypto.randomUUID() }), '4003');
});

test('shop offers, purchases and free gifts are account-scoped with atomic receipt rollback', async (t) => {
  const f = await progressionFixture(t);
  const shop = success(await f.post('shop_getshopinfo')).shop_info;
  f.edit((state) => { state.user_info.gold = '10000'; state.user_info.jewel = '1000'; });
  const other = success(await (await f.raw(guest())).json());
  const identity = { gsn: other.gsn, sessionid: other.sessionid };
  success(await f.post('user_nickupdate', { ...identity, nickname: 'OtherShop' }));
  success(await f.post('shop_getshopinfo', identity));
  const fields = {
    product_id: '500001', shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
  };
  error(await f.post('shop_buyitem', { ...fields, ...identity }), '4003');
  const before = f.read();
  f.db.exec(`CREATE TRIGGER reject_shop_receipt BEFORE UPDATE OF response_json ON mutations
    BEGIN SELECT RAISE(ABORT, 'Test-only shop transaction failure'); END`);
  const requests = [
    { pg: 'shop_buyitem', ...fields },
    { pg: 'shop_buyitem', ...fields, product_id: shop.items[0].product_id, request_id: crypto.randomUUID() },
    { pg: 'shop_buyitem', ...fields, product_id: '300001', request_id: crypto.randomUUID() },
    { pg: 'shop_buyitem', ...fields, product_id: '600001', request_id: crypto.randomUUID() },
    { pg: 'shop_freechest', shop_day: shop.shop_day, request_id: crypto.randomUUID() },
  ];
  for (const request of requests) {
    const response = await f.raw(request);
    assert.equal(response.status, 500);
    error(await response.json(), '5000');
    assert.deepEqual(f.read(), before);
    assert.equal(f.db.prepare('SELECT COUNT(*) AS total FROM mutations').get().total, 0);
  }
  f.db.exec('DROP TRIGGER reject_shop_receipt');
  success(await f.post('shop_buyitem', fields));
  assert.deepEqual(success(await f.post('shop_getshopinfo', identity)).curGold, '100');
});

test('daily Legend offers unlock each newly released hero and allow real skill upgrades', async t => {
  const f = await progressionFixture(t);
  const legends = table('Shop').filter(p => p.Category === 2 && p.IsActive === 1
    && table('Character').some(h => h.CharacterID === p.ItemID && h.Tier === 4));
  let index;
  t.mock.method(crypto, 'randomInt', max => max === legends.length ? index : 0);
  for (const id of [201005, 202002, 202003, 202004, 203002, 204001, 204002]) {
    index = legends.findIndex(p => p.ItemID === id);
    assert.ok(index >= 0);
    f.edit(state => { delete state.shop; state.user_info.gold = '5100'; });
    const shop = success(await f.post('shop_getshopinfo')).shop_info;
    const purchase = success(await f.post('shop_buyitem', {
      product_id: shop.items.at(-1).product_id, shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
    }));
    assert.equal(purchase.item_id, String(id));
    assert.equal(purchase.curCount, '2');
    assert.equal(purchase.curGold, '200');
    const upgrade = success(await f.post('character_upgradeskill', {
      char_id: String(id), skill_type: '1', expected_level: '0', request_id: crypto.randomUUID(),
    }));
    assert.equal(upgrade.skill_value, '1');
    assert.equal(upgrade.remain_stone, '0');
  }
});

test('daily shop rarity cutoffs match the existing 50/10/20 percent UI rules without duplicate heroes', async (t) => {
  const f = await progressionFixture(t);
  let rates;
  t.mock.method(crypto, 'randomInt', (max) => max === 100 ? rates.shift() : max - 1);
  const products = table('Shop');
  const heroes = table('Character');
  for (const [rolls, expected] of [
    [[0, 0, 0], [1, 1, 2, 3, 4]],
    [[49, 9, 19], [1, 1, 2, 3, 4]],
    [[50, 10, 20], [1, 1, 1, 2, 3]],
    [[99, 99, 99], [1, 1, 1, 2, 3]],
  ]) {
    rates = [...rolls];
    f.edit((state) => { delete state.shop; });
    const shop = success(await f.post('shop_getshopinfo')).shop_info;
    const selected = shop.items.map((row) => products.find((product) => String(product.ProductID) === row.product_id));
    assert.equal(new Set(selected.map((product) => product.ItemID)).size, 5);
    assert.deepEqual(selected.map((product) => heroes.find((hero) => hero.CharacterID === product.ItemID).Tier), expected);
    assert.equal(rates.length, 0);
  }
});

test('paid refresh makes sold daily products eligible again but cannot be replayed to reset their next purchase', async (t) => {
  const f = await progressionFixture(t);
  t.mock.method(crypto, 'randomInt', () => 0);
  const shop = success(await f.post('shop_getshopinfo')).shop_info;
  f.edit((state) => { state.user_info.gold = '10000'; state.user_info.jewel = '100'; });
  const productId = shop.items[0].product_id;
  const buy = {
    product_id: productId, shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
  };
  const first = success(await f.post('shop_buyitem', buy));
  const refresh = {
    product_id: '600001', shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
  };
  const reroll = success(await f.post('shop_buyitem', refresh));
  const newBuy = { ...buy, shop_instance: reroll.shop_info.shop_instance, request_id: crypto.randomUUID() };
  const second = success(await f.post('shop_buyitem', newBuy));
  assert.equal(Number(second.curCount), Number(first.curCount) * 2);
  assert.equal(second.curJewel, '80');
  const stateAfter = f.read();
  assert.deepEqual(success(await f.post('shop_buyitem', refresh)), reroll);
  assert.deepEqual(success(await f.post('shop_buyitem', buy)), first);
  assert.deepEqual(f.read(), stateAfter);
  error(await f.post('shop_buyitem', { ...newBuy, request_id: crypto.randomUUID() }), '4003');
  f.edit((state) => { state.user_info.jewel = '19'; });
  error(await f.post('shop_buyitem', {
    product_id: '600001', shop_instance: reroll.shop_info.shop_instance, request_id: crypto.randomUUID(),
  }), '4003');
  assert.equal(f.read().shop.instance, reroll.shop_info.shop_instance);
});

test('quest/achievement list DTOs match active tables, notifications and exact UTC deadline', async (t) => {
  const f = await progressionFixture(t);
  const daily = success(await f.post('quest_daily'));
  const achievements = success(await f.post('achievement_list'));
  const active = table('Quest').filter((row) => row.Active === 1);
  assert.deepEqual(daily.list.map((row) => row.id),
    active.filter((row) => row.Category === 1).map((row) => String(row.QuestID)));
  assert.equal(daily.list.length, 6);
  assert.equal(achievements.list.length, 16);
  assert.equal(daily.quest_day, new Date().toISOString().slice(0, 10));
  assert.match(daily.next_reset, /^\d{8}000000$/);
  assert.equal(daily.quest_cnt, '1');
  assert.equal(daily.achievement_cnt, '1');
  assert.deepEqual(daily.list[0], { id: '10100001', progressCnt: '1', status: '1' });
  assert.deepEqual(achievements.list[0], { id: '20100001', progressCnt: '1', status: '1', step: '1' });
  for (const row of [...daily.list, ...achievements.list]) {
    for (const value of Object.values(row)) {
      assert.match(value, /^\d+$/);
    }
  }
  assert.ok(!achievements.list.some((row) => ['20500001', '20800001'].includes(row.id)));
  const lobby = success(await f.post('check_lobby'));
  assert.equal(lobby.user_info.quest_cnt, daily.quest_cnt);
  assert.equal(lobby.user_info.achievement_cnt, daily.achievement_cnt);
  await f.restart();
  assert.deepEqual(success(await f.post('quest_daily')), daily);
  assert.deepEqual(success(await f.post('achievement_list')), achievements);
  error(await f.post('quest_daily', { sessionid: 'bad-session' }), '4001');
  const pending = success(await (await f.raw(guest())).json());
  for (const pg of ['quest_daily', 'achievement_list', 'quest_complete', 'achievement_complete']) {
    error(await f.post(pg, { gsn: pending.gsn, sessionid: pending.sessionid }), '4003');
  }
});

test('reward tables restore original objective, tutorial, chest, level-up and clan jewels', () => {
  const rewards = table('QuestReward');
  assert.equal(rewards.filter((row) => row.ItemType === 6).length, 103);
  for (const [id, amount] of [
    [10100001, 1], [10200001, 30], [10300001, 30], [10400001, 15],
    [11000001, 30], [11200001, 9],
    [20100001, 5], [20100002, 10], [20100007, 50], [20910005, 250],
  ]) {
    assert.equal(rewards.find((row) => row.QuestRewardID === id).ItemCount, amount, `Reward ${id}`);
  }
  assert.equal(table('Common')[0].TutoReward_Jewel, 5);
  assert.equal(table('Common')[0].TutoReward_Gold, 100);
  assert.equal(table('Chest').filter((row) => row.GetJewelRate > 0).length, 34);
  for (const [id, min, max, rate] of [
    [301001, 1, 2, 500], [302001, 1, 2, 1000], [304001, 1, 1, 200],
    [304002, 1, 2, 100], [304003, 1, 3, 50], [311001, 70, 70, 10000],
    [311002, 160, 160, 10000], [311003, 500, 500, 10000],
  ]) {
    const chest = table('Chest').find((row) => row.ChestID === id);
    assert.deepEqual([chest.Jewel_Min, chest.Jewel_Max, chest.GetJewelRate], [min, max, rate]);
  }
  for (const level of table('UserLevel')) {
    for (const n of [1, 2]) {
      assert.equal(level[`LevelUpReward${n}Type`], n === 1 ? 6 : 0);
      assert.equal(level[`LevelUpReward${n}Count`], n === 1 ? 2 : 0);
    }
  }
  assert.equal(table('ClanAttendReward').find((row) => row.RewardItemType === 6).RewardItemCount, 1);
  const br = table('BattleMode').find((row) => row.ModeID === 3);
  assert.equal(br.EntryFeeType, 6);
  assert.equal(br.EntryFee, 1);
  assert.deepEqual(table('IngameReward').filter((row) => row.IngameModeID === 3)
    .map((row) => row.GetEntryFee), [2, 1, 0, 0, 0, 0, 0, 0, 0, 0]);
  const iapJewels = table('Shop').filter((row) => row.ItemType === 6 && row.IsActive === 1);
  assert.equal(iapJewels.length, 12);
  assert.ok(iapJewels.every((row) => row.MoneyType === 1 && [1, 2].includes(row.StoreType)
    && row.ItemCount > 0 && row.ShopProductID.startsWith('heroes.dia')));
  const config = JSON.parse(fs.readFileSync(path.join(__dirname, 'bootstrap-config.json'), 'utf8'));
  assert.equal(config.tabledata.QuestRewardTable, 3);
  assert.equal(config.tabledata.ChestTable, 4);
  for (const name of ['CommonTable', 'UserLevelTable', 'ClanAttendRewardTable']) {
    assert.equal(config.tabledata[name], 3);
  }
});

test('existing jewels and claimed progress survive reward changes; new quest claims grant original jewels', async (t) => {
  const f = await progressionFixture(t);
  f.edit((state) => {
    state.user_info.jewel = '67';
    state.progress.achievements[20100001] = 1;
  });
  const original = f.read();
  await f.restart();
  assert.deepEqual(f.read(), original, 'A restart must not migrate balances or reset objective claims');
  const daily = success(await f.post('quest_daily'));
  const result = success(await f.post('quest_complete', {
    id: '10100001', quest_day: daily.quest_day, request_id: crypto.randomUUID(),
  }));
  assert.equal(result.curMoneyType, '6');
  assert.equal(result.curGold, '100');
  assert.equal(result.curJewel, '68');
  assert.equal(f.read().progress.achievements[20100001], 1);
  error(await f.post('achievement_complete', {
    id: '20100001', expected_step: '1', request_id: crypto.randomUUID(),
  }), '4003');
});

test('legacy jewel reward receipts replay unchanged without issuing a second or converted reward', async (t) => {
  const f = await progressionFixture(t);
  const daily = success(await f.post('quest_daily'));
  const fields = { id: '10100001', quest_day: daily.quest_day, request_id: crypto.randomUUID() };
  const historical = { curMoneyType: '6', curMoney: '68', curGold: '100', curJewel: '68', status: '2' };
  f.edit((state) => {
    state.user_info.jewel = '68';
    state.progress.claimed.push(10100001);
    state.progress.daily[1200] = 1;
    state.progress.totals[1200] = 1;
  });
  f.db.prepare(`INSERT INTO mutations (gsn, request_id, pg, fingerprint, response_json)
    VALUES (?, ?, 'quest_complete', ?, ?)`).run(Number(f.login.data.gsn), fields.request_id,
    JSON.stringify([['id', fields.id], ['quest_day', fields.quest_day]]), JSON.stringify(historical));
  const before = f.read();
  await f.restart();
  assert.deepEqual(success(await f.post('quest_complete', fields)), historical);
  assert.deepEqual(f.read(), before);
  error(await f.post('quest_complete', { ...fields, request_id: crypto.randomUUID() }), '4003');
  assert.deepEqual(f.read(), before, 'A gold reward must not be granted again for a historical jewel claim');
});

test('daily login rewards grant table money once, reject invalid/stale claims and replay after restart', async (t) => {
  const f = await progressionFixture(t);
  const daily = success(await f.post('quest_daily'));
  const fields = { id: '10100001', quest_day: daily.quest_day, request_id: crypto.randomUUID() };
  error(await f.post('quest_complete', { ...fields, id: '10200001' }), '4003');
  error(await f.post('quest_complete', { ...fields, id: '10500001' }), '4004');
  error(await f.post('quest_complete', { ...fields, quest_day: '2000-01-01' }), '4003');
  error(await f.post('quest_complete', { ...fields, request_id: '' }), '4000');
  const result = success(await f.post('quest_complete', fields));
  const row = table('QuestReward').find((row) => row.QuestRewardID === 10100001);
  assert.equal(result.curMoneyType, String(row.ItemType));
  assert.equal(result.curGold, '100');
  assert.equal(result.curJewel, String(5 + row.ItemCount));
  assert.equal(result.curMoney, result.curJewel);
  assert.equal(result.status, '2');
  assert.equal(result.quests.find((row) => row.id === '11200001').progressCnt, '1');
  assert.equal(result.quest_cnt, '0');
  const state = f.read();
  assert.deepEqual(success(await f.post('quest_complete', fields)), result);
  assert.deepEqual(f.read(), state);
  error(await f.post('quest_complete', { ...fields, request_id: crypto.randomUUID() }), '4003');
  error(await f.post('quest_complete', { ...fields, id: '11200001' }), '4003');
  await f.restart();
  assert.deepEqual(success(await f.post('quest_complete', fields)), result);
  assert.deepEqual(f.read(), state);
});

test('battle events count wins, MVP, first kill, gems, turrets, potions and kills once including defeats', async (t) => {
  const f = await progressionFixture(t);
  const first = battleFields(1, {
    total_kill: '10', get_potion: '10', get_jam: '12', turret_kill: '0',
    first_kill: f.login.data.gsn, mvp: f.login.data.gsn,
  });
  success(await f.post('game_entryfee', first));
  success(await f.post('game_singleresult', first));
  const counts = f.read().progress;
  for (const [type, amount] of [[200, 1], [210, 12], [600, 10], [610, 10], [620, 1], [630, 1]]) {
    assert.equal(counts.totals[type], amount);
  }
  success(await f.post('game_singleresult', first));
  assert.deepEqual(f.read().progress, counts);
  error(await f.post('game_singleresult', { ...first, total_kill: '11' }), '4003');
  error(await f.post('game_singleresult', { ...first, get_potion: '-1' }), '4000');
  error(await f.post('game_singleresult', { ...first, get_jam: '100001' }), '4000');
  error(await f.post('game_singleresult', { ...first, turret_kill: '1' }), '4000');
  const defense = battleFields(2, { win: '2', total_kill: '2', get_potion: '3', turret_kill: '1', get_jam: '0' });
  success(await f.post('game_entryfee', defense));
  success(await f.post('game_singleresult', defense));
  assert.equal(f.read().progress.totals[310], 1, 'Individual turret kill counts even in a defeat');
  assert.equal(f.read().progress.totals[610], 12);
  assert.equal(f.read().progress.totals[300] || 0, 0);
  f.edit((state) => { state.user_info.jewel = '5'; });
  const br = battleFields(3);
  success(await f.post('game_entryfee', br));
  success(await f.post('game_singleresult', br));
  assert.equal(f.read().progress.totals[400], 1);
  const brLoss = battleFields(3, { battle_rank: '2' });
  success(await f.post('game_entryfee', brLoss));
  success(await f.post('game_singleresult', brLoss));
  assert.equal(f.read().progress.totals[400], 1);
  const list = success(await f.post('achievement_list')).list;
  for (const id of ['20210001', '20310001', '20600001', '20610001']) {
    assert.equal(list.find((row) => row.id === id).status, '1');
  }
});

test('all five daily objectives unlock the daily completion reward without claim replay inflation', async (t) => {
  const f = await progressionFixture(t);
  f.edit((state) => { state.user_info.jewel = '5'; });
  for (const mode of [1, 1, 1, 2, 2, 2, 3]) {
    const fields = battleFields(mode);
    success(await f.post('game_entryfee', fields));
    success(await f.post('game_singleresult', fields));
  }
  f.edit((state) => { state.user_info.jewel = '1000'; });
  const shop = success(await f.post('shop_getshopinfo')).shop_info;
  for (let i = 0; i < 3; i++) {
    success(await f.post('shop_buyitem', {
      product_id: '300001', shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
    }));
  }
  const daily = success(await f.post('quest_daily'));
  assert.equal(daily.quest_cnt, '5');
  const meta = daily.list.find((row) => row.id === '11200001');
  assert.equal(meta.status, '0');
  for (const quest of daily.list.filter((row) => row.id !== meta.id)) {
    const fields = { id: quest.id, quest_day: daily.quest_day, request_id: crypto.randomUUID() };
    success(await f.post('quest_complete', fields));
    success(await f.post('quest_complete', fields));
  }
  const ready = success(await f.post('quest_daily'));
  assert.equal(ready.list.find((row) => row.id === meta.id).progressCnt, '5');
  assert.equal(ready.list.find((row) => row.id === meta.id).status, '1');
  assert.equal(ready.quest_cnt, '1');
  const reward = success(await f.post('quest_complete', {
    id: meta.id, quest_day: daily.quest_day, request_id: crypto.randomUUID(),
  }));
  assert.equal(reward.quest_cnt, '0');
  assert.ok(reward.quests.every((row) => row.status === '2'));
  assert.equal(reward.quests.find((row) => row.id === meta.id).progressCnt, '6');
});

test('achievement steps award each threshold exactly once and retain the final step after completion', async (t) => {
  const f = await progressionFixture(t);
  f.edit((state) => { state.progress.totals[610] = 3000; });
  const steps = table('Quest').filter((row) => row.Active === 1 && row.QuestID === 20610001);
  let lastFields;
  let lastResult;
  for (const quest of steps) {
    const before = f.read();
    const fields = {
      id: String(quest.QuestID), expected_step: String(quest.QuestStep), request_id: crypto.randomUUID(),
    };
    const result = success(await f.post('achievement_complete', fields));
    const reward = table('QuestReward').find((row) => row.QuestRewardID === quest.QuestRewardID);
    const currency = reward.ItemType === 5 ? 'gold' : 'jewel';
    assert.equal(Number(f.read().user_info[currency]) - Number(before.user_info[currency]), reward.ItemCount);
    assert.equal(result.curStep, String(Math.min(quest.QuestStep + 1, steps.at(-1).QuestStep)));
    assert.equal(result.status, quest === steps.at(-1) ? '2' : '1');
    assert.equal(result.progressCnt, '3000');
    const after = f.read();
    assert.deepEqual(success(await f.post('achievement_complete', fields)), result);
    assert.deepEqual(f.read(), after);
    error(await f.post('achievement_complete', { ...fields, request_id: crypto.randomUUID() }), '4003');
    lastFields = fields;
    lastResult = result;
  }
  await f.restart();
  assert.deepEqual(success(await f.post('achievement_complete', lastFields)), lastResult);
  assert.equal(success(await f.post('achievement_list')).list.find((row) => row.id === '20610001').status, '2');
});

test('chest, currency spend, upgrade and roster achievements track their actual successful server actions', async (t) => {
  const f = await progressionFixture(t);
  f.edit((state) => {
    state.user_info.gold = '10000';
    state.user_info.jewel = '1000';
    state.heroes[0].stone = '100';
    state.heroes[0].trophy = '100';
    state.user_info.trophy_sum = '100';
  });
  const before = structuredClone(f.read().progress);
  const upgrade = { char_id: '201001', skill_type: '0', expected_level: '0', request_id: crypto.randomUUID() };
  success(await f.post('character_upgradeskill', upgrade));
  assert.equal(f.read().progress.totals[710], before.totals[710] + 1);
  assert.equal(f.read().progress.totals[900], 10);
  success(await f.post('character_upgradeskill', upgrade));
  assert.equal(f.read().progress.totals[900], 10);
  const shop = success(await f.post('shop_getshopinfo')).shop_info;
  const product = table('Shop').find((row) => shop.items.some((item) => item.product_id === String(row.ProductID))
    && !f.read().heroes.some((hero) => hero.char_id === String(row.ItemID)));
  success(await f.post('shop_buyitem', {
    product_id: String(product.ProductID), shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
  }));
  assert.equal(f.read().progress.totals[900], 10 + product.Price);
  success(await f.post('shop_buyitem', {
    product_id: '500001', shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
  }));
  success(await f.post('shop_buyitem', {
    product_id: '300001', shop_instance: shop.shop_instance, request_id: crypto.randomUUID(),
  }));
  success(await f.post('shop_freechest', { shop_day: shop.shop_day, request_id: crypto.randomUUID() }));
  const chest = f.chest(3, { nowYN: 'Y' });
  success(await f.post('chest_open', chest));
  assert.equal(f.read().progress.totals[1000], 3);
  assert.equal(f.read().progress.totals[910], 108, '20 gold pack + 70 chest + 18 instant unlock');
  const br = battleFields(3);
  success(await f.post('game_entryfee', br));
  assert.equal(f.read().progress.totals[910], 109);
  const list = success(await f.post('achievement_list')).list;
  for (const id of ['20700001', '20710001', '20720001', '20900001', '20910001']) {
    assert.equal(list.find((row) => row.id === id).status, '1');
  }
  const state = f.read();
  error(await f.post('chest_open', { ...chest, request_id: crypto.randomUUID() }), '4003');
  assert.deepEqual(f.read(), state);
});

test('UTC midnight resets daily objectives but keeps lifetime progress and login streak resets after a missed day', async (t) => {
  const f = await progressionFixture(t);
  const now = Date.now();
  t.mock.timers.enable({ apis: ['Date'], now });
  f.db.prepare('UPDATE sessions SET expires_at = ?').run(now + 10 * 86400000);
  const daily = success(await f.post('quest_daily'));
  const claim = { id: '10100001', quest_day: daily.quest_day, request_id: crypto.randomUUID() };
  const first = success(await f.post('quest_complete', claim));
  const win = battleFields(1);
  success(await f.post('game_entryfee', win));
  success(await f.post('game_singleresult', win));
  const midnight = Date.parse(`${daily.quest_day}T00:00:00Z`) + 86400000;
  t.mock.timers.setTime(midnight - 1);
  assert.equal(success(await f.post('quest_daily')).quest_day, daily.quest_day);
  t.mock.timers.setTime(midnight);
  const next = success(await f.post('quest_daily'));
  assert.notEqual(next.quest_day, daily.quest_day);
  assert.equal(next.list.find((row) => row.id === '10100001').status, '1');
  assert.equal(next.list.find((row) => row.id === '10200001').progressCnt, '0');
  assert.equal(next.list.find((row) => row.id === '11200001').progressCnt, '0');
  assert.equal(f.read().progress.totals[200], 1);
  assert.equal(f.read().progress.streak, 2);
  assert.deepEqual(success(await f.post('quest_complete', claim)), first);
  assert.equal(success(await f.post('quest_daily')).list[0].status, '1');
  error(await f.post('quest_complete', { ...claim, request_id: crypto.randomUUID() }), '4003');
  success(await f.post('game_singleresult', win));
  assert.equal(success(await f.post('quest_daily')).list.find((row) => row.id === '10200001').progressCnt, '0');
  assert.equal(f.read().progress.streak, 2, 'Repeated calls within a day do not grow streak');
  t.mock.timers.setTime(midnight + 2 * 86400000);
  assert.equal(success(await f.post('achievement_list')).list.find((row) => row.id === '20100001').progressCnt, '1');
  assert.equal(f.read().progress.streak, 1);
  await f.restart();
  assert.equal(success(await f.post('achievement_list')).list.find((row) => row.id === '20100001').progressCnt, '1');
});

test('quest reward receipts and battle statistics roll back atomically and are isolated between accounts', async (t) => {
  const f = await progressionFixture(t);
  const daily = success(await f.post('quest_daily'));
  const fields = { id: '10100001', quest_day: daily.quest_day, request_id: crypto.randomUUID() };
  const before = f.read();
  f.db.exec(`CREATE TRIGGER reject_quest_claim BEFORE UPDATE OF response_json ON mutations
    BEGIN SELECT RAISE(ABORT, 'Test-only quest reward failure'); END`);
  const response = await f.raw({ pg: 'quest_complete', ...fields });
  assert.equal(response.status, 500);
  error(await response.json(), '5000');
  assert.deepEqual(f.read(), before);
  assert.equal(f.db.prepare('SELECT COUNT(*) AS total FROM mutations').get().total, 0);
  const failedAchievement = await f.raw({
    pg: 'achievement_complete', id: '20100001', expected_step: '1', request_id: crypto.randomUUID(),
  });
  assert.equal(failedAchievement.status, 500);
  error(await failedAchievement.json(), '5000');
  assert.deepEqual(f.read(), before);
  f.db.exec('DROP TRIGGER reject_quest_claim');
  success(await f.post('quest_complete', fields));
  const other = success(await (await f.raw(guest())).json());
  const identity = { gsn: other.gsn, sessionid: other.sessionid };
  success(await f.post('user_nickupdate', { ...identity, nickname: 'OtherQuest' }));
  const otherList = success(await f.post('quest_daily', identity));
  assert.equal(otherList.list[0].status, '1');
  success(await f.post('quest_complete', { ...fields, ...identity }));
  const battle = battleFields(1, { total_kill: '10', get_potion: '5', get_jam: '15' });
  success(await f.post('game_entryfee', battle));
  const state = f.read();
  f.db.exec(`CREATE TRIGGER reject_progress_battle BEFORE UPDATE OF result_json ON battles
    BEGIN SELECT RAISE(ABORT, 'Test-only progress failure'); END`);
  const failed = await f.raw({ pg: 'game_singleresult', ...battle });
  assert.equal(failed.status, 500);
  error(await failed.json(), '5000');
  assert.deepEqual(f.read(), state);
  f.db.exec('DROP TRIGGER reject_progress_battle');
  success(await f.post('game_singleresult', battle));
  assert.equal(f.read().progress.totals[610], 10);
  assert.equal(success(await f.post('achievement_list', identity)).list.find((row) => row.id === '20610001').progressCnt, '0');
});

test('every active achievement chain uses actual reward tables and remains completed at its final valid step', async (t) => {
  const f = await progressionFixture(t);
  const active = table('Quest').filter((row) => row.Active === 1 && row.Category === 2);
  f.edit((state) => {
    state.progress.streak = 7;
    for (const quest of active) {
      state.progress.totals[quest.QuestType] = Math.max(state.progress.totals[quest.QuestType] || 0, quest.QuestCount);
    }
    state.heroes = table('Character').filter((row) => row.Type === 0 && row.ViewType === 1 && row.Tier <= 4)
      .map((hero) => ({
        char_id: String(hero.CharacterID), char_lv: '1', skin_id: '0', trophy: '100',
        stone: '0', health_lv: '0', primary_lv: '0', super_lv: '0',
      }));
  });
  for (const id of [...new Set(active.map((row) => row.QuestID))]) {
    const steps = active.filter((row) => row.QuestID === id).sort((a, b) => a.QuestStep - b.QuestStep);
    for (const step of steps) {
      const before = f.read().user_info;
      const result = success(await f.post('achievement_complete', {
        id: String(id), expected_step: String(step.QuestStep), request_id: crypto.randomUUID(),
      }));
      const rewards = table('QuestReward').filter((row) => row.QuestRewardID === step.QuestRewardID);
      assert.equal(Number(result.curGold) - Number(before.gold),
        rewards.filter((row) => row.ItemType === 5).reduce((sum, row) => sum + row.ItemCount, 0));
      assert.equal(Number(result.curJewel) - Number(before.jewel),
        rewards.filter((row) => row.ItemType === 6).reduce((sum, row) => sum + row.ItemCount, 0));
    }
    const last = success(await f.post('achievement_list')).list.find((row) => row.id === String(id));
    assert.equal(last.status, '2');
    assert.equal(last.step, String(steps.at(-1).QuestStep));
  }
  assert.equal(success(await f.post('achievement_list')).achievement_cnt, '0');
});

test('legacy accounts migrate known roster/skill state but not invented past events; legacy battle replays grant nothing', async (t) => {
  const f = await progressionFixture(t);
  const battle = battleFields(1, { total_kill: '10', get_potion: '5' });
  success(await f.post('game_entryfee', battle));
  success(await f.post('game_singleresult', battle));
  const stored = f.db.prepare('SELECT result_request FROM battles WHERE room_id = ?').get(battle.room_id);
  const normalized = JSON.parse(stored.result_request);
  delete normalized.stats;
  f.db.prepare('UPDATE battles SET result_request = ? WHERE room_id = ?')
    .run(JSON.stringify(normalized), battle.room_id);
  f.edit((state) => {
    delete state.progress;
    state.heroes[0].health_lv = '2';
    state.heroes[0].primary_lv = '1';
    state.heroes[0].char_lv = '4';
  });
  const before = f.read();
  await f.restart();
  const list = success(await f.post('achievement_list'));
  assert.equal(list.list.find((row) => row.id === '20710001').progressCnt, '3');
  assert.equal(list.list.find((row) => row.id === '20610001').progressCnt, '0');
  assert.equal(list.list.find((row) => row.id === '20200001').progressCnt, '0');
  assert.deepEqual(f.read().heroes, before.heroes);
  const migrated = f.read();
  success(await f.post('game_singleresult', battle));
  assert.deepEqual(f.read(), migrated, 'Old receipt returns without backfilling progress');
});

function leagueClock(t, f) {
  const end = Date.parse('2030-01-06T17:00:00Z');
  t.mock.timers.enable({ apis: ['Date'], now: end - 60000 });
  f.db.prepare('UPDATE sessions SET expires_at = ?').run(end + 90 * 86400000);
  return { end, start: end - 7 * 86400000 };
}

function seedLeagueMembers(f, week, leagueId, scores) {
  const ids = [];
  const template = f.read();
  for (const [index, score] of scores.entries()) {
    const state = structuredClone(template);
    state.user_info.grade = String(leagueId);
    state.user_info.nickname = `League${leagueId}-${index}`;
    const inserted = f.db.prepare('INSERT INTO accounts (member_id, tutorial_completed, state_json) VALUES (?, 1, ?)')
      .run(crypto.randomUUID(), JSON.stringify(state));
    const gsn = Number(inserted.lastInsertRowid);
    f.db.prepare('INSERT INTO weekly_scores (week_start, gsn, score) VALUES (?, ?, ?)').run(week, gsn, score);
    f.db.prepare('INSERT INTO league_members (week_start, gsn, league_id) VALUES (?, ?, ?)').run(week, gsn, leagueId);
    ids.push(gsn);
  }
  return ids;
}

test('league list only enrolls finished battles, uses weekly gains, stable ties and exact thresholds', async (t) => {
  const f = await progressionFixture(t);
  leagueClock(t, f);
  const empty = success(await f.post('league_list'));
  assert.equal(empty.league_id, '103');
  assert.deepEqual(empty.rank, []);
  assert.equal(empty.next_league, '20300106170000');
  error(await f.post('league_weekly'), '4003');
  const fields = battleFields(1);
  success(await f.post('game_entryfee', fields));
  assert.deepEqual(success(await f.post('league_list')).rank, [], 'Entry or an abandoned match is not participation');
  success(await f.post('game_singleresult', fields));
  const list = success(await f.post('league_list'));
  assert.equal(list.pRank, '1', 'Positive-score singleton may promote');
  assert.equal(list.dRank, '0', 'Bottom league cannot demote');
  assert.deepEqual(list.rank, [{
    rank: '1', gsn: f.login.data.gsn, icon: '201001', nickname: 'BattleHero', score: '5',
  }]);
  success(await f.post('game_singleresult', fields));
  assert.deepEqual(success(await f.post('league_list')), list);
  error(await f.post('league_list', { sessionid: 'invalid' }), '4001');
});

test('all leagues settle promotion/keep/demotion ratios once and choose rewards from old league and global ranks', async (t) => {
  const f = await progressionFixture(t);
  const { start, end } = leagueClock(t, f);
  const groups = table('League').map((league) => ({
    league, ids: seedLeagueMembers(f, start, league.LeagueID, [10, 10, 8, 7, 6, 5, 4, 3, 2, 1]),
  }));
  const offlineProgress = JSON.parse(f.db.prepare('SELECT state_json FROM accounts WHERE gsn = ?')
    .get(groups[0].ids[0]).state_json).progress;
  t.mock.timers.setTime(end);
  success(await f.post('check_lobby'));
  assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM league_periods').get().n, 1);
  assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM league_results').get().n, 170);
  for (const { league, ids } of groups) {
    const promote = league.PromoteLeagueID === league.LeagueID ? 0 : Math.floor(10 * league.PromoteRank / 10000);
    const keep = Math.max(promote, Math.floor(10 * league.DemoteRank / 10000));
    for (const [index, id] of ids.entries()) {
      const stored = f.db.prepare('SELECT data_json FROM league_results WHERE gsn = ?').get(id);
      const data = JSON.parse(stored.data_json);
      const expectedLeague = index < promote ? league.PromoteLeagueID
        : index >= keep ? league.DemoteLeagueID : league.LeagueID;
      assert.equal(data.league_id, String(league.LeagueID));
      assert.equal(data.new_league_id, String(expectedLeague));
      assert.equal(data.my_rank, String(index + 1));
      assert.equal(data.pRank, String(promote));
      assert.equal(data.dRank, league.DemoteLeagueID === league.LeagueID ? '0' : String(keep));
      assert.deepEqual(data.rank.map((row) => Number(row.gsn)), ids, 'GSN ascending breaks score ties');
      const account = JSON.parse(f.db.prepare('SELECT state_json FROM accounts WHERE gsn = ?').get(id).state_json);
      assert.equal(account.user_info.grade, String(expectedLeague));
      assert.equal(account.user_info.league_flag, '1');
      assert.deepEqual(account.progress, offlineProgress, 'Offline settlement must not create login/streak activity');
      const rewards = f.db.prepare('SELECT kind, chest_id FROM season_rewards WHERE gsn = ? ORDER BY kind').all(id);
      const prize = table('LeagueReward').find((row) => row.LeagueID === league.LeagueID
        && row.MinRank <= index + 1 && (row.MaxRank === 0 || row.MaxRank >= index + 1));
      assert.equal(rewards[0].kind, 'league');
      assert.equal(rewards[0].chest_id, prize.RewardChestID);
      assert.equal(rewards.length, Number(data.global_rank) <= 50 ? 2 : 1);
      if (rewards.length === 2) {
        const weekly = table('WeeklyRankingReward').find((row) => row.MinRank <= Number(data.global_rank)
          && row.MaxRank >= Number(data.global_rank));
        assert.equal(rewards[1].kind, 'weekly');
        assert.equal(rewards[1].chest_id, weekly.ChestID);
      }
    }
  }
  const before = f.db.prepare('SELECT COUNT(*) AS n FROM season_rewards').get().n;
  assert.equal(before, 220, '170 league rewards plus 50 global ranking rewards');
  success(await f.post('check_lobby'));
  await f.restart();
  success(await f.post('check_lobby'));
  assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM season_rewards').get().n, before);
  assert.equal(f.read().user_info.grade, '103', 'Nonparticipant never promotes or demotes');
  assert.equal(f.read().user_info.league_flag, '0');
});

test('week boundary snapshots old scores, late results enroll in new league and no-play weeks do not generate rewards', async (t) => {
  const f = await progressionFixture(t);
  const { end } = leagueClock(t, f);
  const first = battleFields(1);
  success(await f.post('game_entryfee', first));
  success(await f.post('game_singleresult', first));
  const late = battleFields(1);
  success(await f.post('game_entryfee', late));
  t.mock.timers.setTime(end - 1);
  assert.equal(success(await f.post('check_lobby')).user_info.grade, '103');
  t.mock.timers.setTime(end);
  const lobby = success(await f.post('check_lobby'));
  assert.equal(lobby.user_info.grade, '102');
  assert.equal(lobby.user_info.league_flag, '1');
  const season = success(await f.post('league_weekly'));
  assert.equal(season.league_id, '103');
  assert.equal(season.new_league_id, '102');
  assert.equal(season.my_score, '5');
  assert.equal(season.rewards.length, 2);
  success(await f.post('game_singleresult', first));
  assert.deepEqual(success(await f.post('league_list')).rank, [], 'Old replay must not enroll new week');
  success(await f.post('game_singleresult', late));
  assert.equal(success(await f.post('league_list')).rank[0].score, '5');
  assert.equal(success(await f.post('league_list')).league_id, '102');
  assert.deepEqual(success(await f.post('league_weekly')), season, 'Old season immutable after later battles');
  t.mock.timers.setTime(end + 3 * 7 * 86400000);
  assert.equal(success(await f.post('check_lobby')).user_info.grade, '101');
  assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM league_results WHERE gsn = ?').get(Number(f.login.data.gsn)).n, 2);
  assert.deepEqual(success(await f.post('league_weekly')), season, 'Oldest unacknowledged season remains first');
});

test('one request uses one season cutoff even if the clock crosses Monday between score and enrollment writes', async (t) => {
  const f = await progressionFixture(t);
  const { start, end } = leagueClock(t, f);
  const fields = battleFields(1);
  success(await f.post('game_entryfee', fields));
  const clock = t.mock.method(Date, 'now', () => f.db.prepare('SELECT COUNT(*) AS n FROM weekly_scores').get().n ? end : end - 1);
  try {
    success(await f.post('game_singleresult', fields));
    assert.equal(f.db.prepare('SELECT week_start FROM weekly_scores').get().week_start, start);
    assert.equal(f.db.prepare('SELECT week_start FROM league_members').get().week_start, start);
    const season = success(await f.post('league_weekly'));
    assert.equal(season.my_score, '5');
    assert.equal(season.new_league_id, '102');
  } finally {
    clock.mock.restore();
  }
});

test('league rewards roll exact chest tables once, remain pending across restart and ack requires every prize', async (t) => {
  const f = await progressionFixture(t);
  const { end } = leagueClock(t, f);
  const win = battleFields(1);
  success(await f.post('game_entryfee', win));
  success(await f.post('game_singleresult', win));
  t.mock.timers.setTime(end);
  const season = success(await f.post('league_weekly'));
  const ack = { season_id: season.season_id, request_id: crypto.randomUUID() };
  error(await f.post('league_ack', ack), '4003');
  error(await f.post('league_rewardclaim', { reward_id: 'missing', request_id: crypto.randomUUID() }), '4003');
  t.mock.method(crypto, 'randomInt', (min, max) => max === undefined ? 0 : max - 1);
  const slots = f.read().chest_info;
  for (const reward of season.rewards) {
    const before = f.read();
    const fields = { reward_id: reward.reward_id, request_id: crypto.randomUUID() };
    const chest = table('Chest').find((row) => String(row.ChestID) === reward.chest_id);
    const result = success(await f.post('league_rewardclaim', fields));
    assert.equal(result.chest_id, reward.chest_id);
    assert.equal(result.gold, String(chest.Gold_Max));
    assert.equal(Number(result.curGold), Number(before.user_info.gold) + chest.Gold_Max);
    assert.equal(result.curJewel, before.user_info.jewel);
    assert.deepEqual(f.read().chest_info, slots);
    const groups = ['CommonCard', 'RareCard', 'EpicCard', 'LegendCard']
      .filter((prefix) => chest[`${prefix}_Rate`] > 0 && chest[`${prefix}_Max`] > 0);
    assert.deepEqual(result.card.map((row) => row.count), groups.map((prefix) => String(chest[`${prefix}_Max`])));
    const after = f.read();
    assert.deepEqual(success(await f.post('league_rewardclaim', fields)), result);
    assert.deepEqual(f.read(), after);
    error(await f.post('league_rewardclaim', { ...fields, request_id: crypto.randomUUID() }), '4003');
    error(await f.post('league_rewardclaim', { ...fields, reward_id: 'changed' }), '4003');
    await f.restart();
    assert.deepEqual(success(await f.post('league_rewardclaim', fields)), result);
    assert.deepEqual(f.read(), after);
  }
  assert.deepEqual(success(await f.post('league_weekly')).rewards, []);
  const response = success(await f.post('league_ack', ack));
  assert.deepEqual(response, { league_id: '102', league_flag: '0' });
  assert.deepEqual(success(await f.post('league_ack', ack)), response);
  error(await f.post('league_ack', { ...ack, request_id: crypto.randomUUID() }), '4003');
  error(await f.post('league_weekly'), '4003');
  assert.equal(success(await f.post('check_lobby')).user_info.league_flag, '0');
  assert.equal(f.read().progress.totals[1000], 2, 'Actual season reward opens count as opened chests');
});

test('league settlement, claim and ack database errors roll back all grades, reward receipts and grants', async (t) => {
  const f = await progressionFixture(t);
  const { start, end } = leagueClock(t, f);
  const win = battleFields(1);
  success(await f.post('game_entryfee', win));
  success(await f.post('game_singleresult', win));
  seedLeagueMembers(f, start, 103, [1]);
  const before = f.read();
  f.db.exec(`CREATE TRIGGER reject_league_period BEFORE INSERT ON league_periods
    BEGIN SELECT RAISE(ABORT, 'Test-only settlement failure'); END`);
  t.mock.timers.setTime(end);
  const failed = await f.raw({ pg: 'check_lobby' });
  assert.equal(failed.status, 500);
  error(await failed.json(), '5000');
  assert.deepEqual(f.read(), before);
  for (const tableName of ['league_results', 'season_rewards', 'league_periods']) {
    assert.equal(f.db.prepare(`SELECT COUNT(*) AS n FROM ${tableName}`).get().n, 0);
  }
  f.db.exec('DROP TRIGGER reject_league_period');
  const season = success(await f.post('league_weekly'));
  const state = f.read();
  const fields = { reward_id: season.rewards[0].reward_id, request_id: crypto.randomUUID() };
  f.db.exec(`CREATE TRIGGER reject_league_receipt BEFORE UPDATE OF response_json ON mutations
    BEGIN SELECT RAISE(ABORT, 'Test-only season receipt failure'); END`);
  const rejected = await f.raw({ pg: 'league_rewardclaim', ...fields });
  assert.equal(rejected.status, 500);
  error(await rejected.json(), '5000');
  assert.deepEqual(f.read(), state);
  assert.equal(f.db.prepare('SELECT response_json FROM season_rewards WHERE reward_id = ?')
    .get(fields.reward_id).response_json, null);
  f.db.exec('DROP TRIGGER reject_league_receipt');
  for (const reward of season.rewards) {
    success(await f.post('league_rewardclaim', { reward_id: reward.reward_id, request_id: crypto.randomUUID() }));
  }
  f.db.exec(`CREATE TRIGGER reject_league_ack BEFORE UPDATE OF acknowledged ON league_results
    BEGIN SELECT RAISE(ABORT, 'Test-only ack failure'); END`);
  const ack = { season_id: season.season_id, request_id: crypto.randomUUID() };
  const ackResponse = await f.raw({ pg: 'league_ack', ...ack });
  assert.equal(ackResponse.status, 500);
  error(await ackResponse.json(), '5000');
  assert.equal(f.db.prepare('SELECT acknowledged FROM league_results WHERE gsn = ?')
    .get(Number(f.login.data.gsn)).acknowledged, 0);
  assert.equal(f.read().user_info.league_flag, '1');
  f.db.exec('DROP TRIGGER reject_league_ack');
  success(await f.post('league_ack', ack));
});

test('zero-point participants still receive league rewards, inactive accounts do not, and ownership is enforced', async (t) => {
  const f = await progressionFixture(t);
  const { end } = leagueClock(t, f);
  const lose = battleFields(1, { win: '2' });
  success(await f.post('game_entryfee', lose));
  success(await f.post('game_singleresult', lose));
  assert.equal(success(await f.post('league_list')).pRank, '0', 'Zero-point singleton does not use promotion exception');
  const other = success(await (await f.raw(guest())).json());
  const identity = { gsn: other.gsn, sessionid: other.sessionid };
  success(await f.post('user_nickupdate', { ...identity, nickname: 'Inactive' }));
  t.mock.timers.setTime(end);
  const season = success(await f.post('league_weekly'));
  assert.equal(season.new_league_id, '103');
  assert.equal(season.rewards.length, 2);
  error(await f.post('league_weekly', identity), '4003');
  error(await f.post('league_rewardclaim', {
    ...identity, reward_id: season.rewards[0].reward_id, request_id: crypto.randomUUID(),
  }), '4003');
  error(await f.post('league_ack', { ...identity, season_id: season.season_id, request_id: crypto.randomUUID() }), '4003');
  assert.equal(success(await f.post('check_lobby', identity)).user_info.grade, '103');
  const pending = success(await (await f.raw(guest())).json());
  for (const pg of ['league_list', 'league_weekly', 'league_rewardclaim', 'league_ack']) {
    error(await f.post(pg, { gsn: pending.gsn, sessionid: pending.sessionid }), '4003');
  }
});

test('small league groups honor floor cutoffs and the top ceiling including a zero-score singleton', async (t) => {
  const f = await progressionFixture(t);
  const { start, end } = leagueClock(t, f);
  const top = seedLeagueMembers(f, start, 701, [5]);
  const zero = seedLeagueMembers(f, start, 102, [0]);
  const small = seedLeagueMembers(f, start, 101, [5, 4, 3]);
  t.mock.timers.setTime(end);
  success(await f.post('check_lobby'));
  const result = (id) => JSON.parse(f.db.prepare('SELECT data_json FROM league_results WHERE gsn = ?').get(id).data_json);
  assert.equal(result(top[0]).new_league_id, '601', 'Highest singleton cannot promote; safe count floors to zero');
  assert.equal(result(top[0]).pRank, '0');
  assert.equal(result(zero[0]).new_league_id, '103', 'Zero singleton demotes in higher leagues');
  assert.equal(result(zero[0]).dRank, '0');
  assert.deepEqual(small.map((id) => result(id).new_league_id), ['101', '101', '102']);
  assert.equal(result(small[0]).pRank, '0', 'floor(3 * 0.3) is zero, no rounding up');
  assert.equal(result(small[0]).dRank, '2');
});

test('all league/global reward chests expose exact approved card and currency ranges through claims', async (t) => {
  const f = await progressionFixture(t);
  const { start } = leagueClock(t, f);
  const ids = [...new Set([
    ...table('LeagueReward').map((row) => row.RewardChestID),
    ...table('WeeklyRankingReward').map((row) => row.ChestID),
  ])];
  const fixtures = table('Chest').filter((row) => ids.includes(row.ChestID));
  assert.equal(fixtures.length, 72);
  for (const [id, min, max] of [[307131, 40, 45], [307132, 39, 44], [307133, 39, 44], [307134, 38, 43]]) {
    const chest = fixtures.find((row) => row.ChestID === id);
    assert.equal(chest.RareCard_Min, min);
    assert.equal(chest.RareCard_Max, max);
  }
  let maximum = false;
  t.mock.method(crypto, 'randomInt', (min, max) => max === undefined ? 0 : maximum ? max - 1 : min);
  for (const [index, chest] of fixtures.entries()) {
    for (const useMax of [false, true]) {
      maximum = useMax;
      const rewardId = crypto.randomUUID();
      f.db.prepare(`INSERT INTO season_rewards (reward_id, week_start, gsn, kind, chest_id)
        VALUES (?, ?, ?, 'league', ?)`)
        .run(rewardId, start - (index * 2 + Number(useMax)) * 7 * 86400000, Number(f.login.data.gsn), chest.ChestID);
      const reward = success(await f.post('league_rewardclaim', { reward_id: rewardId, request_id: crypto.randomUUID() }));
      const suffix = useMax ? 'Max' : 'Min';
      assert.equal(reward.gold, String(chest.GetGoldRate > 0 ? chest[`Gold_${suffix}`] : 0));
      assert.equal(reward.jewel, String(chest.GetJewelRate > 0 ? chest[`Jewel_${suffix}`] : 0));
      const rarities = ['CommonCard', 'RareCard', 'EpicCard', 'LegendCard'];
      const expected = rarities.map((prefix, tier) => ({
        tier: tier + 1, count: chest[`${prefix}_Rate`] > 0 ? chest[`${prefix}_${suffix}`] : 0,
      })).filter((row) => row.count > 0);
      assert.equal(reward.card.length, expected.length);
      reward.card.forEach((card, cardIndex) => {
        const hero = table('Character').find((row) => String(row.CharacterID) === card.id);
        assert.equal(hero.Tier, expected[cardIndex].tier);
        assert.equal(hero.Type, 0);
        assert.equal(hero.ViewType, 1);
        assert.equal(card.count, String(expected[cardIndex].count));
      });
    }
  }
  assert.equal(f.read().progress.totals[1000], 144);
});

test('multiple pending seasons acknowledge oldest first without changing the current grade to a historical grade', async (t) => {
  const f = await progressionFixture(t);
  const { end } = leagueClock(t, f);
  const firstBattle = battleFields(1);
  success(await f.post('game_entryfee', firstBattle));
  success(await f.post('game_singleresult', firstBattle));
  t.mock.timers.setTime(end);
  const first = success(await f.post('league_weekly'));
  const secondBattle = battleFields(1);
  success(await f.post('game_entryfee', secondBattle));
  success(await f.post('game_singleresult', secondBattle));
  t.mock.timers.setTime(end + 7 * 86400000);
  success(await f.post('check_lobby'));
  await f.restart();
  assert.deepEqual(success(await f.post('league_weekly')), first);
  for (const [index, expectedGrade] of ['102', '101'].entries()) {
    const pending = success(await f.post('league_weekly'));
    assert.equal(pending.new_league_id, expectedGrade);
    for (const reward of pending.rewards) {
      success(await f.post('league_rewardclaim', { reward_id: reward.reward_id, request_id: crypto.randomUUID() }));
    }
    const ack = success(await f.post('league_ack', { season_id: pending.season_id, request_id: crypto.randomUUID() }));
    assert.deepEqual(ack, { league_id: '101', league_flag: index === 0 ? '1' : '0' });
  }
  error(await f.post('league_weekly'), '4003');
});

test('upgrade migration enrolls only current-week completed scores without fabricating old seasons', async (t) => {
  const f = await progressionFixture(t);
  const { start, end } = leagueClock(t, f);
  const battle = battleFields(1);
  success(await f.post('game_entryfee', battle));
  success(await f.post('game_singleresult', battle));
  f.db.exec('DELETE FROM league_members');
  f.db.prepare('INSERT INTO weekly_scores (week_start, gsn, score) VALUES (?, ?, ?)')
    .run(start - 7 * 86400000, Number(f.login.data.gsn), 50);
  await f.restart();
  const members = f.db.prepare('SELECT * FROM league_members').all();
  assert.deepEqual(members.map((row) => ({ ...row })), [{
    week_start: start, gsn: Number(f.login.data.gsn), league_id: 103,
  }]);
  t.mock.timers.setTime(end);
  const result = success(await f.post('league_weekly'));
  assert.equal(result.my_score, '5');
  assert.equal(result.new_league_id, '102');
  assert.equal(f.db.prepare('SELECT COUNT(*) AS n FROM league_results').get().n, 1);
});

test('shop_nickupdate charges once, persists the name and supports older clients', async t => {
  const f = await progressionFixture(t);
  f.edit(state => { state.user_info.jewel = '40'; });
  const change = { nickname: 'NewHero', request_id: crypto.randomUUID() };
  const rename = fields => f.post('shop_nickupdate', fields);
  error(await rename({ ...change, nickname: ' Hero' }), '4000');
  const expected = { nick: 'NewHero', curMoneyType: '6', curMoney: '20' };
  assert.deepEqual(success(await rename(change)), expected);
  await f.restart();
  assert.deepEqual(success(await rename(change)), expected);
  error(await rename({ ...change, nickname: 'OtherHero' }), '4003');
  assert.deepEqual(success(await rename({ nickname: 'NewHero' })), expected);
  assert.equal(success(await rename({ nickname: 'OtherHero' })).curMoney, '0');
  error(await rename({ nickname: 'TooPoor' }), '4003');
  const user = f.read().user_info;
  assert.equal(user.nickname, 'OtherHero');
  assert.equal(user.jewel, '0');
});

test('Editor MAX reward updates the development chest and survives a lobby refresh', async t => {
  const app = await start(':memory:', { development: true });
  t.after(() => app.close());
  const login = await battleGuest(app);
  assert.equal(login.data.editor_chest_ad_seconds, 3600);
  assert.equal(login.data.max_chest_ad_seconds, undefined);
  const post = async (pg, fields) => success(await app.post(authenticated(login, pg, fields)));
  const chest = async () => (await post('check_lobby')).chest_info[2];
  const { slot_id, chest_id, chest_instance } = await chest();
  const fields = { slot_id, chest_id, chest_instance };
  await post('chest_unlock', { ...fields, request_id: crypto.randomUUID(), nowYN: 'N' });
  const before = (await chest()).complete_value;
  const result = await post('chest_ad_reduce', {
    ...fields, expected_complete_value: before, request_id: crypto.randomUUID(),
  });
  assert.ok(result.completeValue < before);
  assert.equal((await chest()).complete_value, result.completeValue);
});

test('MAX chest ads reduce only the current reward timer once per view and never charge jewels', async t => {
  const f = await progressionFixture(t);
  assert.equal(f.login.data.editor_chest_ad_seconds, undefined);
  assert.equal(f.login.data.max_chest_ad_seconds, 3600);
  const jewels = f.read().user_info.jewel;
  const claim = (extra = {}) => f.post('chest_ad_reduce', f.chest(3, {
    expected_complete_value: f.read().chest_info[2].complete_value, ...extra,
  }));
  error(await claim(), '4003');
  success(await f.post('chest_unlock', f.chest(3)));
  error(await claim({ slot_id: '1' }), '4000');
  error(await claim({ chest_instance: crypto.randomUUID() }), '4003');
  const now = Date.now();
  t.mock.timers.enable({ apis: ['Date'], now });
  const utc = minutes => new Date(now + minutes * 60000).toISOString().slice(0, 19).replace(/[-T:]/g, '');
  f.edit(state => { state.chest_info[2].complete_value = utc(135); });
  const view = { request_id: crypto.randomUUID(), expected_complete_value: utc(135) };
  assert.equal(success(await claim(view)).completeValue, utc(75));
  await f.restart();
  assert.equal(success(await claim(view)).completeValue, utc(75));
  error(await claim({ expected_complete_value: utc(135) }), '4003');
  assert.equal(success(await claim()).completeValue, utc(15));
  assert.equal(success(await claim()).completeValue, utc(0));
  t.mock.timers.setTime(now + 5000);
  assert.equal(success(await claim()).completeValue, utc(0));
  assert.equal(f.read().user_info.jewel, jewels);
  success(await f.post('chest_open', f.chest(3)));
});

test('chests validate ownership/readiness, enforce one timer and charge exact instant-open cost', async (t) => {
  const f = await progressionFixture(t);
  const locked = f.chest(3);
  error(await f.post('chest_open', locked), '4003');
  error(await f.post('chest_open', { ...locked, nowYN: 'Y' }), '4003');
  error(await f.post('chest_open', { ...locked, nowYN: 'invalid' }), '4000');
  error(await f.post('chest_open', { ...locked, request_id: '' }), '4000');
  error(await f.post('chest_open', { ...locked, chest_id: '304002' }), '4003');
  error(await f.post('chest_open', { ...locked, slot_id: '4' }), '4003');
  error(await f.post('chest_open', { ...locked, chest_instance: crypto.randomUUID() }), '4003');
  error(await f.post('chest_open', f.chest(1)), '4003');
  error(await f.post('chest_open', f.chest(2)), '4003');
  const unlock = success(await f.post('chest_unlock', locked));
  const expires = new Date(`${unlock.completeValue.slice(0, 4)}-${unlock.completeValue.slice(4, 6)}-${unlock.completeValue.slice(6, 8)}T${unlock.completeValue.slice(8, 10)}:${unlock.completeValue.slice(10, 12)}:${unlock.completeValue.slice(12)}Z`);
  assert.ok(Math.abs(expires - Date.now() - 180 * 60000) < 2000);
  assert.deepEqual(success(await f.post('chest_unlock', locked)), unlock);
  assert.deepEqual(success(await f.post('chest_unlock', f.chest(3))), unlock);
  f.edit((state) => {
    state.chest_info[3] = {
      ...state.chest_info[3], chest_id: '304002', complete_type: '0', complete_value: '0',
    };
  });
  error(await f.post('chest_unlock', f.chest(4)), '4003');
  error(await f.post('chest_unlock', f.chest(1)), '4000');
  error(await f.post('chest_open', { ...locked, request_id: crypto.randomUUID() }), '4003');

  t.mock.method(crypto, 'randomInt', (min) => min === 10000 ? 0 : min);
  f.edit((state) => {
    state.user_info.jewel = '100';
    state.chest_info[2].complete_value = '20000101000000';
  });
  const expired = success(await f.post('chest_open', f.chest(3)));
  assert.equal(expired.curJewel, '101', 'Expired chest grants its rolled jewel without charging jewels');
  assert.equal(expired.chest_id, '0');
  assert.deepEqual(expired.chest_info, f.read().chest_info[2]);
  const paid = success(await f.post('chest_open', f.chest(4, { nowYN: 'Y' })));
  assert.equal(Number(expired.curJewel) + Number(paid.jewel) - Number(paid.curJewel), 48);
  f.edit((state) => {
    state.chest_info[3] = {
      ...state.chest_info[3], chest_id: '304001', complete_type: '1',
      complete_value: new Date(Date.now() + 25 * 60000).toISOString().slice(0, 19).replace(/[-T:]/g, ''),
      chest_instance: crypto.randomUUID(),
    };
  });
  const before = Number(f.read().user_info.jewel);
  const running = success(await f.post('chest_open', f.chest(4, { nowYN: 'Y' })));
  assert.equal(before + Number(running.jewel) - Number(running.curJewel), 3);
});

test('weighted card bundles grant released heroes, exact strings, and durable receipt replays', async (t) => {
  const f = await progressionFixture(t);
  t.mock.method(crypto, 'randomInt', (min) => min === 10000 ? 0 : min);
  f.edit((state) => { state.user_info.jewel = '100'; });
  const fields = f.chest(3, { nowYN: 'Y' });
  const result = success(await f.post('chest_open', fields));
  assert.equal(result.gold, '25');
  assert.equal(result.jewel, '1');
  assert.equal(result.curGold, '125');
  assert.equal(result.curJewel, '83', '100 - 18 instant cost + 1 rolled jewel');
  assert.equal(result.card.length, 2, 'One hero bundle per successful rarity, not one hero per card');
  assert.deepEqual(result.card.map(({ id, count, curCount }) => ({ id, count, curCount })), [
    { id: '201001', count: '3', curCount: '3' }, { id: '201004', count: '1', curCount: '1' },
  ]);
  for (const value of [result.gold, result.jewel, result.curGold, result.curJewel, result.gSeq, result.jSeq]) {
    assert.match(value, /^\d+$/);
  }
  const added = f.read().heroes.find((hero) => hero.char_id === '201004');
  assert.deepEqual(added, {
    char_id: '201004', char_lv: '1', skin_id: '0', trophy: '0',
    stone: '1', health_lv: '0', primary_lv: '0', super_lv: '0',
  });
  const after = f.read();
  assert.deepEqual(success(await f.post('chest_open', fields)), result);
  assert.deepEqual(f.read(), after);
  error(await f.post('chest_open', { ...fields, nowYN: 'N' }), '4003');
  error(await f.post('chest_unlock', fields), '4003');
  error(await f.post('chest_open', { ...fields, request_id: crypto.randomUUID() }), '4003');
  await f.restart();
  assert.deepEqual(success(await f.post('chest_open', fields)), result);
  assert.deepEqual(f.read(), after);
  f.edit((state) => {
    state.chest_info[2] = {
      ...state.chest_info[2], chest_id: '304001', complete_type: '0',
      chest_instance: crypto.randomUUID(),
    };
  });
  const reused = f.read();
  assert.deepEqual(success(await f.post('chest_open', fields)), result);
  assert.deepEqual(f.read(), reused, 'Retrying an old receipt must not consume a later chest in the same slot');
  error(await f.post('chest_open', { ...fields, request_id: crypto.randomUUID() }), '4003');
  const second = success(await f.post('chest_open', f.chest(3, { nowYN: 'Y' })));
  assert.equal(second.card[0].curCount, '6');
});

test('free/play chest renewal, empty drops, max rolls and uniform fallback exclude unavailable heroes', async (t) => {
  const f = await progressionFixture(t);
  f.edit((state) => { state.chest_info[0].complete_value = '20000101000000'; });
  const miss = t.mock.method(crypto, 'randomInt', (max) => max - 1);
  const empty = success(await f.post('chest_open', f.chest(1)));
  assert.deepEqual(empty.card, []);
  assert.equal(empty.gold, '0');
  assert.equal(empty.jewel, '0');
  assert.equal(empty.curGold, '100');
  assert.equal(empty.curJewel, '5');
  assert.equal(empty.chest_id, '301001');
  assert.equal(empty.chest_info.complete_type, '1');
  assert.ok(empty.chest_info.complete_value > new Date(Date.now() + 359 * 60000)
    .toISOString().slice(0, 19).replace(/[-T:]/g, ''));
  error(await f.post('chest_open', f.chest(1)), '4003');
  error(await f.post('chest_open', { ...f.chest(1), nowYN: 'Y' }), '4003');
  miss.mock.restore();
  f.edit((state) => { state.chest_info[1].complete_value = '10'; });
  t.mock.method(crypto, 'randomInt', (min, max) => max === undefined ? 0 : max - 1);
  const playChest = success(await f.post('chest_open', f.chest(2)));
  assert.equal(playChest.chest_id, '302001');
  assert.equal(playChest.chest_info.complete_type, '2');
  assert.equal(playChest.chest_info.complete_value, '0');
  assert.deepEqual(playChest.card.map((card) => card.count), ['3', '2']);
  assert.equal(playChest.gold, '25');
  assert.equal(playChest.jewel, '2');
  error(await f.post('chest_open', f.chest(2)), '4003');
  const heroes = table('Character').filter((row) => row.Type === 0 && row.ViewType === 1);
  for (const card of playChest.card) {
    assert.ok(heroes.some((hero) => String(hero.CharacterID) === card.id));
  }
  f.edit((state) => {
    state.chest_info[3] = {
      ...state.chest_info[3], chest_id: '304003', complete_type: '1',
      complete_value: '20000101000000',
    };
  });
  const legendary = success(await f.post('chest_open', f.chest(4)));
  assert.ok(legendary.card.some((card) => heroes.some((hero) => hero.Tier === 4
    && String(hero.CharacterID) === card.id)), 'Missing chest weights must support released legendary heroes');
});

test('hero upgrades use all tier/skill/level costs, reject stale/invalid requests, and replay after restart', async (t) => {
  const f = await progressionFixture(t);
  const fields = {
    char_id: '201001', skill_type: '0', expected_level: '0', request_id: crypto.randomUUID(),
  };
  error(await f.post('character_upgradeskill', fields), '4003', 'Starter hero has no cards');
  error(await f.post('character_upgradeskill', { ...fields, char_id: '204003' }), '4004');
  for (const invalid of [{ skill_type: '3' }, { expected_level: '8' }, { request_id: '' }]) {
    error(await f.post('character_upgradeskill', { ...fields, ...invalid }), '4000');
  }
  f.edit((state) => {
    state.user_info.gold = '9';
    state.heroes[0].stone = '2';
  });
  error(await f.post('character_upgradeskill', fields), '4003', 'Insufficient gold');
  f.edit((state) => { state.user_info.gold = '100'; });
  const first = success(await f.post('character_upgradeskill', fields));
  assert.deepEqual(first, {
    char_id: '201001', skill_type: '0', skill_value: '1',
    char_lv: '2', remain_value: '90', remain_stone: '0',
  });
  const stateAfter = f.read();
  assert.deepEqual(success(await f.post('character_upgradeskill', fields)), first);
  assert.deepEqual(f.read(), stateAfter);
  error(await f.post('character_upgradeskill', { ...fields, request_id: crypto.randomUUID() }), '4003');
  error(await f.post('character_upgradeskill', { ...fields, skill_type: '1' }), '4003');
  await f.restart();
  assert.deepEqual(success(await f.post('character_upgradeskill', fields)), first);

  const heroes = table('Character').filter((row) => row.Type === 0 && row.ViewType === 1);
  const costs = table('CharacterUpgrade');
  for (let tier = 1; tier <= 4; tier++) {
    const id = String(heroes.find((hero) => hero.Tier === tier).CharacterID);
    f.edit((state) => {
      state.user_info.gold = '1000000';
      state.heroes = [{
        ...state.heroes[0], char_id: id, char_lv: '1', stone: '100000',
        health_lv: '0', primary_lv: '0', super_lv: '0',
      }];
    });
    for (let skill = 0; skill <= 2; skill++) {
      for (let level = 0; level < 7; level++) {
        const before = f.read();
        const result = success(await f.post('character_upgradeskill', {
          char_id: id, skill_type: String(skill), expected_level: String(level), request_id: crypto.randomUUID(),
        }));
        const settings = costs.find((row) => row.Tier === tier && row.Level === level + 1);
        assert.equal(result.skill_value, String(level + 1));
        assert.equal(result.char_lv, String(1 + skill * 7 + level + 1));
        assert.equal(Number(before.user_info.gold) - Number(result.remain_value), settings.Upgrade_Gold);
        assert.equal(Number(before.heroes[0].stone) - Number(result.remain_stone), settings.Upgrade_HeroStone);
        for (const [i, key] of ['health_lv', 'primary_lv', 'super_lv'].entries()) {
          if (i !== skill) {
            assert.equal(f.read().heroes[0][key], before.heroes[0][key], 'Do not change other skills');
          }
        }
      }
      error(await f.post('character_upgradeskill', {
        char_id: id, skill_type: String(skill), expected_level: '7', request_id: crypto.randomUUID(),
      }), '4003');
    }
    assert.equal(f.read().heroes[0].char_lv, '22');
  }
});

test('chest and hero mutations roll back with receipts on a storage failure', async (t) => {
  const f = await progressionFixture(t);
  f.edit((state) => {
    state.user_info.jewel = '100';
    state.heroes[0].stone = '10';
  });
  const requests = [
    { pg: 'chest_unlock', ...f.chest(3) },
    { pg: 'chest_open', ...f.chest(3, { nowYN: 'Y' }) },
    {
      pg: 'character_upgradeskill', char_id: '201001', skill_type: '0', expected_level: '0',
      request_id: crypto.randomUUID(),
    },
  ];
  const before = f.read();
  f.db.exec(`CREATE TRIGGER reject_mutation BEFORE UPDATE OF response_json ON mutations
    BEGIN SELECT RAISE(ABORT, 'Test-only mutation receipt failure'); END`);
  for (const fields of requests) {
    const response = await f.raw(fields);
    assert.equal(response.status, 500);
    error(await response.json(), '5000');
    assert.deepEqual(f.read(), before, 'All debits, drops, timers and upgrades must roll back with the receipt');
    assert.equal(f.db.prepare('SELECT COUNT(*) AS total FROM mutations').get().total, 0);
  }
  f.db.exec('DROP TRIGGER reject_mutation');
  for (const fields of requests) {
    success(await f.post(fields.pg, fields));
  }
});

test('instant pricing at exact ten-minute boundaries, expiry and stale instances is server-authoritative', async (t) => {
  const f = await progressionFixture(t);
  const now = Math.floor(Date.now() / 60000) * 60000;
  t.mock.timers.enable({ apis: ['Date'], now });
  t.mock.method(crypto, 'randomInt', (min, max) => max === undefined ? min - 1 : min);
  for (const [minutes, cost] of [[30, 4], [20, 3], [10, 2], [1, 1], [0, 0], [-1, 0]]) {
    f.edit((state) => {
      state.user_info.jewel = '100';
      state.chest_info[2] = {
        ...state.chest_info[2], chest_id: '304001', complete_type: '1',
        complete_value: new Date(now + minutes * 60000).toISOString().slice(0, 19).replace(/[-T:]/g, ''),
        chest_instance: crypto.randomUUID(),
      };
    });
    const result = success(await f.post('chest_open', f.chest(3, { nowYN: 'Y', cost: '0' })));
    assert.equal(100 + Number(result.jewel) - Number(result.curJewel), cost, `${minutes} minutes`);
  }
});

test('explicit hero weights honor every cumulative boundary and missing weights are uniformly indexed', async (t) => {
  const f = await progressionFixture(t);
  const common = [
    [0, '201001'], [2999, '201001'], [3000, '201002'], [5999, '201002'],
    [6000, '201003'], [8699, '201003'], [8700, '201006'], [9499, '201006'],
    [9500, '201007'], [9999, '201007'],
  ];
  const rare = [
    [0, '201004'], [599, '201004'], [600, '202001'], [2899, '202001'],
    [2900, '202005'], [8499, '202005'], [8500, '202006'], [9999, '202006'],
  ];
  let calls;
  let index;
  const weighted = t.mock.method(crypto, 'randomInt', (min, max) => {
    if (max !== undefined) {
      return min;
    }
    const call = calls++;
    return call === 3 ? common[index][0] : call === 5 ? rare[index % rare.length][0] : 0;
  });
  for (index = 0; index < common.length; index++) {
    calls = 0;
    f.edit((state) => {
      state.user_info.jewel = '100';
      state.chest_info[2] = {
        ...state.chest_info[2], chest_id: '304001', complete_type: '0', chest_instance: crypto.randomUUID(),
      };
    });
    const result = success(await f.post('chest_open', f.chest(3, { nowYN: 'Y' })));
    assert.deepEqual(result.card.map((row) => row.id), [common[index][1], rare[index % rare.length][1]]);
  }
  weighted.mock.restore();
  const pools = [1, 2, 3, 4].map((tier) => table('Character')
    .filter((row) => row.Type === 0 && row.ViewType === 1 && row.Tier === tier));
  const uniform = t.mock.method(crypto, 'randomInt', (min, max) => {
    if (max !== undefined) {
      return max - 1;
    }
    return min === 10000 ? 0 : index % min;
  });
  for (index = 0; index < Math.max(...pools.map(pool => pool.length)); index++) {
    f.edit((state) => {
      state.chest_info[3] = {
        ...state.chest_info[3], chest_id: '304003', complete_type: '1',
        complete_value: '20000101000000', chest_instance: crypto.randomUUID(),
      };
    });
    const result = success(await f.post('chest_open', f.chest(4)));
    assert.deepEqual(result.card.map((row) => row.id), pools.map((pool) => String(pool[index % pool.length].CharacterID)));
  }
  uniform.mock.restore();
});

test('drop rates have exact /10000 cutoffs; receipts and chest instances are account-scoped', async (t) => {
  const f = await progressionFixture(t);
  let roll;
  t.mock.method(crypto, 'randomInt', (min, max) => max === undefined ? (min === 10000 ? roll : 0) : max - 1);
  for (const [value, gold, jewel, cards] of [
    [99, '30', '2', 1], [100, '30', '2', 0],
    [499, '30', '2', 0], [500, '30', '0', 0],
    [9499, '30', '0', 0], [9500, '0', '0', 0],
  ]) {
    roll = value;
    f.edit((state) => { state.chest_info[0].complete_value = '20000101000000'; });
    const result = success(await f.post('chest_open', f.chest(1)));
    assert.equal(result.gold, gold);
    assert.equal(result.jewel, jewel);
    assert.equal(result.card.length, cards);
  }
  const firstRequest = f.chest(3);
  success(await f.post('chest_unlock', firstRequest));
  const other = success(await (await f.raw(guest())).json());
  const identity = { gsn: other.gsn, sessionid: other.sessionid };
  success(await f.post('user_nickupdate', { ...identity, nickname: 'OtherHero' }));
  error(await f.post('chest_unlock', { ...firstRequest, ...identity }), '4003');
  const otherLobby = success(await f.post('check_lobby', identity));
  success(await f.post('chest_unlock', {
    ...firstRequest, ...identity, chest_instance: otherLobby.chest_info[2].chest_instance,
  }));
  assert.equal(f.db.prepare('SELECT COUNT(*) AS total FROM mutations WHERE request_id = ?')
    .get(firstRequest.request_id).total, 2, 'The same request ID belongs to separate accounts independently');
});

test('pre-chest-system account state gains stable slot identities without losing existing progress', async (t) => {
  const f = await progressionFixture(t);
  f.edit((state) => {
    for (const chest of state.chest_info) {
      delete chest.chest_instance;
    }
    state.user_info.gold = '345';
    state.user_info.jewel = '67';
    state.heroes[0].stone = '89';
    state.chest_info[2].complete_type = '1';
    state.chest_info[2].complete_value = '20990101000000';
  });
  const legacy = f.read();
  await f.restart();
  const migrated = success(await f.post('check_lobby'));
  assert.deepEqual(migrated.user_info, legacy.user_info);
  assert.deepEqual(f.read().heroes, legacy.heroes);
  assert.equal(migrated.chest_info[2].complete_value, legacy.chest_info[2].complete_value);
  for (const chest of migrated.chest_info) {
    assert.match(chest.chest_instance, /^[a-f0-9-]{36}$/);
  }
  assert.deepEqual(success(await f.post('check_lobby')).chest_info, migrated.chest_info);
  await f.restart();
  assert.deepEqual(success(await f.post('check_lobby')).chest_info, migrated.chest_info);
});

test('bot victories, loss, draw, level rewards and combined gold cap persist exact amounts', async (t) => {
  const app = await start();
  t.after(() => app.close());
  const login = await battleGuest(app);
  const initial = success(await app.post(authenticated(login, 'check_lobby')));
  const firstFields = battleFields(1, { mvp: login.data.gsn, winGold: '999999', accExp: '999999' });
  const first = await play(app, login, firstFields);
  assert.deepEqual(Object.keys(first).sort(), [
    'result', 'accExp', 'trophy', 'winGold', 'mvpGold', 'boosterGold',
    'chestReceive', 'chestGrade', 'entryFeeType', 'entryFee',
  ].sort());
  for (const value of Object.values(first)) {
    assert.equal(typeof value, 'string');
    assert.match(value, /^-?\d+$/);
  }
  assert.equal(first.accExp, '8');
  assert.equal(first.trophy, '5');
  assert.equal(first.winGold, '6');
  assert.equal(first.mvpGold, '5');
  assert.equal(first.boosterGold, '0');
  assert.equal(first.entryFee, '0');
  assert.equal(first.chestReceive, '1');
  assert.ok(['2', '3'].includes(first.chestGrade));
  const afterFirst = success(await app.post(authenticated(login, 'check_lobby')));
  assert.equal(Number(afterFirst.user_info.gold), Number(initial.user_info.gold) + 11);
  assert.equal(afterFirst.user_info.trophy_sum, '5');
  assert.equal(afterFirst.user_info.trophy_max, '5');
  assert.equal(afterFirst.user_info.win_sum, '1');
  assert.equal(afterFirst.chest_info[1].complete_value, '1');
  assert.equal(afterFirst.chest_info[3].complete_type, '0');
  const saved = JSON.stringify(afterFirst);
  const retries = await Promise.all([1, 2, 3].map(() => app.post(authenticated(
    login, 'game_singleresult', firstFields,
  ))));
  retries.forEach((response) => assert.deepEqual(success(response), first));
  assert.equal(JSON.stringify(success(await app.post(authenticated(login, 'check_lobby')))), saved);
  error(await app.post(authenticated(login, 'game_singleresult', { ...firstFields, win: '2' })), '4003');

  const second = await play(app, login, battleFields(1, { win: '2' }));
  assert.equal(second.accExp, '11');
  assert.equal(second.trophy, '-3');
  assert.equal(second.chestReceive, '0');
  const afterSecond = success(await app.post(authenticated(login, 'check_lobby')));
  assert.equal(afterSecond.user_info.level, '2');
  assert.equal(afterSecond.user_info.jewel, '7', 'Level 2 grants 2 jewels once');
  assert.equal(afterSecond.user_info.trophy_sum, '2');
  assert.equal(afterSecond.user_info.trophy_max, '5');
  const draw = await play(app, login, battleFields(2, { win: '3' }));
  assert.equal(draw.accExp, '16');
  assert.equal(draw.trophy, '0');
  assert.equal(draw.winGold, '4');
  assert.equal(draw.chestReceive, '0');
  const floor = await play(app, login, battleFields(2, { win: '2' }));
  assert.equal(floor.trophy, '-2', 'Loss cannot reduce a hero below zero trophies');
  assert.equal(success(await app.post(authenticated(login, 'check_lobby'))).user_info.trophy_sum, '0');

  let modeOneTotal = 13; // 11 for victory + 2 for loss above.
  for (let i = 0; i < 5; i++) {
    const result = await play(app, login, battleFields(1, { mvp: login.data.gsn }));
    const remaining = Math.max(0, 50 - modeOneTotal);
    assert.equal(Number(result.winGold), Math.min(6, remaining));
    assert.equal(Number(result.mvpGold), Math.min(5, Math.max(0, remaining - 6)));
    modeOneTotal += Number(result.winGold) + Number(result.mvpGold);
  }
  assert.equal(modeOneTotal, 50);
  const capped = await play(app, login, battleFields(1, { mvp: login.data.gsn }));
  assert.equal(capped.winGold, '0');
  assert.equal(capped.mvpGold, '0');
  assert.equal(capped.trophy, '5');
  assert.equal(capped.chestReceive, '-1', 'Full reward slots report rejected chest explicitly');
  assert.ok(Number(capped.chestGrade) >= 2);
  const cappedLobby = success(await app.post(authenticated(login, 'check_lobby')));
  assert.equal(cappedLobby.battle_mode[0].bonusGold, '50');
  assert.equal(cappedLobby.chest_info[1].complete_value, '10', 'Play chest counter stops at its requirement');
});

test('all Battle Royale ranks use table rewards and debit entry fees only once', async (t) => {
  for (let rank = 1; rank <= 8; rank++) {
    const f = await progressionFixture(t);
    f.edit((state) => { state.user_info.jewel = '5'; });
    const fields = battleFields(3, { battle_rank: String(rank), win: '0' });
    const entry = success(await f.post('game_entryfee', fields));
    assert.equal(entry.curMoneyType, '6');
    assert.equal(entry.curMoney, '4');
    assert.deepEqual(success(await f.post('game_entryfee', fields)), entry);
    const before = success(await f.post('check_lobby'));
    assert.equal(before.user_info.jewel, '4');
    const reward = table('IngameReward').find((row) => row.IngameModeID === 3 && row.IngameResult === rank);
    const result = success(await f.post('game_singleresult', fields));
    assert.equal(result.accExp, String(reward.GetExp));
    assert.equal(result.trophy, String(Math.max(0, reward.GetTrophy)));
    assert.equal(result.winGold, String(reward.GetBonusGold));
    assert.equal(result.mvpGold, '0');
    assert.equal(result.entryFee, String(reward.GetEntryFee));
    assert.equal(result.entryFeeType, '6');
    if (rank <= 2) {
      assert.equal(result.chestReceive, '1');
    } else if (rank > 3) {
      assert.equal(result.chestReceive, '0');
    }
    const after = success(await f.post('check_lobby'));
    assert.equal(after.user_info.jewel, String(4 + reward.GetEntryFee));
    assert.equal(after.user_info.gold, String(100 + reward.GetBonusGold));
    assert.equal(after.user_info.win_sum, rank === 1 ? '1' : '0');
    assert.deepEqual(success(await f.post('game_singleresult', fields)), result);
    error(await f.post('game_entryfee', fields), '4003');
  }
  const broke = await progressionFixture(t);
  broke.edit((state) => { state.user_info.jewel = '0'; });
  error(await broke.post('game_entryfee', battleFields(3)), '4003');
  broke.edit((state) => { state.user_info.jewel = '5'; });
  for (let i = 0; i < 5; i++) {
    success(await broke.post('game_entryfee', battleFields(3)));
  }
  error(await broke.post('game_entryfee', battleFields(3)), '4003');
  assert.equal(success(await broke.post('check_lobby')).user_info.jewel, '0');
});

test('battle result rejects unregistered, altered, unowned and multiplayer claims', async (t) => {
  const app = await start();
  t.after(() => app.close());
  const login = await battleGuest(app);
  const other = await battleGuest(app);
  const fields = battleFields();
  const before = success(await app.post(authenticated(login, 'check_lobby')));
  error(await app.post(authenticated(login, 'game_singleresult', fields)), '4003');
  error(await app.post(authenticated(login, 'game_entryfee', { ...fields, play_char_id: '999999' })), '4004');
  for (const extra of [{ mode: '4' }, { mode: 'NaN' }, { map_idx: '3' }, { map_idx: '-1' }]) {
    error(await app.post(authenticated(login, 'game_entryfee', { ...fields, ...extra })), '4000');
  }
  success(await app.post(authenticated(login, 'game_entryfee', fields)));
  error(await app.post(authenticated(login, 'game_entryfee', { ...fields, mode: '2' })), '4003');
  for (const extra of [{ win: '0' }, { win: '4' }, { battle_rank: '1' }, { entry_user_cnt: '2' }]) {
    error(await app.post(authenticated(login, 'game_singleresult', { ...fields, ...extra })), '4000');
  }
  for (const extra of [{ mode: '2' }, { map_idx: '1' }, { play_char_id: '201002' }]) {
    error(await app.post(authenticated(login, 'game_singleresult', { ...fields, ...extra })), '4003');
  }
  error(await app.post(authenticated(other, 'game_singleresult', fields)), '4003');
  assert.deepEqual(success(await app.post(authenticated(login, 'check_lobby'))), before);
  const unfinished = await app.post(guest());
  error(await app.post(authenticated(unfinished, 'game_entryfee', battleFields())), '4003');
});

test('chest probability cutoffs follow the exact table weights', async (t) => {
  const app = await start();
  t.after(() => app.close());
  let roll = 0;
  t.mock.method(crypto, 'randomInt', (maximum) => {
    assert.equal(maximum, 10000);
    return roll;
  });
  for (const mode of [1, 2]) {
    for (const value of [0, 8999, 9000, 9999]) {
      const login = await battleGuest(app);
      roll = value;
      const result = await play(app, login, battleFields(mode));
      assert.equal(result.chestReceive, '1');
      assert.equal(result.chestGrade, value < 9000 ? '2' : '3');
      const lobby = success(await app.post(authenticated(login, 'check_lobby')));
      assert.equal(lobby.chest_info[3].chest_id, value < 9000 ? '304001' : '304002');
    }
    for (const win of ['2', '3']) {
      const login = await battleGuest(app);
      roll = 0;
      const result = await play(app, login, battleFields(mode, { win }));
      const row = table('IngameReward').find((reward) => reward.IngameModeID === mode
        && reward.IngameResult === Number(win));
      assert.equal(result.accExp, String(row.GetExp));
      assert.equal(result.winGold, String(row.GetBonusGold));
      assert.equal(result.chestReceive, '0');
      assert.equal(result.chestGrade, '0');
    }
  }
  for (const value of [9499, 9500]) {
    const f = await progressionFixture(t);
    f.edit((state) => { state.user_info.jewel = '5'; });
    roll = value;
    const fields = battleFields(3);
    success(await f.post('game_entryfee', fields));
    const result = success(await f.post('game_singleresult', fields));
    assert.equal(result.chestGrade, value < 9500 ? '2' : '3');
  }
  for (const value of [4999, 5000]) {
    const f = await progressionFixture(t);
    f.edit((state) => { state.user_info.jewel = '5'; });
    roll = value;
    const fields = battleFields(3, { battle_rank: '3' });
    success(await f.post('game_entryfee', fields));
    const result = success(await f.post('game_singleresult', fields));
    assert.equal(result.chestReceive, value < 5000 ? '1' : '0');
    assert.equal(result.chestGrade, value < 5000 ? '2' : '0');
  }
});

test('battle entry and results are atomic and replay-safe across SQLite reopen', async (t) => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'hero-pocket-battles-'));
  const databasePath = path.join(directory, 'game.sqlite');
  let app = await start(databasePath);
  const db = new DatabaseSync(databasePath);
  t.after(async () => {
    db.close();
    await app.close();
    fs.rmSync(directory, { recursive: true });
  });
  const login = await battleGuest(app);
  const funded = JSON.parse(db.prepare('SELECT state_json FROM accounts WHERE gsn = ?').get(Number(login.data.gsn)).state_json);
  funded.user_info.jewel = '5';
  db.prepare('UPDATE accounts SET state_json = ? WHERE gsn = ?').run(JSON.stringify(funded), Number(login.data.gsn));
  const fields = battleFields(3);
  const before = success(await app.post(authenticated(login, 'check_lobby')));
  db.exec(`CREATE TRIGGER reject_battle_entry BEFORE INSERT ON battles
    BEGIN SELECT RAISE(ABORT, 'Test-only entry failure'); END`);
  async function expectDatabaseFailure(pg) {
    const response = await fetch(`${app.baseUrl}/mph`, {
      method: 'POST', body: new URLSearchParams(authenticated(login, pg, fields)),
    });
    assert.equal(response.status, 500);
    error(await response.json(), '5000');
  }
  await expectDatabaseFailure('game_entryfee');
  assert.deepEqual(success(await app.post(authenticated(login, 'check_lobby'))), before);
  db.exec('DROP TRIGGER reject_battle_entry');
  const entry = success(await app.post(authenticated(login, 'game_entryfee', fields)));
  const afterEntry = success(await app.post(authenticated(login, 'check_lobby')));
  db.exec(`CREATE TRIGGER reject_battle_result BEFORE UPDATE OF result_json ON battles
    BEGIN SELECT RAISE(ABORT, 'Test-only result failure'); END`);
  await expectDatabaseFailure('game_singleresult');
  assert.deepEqual(success(await app.post(authenticated(login, 'check_lobby'))), afterEntry);
  assert.equal(db.prepare('SELECT result_json FROM battles').get().result_json, null);
  db.exec('DROP TRIGGER reject_battle_result');
  await app.close();
  app = await start(databasePath);
  assert.deepEqual(success(await app.post(authenticated(login, 'game_entryfee', fields))), entry);
  const result = success(await app.post(authenticated(login, 'game_singleresult', fields)));
  const afterResult = success(await app.post(authenticated(login, 'check_lobby')));
  await app.close();
  app = await start(databasePath);
  assert.deepEqual(success(await app.post(authenticated(login, 'game_singleresult', fields))), result);
  assert.deepEqual(success(await app.post(authenticated(login, 'check_lobby'))), afterResult);

  const state = JSON.parse(db.prepare('SELECT state_json FROM accounts').get().state_json);
  state.user_info.exp = '49989';
  state.user_info.level = '99';
  state.battle_mode[0].bonusGold = '50';
  state.battle_mode[0].init_time = '20000101000000';
  db.prepare('UPDATE accounts SET state_json = ?').run(JSON.stringify(state));
  const maxed = await play(app, login, battleFields(1));
  assert.equal(maxed.accExp, '49990');
  assert.equal(maxed.winGold, '6', 'Expired mode budget refreshes even without a lobby request');
  const atMax = success(await app.post(authenticated(login, 'check_lobby')));
  assert.equal(atMax.user_info.level, '100');
  assert.equal(Number(atMax.user_info.jewel), Number(afterResult.user_info.jewel) + 2, 'Reaching maximum level grants 2 jewels once');
  await play(app, login, battleFields(1));
  const stillMax = success(await app.post(authenticated(login, 'check_lobby')));
  assert.equal(stillMax.user_info.exp, '49990');
  assert.equal(stillMax.user_info.jewel, atMax.user_info.jewel, 'Max-level reward cannot be granted twice');
});
