using System.Globalization;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace FilmTarayici;

/// <summary>
/// İki PC'nin saati birbirinden farklı olabilir. Burada internet saatinden (SNTP) kendi sapmamızı ölçeriz;
/// "şu anda başlat" komutu bu ortak saatle verilir, böylece ikisi de AYNI saniyede başlar.
/// Ulaşılamazsa sapma 0 kalır (Windows saati kullanılır).
/// </summary>
static class Clock
{
    static double offsetMs;
    public static bool Synced { get; private set; }
    public static double OffsetMs => Volatile.Read(ref offsetMs);   // gerçek saat - yerel saat

    static double LocalMs() => (DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds;
    /// <summary>Ortak (düzeltilmiş) zaman, Unix ms.</summary>
    public static double NowMs() => LocalMs() + OffsetMs;

    static double Ts(byte[] b, int o)
    {
        ulong sec = ((ulong)b[o] << 24) | ((ulong)b[o + 1] << 16) | ((ulong)b[o + 2] << 8) | b[o + 3];
        ulong frac = ((ulong)b[o + 4] << 24) | ((ulong)b[o + 5] << 16) | ((ulong)b[o + 6] << 8) | b[o + 7];
        return ((double)sec - 2208988800.0) * 1000.0 + frac / 4294967296.0 * 1000.0;
    }

    /// <summary>Önce internet saat sunucusu (UDP 123); ağ UDP'yi kapatmışsa Cloudflare'in HTTPS saat adresine geçer.</summary>
    public static async Task Sync()
    {
        await Sync(new[] { "time.cloudflare.com", "time.windows.com", "pool.ntp.org" }, 123);
        if (!Synced)
            await SyncHttp(new[] { "https://www.cloudflare.com/cdn-cgi/trace", "https://1.1.1.1/cdn-cgi/trace" });
    }

    /// <summary>"cdn-cgi/trace" cevabındaki "ts=1766073600.123" satırından saat sapmasını (gidiş-dönüş süresi düşülerek) ölçer.</summary>
    public static async Task SyncHttp(string[] urls)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        foreach (var url in urls)
        {
            try
            {
                double bestRtt = double.MaxValue, bestOff = 0;
                for (int i = 0; i < 6; i++)   // ilk istek TLS kurulumu yüzünden yavaş olur; en kısa gidiş-dönüşü seçeriz
                {
                    double t0 = LocalMs();
                    var body = await http.GetStringAsync(url);
                    double t3 = LocalMs();
                    var m = Regex.Match(body, @"(?m)^ts=(\d+(?:\.\d+)?)");
                    if (!m.Success) break;
                    double srv = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 1000.0;
                    double rtt = t3 - t0;
                    if (rtt < bestRtt) { bestRtt = rtt; bestOff = srv - (t0 + t3) / 2; }
                }
                if (bestRtt < double.MaxValue)
                {
                    Volatile.Write(ref offsetMs, bestOff);
                    Synced = true;
                    return;
                }
            }
            catch { }
        }
    }

    public static Task Sync(string[] hosts, int port) => SyncNtp(hosts, port);

    static async Task SyncNtp(string[] hosts, int port)
    {
        foreach (var host in hosts)
        {
            try
            {
                double bestRtt = double.MaxValue, bestOff = 0;
                for (int i = 0; i < 5; i++)
                {
                    using var cts = new CancellationTokenSource(1500);
                    using var udp = new UdpClient();
                    udp.Connect(host, port);
                    var req = new byte[48]; req[0] = 0x1B;               // SNTP istemci isteği
                    double t0 = LocalMs();
                    await udp.SendAsync(req, req.Length);
                    var res = await udp.ReceiveAsync(cts.Token);
                    double t3 = LocalMs();
                    var b = res.Buffer;
                    if (b.Length < 48) continue;
                    double t1 = Ts(b, 32), t2 = Ts(b, 40);
                    double rtt = (t3 - t0) - (t2 - t1);
                    if (rtt < bestRtt) { bestRtt = rtt; bestOff = ((t1 - t0) + (t2 - t3)) / 2; }
                }
                if (bestRtt < double.MaxValue)
                {
                    Volatile.Write(ref offsetMs, bestOff);
                    Synced = true;
                    return;
                }
            }
            catch { }
        }
    }
}
