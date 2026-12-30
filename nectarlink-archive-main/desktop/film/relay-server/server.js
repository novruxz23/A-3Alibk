const http = require('http');
const { WebSocketServer } = require('ws');

const PORT = process.env.PORT || 8080;

// Basit HTTP yanıtı (Render / Railway / Fly.io sağlık kontrolü için)
const server = http.createServer((req, res) => {
  res.writeHead(200, { 'Content-Type': 'text/plain; charset=utf-8' });
  res.end('Film Gecesi Relay Calisiyor');
});

// perMessageDeflate: false -> sıfır sıkıştırma gecikmesi (fare için en düşük ms)
const wss = new WebSocketServer({ server, perMessageDeflate: false });

const rooms = new Map(); // roomCode -> { host: ws|null, client: ws|null }

function getRoom(code) {
  let r = rooms.get(code);
  if (!r) {
    r = { host: null, client: null };
    rooms.set(code, r);
  }
  return r;
}

function sendSafe(ws, msg) {
  if (ws && ws.readyState === 1) {
    try { ws.send(msg); } catch (_) {}
  }
}

function cleanupSocket(ws) {
  const code = ws._roomCode;
  if (!code) return;
  const r = rooms.get(code);
  if (!r) return;

  if (ws._role === 'host' && r.host === ws) {
    r.host = null;
    sendSafe(r.client, 'PEER_LEFT');
  } else if (ws._role === 'client' && r.client === ws) {
    r.client = null;
    sendSafe(r.host, 'PEER_LEFT');
  }

  if (!r.host && !r.client) rooms.delete(code);
}

wss.on('connection', (ws, req) => {
  // Nagle algoritmasını kapat: küçük fare paketleri beklemeden gitsin
  try { req.socket.setNoDelay(true); } catch (_) {}

  ws._isAlive = true;
  ws.on('pong', () => { ws._isAlive = true; });

  ws.on('message', (data, isBinary) => {
    const msg = isBinary ? data.toString('utf8') : String(data);

    // Oda kurma / katılma (ilk el sıkışma)
    if (!ws._role) {
      if (msg.startsWith('HOST|')) {
        const code = msg.slice(5).trim().toUpperCase();
        if (!code) { sendSafe(ws, 'ERR|Gecersiz oda kodu'); return; }
        const r = getRoom(code);
        if (r.host && r.host !== ws) {
          try { r.host.close(); } catch (_) {}
        }
        r.host = ws;
        ws._role = 'host';
        ws._roomCode = code;
        if (r.client && r.client.readyState === 1) {
          sendSafe(r.host, 'PAIRED');
          sendSafe(r.client, 'PAIRED');
        } else {
          sendSafe(ws, 'WAIT|' + code);
        }
        return;
      }

      if (msg.startsWith('JOIN|')) {
        const code = msg.slice(5).trim().toUpperCase();
        if (!code) { sendSafe(ws, 'ERR|Gecersiz oda kodu'); return; }
        const r = getRoom(code);
        if (r.client && r.client !== ws) {
          try { r.client.close(); } catch (_) {}
        }
        r.client = ws;
        ws._role = 'client';
        ws._roomCode = code;
        if (r.host && r.host.readyState === 1) {
          sendSafe(r.host, 'PAIRED');
          sendSafe(r.client, 'PAIRED');
        } else {
          sendSafe(ws, 'WAIT_HOST|' + code);
        }
        return;
      }
      return;
    }

    // Eşleşmiş odada aktarım
    const r = rooms.get(ws._roomCode);
    if (!r) return;

    if (ws._role === 'host') {
      // 1. PC -> 2. PC: tüm link ve fare/klavye komutları anında aktarılır
      sendSafe(r.client, msg);
    } else if (ws._role === 'client' && /^(M|D|U|W|K|V|S|P|Q|R)\|/.test(msg)) {
      // 2. PC -> 1. PC: yalnızca fare/klavye (kontrol ondayken), video olayları ve saat ölçümü.
      // Link değiştirme (NAV/SYNC/HOME) hâlâ yalnızca 1. PC'de.
      sendSafe(r.host, msg);
    }
  });

  ws.on('close', () => cleanupSocket(ws));
  ws.on('error', () => cleanupSocket(ws));
});

// Bağlantının uyuyup kopmaması için 25 saniyede bir ping
const pingTimer = setInterval(() => {
  wss.clients.forEach((ws) => {
    if (ws._isAlive === false) {
      cleanupSocket(ws);
      return ws.terminate();
    }
    ws._isAlive = false;
    try { ws.ping(); } catch (_) {}
  });
}, 25000);

wss.on('close', () => clearInterval(pingTimer));

server.listen(PORT, '0.0.0.0', () => {
  console.log(`Film Gecesi Relay dinleniyor: port ${PORT}`);
});
