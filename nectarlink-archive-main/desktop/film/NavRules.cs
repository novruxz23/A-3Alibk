namespace FilmTarayici;

/// <summary>Reklam yönlendirmelerini kesmek için saf (WebView'a bağlı olmayan) yardımcılar.</summary>
static class NavRules
{
    static readonly HashSet<string> SecondLevel = new() { "com", "net", "org", "gov", "edu", "co", "gen", "biz", "info", "web", "k12", "av", "tv" };

    /// <summary>"www.sub.site.com.tr" -> "site.com.tr"</summary>
    public static string Site(string host)
    {
        host = host.ToLowerInvariant().TrimEnd('.');
        if (host.StartsWith("www.")) host = host.Substring(4);
        var p = host.Split('.');
        if (p.Length <= 2) return host;
        int take = (p[^1].Length == 2 && SecondLevel.Contains(p[^2])) ? 3 : 2;
        return string.Join('.', p.Skip(p.Length - take));
    }

    public static bool SameSite(string a, string b)
    {
        try { return Site(new Uri(a).Host) == Site(new Uri(b).Host); }
        catch { return false; }
    }

    /// <summary>Aynı sayfa mı? (şema, # parçası ve sondaki / farklarını yok sayar; sorgu da yok sayılır)</summary>
    public static bool SameTarget(string a, string b)
    {
        try
        {
            var x = new Uri(a); var y = new Uri(b);
            return string.Equals(x.Host, y.Host, StringComparison.OrdinalIgnoreCase)
                && string.Equals(x.AbsolutePath.TrimEnd('/'), y.AbsolutePath.TrimEnd('/'), StringComparison.Ordinal);
        }
        catch { return false; }
    }

    /// <summary>Arama kutusuna yazılanı adrese çevirir: link ise linke, değilse Google aramasına.</summary>
    public static string ToUrl(string input)
    {
        var s = (input ?? "").Trim();
        if (s.Length == 0) return "";
        if (Uri.TryCreate(s, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) && u.Host.Length > 0)
            return s;
        if (!s.Contains(' ') && s.Contains('.') && !s.StartsWith('.') && !s.EndsWith('.')
            && Uri.TryCreate("https://" + s, UriKind.Absolute, out var u2) && u2.Host.Contains('.'))
            return "https://" + s;
        return "https://www.google.com/search?q=" + Uri.EscapeDataString(s);
    }
}
