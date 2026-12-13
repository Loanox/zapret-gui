namespace ZapretGui.Core.Scripts;

public static class BatQuoting
{
    /// <summary>Bat dosyası için: boşluk varsa sarar. --ad=değer ise yalnız değer sarılır.</summary>
    public static string Arg(string a) => Wrap(a, "\"");

    /// <summary>sc create binPath= "..." içindeki iç dize. Tırnaklar \" ile kaçar; dış tırnağı çağıran ekler.</summary>
    public static string ForScBinPath(string exe, IReadOnlyList<string> args) =>
        string.Join(' ', args.Select(a => Wrap(a, "\\\"")).Prepend("\\\"" + exe + "\\\""));

    private static string Wrap(string a, string q)
    {
        if (!a.Contains(' ')) return a;
        var eq = a.IndexOf('=');
        if (a.StartsWith("--") && eq > 0)
            return a[..(eq + 1)] + q + a[(eq + 1)..] + q;
        return q + a + q;
    }
}
