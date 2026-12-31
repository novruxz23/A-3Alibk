// Film Gecesi relay - Cloudflare Worker + Durable Object (Room)
// Eski worker ile ayni yapi (ROOMS baglantisi, Room sinifi, hibernation). Tek fark:
// 2. PC (client) -> 1. PC (host) yonu acildi, yalniz M D U W K V S P Q R mesajlari gecer (R: kamera sinyali).
import { DurableObject } from "cloudflare:workers";

export default {
  async fetch(request, env) {
    const upgrade = request.headers.get("Upgrade");
    if (!upgrade || upgrade.toLowerCase() !== "websocket") {
      return new Response("Film Gecesi Relay Calisiyor", { status: 200 });
    }
    const id = env.ROOMS.idFromName("global-lobby");
    return env.ROOMS.get(id).fetch(request);
  },
};

const CLIENT_ALLOWED = /^(M|D|U|W|K|V|S|P|Q|R)\|/;

export class Room extends DurableObject {
  constructor(ctx, env) {
    super(ctx, env);
    this.ctx = ctx;
  }

  async fetch() {
    const pair = new WebSocketPair();
    const [client, server] = Object.values(pair);
    this.ctx.acceptWebSocket(server);
    server.serializeAttachment({ role: null, code: null });
    return new Response(null, { status: 101, webSocket: client });
  }

  getPeers(code) {
    let host = null, client = null;
    for (const ws of this.ctx.getWebSockets()) {
      const meta = ws.deserializeAttachment() || {};
      if (meta.code !== code) continue;
      if (meta.role === "host") host = ws;
      else if (meta.role === "client") client = ws;
    }
    return { host, client };
  }

  sendSafe(ws, msg) {
    if (!ws) return;
    try { ws.send(msg); } catch (_) {}
  }

  webSocketMessage(ws, message) {
    const msg = typeof message === "string" ? message : new TextDecoder().decode(message);
    const meta = ws.deserializeAttachment() || { role: null, code: null };

    if (!meta.role) {
      if (msg.startsWith("HOST|")) {
        const code = msg.slice(5).trim().toUpperCase();
        if (!code) { this.sendSafe(ws, "ERR|Gecersiz oda kodu"); return; }
        const { host: oldHost, client } = this.getPeers(code);
        if (oldHost && oldHost !== ws) { try { oldHost.close(1000, "Replaced"); } catch (_) {} }
        ws.serializeAttachment({ role: "host", code });
        if (client) { this.sendSafe(ws, "PAIRED"); this.sendSafe(client, "PAIRED"); }
        else this.sendSafe(ws, "WAIT|" + code);
        return;
      }
      if (msg.startsWith("JOIN|")) {
        const code = msg.slice(5).trim().toUpperCase();
        if (!code) { this.sendSafe(ws, "ERR|Gecersiz oda kodu"); return; }
        const { host, client: oldClient } = this.getPeers(code);
        if (oldClient && oldClient !== ws) { try { oldClient.close(1000, "Replaced"); } catch (_) {} }
        ws.serializeAttachment({ role: "client", code });
        if (host) { this.sendSafe(host, "PAIRED"); this.sendSafe(ws, "PAIRED"); }
        else this.sendSafe(ws, "WAIT_HOST|" + code);
        return;
      }
      return;
    }

    if (meta.role === "host") {
      const { client } = this.getPeers(meta.code);
      this.sendSafe(client, msg);
    } else if (meta.role === "client" && CLIENT_ALLOWED.test(msg)) {
      // YENI: 2. PC -> 1. PC (fare/klavye kontrol devri, video olaylari, saat olcumu)
      const { host } = this.getPeers(meta.code);
      this.sendSafe(host, msg);
    }
  }

  webSocketClose(ws) { this.notifyLeft(ws); }
  webSocketError(ws) { this.notifyLeft(ws); }

  notifyLeft(ws) {
    const meta = ws.deserializeAttachment() || {};
    if (!meta.code) return;
    const { host, client } = this.getPeers(meta.code);
    if (meta.role === "host" && client && client !== ws) this.sendSafe(client, "PEER_LEFT");
    else if (meta.role === "client" && host && host !== ws) this.sendSafe(host, "PEER_LEFT");
  }
}
