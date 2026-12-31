namespace FilmTarayici;

/// <summary>Iki PC'nin ortak oda kodu.</summary>
static class Ayar
{
    public const string Oda = "LMXLAHERBAZ4";          // iki PC'nin gizli oda kodu
    // NectarLink 2. PC'de "--ikinci" ile acar.
    // Demo: ikinci PC olmadan denemek icin (NectarLink ayarlarindan "--demo" ile acilir).
    public static readonly bool Demo = Environment.GetCommandLineArgs().Contains("--demo");
    public static readonly bool Ikinci = Environment.GetCommandLineArgs().Contains("--ikinci");
}
