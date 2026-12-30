namespace FilmTarayici;

/// <summary>Iki PC'nin ortak oda kodu.</summary>
static class Ayar
{
    public const string Oda = "DG77RLMDT3B6";          // iki PC'nin gizli oda kodu
    // NectarLink 2. PC'de "--ikinci" ile acar.
    public static readonly bool Ikinci = Environment.GetCommandLineArgs().Contains("--ikinci");
}
