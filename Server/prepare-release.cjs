const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const crypto = require('node:crypto');
const { execFileSync } = require('node:child_process');
const { DatabaseSync, backup } = require('node:sqlite');

process.umask(0o077);

function checkDatabase(db) {
  const checks = db.prepare('PRAGMA integrity_check').all();
  if (checks.length !== 1 || checks[0].integrity_check !== 'ok') throw new Error('SQLite integrity check failed.');
  if (db.prepare('PRAGMA foreign_key_check').get()) throw new Error('SQLite foreign key check failed.');
  return db.prepare('SELECT count(*) AS n FROM accounts').get().n;
}

async function snapshot(source, destination) {
  const db = new DatabaseSync(source, { readOnly: true });
  try {
    db.exec('PRAGMA busy_timeout = 5000');
    db.prepare('SELECT gsn FROM accounts LIMIT 1').get();
    await backup(db, destination, { rate: 128 });
  } finally {
    db.close();
  }
}

async function checksum(file) {
  const hash = crypto.createHash('sha256');
  for await (const chunk of fs.createReadStream(file)) hash.update(chunk);
  return hash.digest('hex');
}

async function saveRelease(root) {
  if (!root || !path.isAbsolute(root)) throw new Error('Supply the absolute deployed project root containing Server/ and Assets/.');
  root = fs.realpathSync(root);
  const server = path.join(root, 'Server');
  const source = path.join(server, 'data/game.sqlite');
  const resources = 'Assets/Resources';
  const tables = `${resources}/jsonres`;
  const files = ['Server/bootstrap-server.cjs', 'Server/game-api.cjs', 'Server/bootstrap-config.json',
    `${resources}/UwpMonetization.json`, ...fs.readdirSync(path.join(root, tables))
      .filter(name => /^JSON[A-Za-z]+Table\.json$/.test(name)).map(name => `${tables}/${name}`)];
  for (const name of ['monetization.cjs', 'microsoft-store.cjs', 'amazon-store.cjs', 'google-play-store.cjs',
    'package.json', 'package-lock.json']) {
    if (fs.existsSync(path.join(server, name))) files.push(`Server/${name}`);
  }
  if (fs.existsSync(path.join(server, 'multiplayer'))) {
    for (const name of fs.readdirSync(path.join(server, 'multiplayer'))) {
      if (/^[\w-]+\.cjs$/.test(name)) files.push(`Server/multiplayer/${name}`);
    }
  }
  if (!files.includes(`${tables}/JSONCharacterTable.json`)) throw new Error('Missing production game tables.');
  for (const name of [...files.map(file => path.join(root, file)), source]) {
    if (!fs.lstatSync(name).isFile() || fs.realpathSync(name) !== name) throw new Error(`Expected a regular, non-linked file: ${name}`);
  }
  const home = fs.realpathSync(os.homedir());
  if (home === root || home.startsWith(root + path.sep)) throw new Error('Backup location must be outside the deployed project.');
  const { bavail, bsize } = fs.statfsSync(home);
  const size = file => fs.statSync(file).size;
  const dbSize = size(source) + (fs.existsSync(source + '-wal') ? size(source + '-wal') : 0);
  const codeSize = files.reduce((n, file) => n + size(path.join(root, file)), 0);
  if (bavail * bsize < 3 * dbSize + 2 * codeSize + 128 * 1024 * 1024) throw new Error('Insufficient free space for backup and restore check.');
  const dir = fs.mkdtempSync(path.join(home, `heroclash-backup-${new Date().toISOString().replace(/[:.]/g, '-')}-`));
  console.log(`Source: ${source}\nBackup directory: ${dir}`);
  const copy = path.join(dir, 'game.sqlite');
  const restored = path.join(dir, 'restore-test.sqlite');
  const archive = path.join(dir, 'server.tar.gz');
  await snapshot(source, copy);
  await snapshot(copy, restored);
  const saved = new DatabaseSync(copy, { readOnly: true });
  const test = new DatabaseSync(restored, { readOnly: true });
  try {
    if (checkDatabase(saved) !== checkDatabase(test)) throw new Error('Restored account count differs.');
  } finally {
    saved.close();
    test.close();
  }
  fs.unlinkSync(restored);
  execFileSync('tar', ['-czf', archive, '-C', root, ...files]);
  const entries = execFileSync('tar', ['-tzf', archive], { encoding: 'utf8' }).trim().split('\n');
  if (!files.every(name => entries.includes(name))) throw new Error('Incomplete server archive.');
  const manifest = await Promise.all([copy, archive].map(async file => `${await checksum(file)}  ${path.basename(file)}\n`));
  fs.writeFileSync(path.join(dir, 'SHA256SUMS'), manifest.join(''));
  console.log(`BACKUP VERIFIED: ${dir}`);
}

async function stage() {
  const https = process.env.STAGING_HTTPS ?? 'false';
  if (!['true', 'false'].includes(https)) throw new Error('STAGING_HTTPS must be true or false.');
  const stagingHttps = https === 'true';
  if (process.getuid() === 0) throw new Error('Run staging as a non-root account in a separate extracted release directory.');
  if (!fs.existsSync(path.join(__dirname, '.staging-bundle')) || fs.existsSync(path.join(__dirname, 'data/game.sqlite'))) {
    throw new Error('Run stage only from the standalone staging bundle, never from the deployed project.');
  }
  const data = path.join(__dirname, 'data');
  fs.mkdirSync(data, { recursive: true });
  if (fs.realpathSync(data) !== data || fs.statSync(data).uid !== process.getuid()) throw new Error('Expected a private staging data directory.');
  const { createBootstrapServer, developmentOptions } = require('./bootstrap-server.cjs');
  const options = developmentOptions({
    MULTIPLAYER_ENABLED: 'true', DEFENSE_PREVIEW: 'true', BATTLE_ROYALE_PREVIEW: 'true',
  });
  const server = createBootstrapServer({ ...options, stagingHttps });
  await new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(3100, '127.0.0.1', resolve);
  });
  try {
    const url = 'http://127.0.0.1:3100/mph_config.json';
    const response = await fetch(url, { signal: AbortSignal.timeout(5000) });
    const config = await response.json();
    const expectedApi = stagingHttps ? 'https://staging.heroclasharena.info/mph' : 'http://127.0.0.1:3100/mph';
    if (!response.ok || config.environment !== (stagingHttps ? 'staging' : 'development') || config.api !== expectedApi
      || config.multiplayer_modes.join(',') !== '1,2,3' || !server.io) throw new Error('Unexpected staging config.');
    console.log(`STAGING READY: ${url}\nDatabase: ${data}/game-dev.sqlite\nPress Ctrl+C to stop.`);
  } catch (error) {
    await server.io.close();
    throw error;
  }
}

async function main() {
  const [, , command, root] = process.argv;
  if (command === 'backup' && process.argv.length === 4) return saveRelease(root);
  if (command === 'stage' && process.argv.length === 3) return stage();
  throw new Error('Usage: node Server/prepare-release.cjs backup /absolute/project/root | stage');
}

main().catch(error => {
  console.error('FAILED:', error.message);
  process.exitCode = 1;
});
