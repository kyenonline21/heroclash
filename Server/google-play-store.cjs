const fs = require('node:fs');
const crypto = require('node:crypto');

// Server-only OAuth service account. Never accept package name or credentials from the app.
function createGooglePlayStore({ env = process.env, fetchImpl = fetch } = {}) {
  const packageName = env.GOOGLE_PLAY_PACKAGE_NAME;
  const file = env.GOOGLE_APPLICATION_CREDENTIALS;
  if (!packageName || !file) return { configured: false };
  const credentials = JSON.parse(fs.readFileSync(file, 'utf8'));
  if (!credentials.client_email || !credentials.private_key || credentials.type !== 'service_account') {
    throw new Error('Google Play requires a service-account JSON key.');
  }
  const key = crypto.createPrivateKey(credentials.private_key);
  const tokenUrl = 'https://oauth2.googleapis.com/token';
  const encode = (obj) => Buffer.from(JSON.stringify(obj)).toString('base64url');
  let cached;
  async function accessToken() {
    const now = Math.floor(Date.now() / 1000);
    if (cached && cached.until > now + 60) return cached.token;
    const jwt = `${encode({ alg: 'RS256', typ: 'JWT' })}.${encode({
      iss: credentials.client_email, scope: 'https://www.googleapis.com/auth/androidpublisher',
      aud: tokenUrl, iat: now, exp: now + 3600,
    })}`;
    const signature = crypto.sign('RSA-SHA256', Buffer.from(jwt), key).toString('base64url');
    const response = await fetchImpl(tokenUrl, { method: 'POST', signal: AbortSignal.timeout(5000),
      body: new URLSearchParams({ grant_type: 'urn:ietf:params:oauth:grant-type:jwt-bearer', assertion: `${jwt}.${signature}` }),
    });
    if (!response.ok) throw new Error('Google Play OAuth failed.');
    const data = await response.json();
    if (!data.access_token) throw new Error('Missing Google OAuth token.');
    cached = { token: data.access_token, until: now + Number(data.expires_in) };
    return cached.token;
  }
  return {
    configured: true,
    async verify(token) {
      const url = `https://androidpublisher.googleapis.com/androidpublisher/v3/applications/${encodeURIComponent(packageName)}`
        + `/purchases/productsv2/tokens/${encodeURIComponent(token)}`;
      const response = await fetchImpl(url, { headers: { Authorization: `Bearer ${await accessToken()}` },
        signal: AbortSignal.timeout(5000) });
      if (!response.ok) throw new Error(`Google Play verification failed (${response.status}).`);
      return response.json();
    },
  };
}

module.exports = { createGooglePlayStore };
