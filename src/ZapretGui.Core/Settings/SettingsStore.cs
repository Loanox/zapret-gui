using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZapretGui.Core.Settings;

public class SettingsCorruptException(string path, Exception inner)
    : Exception($"Ayar dosyası bozuk: {path}", inner);

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppSettings Load(string path)
    {
        if (!File.Exists(path)) return new AppSettings();
        try
        {
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path, Encoding.UTF8), Options)
                ?? throw new JsonException("Boş ayar dosyası.");
            // Site grupları artık arayüzden seçilmez; eski kayıtlardaki farklı küme yok sayılır.
            s.Groups = Sites.SiteGroups.Default();
            return s;
        }
        catch (JsonException e)
        {
            throw new SettingsCorruptException(path, e);
        }
    }

    public static void Save(string path, AppSettings s)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(s, Options), new UTF8Encoding(false));
    }
}
