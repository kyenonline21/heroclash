const { Server } = require('socket.io');
const { createMatchmaking } = require('./matchmaking.cjs');

function attachSocketServer(server, api, config, tables) {
  const io = new Server(server, {
    serveClient: false,
    transports: ['websocket'],
    connectTimeout: 10000,
    maxHttpBufferSize: 16384,
  });
  const players = new Map();
  const registerMatchmaking = createMatchmaking(io, api, config, tables);

  function publishCount() {
    console.log(`Socket.IO online: ${players.size}`);
    io.to('online').emit('ONLINE_COUNT', { count: players.size });
  }

  io.on('connection', (socket) => {
    function reject(code, message) {
      socket.emit('LOGIN_ERROR', { code, message });
      socket.disconnect(true);
    }

    let deadline = setTimeout(() => reject('4001', 'Socket login timed out.'), 10000);
    socket.on('disconnect', () => {
      clearTimeout(deadline);
      if (players.delete(socket.data.gsn)) {
        publishCount();
      }
    });

    socket.once('LOGIN', (fields) => {
      let session;
      try {
        session = api.authenticateSocket(fields ?? {});
      } catch (error) {
        if (error.code === '4000' || error.code === '4001' || error.code === '4260') {
          reject(error.code, error.message);
        } else {
          console.error('Socket login failed:', error);
          reject('5000', 'Socket login unavailable.');
        }
        return;
      }
      if (players.has(session.gsn)) {
        reject('4003', 'Account already connected.');
        return;
      }
      clearTimeout(deadline);
      deadline = setTimeout(() => reject('4001', 'Session expired.'), session.expiresAt - Date.now());
      socket.data.gsn = session.gsn;
      players.set(session.gsn, socket.id);
      socket.join('online');
      registerMatchmaking(socket);
      socket.emit('LOGIN', { result: 'success', gsn: session.gsn });
      publishCount();
    });
  });
  return io;
}

module.exports = { attachSocketServer };
