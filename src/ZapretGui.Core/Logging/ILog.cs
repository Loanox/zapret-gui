namespace ZapretGui.Core.Logging;

/// <summary>Kayıt satırının seviyesi. Terminal görünümünde BİLGİ, UYARI, HATA, KOMUT, ÇIKTI etiketleriyle gösterilir.</summary>
public enum LogLevel { Info, Warn, Error, Command, Output }

/// <summary>Her iş parçacığından yazılabilen kayıt arayüzü. Çok satırlı metin satırlara bölünerek yazılır.</summary>
public interface ILog
{
    void Write(LogLevel level, string text);
}

public sealed class NullLog : ILog
{
    public static readonly NullLog Instance = new();
    public void Write(LogLevel level, string text) { }
}

public static class LogExtensions
{
    public static void Info(this ILog log, string text) => log.Write(LogLevel.Info, text);
    public static void Warn(this ILog log, string text) => log.Write(LogLevel.Warn, text);
    public static void Error(this ILog log, string text) => log.Write(LogLevel.Error, text);
    public static void Command(this ILog log, string text) => log.Write(LogLevel.Command, text);
    public static void Output(this ILog log, string text) => log.Write(LogLevel.Output, text);
}

/// <summary>İçinde çalışan dış komutlar kayda yazılmaz (ör. sık yapılan durum okumaları).</summary>
public static class LogScope
{
    private static readonly AsyncLocal<bool> Quiet = new();

    public static bool IsQuiet => Quiet.Value;

    public static IDisposable Silence()
    {
        Quiet.Value = true;
        return new Restore();
    }

    private sealed class Restore : IDisposable
    {
        public void Dispose() => Quiet.Value = false;
    }
}

public static class LogFormat
{
    public static string Label(LogLevel level) => level switch
    {
        LogLevel.Warn => "UYARI",
        LogLevel.Error => "HATA",
        LogLevel.Command => "KOMUT",
        LogLevel.Output => "ÇIKTI",
        _ => "BİLGİ",
    };

    /// <summary>"[HH:mm:ss] BİLGİ  metin": etiket 5 karaktere doldurulur, sütunlar hizalı kalır.</summary>
    public static string Line(DateTime time, LogLevel level, string text) =>
        $"[{time:HH:mm:ss}] {Label(level),-5} {text}";

    /// <summary>Metni satırlara böler; boş satırlar atılır, satır sonu karakterleri temizlenir.</summary>
    public static IEnumerable<string> SplitLines(string text) =>
        text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0);
}
