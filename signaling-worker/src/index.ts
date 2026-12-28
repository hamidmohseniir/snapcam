export interface Env {
  SIGNALING_ROOM: DurableObjectNamespace;
}

export class SignalingRoom implements DurableObject {
  private sessions: Set<WebSocket> = new Set();

  constructor(private readonly state: DurableObjectState) {}

  async fetch(request: Request): Promise<Response> {
    if (request.headers.get("Upgrade") !== "websocket") {
      return new Response("Expected WebSocket upgrade", { status: 426 });
    }

    if (this.sessions.size >= 2) {
      return new Response("Room is full", { status: 409 });
    }
    const pair = new WebSocketPair();
    const [client, server] = Object.values(pair);
    server.accept();
    this.sessions.add(server);

    server.addEventListener("message", (event) => {
      const data = typeof event.data === "string" ? event.data : "";
      if (!data || data.length > 65536) return;
      for (const peer of this.sessions) {
        if (peer !== server && peer.readyState === WebSocket.OPEN) {
          peer.send(data);
        }
      }
    });

    const cleanup = () => {
      this.sessions.delete(server);
      try {
        server.close();
      } catch {
        // ignore
      }
    };
    server.addEventListener("close", cleanup);
    server.addEventListener("error", cleanup);

    return new Response(null, { status: 101, webSocket: client });
  }
}

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    const url = new URL(request.url);
    if (url.pathname === "/health") {
      return Response.json({ ok: true, service: "snapcam-signaling" });
    }
    if (url.pathname === "/ws") {
      const room = (url.searchParams.get("room") ?? "").trim().toUpperCase();
      if (!room || room.length > 32) {
        return new Response("Missing or invalid room code", { status: 400 });
      }
      const id = env.SIGNALING_ROOM.idFromName(room);
      return env.SIGNALING_ROOM.get(id).fetch(request);
    }
    return new Response("SnapCam Signaling Worker", { status: 200 });
  },
};
