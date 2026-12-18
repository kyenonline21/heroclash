const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');
const { createGameApi } = require('./game-api.cjs');
const { createMicrosoftStore } = require('./microsoft-store.cjs');
const { createAmazonStore } = require('./amazon-store.cjs');
const { createGooglePlayStore } = require('./google-play-store.cjs');

const devDatabase = path.join(__dirname, 'data', 'game-dev.sqlite');
const productionHost = 'heroclasharena.info';

function playerLimit(env, limit) {
  if (env.MAX_REAL_PLAYER != null && env.MAX_REAL_PLAYERS != null && env.MAX_REAL_PLAYER !== env.MAX_REAL_PLAYERS) {
    throw new Error('MAX_REAL_PLAYER and MAX_REAL_PLAYERS must agree.');
  }
  const maxRealPlayers = Number(env.MAX_REAL_PLAYERS ?? env.MAX_REAL_PLAYER ?? limit);
  if (!Number.isInteger(maxRealPlayers) || maxRealPlayers < 1 || maxRealPlayers > limit) {
    throw new Error(`MAX_REAL_PLAYERS must be an integer from 1 to ${limit}.`);
  }
  return maxRealPlayers;
}

function productionOptions(env = process.env) {
  if (env.MULTIPLAYER_ENABLED == null || env.MULTIPLAYER_ENABLED === 'false') return {};
  if (env.MULTIPLAYER_ENABLED !== 'true') throw new Error('MULTIPLAYER_ENABLED must be true or false.');
  if (env.NODE_ENV !== 'production') throw new Error('Production multiplayer requires NODE_ENV=production.');
  if (env.PUBLIC_API_URL && env.PUBLIC_API_URL !== `https://${productionHost}/mph`) {
    throw new Error(`Production multiplayer requires PUBLIC_API_URL=https://${productionHost}/mph.`);
  }
  return { productionMultiplayer: true, maxRealPlayers: playerLimit(env, 8) };
}

function developmentOptions(env = process.env) {
  const flag = env.MULTIPLAYER_ENABLED ?? 'false';
  const defensePreview = env.DEFENSE_PREVIEW ?? 'false';
  const royalePreview = env.BATTLE_ROYALE_PREVIEW ?? 'false';
  if (!['true', 'false'].includes(royalePreview)) {
    throw new Error('BATTLE_ROYALE_PREVIEW must be true or false.');
  }
  if (!['true', 'false'].includes(defensePreview)) {
    throw new Error('DEFENSE_PREVIEW must be true or false.');
  }
  if (!['true', 'false'].includes(flag)) {
    throw new Error('MULTIPLAYER_ENABLED must be true or false.');
  }
  return {
    databasePath: devDatabase,
    development: true,
    multiplayerEnabled: flag === 'true',
    defensePreview: defensePreview === 'true',
    royalePreview: royalePreview === 'true',
    maxRealPlayers: playerLimit(env, royalePreview === 'true' ? 8 : 6),
  };
}

