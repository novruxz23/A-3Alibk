using System.Runtime.InteropServices;

namespace FilmTarayici;

/// <summary>Sistem geneli fare ve klavye kancası (olayları engellemez, sadece dinler).</summary>
static class Hooks
{
    delegate IntPtr Proc(int code, IntPtr w, IntPtr l);

    [StructLayout(LayoutKind.Sequential)]
    struct MSLL { public int x, y; public uint data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct KBLL { public uint vk, scan, flags, time; public IntPtr extra; }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint tid);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;
    const uint GA_ROOTOWNER = 3;

    static Proc? mp;
    static IntPtr mh, kh;

    /// <summary>msg, x, y (ekran), data</summary>
    public static event Action<int, int, int, int>? Mouse;
    /// <summary>vk, down</summary>
    public static event Action<int, bool>? Key;

    public static bool IsWindowForeground(IntPtr formHandle)
    {
        if (formHandle == IntPtr.Zero) return false;
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        return fg == formHandle || GetAncestor(fg, GA_ROOTOWNER) == formHandle;
    }

    public static void Install()
    {
        if (mh != IntPtr.Zero) return;
        mp = MouseProc;
        var mod = GetModuleHandle(null);
        mh = SetWindowsHookEx(14, mp, mod, 0);
    }

    public static void Uninstall()
    {
        if (mh != IntPtr.Zero) UnhookWindowsHookEx(mh);
        if (kh != IntPtr.Zero) UnhookWindowsHookEx(kh);
        mh = kh = IntPtr.Zero;
    }

    static IntPtr MouseProc(int c, IntPtr w, IntPtr l)
    {
        if (c >= 0)
        {
            try
            {
                var s = Marshal.PtrToStructure<MSLL>(l);
                Mouse?.Invoke((int)w, s.x, s.y, unchecked((int)s.data));
            }
            catch { }
        }
        return CallNextHookEx(mh, c, w, l);
    }

    static IntPtr KeyProc(int c, IntPtr w, IntPtr l)
    {
        if (c >= 0)
        {
            try
            {
                var s = Marshal.PtrToStructure<KBLL>(l);
                int m = (int)w;
                if (m == 0x100 || m == 0x104) Key?.Invoke((int)s.vk, true);
                else if (m == 0x101 || m == 0x105) Key?.Invoke((int)s.vk, false);
            }
            catch { }
        }
        return CallNextHookEx(kh, c, w, l);
    }
}
