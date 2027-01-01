using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FilmTarayici;

// Film penceresini NectarLink penceresinin ICINE oturtur: sol menu ve ust cubuk disarida kalir.
partial class MainForm
{
    [StructLayout(LayoutKind.Sequential)] struct Alan { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr Stil(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr StilYaz(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Alan r);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr h, int x, int y, int w, int ht, bool ciz);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

    IntPtr govde;                                   // A<3A penceresi (0 = gomulu degil)
    readonly System.Windows.Forms.Timer yerTimer = new() { Interval = 15 };
    readonly Stopwatch giris = new();
    Rectangle sonYer;

    static IntPtr NectarPenceresi() =>
        Process.GetProcessesByName("nectarlink-desktop").Select(x => x.MainWindowHandle).FirstOrDefault(h => h != IntPtr.Zero);

    bool Gom()
    {
        if (govde != IntPtr.Zero) { giris.Restart(); sonYer = default; yerTimer.Interval = 15; Show(); Yerlestir(); return true; }
        var hedef = NectarPenceresi();
        if (hedef == IntPtr.Zero) return false;                // A<3A gizliyse ayri pencere olarak kalir
        WindowState = FormWindowState.Normal;
        MinimumSize = Size.Empty;
        Padding = Padding.Empty;
        Region = null;
        govde = hedef;
        // Iceride yalnizca kapat dugmesi kalsin.
        _ = ui.CoreWebView2?.ExecuteScriptAsync("document.documentElement.classList.add('gomulu')");
        // WS_POPUP, WS_CAPTION, WS_THICKFRAME, WS_MAXIMIZE, WS_MINIMIZE cikar; WS_CHILD ekle
        long stil = Stil(Handle, -16).ToInt64() & ~(0x80000000L | 0x00C00000L | 0x00040000L | 0x01000000L | 0x20000000L);
        StilYaz(Handle, -16, new IntPtr(stil | 0x40000000L));
        SetParent(Handle, govde);
        yerTimer.Tick += (_, _) => Yerlestir();
        giris.Restart();
        yerTimer.Start();
        Show();
        Yerlestir();
        return true;
    }

    // Ilk 450 ms asagidan yukari kayarak gelir, sonra NectarLink'in boyutunu izler.
    void Yerlestir()
    {
        if (!IsWindow(govde)) { Environment.Exit(0); return; }
        GetClientRect(govde, out var r);
        double olcek = GetDpiForWindow(govde) / 96.0;
        int x = (int)(80 * olcek), y = (int)(52 * olcek);          // A<3A: railWidth, topBarHeight
        double t = Math.Min(1, giris.ElapsedMilliseconds / 450.0);
        int kayma = (int)((r.B - y) * Math.Pow(1 - t, 3));
        var yer = new Rectangle(x, y + kayma, r.R - x - (int)(340 * olcek), r.B - y);
        if (t >= 1) yerTimer.Interval = 200;
        if (yer == sonYer) return;
        sonYer = yer;
        MoveWindow(Handle, yer.X, yer.Y, yer.Width, yer.Height, true);
    }
}