function createBootstrapServer({
  development = false,
  stagingHttps = false,
  multiplayerEnabled: devMultiplayer = false,
  productionMultiplayer = false,
  defensePreview = false,
  royalePreview = false,
  maxRealPlayers = 6,
  databasePath = path.join(__dirname, 'data', 'game.sqlite'),
  monetizationConfig = development ? { products: [], privacyConfigured: false } : JSON.parse(fs.readFileSync(path.join(
    __dirname, '..', 'Assets', 'Resources', 'UwpMonetization.json'), 'utf8')),
  store = development ? null : createMicrosoftStore(),
  amazonStore = development ? null : createAmazonStore(),
  googleStore = development ? null : createGooglePlayStore(),
  callbackSecret = development ? null : process.env.VUNGLE_CALLBACK_SECRET,
} = {}) {
  if (stagingHttps && !development) throw new Error('HTTPS staging requires Development isolation.');
  if (development && productionMultiplayer) throw new Error('Production multiplayer cannot run in Development.');
  const multiplayerEnabled = development ? devMultiplayer : productionMultiplayer;
  const config = JSON.parse(fs.readFileSync(path.join(__dirname, 'bootstrap-config.json'), 'utf8'));
  const minAppVersion = development ? undefined : process.env.MIN_APP_VERSION ?? (productionMultiplayer ? '1.1.12' : undefined);
  if (minAppVersion !== undefined) config.version = minAppVersion;
  if (development) {
    if (databasePath !== ':memory:' && databasePath !== devDatabase) {
      throw new Error('Development cannot use the production database.');
    }
    const file = fs.lstatSync(databasePath, { throwIfNoEntry: false });
    if (file && (!file.isFile() || file.nlink !== 1)) {
      throw new Error('Development requires a separate SQLite file.');
    }
  }
  if (development || productionMultiplayer) {
    config.environment = productionMultiplayer ? 'production' : stagingHttps ? 'staging' : 'development';
    if (stagingHttps || productionMultiplayer) {
      config.host = productionMultiplayer ? productionHost : 'staging.heroclasharena.info';
      config.port = '443';
      config.api = `https://${config.host}/mph`;
      config.socket_url = `wss://${config.host}/socket.io/?EIO=4&transport=websocket`;
    } else {
      config.host = '127.0.0.1';
      config.port = '3100';
      config.api = 'http://127.0.0.1:3100/mph';
    }
    config.multiplayer_enabled = multiplayerEnabled;
    if (multiplayerEnabled) {
      config.private_rooms = true;
      config.player_profiles = true;
      config.friend_requests = true;
      config.friend_list = true;
      config.friend_presence = true;
      config.room_invites = true;
    }
    config.multiplayer_modes = multiplayerEnabled && (productionMultiplayer || defensePreview) ? [1, 2] : [1];
    config.battle_royale_preview = multiplayerEnabled && (productionMultiplayer || royalePreview);
    if (config.battle_royale_preview) config.multiplayer_modes.push(3);
    config.match_timeout = 10;
    config.max_real_players = maxRealPlayers;
    config.allow_bot_fill = maxRealPlayers !== 2;
  } else {
    config.api = process.env.PUBLIC_API_URL || config.api;
    config.host = process.env.PUBLIC_SOCKET_HOST || config.host;
    config.port = process.env.PUBLIC_SOCKET_PORT || config.port;
  }
  const tablesDirectory = path.join(__dirname, '..', 'Assets', 'Resources', 'jsonres');
  const routes = new Map();
  const tables = new Map();

  for (const [name, version] of Object.entries(config.tabledata)) {
    if (!/^[A-Za-z]+Table$/.test(name) || !Number.isSafeInteger(version) || version < 0) {
      throw new Error(`Invalid table name or version: ${name}`);
    }
    const filename = `JSON${name}.json`;
    const content = fs.readFileSync(path.join(tablesDirectory, filename));
    const rows = JSON.parse(content.toString('utf8'));
    if (!Array.isArray(rows)) {
      throw new Error(`Table must contain a JSON array: ${filename}`);
    }
    routes.set(`/${filename}`, content);
    tables.set(name, rows);
  }

  const weeklyRewardRows = JSON.parse(fs.readFileSync(
    path.join(tablesDirectory, 'JSONWeeklyRankingRewardTable.json'), 'utf8',
  ));
  if (!Array.isArray(weeklyRewardRows)) {
    throw new Error('WeeklyRankingRewardTable must contain a JSON array.');
  }
  tables.set('WeeklyRankingRewardTable', weeklyRewardRows);

  // The legacy Unity parser expects these nested objects as JSON strings.
  routes.set('/mph_config.json', Buffer.from(JSON.stringify({
    ...config,
    maintenance: JSON.stringify(config.maintenance),
    tabledata: JSON.stringify(config.tabledata),
  })));

  const api = createGameApi({ tables, databasePath, monetizationConfig, store, amazonStore, googleStore, callbackSecret,
    development, multiplayerEnabled, minAppVersion });
  const server = http.createServer(async (request, response) => {
    const pathname = new URL(request.url, 'http://localhost').pathname;
    let status = 200;
    let body;
    if (pathname === '/mph') {
      if (request.method !== 'POST') {
        status = 405;
        response.setHeader('Allow', 'POST');
        body = Buffer.from(JSON.stringify({ result: 'error', data: { code: '4000', message: 'Use POST for /mph.' } }));
      } else {
        const result = await api.handle(request);
        status = result.status;
        body = Buffer.from(JSON.stringify(result.body));
      }
    } else if (pathname === '/vungle/reward' && !development) {
      if (request.method !== 'GET') {
        status = 405;
        response.setHeader('Allow', 'GET');
        body = Buffer.from(JSON.stringify({ error: 'Use GET for the Vungle callback.' }));
      } else {
        const result = api.rewardCallback(new URL(request.url, 'http://localhost'));
        status = result.status;
        body = Buffer.from(JSON.stringify(result.body));
      }
    } else if (request.method !== 'GET' && request.method !== 'HEAD') {
      status = 405;
      response.setHeader('Allow', 'GET, HEAD');
      body = Buffer.from(JSON.stringify({ error: 'METHOD_NOT_ALLOWED' }));
    } else if (routes.has(pathname)) {
      body = routes.get(pathname);
    } else {
      status = 404;
      body = Buffer.from(JSON.stringify({ error: 'NOT_FOUND' }));
    }
    response.writeHead(status, {
      'Content-Type': 'application/json; charset=utf-8',
      'Content-Length': body.length,
      'Cache-Control': 'no-store',
    });
    response.end(request.method === 'HEAD' ? undefined : body);
    console.log(`${request.method} ${pathname} -> ${status}`);
  });
  server.requestTimeout = 15000;
  if (multiplayerEnabled) {
    const { attachSocketServer } = require('./multiplayer/socket-server.cjs');
    server.io = attachSocketServer(server, api, config, tables);
  }
  // Only after binding: a failed second start must not refund the live server's rooms.
  server.once('listening', api.recoverRoyaleEntries);
  server.on('close', () => api.close());
  return server;
}

