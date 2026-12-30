using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;

namespace FilmTarayici;

/// <summary>
/// WebSocket relay sunucusu üzerinden iki PC arasındaki düşük gecikmeli bağlantı.
/// Güvenilir komutlar (NAV/SYNC/HOME/tıklama/tekerlek/klavye) kuyruktan,
/// anlık fare hareketleri (M|) ise yalnızca en güncel konum (coalescing) ile gecikmesiz gönderilir.
/// </summary>
class SyncNet
{
    ClientWebSocket? ws;
    CancellationTokenSource? cts;
    ConcurrentQueue<string>? sendQueue;
    readonly AutoResetEvent sendSignal = new(false);
    string? pendingMove;
    long sendSeq;
    long lastRecvSeq;
    int gen;

    public event Action<string>? Received;
    public event Action<string>? FastMove;
    public event Action<string>? Status;
    public bool Connected => ws != null && ws.State == WebSocketState.Open;

    public static string NormalizeUrl(string raw)
    {
        var s = raw.Trim().TrimEnd('/');
        if (s.Length == 0) return "";
        if (s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return "wss://" + s[8..];
        if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return "ws://" + s[7..];
        if (s.StartsWith("wss://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("ws://", StringComparison.OrdinalIgnoreCase)) return s;
        // IP veya localhost:port ise ws://, alan adıysa wss://
        if (s.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) ||
            char.IsDigit(s[0]))
            return "ws://" + s;
        return "wss://" + s;
    }

    public async Task ConnectRelay(string serverUrl, string roomCode, bool isHost)
    {
        Close();
        int g = gen;
        var norm = NormalizeUrl(serverUrl);
        var code = roomCode.Trim().ToUpperInvariant();
        if (norm.Length == 0) throw new ArgumentException("Sunucu adresini yaz.");
        if (code.Length == 0) throw new ArgumentException("Oda kodunu yaz.");

        var sock = new ClientWebSocket();
        sock.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        var tokenSource = new CancellationTokenSource();
        ws = sock;
        cts = tokenSource;
        Interlocked.Exchange(ref sendSeq, 0);
        Interlocked.Exchange(ref lastRecvSeq, 0);
        pendingMove = null;

        Status?.Invoke("Sunucuya bağlanılıyor...");
        await sock.ConnectAsync(new Uri(norm), tokenSource.Token);
        if (g != gen) { sock.Dispose(); return; }

        var q = new ConcurrentQueue<string>();
        sendQueue = q;

        // Gönderici döngü: önce komutlar, ardından yalnızca en güncel fare hareketi
        _ = Task.Run(async () =>
        {
            var ct = tokenSource.Token;
            try
            {
                while (g == gen && sock.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    bool sent = false;
                    while (q.TryDequeue(out var msg))
                    {
                        var bytes = Encoding.UTF8.GetBytes(msg);
                        await sock.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
                        sent = true;
                    }
                    var mv = Interlocked.Exchange(ref pendingMove, null);
                    if (mv != null)
                    {
                        var bytes = Encoding.UTF8.GetBytes(mv);
                        await sock.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
                        sent = true;
                    }
                    if (!sent)
                        await Task.Run(() => sendSignal.WaitOne(10), ct);
                }
            }
            catch { }
        });

        // El sıkışma: HOST|kod veya JOIN|kod
        Send((isHost ? "HOST|" : "JOIN|") + code);

        // Alıcı döngü
        _ = Task.Run(async () =>
        {
            var buf = new byte[8192];
            var sb = new StringBuilder();
            var ct = tokenSource.Token;
            try
            {
                while (g == gen && sock.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    sb.Clear();
                    WebSocketReceiveResult res;
                    do
                    {
                        res = await sock.ReceiveAsync(buf, ct);
                        if (res.MessageType == WebSocketMessageType.Close)
                        {
                            if (g == gen) Status?.Invoke("Bağlantı koptu");
                            return;
                        }
                        sb.Append(Encoding.UTF8.GetString(buf, 0, res.Count));
                    } while (!res.EndOfMessage);

                    var line = sb.ToString();
                    if (line == "PAIRED") { Status?.Invoke("Bağlandı ✔"); continue; }
                    if (line.StartsWith("WAIT|")) { Status?.Invoke($"Oda hazır ({code}) – 2. PC bekleniyor..."); continue; }
                    if (line.StartsWith("WAIT_HOST|")) { Status?.Invoke($"Oda ({code}) – 1. PC bekleniyor..."); continue; }
                    if (line == "PEER_LEFT") { Status?.Invoke("Bağlantı koptu (karşı taraf ayrıldı)"); continue; }
                    if (line.StartsWith("ERR|")) { Status?.Invoke("Hata: " + line[4..]); continue; }
                    if (line.StartsWith("M|")) { HandleMovePacket(line); continue; }

                    Received?.Invoke(line);
                }
            }
            catch { }
            if (g == gen) Status?.Invoke("Bağlantı koptu");
        });
    }

    void HandleMovePacket(string line)
    {
        // Format: M|seq|nx|ny|mask
        int p1 = line.IndexOf('|');
        if (p1 < 0) return;
        int p2 = line.IndexOf('|', p1 + 1);
        if (p2 < 0) return;
        if (long.TryParse(line.AsSpan(p1 + 1, p2 - p1 - 1), out var seq))
        {
            long prev = Interlocked.Read(ref lastRecvSeq);
            if (seq <= prev) return;
            Interlocked.Exchange(ref lastRecvSeq, seq);
            FastMove?.Invoke(line[(p2 + 1)..]);
        }
    }

    /// <summary>Anlık fare hareketini yalnızca en güncel konumu tutarak (sıra no ile) gönderir.</summary>
    public void SendMove(string coordsAndMask)
    {
        if (sendQueue == null) return;
        long seq = Interlocked.Increment(ref sendSeq);
        Interlocked.Exchange(ref pendingMove, $"M|{seq}|{coordsAndMask}");
        try { sendSignal.Set(); } catch { }
    }

    public void Send(string msg)
    {
        var q = sendQueue;
        if (q == null) return;
        q.Enqueue(msg.Replace("\n", " ").Replace("\r", ""));
        try { sendSignal.Set(); } catch { }
    }

    public void Close()
    {
        gen++;
        pendingMove = null;
        try { sendSignal.Set(); } catch { }
        try { cts?.Cancel(); } catch { }
        try { ws?.Dispose(); } catch { }
        try { cts?.Dispose(); } catch { }
        ws = null; cts = null; sendQueue = null;
    }
}
