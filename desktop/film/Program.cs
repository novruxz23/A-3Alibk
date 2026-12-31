namespace FilmTarayici;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var tek = new Mutex(true, "FilmGecesi-" + (Ayar.Ikinci ? "2" : "1"), out var ilk);
        if (!ilk) return;                       // zaten acik
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

static class Pink
{
    public static readonly Color Bg = Color.FromArgb(255, 228, 239);
    public static readonly Color Main = Color.FromArgb(255, 105, 170);
    public static readonly Color Dark = Color.FromArgb(216, 27, 120);
    public static readonly Color Light = Color.FromArgb(255, 245, 250);
}
