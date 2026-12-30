type Handler = (payload: Record<string, unknown>) => void;
export type RealtimeStatus = 'connecting' | 'connected' | 'reconnecting' | 'disconnected';

type NegotiateResponse = {
  connectionToken?: string;
  connectionId?: string;
};

const recordSeparator = String.fromCharCode(0x1e);

export class AuctionRealtimeClient {
  private socket: WebSocket | null = null;
  private handlers = new Map<string, Set<Handler>>();
  private stopped = false;
  private reconnectTimer: number | null = null;
  private pingTimer: number | null = null;
  private invocation = 0;
  private auctionId = '';
  private statusHandlers = new Set<(status: RealtimeStatus) => void>();

  constructor(private readonly token?: string) {}

  on(eventName: string, handler: Handler): () => void {
    const items = this.handlers.get(eventName) ?? new Set<Handler>();
    items.add(handler);
    this.handlers.set(eventName, items);
    return () => items.delete(handler);
  }

  onStatus(handler: (status: RealtimeStatus) => void): () => void {
    this.statusHandlers.add(handler);
    return () => this.statusHandlers.delete(handler);
  }

  async start(auctionId: string): Promise<void> {
    this.auctionId = auctionId;
    this.stopped = false;
    await this.connect();
  }

  stop(): void {
    this.stopped = true;
    if (this.reconnectTimer !== null) window.clearTimeout(this.reconnectTimer);
    if (this.pingTimer !== null) window.clearInterval(this.pingTimer);
    this.reconnectTimer = null;
    this.pingTimer = null;
    if (this.socket && this.socket.readyState <= WebSocket.OPEN) this.socket.close();
    this.socket = null;
    this.emitStatus('disconnected');
  }

  private async connect(): Promise<void> {
    this.emitStatus(this.socket ? 'reconnecting' : 'connecting');
    try {
      const headers: Record<string, string> = {};
      if (this.token) headers.Authorization = `Bearer ${this.token}`;
      const response = await fetch('/api/biddingHub/negotiate?negotiateVersion=1', { method: 'POST', headers });
      if (!response.ok) throw new Error(`Negotiate failed: ${response.status}`);
      const data = await response.json() as NegotiateResponse;
      const connectionToken = data.connectionToken ?? data.connectionId;
      if (!connectionToken) throw new Error('Missing SignalR connection token');

      const protocol = window.location.protocol === 'https:' ? 'wss:' : 'ws:';
      const query = new URLSearchParams({ id: connectionToken });
      if (this.token) query.set('access_token', this.token);
      const socket = new WebSocket(`${protocol}//${window.location.host}/api/biddingHub?${query.toString()}`);
      this.socket = socket;

      socket.onopen = () => {
        socket.send(`${JSON.stringify({ protocol: 'json', version: 1 })}${recordSeparator}`);
      };

      socket.onmessage = (event) => this.handleMessages(String(event.data));
      socket.onerror = () => socket.close();
      socket.onclose = () => {
        if (this.pingTimer !== null) window.clearInterval(this.pingTimer);
        this.pingTimer = null;
        if (!this.stopped) {
          this.emitStatus('reconnecting');
          this.scheduleReconnect();
        }
      };
    } catch {
      if (!this.stopped) {
        this.emitStatus('reconnecting');
        this.scheduleReconnect();
      }
    }
  }

  private handleMessages(raw: string): void {
    for (const part of raw.split(recordSeparator)) {
      if (!part.trim()) continue;
      let message: Record<string, unknown>;
      try {
        message = JSON.parse(part) as Record<string, unknown>;
      } catch {
        continue;
      }

      if (Object.keys(message).length === 0) {
        this.joinAuction();
        this.emitStatus('connected');
        if (this.pingTimer !== null) window.clearInterval(this.pingTimer);
        this.pingTimer = window.setInterval(() => {
          if (this.socket?.readyState === WebSocket.OPEN) this.socket.send(`${JSON.stringify({ type: 6 })}${recordSeparator}`);
        }, 12_000);
        continue;
      }

      if (message.type === 1 && typeof message.target === 'string') {
        const args = Array.isArray(message.arguments) ? message.arguments : [];
        const payload = (args[0] ?? {}) as Record<string, unknown>;
        this.handlers.get(message.target)?.forEach((handler) => handler(payload));
      }

      if (message.type === 7 && this.socket) this.socket.close();
    }
  }

  private joinAuction(): void {
    if (!this.auctionId || this.socket?.readyState !== WebSocket.OPEN) return;
    this.invocation += 1;
    this.socket.send(`${JSON.stringify({
      type: 1,
      invocationId: String(this.invocation),
      target: 'JoinAuction',
      arguments: [this.auctionId]
    })}${recordSeparator}`);
  }

  private scheduleReconnect(): void {
    if (this.reconnectTimer !== null) return;
    this.reconnectTimer = window.setTimeout(() => {
      this.reconnectTimer = null;
      void this.connect();
    }, 2500);
  }

  private emitStatus(status: RealtimeStatus): void {
    this.statusHandlers.forEach((handler) => handler(status));
  }
}
