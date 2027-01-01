using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace FilmTarayici;

partial class MainForm : Form
{
    public static readonly string DataDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FilmTarayici");

    // Sunucu adresi arayüzde HİÇ görünmez; arka planda kullanılır.
    // Değiştirmek istersen: %LOCALAPPDATA%\FilmTarayici\server.txt dosyasına yaz (varsa o kullanılır).
    const string DefaultServer = "wss://film-relay.eliyevnovruz001.workers.dev";
    static readonly string ServerFile = Path.Combine(DataDir, "server.txt");

    const int BarHeightLogical = 56;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

    readonly WebView2 ui = new() { Dock = DockStyle.Fill };    // tüm arayüz (HTML) – ana ekran ve film sırasında üst şerit
    readonly WebView2 web = new() { Dock = DockStyle.Fill };   // film sayfası
    readonly SyncNet net = new();
    readonly WebView2 cam = new() { Bounds = new Rectangle(0, 0, 1, 1) };   // 2. PC'nin kamerası (WebRTC) — 1. PC'de köşede küçük pencere
    bool camOn, camLive, camHidden, camReady;           // camOn: 2. PC kamerayı açtı · camLive: 1. PC görüntü alıyor
    int camCorner;                                      // 0: sağ alt, 1: sol alt (1. PC seçer)
    bool barShown = true;                               // sinema modu: film oynarken üst şerit saklanır
    long barTouch;
    readonly System.Windows.Forms.Timer barTimer = new() { Interval = 250 };
    const int CamW = 240, CamH = 180, CamSelfW = 168, CamSelfH = 126;
    bool myReady, peerReady;                            // "Hazırım" onayı: ikisi de basınca geri sayım kendiliğinden başlar
    long lastHeart;
    readonly List<HeartP> hearts = new();               // ekranda uçan kalpler
    readonly System.Windows.Forms.Timer fxTimer = new() { Interval = 33 };
    readonly Random rng = new();
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);   // film sırasında ekran/uyku kapanmasın
    readonly CursorForm cur = new();
    readonly System.Windows.Forms.Timer vpTimer = new() { Interval = 1000 };
    readonly Stopwatch moveSw = Stopwatch.StartNew();
    readonly JsonSerializerOptions jopt = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    int role;                 // 0: seçilmedi, 1: 1. PC, 2: 2. PC
    string screen = "mode";   // mode | host | join
    string room = "", statusText = "", statusKind = "idle", hint = "";
    bool paired, viewShown, fullscreen, manualFs, connecting, uiReady, f11Held;
    string lastAnchorHref = ""; long lastAnchorTick;      // sayfada en son tıklanan gerçek bağlantı (reklam yönlendirme kontrolü için)
    string? allowNav;                                   // bizim kendi başlattığımız geçiş
    long vidStamp, lastVSent, lastLocalInput;                                     // her video mesajinda artar (Baslat dugmesi taze durumu bekler)
    int owner = 1;                                     // fareyi kim yonetiyor: 1 veya 2 (varsayilan 1. PC)
    long lastActivity; int lastMx, lastMy;
    string? flash;                                     // ust seritte gecici mesaj
    double peerOff; bool peerKnown;                    // karsi PC saati - benim saatim (ms)
    readonly List<(double rtt, double off)> pingSamples = new();
    readonly System.Windows.Forms.Timer ctlTimer = new() { Interval = 250 };    // 1. PC: 2 sn bosta -> kontrol 2. PC'ye
    readonly System.Windows.Forms.Timer pingTimer = new() { Interval = 2000 };  // iki PC arasi saat farki olcumu
    bool vidKnown, vidPlaying, startPending;           // 1. PC: sayfadaki videonun son bilinen durumu
    double vidT;
    bool roundByDwm;                                   // Windows 11: köşeleri sistem yuvarlar, değilse Region ile yuvarlıyoruz
    readonly System.Windows.Forms.Timer dragTimer = new() { Interval = 8 };
    Point dragCursor, dragLoc;
    FormWindowState prevState = FormWindowState.Maximized;
    int vpW = 1280, vpH = 720;
    int mask;                 // basılı fare tuşları (1 sol, 2 sağ, 4 orta)
    int clicks; long lastDown; int lastBtn = -1; Point lastPt;
    string currentUrl = "";
    string? latestMove;       // UI thread'i boğmamak için yalnızca en güncel fare hareketi
    int moveScheduled;

    readonly System.Windows.Forms.Timer yenidenTimer = new() { Interval = 5000 };

    /// <summary>1. / 2. PC diye sormaz: rol exe adindan, oda kodu Ayar'dan.</summary>
    void Basla()
    {
        role = Ayar.Ikinci ? 2 : 1;
        screen = role == 1 ? "host" : "join";
        room = Ayar.Oda; statusText = ""; statusKind = "idle"; hint = "";
        PushState();
        if (Ayar.Demo) OnStatus("Bağlandı (demo)");       // sevgili varmis gibi, sunucuya baglanmaz
        else _ = ConnectAsync(room);
    }

    public MainForm()
    {
        Text = "Film Gecesi 🎀";
        Width = 1280; Height = 800;
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;      // çerçevesiz (headless): başlık çubuğu yok, her şey HTML
        BackColor = Color.FromArgb(255, 160, 202);   // pencere kenarındaki ince pembe çerçeve
        Font = new Font("Segoe UI", 10);
        ui.DefaultBackgroundColor = Pink.Bg;
        cam.DefaultBackgroundColor = Color.FromArgb(42, 13, 31);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }   // exe'nin pembe kalp ikonu

        // Docking sırası: önce üst şerit, kalanı film. Ana ekranda arayüz her şeyin üstünü kaplar.
        Controls.Add(web);
        Controls.Add(cam);
        Controls.Add(ui);
        LayoutLanding();
        // NectarLink aciksa pencere ekran DISINDA hazirlanir: ayri pencere gorunmeden dogrudan iceride belirir.
        if (!Ayar.Ikinci && NectarPenceresi() != IntPtr.Zero) { StartPosition = FormStartPosition.Manual; Location = new Point(-32000, -32000); }
        if (Ayar.Ikinci) WindowState = FormWindowState.Minimized;    // 1. PC baslayana kadar gorev cubugunda bekler
        yenidenTimer.Tick += (_, _) => { if (!Ayar.Demo && role != 0 && !connecting && !net.Connected) _ = ConnectAsync(Ayar.Oda); };
        yenidenTimer.Start();

        net.Received += m => { try { BeginInvoke(() => OnNet(m)); } catch { } };
        net.FastMove += mv =>
        {
            if (!viewShown || owner == role) return;
            Volatile.Write(ref latestMove, mv);
            if (Interlocked.Exchange(ref moveScheduled, 1) == 0)
            {
                try { BeginInvoke(DrainLatestMove); }
                catch { Interlocked.Exchange(ref moveScheduled, 0); }
            }
        };
        net.Status += s => { try { BeginInvoke(() => OnStatus(s)); } catch { } };
        Hooks.Mouse += OnMouseHook;
        vpTimer.Tick += async (_, _) => await RefreshViewport();
        web.Resize += async (_, _) => await RefreshViewport();
        Deactivate += (_, _) => ReleaseHeldButtons();
        HandleCreated += (_, _) => ApplyCorners();
        SizeChanged += (_, _) => UpdateChrome();
        dragTimer.Tick += (_, _) => DragTick();
        ctlTimer.Tick += (_, _) =>
        {
            if (role != 1 || !viewShown || !paired || owner != 1 || mask != 0) return;
            if (Environment.TickCount64 - lastActivity >= 2000) { net.Send("CTL|2"); SetOwner(2); }   // 2 sn biraktin -> kontrol 2. PC'de
        };
        pingTimer.Tick += (_, _) => SendPing();
        Resize += (_, _) => PositionOverlays();
        barTimer.Tick += (_, _) =>
        {
            if (!viewShown) return;
            var cr = RectangleToScreen(ClientRectangle);
            var pt = Cursor.Position;
            bool overBar = barShown && pt.X >= cr.Left && pt.X <= cr.Right && pt.Y >= cr.Top && pt.Y - cr.Top <= LogicalToDeviceUnits(BarHeightLogical) + 4;
            bool recent = Environment.TickCount64 - barTouch < 3000;
            // Sinema modu: film OYNARKEN ve fare şeride uğramıyorken şerit kendiliğinden saklanır. Durunca / duraklayınca geri gelir.
            bool want = !fullscreen && (flash != null || overBar || recent || !vidPlaying);   // F11 tam ekranda şerit tamamen kapalı
            if (want != barShown) { barShown = want; UpdateBar(); }
        };
        barTimer.Start();
        fxTimer.Tick += (_, _) => FxTick();

        Load += async (_, _) =>
        {
            Hooks.Install();
            _ = Task.Run(Clock.Sync);
            try { await InitWeb(); }
            catch (WebView2RuntimeNotFoundException)
            {
                // Windows 10/11'de genelde yüklüdür; yoksa kurulum sayfasını aç
                MessageBox.Show("Film Gecesi için 'Microsoft Edge WebView2 Runtime' gerekli. Kurulum sayfası açılıyor; kurduktan sonra programı tekrar aç 💕",
                    "Film Gecesi", MessageBoxButtons.OK, MessageBoxIcon.Information);
                try { Process.Start(new ProcessStartInfo("https://go.microsoft.com/fwlink/p/?LinkId=2124703") { UseShellExecute = true }); } catch { }
                Close();
            }
        };
        FormClosed += (_, _) => { Hooks.Uninstall(); net.Close(); cur.Dispose(); };
    }

    // ------------------------------------------------------------ çerçevesiz pencere (yuvarlak köşe, sürükle, boyutlandır)
    void ApplyCorners()
    {
        if (govde != IntPtr.Zero) return;
        try
        {
            int round = 2;   // DWMWCP_ROUND
            int hr = DwmSetWindowAttribute(Handle, 33, ref round, 4);
            roundByDwm = hr == 0 && Environment.OSVersion.Version.Build >= 22000;
        }
        catch { roundByDwm = false; }
        UpdateChrome();
    }

    /// <summary>Normal pencerede ince kenar boşluğu (boyutlandırma tutamağı) ve yuvarlak köşe; tam ekranda ikisi de kapanır.</summary>
    void UpdateChrome()
    {
        bool full = govde != IntPtr.Zero || fullscreen || WindowState == FormWindowState.Maximized;   // gomuluyken cerceve yok
        Padding = full ? Padding.Empty : new Padding(LogicalToDeviceUnits(5));
        if (roundByDwm) return;
        var old = Region;
        if (full || WindowState == FormWindowState.Minimized) Region = null;
        else
        {
            int d = LogicalToDeviceUnits(28);
            var h = CreateRoundRectRgn(0, 0, Width + 1, Height + 1, d, d);
            Region = Region.FromHrgn(h);
            DeleteObject(h);
        }
        old?.Dispose();
    }

    void SetWorkAreaBounds()
    {
        var scr = Screen.FromControl(this);
        var wa = scr.WorkingArea; var b = scr.Bounds;
        MaximizedBounds = new Rectangle(wa.X - b.X, wa.Y - b.Y, wa.Width, wa.Height);   // görev çubuğunu kapatma
    }

    void ToggleMax()
    {
        if (fullscreen) return;
        if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
        else { SetWorkAreaBounds(); WindowState = FormWindowState.Maximized; }
    }

    void BeginDrag()
    {
        if (fullscreen) return;
        if (WindowState == FormWindowState.Maximized)
        {
            var c = Cursor.Position;
            double rx = (c.X - Bounds.X) / (double)Math.Max(1, Bounds.Width);
            WindowState = FormWindowState.Normal;
            Location = new Point(c.X - (int)(Width * rx), c.Y - LogicalToDeviceUnits(18));
        }
        dragCursor = Cursor.Position; dragLoc = Location;
        dragTimer.Start();
    }

    void DragTick()
    {
        if ((GetAsyncKeyState(0x01) & 0x8000) == 0) { dragTimer.Stop(); return; }   // sol tuş bırakıldı
        var c = Cursor.Position;
        Location = new Point(dragLoc.X + c.X - dragCursor.X, dragLoc.Y + c.Y - dragCursor.Y);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84 && Padding.Left > 0 && WindowState == FormWindowState.Normal && !fullscreen)   // WM_NCHITTEST
        {
            int lp = unchecked((int)(long)m.LParam);
            var c = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            int g = Padding.Left, cs = LogicalToDeviceUnits(22);
            bool l = c.X < g, r = c.X >= ClientSize.Width - g, t = c.Y < g, b = c.Y >= ClientSize.Height - g;
            bool nl = c.X < cs, nr = c.X >= ClientSize.Width - cs, nt = c.Y < cs, nb = c.Y >= ClientSize.Height - cs;
            int ht = 0;
            if ((l && nt) || (t && nl)) ht = 13;            // sol üst
            else if ((r && nt) || (t && nr)) ht = 14;       // sağ üst
            else if ((l && nb) || (b && nl)) ht = 16;       // sol alt
            else if ((r && nb) || (b && nr)) ht = 17;       // sağ alt
            else if (l) ht = 10; else if (r) ht = 11; else if (t) ht = 12; else if (b) ht = 15;
            if (ht != 0) { m.Result = (IntPtr)ht; return; }
        }
        base.WndProc(ref m);
    }

    // ------------------------------------------------------------ yerleşim
    void LayoutLanding()
    {
        ui.Dock = DockStyle.Fill;
        ui.Visible = true;
        ui.BringToFront();
        UpdateCam();
    }

    /// <summary>Film ekranı: film HER ZAMAN pencerenin tamamını kaplar (iki PC'de aynı görünüm); üst şerit ve kamera üstte yüzer.</summary>
    void LayoutView()
    {
        ui.Dock = DockStyle.None;
        web.Dock = DockStyle.Fill;
        web.SendToBack();
        PositionOverlays();
        cam.BringToFront();
        ui.BringToFront();
    }

    void PositionOverlays()
    {
        if (!viewShown) return;
        int bh = LogicalToDeviceUnits(BarHeightLogical);
        int en = ClientSize.Width;
        ui.SetBounds(0, 0, en, bh);
        int w = LogicalToDeviceUnits(role == 2 ? CamSelfW : CamW), h = LogicalToDeviceUnits(role == 2 ? CamSelfH : CamH);
        int mg = LogicalToDeviceUnits(16);
        int x = (role == 1 && camCorner == 1) ? mg : en - w - mg;
        int y = ClientSize.Height - h - mg;
        if (cam.Bounds != new Rectangle(x, y, w, h))
        {
            cam.SetBounds(x, y, w, h);
            int rr = LogicalToDeviceUnits(26) * 2;
            var hrgn = CreateRoundRectRgn(0, 0, w + 1, h + 1, rr, rr);
            cam.Region = Region.FromHrgn(hrgn);
            DeleteObject(hrgn);
        }
    }

    void UpdateBar() { ui.Visible = !viewShown || barShown; }

    void UpdateCam()
    {
        bool show = camReady && viewShown && (role == 1 ? camLive && !camHidden : camOn);
        if (cam.Visible != show) cam.Visible = show;
        if (show) { PositionOverlays(); cam.BringToFront(); ui.BringToFront(); }
    }

    bool Covered(int x, int y)
    {
        try
        {
            if (rateForm is { IsDisposed: false, Visible: true } && rateForm.Bounds.Contains(x, y)) return true;
            if (ui.Visible && ui.RectangleToScreen(ui.ClientRectangle).Contains(x, y)) return true;
            if (cam.Visible && cam.RectangleToScreen(cam.ClientRectangle).Contains(x, y)) return true;
        }
        catch { }
        return false;
    }

    // ------------------------------------------------------------ arayüz <-> C# köprüsü
    static string LoadRes(string name)
    {
        using var s = typeof(MainForm).Assembly.GetManifestResourceStream(name);
        if (s == null) return "";
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }

    static string LoadUiHtml()
    {
        using var s = typeof(MainForm).Assembly.GetManifestResourceStream("ui.index.html");
        if (s == null) return "<h1 style='font-family:sans-serif'>Arayüz dosyası bulunamadı</h1>";
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }

    string BarText()
    {
        if (flash != null) return flash;
        if (!paired) return "⚠ " + (statusText.Length > 0 ? statusText : "Bağlantı yok");
        if (peerReady && !myReady && !vidPlaying) return "Sevgilin hazır! Sen de 'Hazırım'a bas 💗";
        if (myReady && !peerReady && !vidPlaying) return "Hazırsın ✓ Sevgilini bekliyoruz…";
        if (role == 1) return owner == 1 ? "Film zamanı! Kontrol sende 💗"
                                         : "Kontrol sevgilinde 🍿 (fareyi oynat, geri gelsin)";
        return owner == 2 ? "Kontrol sende, fareni kullan 💗" : "Sevgilin yönetiyor, sen rahatla 🍿";
    }

    void PushState(bool clearLink = false)
    {
        var core = ui.CoreWebView2;
        if (!uiReady || core == null) return;
        var o = new
        {
            t = "state",
            screen = viewShown ? "view" : screen,
            role, room,
            status = statusText, kind = statusKind,
            paired, connecting, hint,
            playing = vidPlaying,
            bar = BarText(),
            mine = owner == role, camOn, camLive, camHidden, camCorner, myReady, peerReady,
            clearLink
        };
        try { core.PostWebMessageAsJson(JsonSerializer.Serialize(o, jopt)); } catch { }
    }

    void OnUiMessage(string? json)
    {
        if (string.IsNullOrEmpty(json)) return;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            switch (root.GetProperty("t").GetString())
            {
                case "ready":
                    uiReady = true;
                    if (role == 0) Basla(); else PushState();
                    if (!Ayar.Ikinci)
                    {
                        if (!Gom()) CenterToScreen();
                        _ = ui.CoreWebView2?.ExecuteScriptAsync("gulGecisi()");
                    }
                    break;

                case "role":
                    role = root.GetProperty("v").GetInt32() == 1 ? 1 : 2;
                    room = role == 1 ? GenerateRoomCode() : "";
                    screen = role == 1 ? "host" : "join";
                    statusText = ""; statusKind = "idle"; hint = ""; paired = false;
                    PushState();
                    break;

                case "back":
                    net.Close();
                    paired = false; connecting = false;
                    Basla();
                    break;

                case "newroom":
                    if (role == 1 && !connecting) { room = GenerateRoomCode(); PushState(); }
                    break;

                case "connect":
                    _ = ConnectAsync(root.GetProperty("room").GetString() ?? "");
                    break;

                case "open":
                    if (role == 1 && paired)
                    {
                        var u = NavRules.ToUrl(root.GetProperty("url").GetString() ?? "");   // link ise linke, değilse aramaya
                        if (u.Length == 0) break;
                        OpenInView(u);
                        net.Send("NAV|" + u);
                        filmName = root.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
                        SendSig(JsonSerializer.Serialize(new { t = "film", f = filmName }));
                    }
                    break;

                case "home":
                    if (viewShown)
                    {
                        GoHome();
                        if (role == 1) net.Send("HOME");
                    }
                    break;

                case "fs":
                    ToggleFs();
                    break;

                case "startstop":
                    _ = StartStopAsync();
                    break;

                case "resync":
                    if (role == 1 && viewShown) _ = RunPage("window.__fmPoke&&window.__fmPoke()");
                    break;

                case "cam":
                    if (role != 2 || !paired) break;
                    if (!camReady) { Flash("Kamera özelliği başlatılamadı 😕"); break; }
                    CamSend(camOn ? "{\"cmd\":\"stop\"}" : "{\"cmd\":\"start\"}");
                    break;

                case "imready":
                    if (paired) SetMyReady(!myReady);
                    if (Ayar.Demo) OnPeerReady(myReady);
                    break;

                case "rate":
                    if (role != 1) break;
                    if (!paired) { Flash("Önce sevgilin bağlansın 🥺"); break; }
                    SendSig("{\"t\":\"end\"}");
                    FilmEnded();
                    break;

                case "heart":
                    SendHearts();
                    break;

                case "camcorner":
                    camCorner ^= 1; PositionOverlays(); PushState();
                    break;

                case "camhide":
                    camHidden = !camHidden; UpdateCam(); PushState();
                    break;

                case "drag": BeginDrag(); break;
                case "max": if (govde == IntPtr.Zero) ToggleMax(); break;
                case "min": if (govde == IntPtr.Zero) WindowState = FormWindowState.Minimized; break;
                case "close": if (!Ayar.Ikinci) Close(); else if (govde != IntPtr.Zero) Hide(); else WindowState = FormWindowState.Minimized; break;
            }
        }
        catch { }
    }

    async Task ConnectAsync(string code)
    {
        if (role == 0 || connecting) return;
        code = code.Trim().ToUpperInvariant();
        if (code.Length == 0)
        {
            statusText = "Oda kodunu yazmayı unuttun 🙈"; statusKind = "err";
            PushState();
            return;
        }
        room = code;
        connecting = true;
        statusText = "Sunucuya bağlanılıyor..."; statusKind = "busy";
        PushState();
        try
        {
            await net.ConnectRelay(ResolveServer(), code, role == 1);
        }
        catch
        {
            // Hata metni sunucu adresini içerebilir; bu yüzden hiç gösterilmez.
            statusText = "Aaa sunucuya ulaşamadım 🥺 İnternete bir bak, tekrar deneyelim.";
            statusKind = "err";
            paired = false;
        }
        finally
        {
            connecting = false;
            PushState();
        }
    }

    static string GenerateRoomCode()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var rnd = new Random();
        return new string(Enumerable.Range(0, 6).Select(_ => chars[rnd.Next(chars.Length)]).ToArray());
    }

    static string ResolveServer()
    {
        try
        {
            if (File.Exists(ServerFile))
            {
                var s = File.ReadAllText(ServerFile).Trim();
                if (s.Length > 0) return s;
            }
        }
        catch { }
        return DefaultServer;
    }

    void OnStatus(string s)
    {
        statusText = s.Replace("✔", "💖").Trim();
        bool onceki = paired;
        paired = s.StartsWith("Bağlandı");
        if (paired && !onceki)
        {
            if (role == 2 && !Gom()) { WindowState = FormWindowState.Maximized; TopMost = true; TopMost = false; Activate(); }
            _ = ui.CoreWebView2?.ExecuteScriptAsync("gulGecisi()");
        }
        else if (!paired && onceki && role == 2)
        {
            if (viewShown) GoHome();
            if (govde != IntPtr.Zero) Hide(); else WindowState = FormWindowState.Minimized;
        }
        statusKind = paired ? "ok"
            : s.Contains("bekleniyor") ? "wait"
            : s.Contains("bağlanılıyor") ? "busy"
            : (s.Contains("koptu") || s.StartsWith("Hata")) ? "err"
            : "idle";
        if (!paired)
        {
            ReleaseHeldButtons();
            if (owner != 1) SetOwner(1);
            pingTimer.Stop(); pingSamples.Clear(); peerKnown = false;
            myReady = peerReady = false;
            if (camOn) CamSend("{\"cmd\":\"stop\"}");                  // bağlantı koparsa kamera kendiliğinden kapanır
            if (camLive) { camLive = false; CamSend("{\"cmd\":\"reset\"}"); UpdateCam(); }
        }
        else if (!pingTimer.Enabled) { pingTimer.Start(); SendPing(); }
        hint = role == 2 && paired && !viewShown ? "Birazdan film başlayacak, bekle bakalımmm 🍿" : "";
        PushState();
    }

    // ------------------------------------------------------------ WebView2
    async Task InitWeb()
    {
        Directory.CreateDirectory(DataDir);
        var opts = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required" };
        var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(DataDir, "profile"), opts);
        await web.EnsureCoreWebView2Async(env);
        await ui.EnsureCoreWebView2Async(env);
        // ---- arayüz (pembe HTML sayfası)
        var uc = ui.CoreWebView2;
        HookF11(ui);
        uc.Settings.AreDefaultContextMenusEnabled = false;
        uc.Settings.IsStatusBarEnabled = false;
        uc.Settings.IsZoomControlEnabled = false;
        uc.Settings.AreBrowserAcceleratorKeysEnabled = false;
        uc.Settings.AreDevToolsEnabled = false;
        uc.NewWindowRequested += (_, e) => e.Handled = true;
        uc.WebMessageReceived += (_, e) => OnUiMessage(e.TryGetWebMessageAsString());
        uc.NavigateToString(LoadUiHtml());
        await InitCam(env);

        // ---- film sayfası
        var core = web.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;

        // Arka planda sessiz reklam engelleme (her zaman açık, arayüzde yazmaz)
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (AdBlock.IsBlocked(e.Request.Uri))
                e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Blocked", "");
        };
        await core.AddScriptToExecuteOnDocumentCreatedAsync(AdBlock.Script);
        await core.AddScriptToExecuteOnDocumentCreatedAsync(FullscreenScript.Script);
        await core.AddScriptToExecuteOnDocumentCreatedAsync(VideoSyncScript.Script);
        core.WebMessageReceived += (_, e) => OnPageMessage(e.TryGetWebMessageAsString());

        // ---- Reklam yönlendirme koruması
        // Popup'lar hiçbir zaman açılmaz. Yalnızca gerçekten tıklanan bir bağlantı (veya aynı site) aynı pencerede açılır.
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            var u = e.Uri;
            if (!u.StartsWith("http", StringComparison.OrdinalIgnoreCase) || AdBlock.IsBlocked(u)) return;
            var cur = core.Source ?? "";
            if (e.IsUserInitiated && (NavRules.SameSite(u, cur) || IsRecentAnchor(u))) Go(u);
        };
        core.NavigationStarting += (_, e) =>
        {
            var uri = e.Uri;
            if (uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) return;
            if (!uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)) { e.Cancel = true; return; }   // intent:, market:, data: vb.
            if (AdBlock.IsBlocked(uri)) { e.Cancel = true; return; }
            if (allowNav != null && NavRules.SameTarget(uri, allowNav)) { allowNav = null; return; }       // adres çubuğu / eşleşme
            if (e.IsRedirected) return;                                                                      // sunucu yönlendirmesi (giriş, kısa link)
            var cur = core.Source;
            if (string.IsNullOrEmpty(cur) || cur.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) return;
            if (NavRules.SameSite(uri, cur)) return;                                                         // aynı site içi gezinti
            if (IsRecentAnchor(uri)) return;                                                                 // kullanıcı bu bağlantıya gerçekten tıkladı
            e.Cancel = true;                                                                                 // başka siteye zorla atma = reklam
        };
        HookF11(web);
        core.ContainsFullScreenElementChanged += async (_, _) =>
        {
            SetFullscreen(core.ContainsFullScreenElement || manualFs);
            await RefreshViewport();
        };
        core.NavigationCompleted += async (_, _) => await RefreshViewport();
        core.SourceChanged += (_, _) =>
        {
            if (role == 1 && viewShown && paired)
            {
                var u = core.Source;
                if (!string.IsNullOrEmpty(u) && u.StartsWith("http", StringComparison.OrdinalIgnoreCase) && u != currentUrl)
                {
                    currentUrl = u;
                    net.Send("SYNC|" + u);
                }
            }
        };
        core.Navigate("about:blank");
    }

    /// <summary>Kendi başlattığımız geçiş: koruma bunu engellemesin.</summary>
    void Go(string url)
    {
        allowNav = url;
        web.CoreWebView2?.Navigate(url);
    }

    bool IsRecentAnchor(string uri) =>
        Environment.TickCount64 - lastAnchorTick < 2500 && lastAnchorHref.Length > 0 && NavRules.SameTarget(uri, lastAnchorHref);

    void OpenInView(string url)
    {
        currentUrl = url;
        Go(url);
        ShowView();
    }

    void ShowView()
    {
        viewShown = true;
        SetThreadExecutionState(0x80000000u | 0x1u | 0x2u);   // ES_CONTINUOUS | SYSTEM_REQUIRED | DISPLAY_REQUIRED
        barShown = true; barTouch = Environment.TickCount64; UpdateBar();
        LayoutView();
        UpdateCam();
        web.Enabled = role == 1 || owner == 2;
        lastActivity = Environment.TickCount64;
        if (owner == role) cur.Hide();
        vpTimer.Start();
        if (role == 1) { ctlTimer.Start(); web.Focus(); }
        _ = RefreshViewport();
        PushState();
    }

    void GoHome()
    {
        ReleaseHeldButtons();
        viewShown = false;
        currentUrl = "";
        vpTimer.Stop();
        cur.Hide();
        ctlTimer.Stop(); owner = 1;
        SetThreadExecutionState(0x80000000u);                  // normal uyku ayarlarına dön
        myReady = peerReady = false;
        vidKnown = false; vidPlaying = false;
        manualFs = false;
        if (fullscreen) SetFullscreen(false);
        web.Enabled = true;
        web.CoreWebView2?.Navigate("about:blank");
        LayoutLanding();   // (kamera penceresi de burada gizlenir)
        hint = role == 2 && paired ? "Yeni film seçiliyor, bekle bakalımmm 🍿" : "";
        PushState(clearLink: true);
    }

    // ------------------------------------------------------------ video eşitleme (oynat / durdur / sar)
    /// <summary>1. PC: sayfadaki video olayı geldi (VideoSync.cs) -> 2. PC'ye ilet.</summary>
    void OnPageMessage(string? json)
    {
        if (string.IsNullOrEmpty(json)) return;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.TryGetProperty("a", out _) && r.TryGetProperty("href", out var hr))   // gerçek bir bağlantıya tıklandı
            {
                lastAnchorHref = hr.GetString() ?? "";
                lastAnchorTick = Environment.TickCount64;
                return;
            }
            if (r.TryGetProperty("kk", out _)) { OnPageKey(r); return; }
            if (!viewShown) return;
            if (!r.TryGetProperty("s", out _)) return;
            string type = r.GetProperty("type").GetString() ?? "";
            if (type is not ("play" or "pause" or "seek" or "ratechange" or "tick")) return;
            double t = r.GetProperty("t").GetDouble();
            bool paused = r.GetProperty("paused").GetBoolean();
            double rate = r.TryGetProperty("rate", out var rr) ? rr.GetDouble() : 1;
            bool changed = !vidKnown || vidPlaying == paused;
            vidKnown = true; vidPlaying = !paused; vidT = t;
            Interlocked.Increment(ref vidStamp);
            if (!paused && (myReady || peerReady)) { myReady = peerReady = false; changed = true; }
            if (changed) PushState();                                   // buton "Durdur" / "Başlat" olsun
            // Oynat/durdur/sar iki PC'den de karşıya gider (çift yönlü). Kayma düzeltmesi (tick) yalnızca 1. PC'den.
            // 2. PC'nin videosu kendi kendine olay uretirse (yukleme, reklam, tampon) 1. PC'yi etkilemesin:
            // yalnızca kontrol ondayken ve son 2 sn içinde gerçekten fareye/klavyeye dokunduysa gönderilir.
            bool mayRelay = role == 1 || (owner == 2 && Environment.TickCount64 - lastLocalInput < 2000);
            if (paired && mayRelay && type != "tick") lastVSent = Environment.TickCount64;
            if (paired && mayRelay && (type != "tick" || role == 1)) net.Send($"V|{type}|{I(t)}|{(paused ? 1 : 0)}|{I(rate)}");
        }
        catch { }
    }

    /// <summary>2. PC: gelen video komutunu sayfadaki videoya uygula.</summary>
    void ApplyVideo(string[] p)
    {
        try
        {
            var cmd = new
            {
                type = p[1],
                t = D(p[2]),
                paused = p[3] == "1",
                rate = D(p[4])
            };
            _ = RunPage($"window.__fmRun&&window.__fmRun({JsonSerializer.Serialize(cmd)})");
        }
        catch { }
    }

    /// <summary>Her iki PC'deki düğme: oynuyorsa durdurur; duruyorsa 3 sn sonra iki PC'de AYNI anda başlatır.
    /// Zamanlama internet saatine değil, iki PC'nin birbirine ölçtüğü saat farkına dayanır (P/Q ping).</summary>
    async Task StartStopAsync(bool startOnly = false)
    {
        if (!viewShown || !paired || startPending) return;
        startPending = true;
        try
        {
            long st = Interlocked.Read(ref vidStamp);
            await RunPage("window.__fmPoke&&window.__fmPoke()");         // videonun şu anki durumunu TAZE öğren
            for (int i = 0; i < 30 && Interlocked.Read(ref vidStamp) == st; i++) await Task.Delay(50);
            if (Interlocked.Read(ref vidStamp) == st) { Flash("Sayfada video bulamadım 🙈 (reklam olabilir, bir daha dene)"); return; }
            if (vidPlaying) { if (!startOnly) await RunPage("window.__fmPause&&window.__fmPause()"); return; }
            double t = vidT;
            double startLocal = LocalMs() + 3000;                        // benim saatimle
            net.Send($"S|{I(startLocal)}|{I(t)}");                       // karşı taraf kendi saatine çevirir
            await RunPage($"window.__fmGo&&window.__fmGo({I(startLocal)},{I(t)})");
            await Task.Delay(4600);
        }
        finally { startPending = false; }
    }

    // ------------------------------------------------------------ kamera (2. PC -> 1. PC, yalnızca görüntü)
    async Task InitCam(CoreWebView2Environment env)
    {
        try
        {
            cam.Visible = true; _ = cam.Handle;      // başlatma için kontrol görünür ve tutamaçlı olmalı (1x1, arayüzün altında)
            await cam.EnsureCoreWebView2Async(env);
            var cc = cam.CoreWebView2;
            HookF11(cam);
            cc.Settings.AreDefaultContextMenusEnabled = false;
            cc.Settings.IsStatusBarEnabled = false;
            cc.Settings.IsZoomControlEnabled = false;
            cc.Settings.AreDevToolsEnabled = false;
            cc.Settings.AreBrowserAcceleratorKeysEnabled = false;
            cc.NewWindowRequested += (_, e) => e.Handled = true;
            cc.PermissionRequested += (_, e) =>   // yalnızca bu yerel sayfa kamerayı kullanabilir
                e.State = e.PermissionKind == CoreWebView2PermissionKind.Camera ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            cc.WebMessageReceived += (_, e) => OnCamMessage(e.TryGetWebMessageAsString());
            var dir = Path.Combine(DataDir, "cam");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "cam.html"), LoadRes("ui.cam.html"), new UTF8Encoding(false));
            cc.SetVirtualHostNameToFolderMapping("filmgecesi.app", dir, CoreWebView2HostResourceAccessKind.Allow);
            cc.Navigate("https://filmgecesi.app/cam.html");
            camReady = true;
        }
        catch { camReady = false; }
        finally { cam.Visible = false; }
    }

    void CamSend(string json)
    {
        try { cam.CoreWebView2?.PostWebMessageAsJson(json); } catch { }
    }

    void OnCamMessage(string? json)
    {
        if (string.IsNullOrEmpty(json)) return;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.TryGetProperty("sig", out var sig))
            {
                if (paired) net.Send("R|" + Uri.EscapeDataString(sig.GetRawText()));
                return;
            }
            switch (r.GetProperty("ev").GetString())
            {
                case "live": camLive = true; break;
                case "dead": case "off": camLive = false; break;
                case "camon": camOn = true; break;
                case "camoff": camOn = false; break;
                case "error":
                    camOn = false;
                    Flash("Kamera açılamadı 🙈 (başka uygulama kullanıyor ya da Windows'ta kamera izni kapalı olabilir)");
                    break;
            }
            UpdateCam();
            PushState();
        }
        catch { }
    }

    // ------------------------------------------------------------ "Hazırım" onayı
    void SendSig(string json) { if (paired) net.Send("R|" + Uri.EscapeDataString(json)); }

    void SetMyReady(bool v)
    {
        myReady = v;
        SendSig("{\"t\":\"rdy\",\"v\":" + (v ? 1 : 0) + "}");
        CheckReady();
        PushState();
    }

    void OnPeerReady(bool v)
    {
        peerReady = v;
        CheckReady();
        PushState();
    }

    /// <summary>İkisi de "Hazırım" dediyse 1. PC geri sayımı başlatır (herkes aynı anda başlasın diye tek taraf karar verir).</summary>
    void CheckReady()
    {
        if (role != 1 || !myReady || !peerReady || startPending || !viewShown) return;
        myReady = peerReady = false;
        PushState();
        _ = StartStopAsync(true);
    }

    // ------------------------------------------------------------ uçan kalpler
    void SendHearts()
    {
        long now = Environment.TickCount64;
        if (now - lastHeart < 500 || !viewShown || !paired) return;
        lastHeart = now;
        SendSig("{\"t\":\"fx\"}");
        Burst(6);
    }

    void Burst(int n, int gap = 130)
    {
        if (!viewShown || hearts.Count > 36) return;
        var r = web.RectangleToScreen(web.ClientRectangle);
        long now = Environment.TickCount64;
        for (int i = 0; i < n; i++)
        {
            hearts.Add(new HeartP
            {
                Start = now + i * gap + rng.Next(0, 90),
                Dur = rng.Next(1600, 2200),
                Size = rng.Next(30, 56),
                X0 = r.Left + r.Width * (0.18 + rng.NextDouble() * 0.64),
                Y0 = r.Bottom - 70,
                Rise = r.Height * (0.45 + rng.NextDouble() * 0.3),
                Sway = 24 + rng.NextDouble() * 34,
                Phase = rng.NextDouble() * Math.PI * 2,
                Kind = rng.Next(3),
            });
        }
        fxTimer.Start();
    }

    void FxTick()
    {
        long now = Environment.TickCount64;
        for (int i = hearts.Count - 1; i >= 0; i--)
        {
            var h = hearts[i];
            double t = (now - h.Start) / (double)h.Dur;
            if (t < 0) continue;
            if (t >= 1)
            {
                try { h.Win?.Close(); h.Win?.Dispose(); } catch { }
                hearts.RemoveAt(i);
                continue;
            }
            if (h.Win == null) { h.Win = new FxHeart(h.Size, h.Kind); h.Win.Show(); }
            double e = 1 - Math.Pow(1 - t, 2);                       // yükselirken yavaşlar
            int x = (int)(h.X0 + Math.Sin(h.Phase + t * Math.PI * 3) * h.Sway) - h.Size / 2;
            int y = (int)(h.Y0 - h.Rise * e);
            byte a = (byte)(255 * (t < 0.65 ? 1.0 : (1 - t) / 0.35));   // sonda silinir
            h.Win.Place(x, y, a);
        }
        if (hearts.Count == 0) fxTimer.Stop();
    }

    static double LocalMs() => (DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds;
    double ConvertPeerTime(double peerMs) => peerKnown ? peerMs - peerOff : LocalMs() + 2850;

    void SendPing() { if (paired) net.Send($"P|{I(LocalMs())}"); }

    void OnQ(string[] p)
    {
        try
        {
            double t0 = D(p[1]), t1 = D(p[2]);
            double rtt = LocalMs() - t0;
            if (rtt < 0 || rtt > 5000) return;
            pingSamples.Add((rtt, t1 - (t0 + rtt / 2)));
            if (pingSamples.Count > 8) pingSamples.RemoveAt(0);
            peerOff = pingSamples.MinBy(s => s.rtt).off;   // en kısa gidiş-dönüş en güvenilir ölçümdür
            peerKnown = true;
        }
        catch { }
    }

    async void Flash(string s)
    {
        flash = s; PushState();
        await Task.Delay(3500);
        if (flash == s) { flash = null; PushState(); }
    }

    /// <summary>Fare kontrolü kimde: 1. PC (öncelikli) veya 2. PC. Kontrolü olmayan taraf karşının imlecini görür.</summary>
    void SetOwner(int o)
    {
        if (owner == o) return;
        owner = o;
        bool mine = owner == role;
        if (role == 2) web.Enabled = mine;
        if (mine) { cur.Pressed = false; cur.Hide(); }
        PushState();
    }

    void ShowRemoteCursor()
    {
        if (cur.Visible) return;
        cur.Show(this);
        Hooks.SetWindowPos(cur.Handle, Hooks.HWND_TOPMOST, 0, 0, 0, 0,
            Hooks.SWP_NOMOVE | Hooks.SWP_NOSIZE | Hooks.SWP_NOACTIVATE | Hooks.SWP_SHOWWINDOW);
    }

    async Task RunPage(string script)
    {
        try { if (web.CoreWebView2 != null) await web.CoreWebView2.ExecuteScriptAsync(script); }
        catch { }
    }

    // ------------------------------------------------------------ tam ekran (F11)
    /// <summary>F11: pencereyi tam ekran yapar ve sayfadaki en büyük videoyu tam ekrana alır; tekrar F11 ile geri döner.</summary>
    void ToggleFs()
    {
        if (!viewShown) return;
        var core = web.CoreWebView2; if (core == null) return;
        if (manualFs || core.ContainsFullScreenElement)
        {
            manualFs = false;
            _ = VideoFs(false);
            if (!core.ContainsFullScreenElement) SetFullscreen(false);   // video tam ekranıysa olay bitince kapanır
        }
        else
        {
            manualFs = true;
            SetFullscreen(true);
            _ = VideoFs(true);
        }
    }

    /// <summary>WinForms WebView2 kontrolü CoreWebView2Controller'ı dışarı açmaz; içindeki alanı yansıtma ile bulup F11 olayına bağlanır.
    /// Bulunamazsa sorun yok: sayfa içi F11 yakalama (OnPageKey) yine çalışır.</summary>
    static void HookF11Core(WebView2 w, EventHandler<CoreWebView2AcceleratorKeyPressedEventArgs> h)
    {
        foreach (var f in typeof(WebView2).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
        {
            if (f.FieldType != typeof(CoreWebView2Controller)) continue;
            if (f.GetValue(w) is CoreWebView2Controller c) { c.AcceleratorKeyPressed += h; return; }
        }
    }

    void HookF11(WebView2 w)
    {
        try { HookF11Core(w, OnAccel); } catch { }
    }

    /// <summary>F11, odak film sayfasında, bir iframe'de, üst şeritte ya da kamerada olsa da çalışır.</summary>
    void OnAccel(object? sender, CoreWebView2AcceleratorKeyPressedEventArgs e)
    {
        if (e.VirtualKey != 0x7A) return;
        e.Handled = true;   // F11 sayfaya / tarayıcıya gitmesin
        bool down = e.KeyEventKind == CoreWebView2KeyEventKind.KeyDown || e.KeyEventKind == CoreWebView2KeyEventKind.SystemKeyDown;
        if (!down) { f11Held = false; return; }
        if (f11Held) return;       // tuş basılı tutulunca tekrar etmesin
        f11Held = true;
        if (viewShown) ToggleFs();
    }

    async Task VideoFs(bool enter)
    {
        try
        {
            var core = web.CoreWebView2; if (core == null) return;
            var args = new
            {
                expression = enter ? "window.__fmFs&&window.__fmFs.enter()" : "window.__fmFs&&window.__fmFs.exit()",
                userGesture = true   // tarayıcı "kullanıcı tıkladı" saysın, yoksa tam ekranı reddeder
            };
            await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(args));
        }
        catch { }
    }

    void SetFullscreen(bool on)
    {
        if (govde != IntPtr.Zero) return;
        if (on && !viewShown) return;
        if (on == fullscreen) return;
        fullscreen = on;
        PositionOverlays();
        barShown = !on; barTouch = Environment.TickCount64 - (on ? 10000 : 0); UpdateBar();
        if (on)
        {
            prevState = WindowState == FormWindowState.Minimized ? FormWindowState.Normal : WindowState;
            var scr = Screen.FromControl(this).Bounds;
            MaximizedBounds = new Rectangle(0, 0, scr.Width, scr.Height);   // görev çubuğunun üstünü de kapla
            WindowState = FormWindowState.Normal;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            WindowState = FormWindowState.Normal;
            SetWorkAreaBounds();
            WindowState = prevState;
        }
        UpdateChrome();
        if (cur.Visible)
        {
            Hooks.SetWindowPos(cur.Handle, Hooks.HWND_TOPMOST, 0, 0, 0, 0,
                Hooks.SWP_NOMOVE | Hooks.SWP_NOSIZE | Hooks.SWP_NOACTIVATE | Hooks.SWP_SHOWWINDOW);
        }
    }

    async Task RefreshViewport()
    {
        try
        {
            var core = web.CoreWebView2; if (core == null) return;
            var r = (await core.ExecuteScriptAsync("innerWidth+'x'+innerHeight")).Trim('"').Split('x');
            if (r.Length == 2 && int.TryParse(r[0], out var w) && int.TryParse(r[1], out var h) && w > 0 && h > 0)
            {
                vpW = w;
                vpH = h;
            }
        }
        catch { }
    }

    // ------------------------------------------------------------ 1. PC: fare/klavye yakala ve gönder
    static string I(double d) => d.ToString("0.####", CultureInfo.InvariantCulture);

    void ReleaseHeldButtons()
    {
        if (mask == 0) return;
        if ((mask & 1) != 0) Up(0, 1, 0.5, 0.5);
        if ((mask & 2) != 0) Up(2, 2, 0.5, 0.5);
        if ((mask & 4) != 0) Up(1, 4, 0.5, 0.5);
        mask = 0;
    }

    void OnMouseHook(int msg, int x, int y, int data)
    {
        if (!viewShown || !paired || !Hooks.IsWindowForeground(Handle)) return;
        if (msg == 0x200)   // gerçek hareket mi? (1-2 piksellik sahte hareketler sayılmaz)
        {
            bool moved = Math.Abs(x - lastMx) + Math.Abs(y - lastMy) >= 2;
            lastMx = x; lastMy = y;
            if (!moved) return;
        }
        if (msg == 0x200 && !fullscreen)   // fare şeridin olduğu üst bölgeye gelirse şerit görünür (sinema modu; tam ekranda hayır)
        {
            var cr = RectangleToScreen(ClientRectangle);
            if (x >= cr.Left && x <= cr.Right && y >= cr.Top && y - cr.Top <= LogicalToDeviceUnits(BarHeightLogical) + 6)
            {
                barTouch = Environment.TickCount64;
                if (!barShown) { barShown = true; UpdateBar(); }
            }
        }
        lastLocalInput = Environment.TickCount64;
        if (role == 1)
        {
            lastActivity = Environment.TickCount64;                    // 1. PC öncelikli: fareye dokunur dokunmaz kontrolü geri alır
            if (owner != 1) { net.Send("CTL|1"); SetOwner(1); }
        }
        else if (owner != 2) return;                                   // 2. PC yalnızca kontrol ondayken gönderir
        var r = web.RectangleToScreen(web.ClientRectangle);
        if (r.Width < 2 || r.Height < 2) return;
        double nx = Math.Clamp((x - r.X) / (double)r.Width, 0, 1);
        double ny = Math.Clamp((y - r.Y) / (double)r.Height, 0, 1);
        bool inside = r.Contains(x, y) && !Covered(x, y);   // şerit ve kamera penceresinin üstündeki hareketler karşıya gitmez

        switch (msg)
        {
            case 0x200: // move (sürüklerken kenar dışına çıkılsa bile gönder)
                if (!inside && mask == 0) return;
                if (moveSw.ElapsedMilliseconds < 4) return;
                moveSw.Restart();
                net.SendMove($"{I(nx)}|{I(ny)}|{mask}");
                break;
            case 0x201: Down(0, 1, nx, ny, inside, x, y); break;
            case 0x204: Down(2, 2, nx, ny, inside, x, y); break;
            case 0x207: Down(1, 4, nx, ny, inside, x, y); break;
            case 0x202: Up(0, 1, nx, ny); break;
            case 0x205: Up(2, 2, nx, ny); break;
            case 0x208: Up(1, 4, nx, ny); break;
            case 0x20A: // dikey tekerlek
                if (inside) net.Send($"W|{I(nx)}|{I(ny)}|0|{-(short)((data >> 16) & 0xFFFF)}");
                break;
            case 0x20E: // yatay tekerlek
                if (inside) net.Send($"W|{I(nx)}|{I(ny)}|{(short)((data >> 16) & 0xFFFF)}|0");
                break;
        }
    }

    void Down(int btn, int bit, double nx, double ny, bool inside, int x, int y)
    {
        if (!inside) return;
        long now = Environment.TickCount64;
        var p = new Point(x, y);
        if (btn == lastBtn && now - lastDown < SystemInformation.DoubleClickTime &&
            Math.Abs(p.X - lastPt.X) < 6 && Math.Abs(p.Y - lastPt.Y) < 6) clicks++;
        else clicks = 1;
        lastDown = now; lastBtn = btn; lastPt = p;
        mask |= bit;
        net.Send($"D|{I(nx)}|{I(ny)}|{btn}|{clicks}|{mask}");
    }

    void Up(int btn, int bit, double nx, double ny)
    {
        if ((mask & bit) == 0) return;
        mask &= ~bit;
        net.Send($"U|{I(nx)}|{I(ny)}|{btn}|{Math.Max(clicks, 1)}|{mask}");
    }

    /// <summary>Klavye artık global kanca yerine film sayfasının içinden gelir (antivirüs "klavye dinleyici" uyarısı vermesin diye).</summary>
    void OnPageKey(JsonElement r)
    {
        try
        {
            lastLocalInput = Environment.TickCount64;
            int vk = r.GetProperty("vk").GetInt32();
            bool down = r.GetProperty("d").GetInt32() == 1;
            bool shift = r.GetProperty("sh").GetInt32() == 1;
            bool ctrlAlt = r.GetProperty("ct").GetInt32() == 1 || r.GetProperty("al").GetInt32() == 1;
            if (vk == 0x7A) // F11: her iki PC'de de kendi penceresini tam ekran yapar (karşıya iletilmez)
            {
                if (!down) f11Held = false;
                else if (!f11Held && viewShown) { f11Held = true; ToggleFs(); }
                return;
            }
            if (down && vk == 0x48 && r.GetProperty("ct").GetInt32() == 1 && r.GetProperty("al").GetInt32() == 0) { SendHearts(); return; }   // Ctrl+H: kalp gönder
            if (!viewShown || !paired || ctrlAlt || KeyMap(vk, false).key == null) return;
            if (role == 1)
            {
                if (owner != 1) return;                       // karşıdan CDP ile gelen tuş sayfada tekrar görünür; yok say
                lastActivity = Environment.TickCount64;
            }
            else if (owner != 2) return;
            net.Send($"K|{(down ? "d" : "u")}|{vk}|{(shift ? 1 : 0)}");
        }
        catch { }
    }

    static (string? key, string? code, string? text) KeyMap(int vk, bool shift)
    {
        if (vk >= 65 && vk <= 90) { var c = (char)vk; var s = (shift ? c : char.ToLower(c)).ToString(); return (s, "Key" + c, s); }
        if (vk >= 48 && vk <= 57) { var s = ((char)vk).ToString(); return (s, "Digit" + s, s); }
        return vk switch
        {
            32 => (" ", "Space", " "),
            13 => ("Enter", "Enter", "\r"),
            27 => ("Escape", "Escape", null),
            8 => ("Backspace", "Backspace", null),
            9 => ("Tab", "Tab", null),
            37 => ("ArrowLeft", "ArrowLeft", null),
            38 => ("ArrowUp", "ArrowUp", null),
            39 => ("ArrowRight", "ArrowRight", null),
            40 => ("ArrowDown", "ArrowDown", null),
            _ => (null, null, null)
        };
    }

    // ------------------------------------------------------------ 2. PC: gelen mesajları uygula
    void DrainLatestMove()
    {
        Interlocked.Exchange(ref moveScheduled, 0);
        if (!viewShown || owner == role) return;
        var mv = Interlocked.Exchange(ref latestMove, null);
        if (mv == null) return;
        var p = mv.Split('|');
        if (p.Length < 3) return;
        try
        {
            double nx = D(p[0]), ny = D(p[1]);
            int m = int.Parse(p[2], CultureInfo.InvariantCulture);
            string b = (m & 1) != 0 ? "left" : (m & 2) != 0 ? "right" : (m & 4) != 0 ? "middle" : "none";
            MoveCursorFast(nx, ny);
            MouseCdpFast("mouseMoved", nx, ny, b, m, 0, 0, 0);
        }
        catch { }
    }

    void OnNet(string msg)
    {
        var p = msg.Split('|');
        switch (p[0])
        {
            case "NAV" when role == 2 && p.Length >= 2:
                OpenInView(string.Join("|", p.Skip(1)));
                break;
            case "SYNC" when role == 2 && p.Length >= 2:
                var url = string.Join("|", p.Skip(1));
                if (url != currentUrl && viewShown) OpenInView(url);
                break;
            case "HOME" when role == 2:
                GoHome();
                break;
            case "D" or "W" or "K":
                if (viewShown && owner != role) Remote(p);
                break;
            case "U":                                                   // bırakma her zaman uygulanır (takılı tuş kalmasın)
                if (viewShown) Remote(p);
                break;
            case "CTL" when role == 2 && p.Length >= 2:
                if (p[1] == "2") SetOwner(2);
                else { ReleaseHeldButtons(); SetOwner(1); }
                break;
            case "V" when viewShown && p.Length >= 5:
                if (role == 1 && owner != 2) break;                                   // kontrol 2. PC'de değilken ondan gelen video komutu yok sayılır
                if (role == 2 && Environment.TickCount64 - lastVSent < 500) break;   // ayni anda iki taraf komut verirse 1. PC kazanir
                ApplyVideo(p);
                break;
            case "S" when viewShown && p.Length >= 3:
                if (myReady || peerReady) { myReady = peerReady = false; PushState(); }
                try { _ = RunPage($"window.__fmGo&&window.__fmGo({I(ConvertPeerTime(D(p[1])))},{I(D(p[2]))})"); } catch { }
                break;
            case "R" when p.Length >= 2:                                // kamera sinyali + "hazırım" + kalpler
                try
                {
                    using var sd = JsonDocument.Parse(Uri.UnescapeDataString(p[1]));
                    var root = sd.RootElement;
                    string t = root.TryGetProperty("t", out var tv) ? tv.GetString() ?? "" : "";
                    if (t == "rdy") OnPeerReady(root.TryGetProperty("v", out var vv) && vv.GetInt32() == 1);
                    else if (t == "fx") Burst(14, 60);                 // karşıdan kalp yağmuru (~3 sn)
                    else if (t == "rate") OnPeerVote(root);
                    else if (t == "film") filmName = root.GetProperty("f").GetString() ?? "";
                    else if (t == "end") FilmEnded();
                    else CamSend(JsonSerializer.Serialize(new { cmd = "sig", sig = root }));
                }
                catch { }
                break;
            case "P" when p.Length >= 2:
                net.Send($"Q|{p[1]}|{I(LocalMs())}");
                break;
            case "Q" when p.Length >= 3:
                OnQ(p);
                break;
        }
    }

    static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    void Remote(string[] p)
    {
        try
        {
            switch (p[0])
            {
                case "D":
                {
                    double nx = D(p[1]), ny = D(p[2]);
                    int btn = int.Parse(p[3], CultureInfo.InvariantCulture);
                    int c = int.Parse(p[4], CultureInfo.InvariantCulture);
                    int m = int.Parse(p[5], CultureInfo.InvariantCulture);
                    MoveCursorFast(nx, ny);
                    cur.Pressed = true;
                    MouseCdpFast("mousePressed", nx, ny, BtnName(btn), m, c, 0, 0);
                    break;
                }
                case "U":
                {
                    double nx = D(p[1]), ny = D(p[2]);
                    int btn = int.Parse(p[3], CultureInfo.InvariantCulture);
                    int c = int.Parse(p[4], CultureInfo.InvariantCulture);
                    int m = int.Parse(p[5], CultureInfo.InvariantCulture);
                    cur.Pressed = m != 0;
                    MouseCdpFast("mouseReleased", nx, ny, BtnName(btn), m, c, 0, 0);
                    break;
                }
                case "W":
                {
                    double nx = D(p[1]), ny = D(p[2]);
                    MoveCursorFast(nx, ny);
                    MouseCdpFast("mouseWheel", nx, ny, "none", 0, 0, D(p[3]), D(p[4]));
                    break;
                }
                case "K":
                {
                    bool down = p[1] == "d";
                    int vk = int.Parse(p[2], CultureInfo.InvariantCulture);
                    bool shift = p[3] == "1";
                    var (key, code, text) = KeyMap(vk, shift);
                    if (key == null) return;
                    var obj = new
                    {
                        type = down ? (text != null ? "keyDown" : "rawKeyDown") : "keyUp",
                        windowsVirtualKeyCode = vk, nativeVirtualKeyCode = vk, key, code,
                        text = down ? text : null, modifiers = shift ? 8 : 0
                    };
                    _ = web.CoreWebView2?.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", JsonSerializer.Serialize(obj, jopt));
                    break;
                }
            }
        }
        catch { }
    }

    static string BtnName(int b) => b == 0 ? "left" : b == 1 ? "middle" : "right";

    void MouseCdpFast(string type, double nx, double ny, string button, int buttons, int clickCount, double dx, double dy)
    {
        var core = web.CoreWebView2; if (core == null) return;
        string px = (nx * vpW).ToString("0.##", CultureInfo.InvariantCulture);
        string py = (ny * vpH).ToString("0.##", CultureInfo.InvariantCulture);
        string json = dx == 0 && dy == 0
            ? $"{{\"type\":\"{type}\",\"x\":{px},\"y\":{py},\"button\":\"{button}\",\"buttons\":{buttons},\"clickCount\":{clickCount}}}"
            : $"{{\"type\":\"{type}\",\"x\":{px},\"y\":{py},\"button\":\"{button}\",\"buttons\":{buttons},\"clickCount\":{clickCount},\"deltaX\":{dx.ToString("0.##", CultureInfo.InvariantCulture)},\"deltaY\":{dy.ToString("0.##", CultureInfo.InvariantCulture)}}}";
        _ = core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", json);
    }

    void MoveCursorFast(double nx, double ny)
    {
        ShowRemoteCursor();
        var r = web.RectangleToScreen(web.ClientRectangle);
        int tx = r.X + (int)(nx * r.Width);
        int ty = r.Y + (int)(ny * r.Height);
        Hooks.SetWindowPos(cur.Handle, IntPtr.Zero, tx - CursorForm.HotX, ty - CursorForm.HotY, 0, 0,
            Hooks.SWP_NOSIZE | Hooks.SWP_NOZORDER | Hooks.SWP_NOACTIVATE);
    }
}

