const crypto = require('node:crypto');

function createGooglePlayStore({ env = process.env } = {}) {
  const packageName = env.GOOGLE_PLAY_PACKAGE_NAME;
  if (!packageName || !env.GOOGLE_PLAY_LICENSE_KEY) return { configured: false };
  const key = crypto.createPublicKey({
    key: Buffer.from(env.GOOGLE_PLAY_LICENSE_KEY, 'base64'), format: 'der', type: 'spki',
  });
  if (key.asymmetricKeyType !== 'rsa') throw new Error('Google Play requires an RSA licensing public key.');
  return {
    configured: true,
    verify(receipt, token, sku, accountId) {
      const envelope = JSON.parse(receipt);
      if (envelope.Store !== 'GooglePlay') throw new Error('Wrong receipt store.');
      const { json, signature } = JSON.parse(envelope.Payload);
      // Play signs the original JSON string, not a reserialized object or the Unity wrapper.
      if (typeof json !== 'string' || typeof signature !== 'string'
        || !crypto.verify('RSA-SHA1', Buffer.from(json), key, Buffer.from(signature, 'base64'))) {
        throw new Error('Invalid Google Play signature.');
      }
      const p = JSON.parse(json);
      const products = p.productIds ?? [p.productId];
      if (p.packageName !== packageName || p.purchaseState !== 0 || p.obfuscatedAccountId !== accountId
        || (p.purchaseToken ?? p.token) !== token || !Array.isArray(products)
        || products.length !== 1 || products[0] !== sku) {
        throw new Error('Google Play receipt does not match this purchase.');
      }
      return p.quantity === undefined ? 1 : p.quantity;
    },
  };
}

module.exports = { createGooglePlayStore };
