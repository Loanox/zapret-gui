using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZapretGui.Core.Settings;

/// <summary>Görünüm seçimi (servis ayarlarından ayrı; yönetici izni gerektirmeyen kullanıcı klasöründe tutulur).</summary>
public sealed record Appearance(ThemeMode Theme = ThemeMode.System, string PaletteId = "gece");

public static class AppearanceStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// <paramref name="file"/> varsa ondan okur. Yoksa <paramref name="legacySettingsFile"/> (ayarlar.json) içindeki Theme/PaletteId alınır.
    /// Her okuma hatasında varsayılanlara (System, "gece") düşer.
    /// </summary>
    public static Appearance Load(string file, string? legacySettingsFile = null)
    {
        try
        {
            if (File.Exists(file))
            {
                var a = JsonSerializer.Deserialize<Appearance>(File.ReadAllText(file, Encoding.UTF8), Options);
                return a is null ? new Appearance() : a with { PaletteId = a.PaletteId ?? "gece" };
            }
            if (legacySettingsFile is not null && File.Exists(legacySettingsFile))
            {
                var s = SettingsStore.Load(legacySettingsFile);
                return new Appearance(s.Theme, s.PaletteId ?? "gece");
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or SettingsCorruptException)
        {
        }
        return new Appearance();
    }

    public static void Save(string file, Appearance a)
    {
        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(file, JsonSerializer.Serialize(a, Options), new UTF8Encoding(false));
    }
}