/// <summary>Karşı PC'nin farenin yerini gösteren imleç: yumuşak kenarlı (per-pixel alpha), gölgeli, parlak pembe ok + küçük "Sevgilin" etiketi.
/// Tıklamaları geçirir. Basılınca koyulaşır ve çevresinde halka çıkar.</summary>
class CursorForm : Form
{
    public const int HotX = 12, HotY = 11;     // okun ucunun form içindeki yeri
    bool pressed;
    string label = "Sevgilin";
    public string Label { get => label; set { if (label != value) { label = value; Redraw(); } } }
    public bool Pressed { get => pressed; set { if (pressed != value) { pressed = value; Redraw(); } } }

    [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct SZ { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref SZ psize, IntPtr hdcSrc, ref PT pptSrc, int crKey, ref BLEND pblend, int dwFlags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

    public CursorForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(150, 74);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000; // LAYERED | TRANSPARENT | TOOLWINDOW | NOACTIVATE
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Redraw(); }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible) Redraw(); }

    internal static GraphicsPath Heart(float x, float y, float w, float h)
    {
        var p = new GraphicsPath();
        p.AddBezier(x + w / 2, y + h, x - w * 0.15f, y + h * 0.45f, x + w * 0.15f, y - h * 0.2f, x + w / 2, y + h * 0.28f);
        p.AddBezier(x + w / 2, y + h * 0.28f, x + w * 0.85f, y - h * 0.2f, x + w * 1.15f, y + h * 0.45f, x + w / 2, y + h);
        p.CloseFigure();
        return p;
    }

    static GraphicsPath Pill(float x, float y, float w, float h)
    {
        var p = new GraphicsPath();
        float d = h;
        p.AddArc(x, y, d, d, 90, 180);
        p.AddArc(x + w - d, y, d, d, 270, 180);
        p.CloseFigure();
        return p;
    }

    void Draw(Graphics g)
    {
        g.TranslateTransform(8, 8);
        var tip = new PointF[] { new(4, 3), new(4, 27), new(10.2f, 21.6f), new(14.6f, 31.5f), new(19f, 29.5f), new(14.6f, 20f), new(22.5f, 20f) };

        if (pressed)   // tıklama halkası
        {
            using var ring = new Pen(Color.FromArgb(170, 255, 255, 255), 2.2f);
            using var ringIn = new Pen(Color.FromArgb(120, 255, 61, 139), 5f);
            g.DrawEllipse(ringIn, 4 - 10, 3 - 10, 20, 20);
            g.DrawEllipse(ring, 4 - 10, 3 - 10, 20, 20);
        }

        for (int i = 4; i >= 1; i--)   // yumuşak gölge
        {
            using var sb = new SolidBrush(Color.FromArgb(18, 90, 0, 50));
            var sp = new PointF[tip.Length];
            for (int k = 0; k < tip.Length; k++) sp[k] = new PointF(tip[k].X + i * 0.9f, tip[k].Y + i * 0.9f + 1);
            g.FillPolygon(sb, sp);
        }
        using var path = new GraphicsPath();
        path.AddPolygon(tip);
        using var fill = new LinearGradientBrush(new RectangleF(4, 3, 19, 29),
            pressed ? Color.FromArgb(255, 238, 64, 134) : Color.FromArgb(255, 255, 170, 210),
            pressed ? Color.FromArgb(255, 168, 14, 88) : Color.FromArgb(255, 255, 61, 139), 90f);
        g.FillPath(fill, path);
        using var pen = new Pen(Color.White, 2.4f) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, path);
        using var shine = new Pen(Color.FromArgb(120, 255, 255, 255), 1.4f) { LineJoin = LineJoin.Round };
        g.DrawLine(shine, 7.2f, 8f, 7.2f, 20f);

        // etiket
        using var font = new Font("Segoe UI", 9f, FontStyle.Bold);
        float tw = g.MeasureString(label, font).Width;
        float pw = tw + 30, ph = 22, px = 24, py = 30;
        using (var sh = Pill(px + 1, py + 2.5f, pw, ph)) using (var shb = new SolidBrush(Color.FromArgb(55, 90, 0, 50))) g.FillPath(shb, sh);
        using var pp = Pill(px, py, pw, ph);
        using var pf = new LinearGradientBrush(new RectangleF(px, py, pw, ph), Color.FromArgb(255, 255, 127, 181), Color.FromArgb(255, 224, 48, 127), 90f);
        g.FillPath(pf, pp);
        using var pb = new Pen(Color.White, 1.8f);
        g.DrawPath(pb, pp);
        using var hp = Heart(px + 9, py + 6.2f, 11, 10);
        g.FillPath(Brushes.White, hp);
        using var tb = new SolidBrush(Color.White);
        g.DrawString(label, font, tb, px + 23, py + 3.2f);
    }

    void Redraw()
    {
        if (!IsHandleCreated) return;
        try
        {
            using var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                Draw(g);
            }
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen);
            IntPtr hb = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mem, hb);
            var size = new SZ { cx = Width, cy = Height };
            var src = new PT();
            var blend = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 };   // AC_SRC_OVER + AC_SRC_ALPHA
            UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, mem, ref src, 0, ref blend, 2);
            SelectObject(mem, old); DeleteObject(hb); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        }
        catch { }
    }
}


