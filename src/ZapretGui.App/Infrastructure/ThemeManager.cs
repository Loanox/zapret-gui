using ThemeMode = ZapretGui.Core.Settings.ThemeMode; // System.Windows.ThemeMode ile çakışmasın
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Theming;

namespace ZapretGui.App.Infrastructure;

/// <summary>
/// Seçilen tema ve paleti çalışma anında App.Resources'taki renk/fırça anahtarlarına yazar (DynamicResource ile bağlı her yer güncellenir),
/// Windows'a uy modunda sistem temasını izler ve başlık çubuğunu açık/koyu yapar. Hesap <see cref="ThemeResolver"/>'dadır.
/// </summary>
public sealed class ThemeManager
{
    private const string PersonalizeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const int DwmUseImmersiveDarkMode = 20;

    private readonly Application _app;
    private readonly Dispatcher _dispatcher;
    private ResolvedTheme _current;

    public ThemeManager(Application app)
    {
        _app = app;
        _dispatcher = app.Dispatcher;
        _current = ThemeResolver.Resolve(ThemeMode.System, Palettes.DefaultId, ReadAppsUseLightTheme());
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        app.Exit += (_, _) => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    public ThemeMode Mode { get; private set; } = ThemeMode.System;
    public string PaletteId => _current.PaletteId;
    public ResolvedTheme Current => _current;

    /// <summary>Renkler (ya da koyu/açık) değişince tetiklenir; arayüz iş parçacığında.</summary>
    public event Action? Changed;

    public void Apply(ThemeMode mode, string? paletteId)
    {
        Mode = mode;
        _current = ThemeResolver.Resolve(mode, paletteId, ReadAppsUseLightTheme());
        Publish();
    }

    /// <summary>Başlık çubuğunu mevcut moda göre açık/koyu yapar. Hata olursa yutulur.</summary>
    public void ApplyTitleBar(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            var value = _current.IsDark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref value, sizeof(int));
        }
        catch { /* eski Windows ya da DWM yok: başlık çubuğu olduğu gibi kalır */ }
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (Mode != ThemeMode.System) return;
        _dispatcher.BeginInvoke(() =>
        {
            if (Mode != ThemeMode.System) return;
            var dark = ThemeResolver.IsDark(ThemeMode.System, ReadAppsUseLightTheme());
            if (dark != _current.IsDark) Apply(ThemeMode.System, _current.PaletteId);
        });
    }

    /// <summary>HKCU ...\Themes\Personalize\AppsUseLightTheme (yalnız okuma); okunamazsa null.</summary>
    public static int? ReadAppsUseLightTheme()
    {
        try { return Registry.GetValue(PersonalizeKey, "AppsUseLightTheme", null) as int?; }
        catch { return null; }
    }

    private void Publish()
    {
        var t = _current;
        var c = t.Colors;
        var s = t.Semantic;
        var r = _app.Resources;

        void Pair(string name, string hex)
        {
            var color = ToColor(hex);
            r[name + "Color"] = color;
            r[name + "Brush"] = Frozen(color);
        }
        void Brush(string key, string hex) => r[key] = Frozen(ToColor(hex));

        Pair("Bg", c.Bg);
        Pair("Card", c.Card);
        Pair("CardHover", c.CardHover);
        Pair("Border", c.Border);
        Pair("Text", c.Text);
        Pair("Muted", c.Muted);
        Pair("Green", s.Green);
        Pair("Amber", s.Amber);
        Pair("Red", s.Red);
        Pair("Gray", s.Gray);
        Pair("Blue", c.Accent);      // Accent
        Pair("Purple", c.Accent2);   // Accent2
        Brush("InputBrush", c.Input);
        Brush("AccentFgBrush", c.AccentFg);
        Brush("AmberFgBrush", s.AmberFg);
        Brush("GreenSoftBrush", ThemeResolver.Soft(s.Green));
        Brush("AmberSoftBrush", ThemeResolver.Soft(s.Amber));
        Brush("RedSoftBrush", ThemeResolver.Soft(s.Red));
        Brush("BlueSoftBrush", ThemeResolver.Soft(c.Accent));
        Brush("PurpleSoftBrush", ThemeResolver.Soft(c.Accent2, ThemeResolver.PurpleSoftAlpha));

        var window = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        window.GradientStops.Add(new GradientStop(ToColor(t.WindowStart), 0));
        window.GradientStops.Add(new GradientStop(ToColor(t.WindowMid), 0.6));
        window.GradientStops.Add(new GradientStop(ToColor(t.WindowEnd), 1));
        window.Freeze();
        r["WindowBrush"] = window;

        foreach (Window w in _app.Windows) ApplyTitleBar(w);
        Changed?.Invoke();
    }

    private static Color ToColor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