if (require.main === module) {
  const development = process.argv.includes('--dev');
  const port = development ? 3100 : Number(process.env.PORT || 38500);
  const host = development ? '127.0.0.1' : process.env.HOST || '127.0.0.1';
  if (!Number.isInteger(port) || port < 1 || port > 65535) {
    throw new Error('PORT must be an integer between 1 and 65535.');
  }
  const server = createBootstrapServer(development ? developmentOptions() : productionOptions());
  server.on('error', (error) => {
    console.error('Bootstrap server failed:', error);
    process.exitCode = 1;
  });
  server.listen(port, host, () => {
    console.log(`Bootstrap server: http://${host}:${port}/mph_config.json`);
    if (development) {
      console.log('DEV only: game-dev.sqlite, payments disabled. Completed team matches grant Dev rewards.');
      console.log(server.io ? 'Socket.IO enabled: /socket.io/ (WebSocket, EIO=4).' : 'Socket.IO disabled.');
      return;
    }
    console.log('Config and tables are loaded at startup. Restart after editing them.');
    console.log('Database: Server/data/game.sqlite. Guest-only accounts.');
    console.log(server.io ? 'Production multiplayer: Team Jam, Defense, Battle Royale (WSS via Caddy).'
      : 'Production multiplayer disabled. Bot matchmaking only.');
    console.log('Bot battle entry fees and results are available.');
    console.log('Chest timers/opening and hero skill upgrades are available.');
    console.log('Total/weekly ranking is available; weekly reset: Monday 00:00 UTC+7.');
    console.log('Shop: daily cards, gold/chests for jewels, paid rerolls and daily gift (00:00 UTC).');
    console.log('Original tutorial, quest/achievement, chest and level-up jewel rewards are restored.');
    console.log('Daily quests reset at 00:00 UTC. BR fee/payouts stay unchanged.');
    console.log('League settlement and pending league/global Top 50 reward chests are available (Monday 00:00 UTC+7).');
    console.log('Mailbox: one welcome gift (100 gold + chest 304001), no fixed 5-jewel bonus; 7-day expiry.');
    console.log('UWP Store packs and Vungle rewards require UwpMonetization.json and server credentials; disabled until configured.');
    console.log('Gold Doubler and external accounts are NOT implemented.');
  });
}

module.exports = { createBootstrapServer, developmentOptions, productionOptions };