class HeartP
{
    public FxHeart? Win;
    public long Start;
    public int Dur, Size, Kind;
    public double X0, Y0, Rise, Sway, Phase;
}

/// <summary>Ekranda süzülen tek bir kalp: tıklamaları geçiren, per-pixel alpha'lı küçük pencere.</summary>
class FxHeart : Form
{
    [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct SZ { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref PT pptDst, ref SZ psize, IntPtr hdcSrc, ref PT pptSrc, int crKey, ref BLEND pblend, int dwFlags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

    static readonly (Color a, Color b)[] Pal =
    {
        (Color.FromArgb(255, 160, 205), Color.FromArgb(255, 45, 130)),
        (Color.FromArgb(255, 130, 130), Color.FromArgb(226, 25, 62)),
        (Color.FromArgb(218, 160, 255), Color.FromArgb(150, 60, 222)),
    };

    readonly int sz, w, h, kind;
    IntPtr hbmp, mem;

    public FxHeart(int size, int kind)
    {
        this.kind = kind; sz = size; w = size + 10; h = (int)(size * 0.95) + 10;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Size = new Size(w, h);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000;   // LAYERED | TRANSPARENT | TOOLWINDOW | NOACTIVATE
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var (c1, c2) = Pal[kind % Pal.Length];
                float m = 5;
                using (var sh = CursorForm.Heart(m + 1.5f, m + 3f, sz, sz * 0.9f))
                using (var shb = new SolidBrush(Color.FromArgb(60, 90, 0, 50))) g.FillPath(shb, sh);
                using var path = CursorForm.Heart(m, m + 1, sz, sz * 0.9f);
                using var fill = new LinearGradientBrush(new RectangleF(m, m, sz, sz), c1, c2, 90f);
                g.FillPath(fill, path);
                using var pen = new Pen(Color.FromArgb(235, 255, 255, 255), 2.2f) { LineJoin = LineJoin.Round };
                g.DrawPath(pen, path);
                using var shine = new SolidBrush(Color.FromArgb(150, 255, 255, 255));
                g.FillEllipse(shine, m + sz * 0.2f, m + sz * 0.2f, sz * 0.2f, sz * 0.13f);
            }
            hbmp = bmp.GetHbitmap(Color.FromArgb(0));
            mem = CreateCompatibleDC(IntPtr.Zero);
            SelectObject(mem, hbmp);
        }
        catch { }
    }

    public void Place(int x, int y, byte alpha)
    {
        if (!IsHandleCreated || mem == IntPtr.Zero) return;
        var pt = new PT { x = x, y = y };
        var size = new SZ { cx = w, cy = h };
        var src = new PT();
        var blend = new BLEND { Op = 0, Flags = 0, Alpha = alpha, Format = 1 };   // AC_SRC_OVER + AC_SRC_ALPHA
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref pt, ref size, mem, ref src, 0, ref blend, 2);
    }

    protected override void Dispose(bool disposing)
    {
        try
        {
            if (mem != IntPtr.Zero) { DeleteDC(mem); mem = IntPtr.Zero; }
            if (hbmp != IntPtr.Zero) { DeleteObject(hbmp); hbmp = IntPtr.Zero; }
        }
        catch { }
        base.Dispose(disposing);
    }
}
