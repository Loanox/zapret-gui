using ZapretGui.App.ViewModels;

namespace ZapretGui.Core.Tests;

public class MainActionsTests
{
    [Theory]
    [InlineData(false, false, PrimaryAction.Install, "Kur")]
    [InlineData(false, true, PrimaryAction.Install, "Kur")]
    [InlineData(true, false, PrimaryAction.Start, "Başlat")]
    [InlineData(true, true, PrimaryAction.Stop, "Durdur")]
    public void Primary_action_follows_install_and_run_state(bool installed, bool running, PrimaryAction kind, string text)
    {
        var a = MainActions.Primary(installed, running);
        Assert.Equal(kind, a);
        Assert.Equal(text, MainActions.PrimaryText(a));
    }

    [Fact]
    public void Each_primary_action_has_its_own_glyph()
    {
        var glyphs = Enum.GetValues<PrimaryAction>().Select(MainActions.PrimaryGlyph).Distinct().Count();
        Assert.Equal(3, glyphs);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void Apply_shows_only_when_installed_and_changes_pending(bool installed, bool pending, bool shown) =>
        Assert.Equal(shown, MainActions.ShowApply(installed, pending));

    [Theory]
    [InlineData(true, true, "RUNNING", "DNS şifreli · Defender istisnası var · Servis çalışıyor")]
    [InlineData(false, false, "STOPPED", "DNS normal · Defender istisnası yok · Servis durdu")]
    [InlineData(false, true, null, "DNS normal · Defender istisnası var · Servis yok")]
    [InlineData(true, false, "START_PENDING", "DNS şifreli · Defender istisnası yok · Servis start_pending")]
    public void Summary_is_one_line_from_status(bool dns, bool defender, string? service, string expected) =>
        Assert.Equal(expected, MainActions.Summary(dns, defender, service));

    // ---- Geçici çalıştırma düğmesi ----
    private static MainActions.TempButton T(bool admin = true, bool systemOk = true, bool busy = false, bool files = true,
        bool service = false, bool temp = false) => MainActions.Temporary(admin, systemOk, busy, files, service, temp);

    [Fact]
    public void Temp_button_is_enabled_with_default_tooltip_when_everything_is_ready()
    {
        var b = T();
        Assert.True(b.Enabled);
        Assert.Equal("Geçici çalıştır", b.Text);
        Assert.Equal("Servis kurmadan şimdiki ayarla çalıştırır. Program kapanınca kendiliğinden durur.", b.ToolTip);
    }

    [Fact]
    public void Temp_button_is_disabled_without_files_with_install_hint() =>
        AssertDisabled(T(files: false), "Önce Kur ile dosyaları kur");

    [Fact]
    public void Temp_button_is_disabled_when_service_runs() =>
        AssertDisabled(T(service: true), "Servis zaten çalışıyor");

    [Fact]
    public void Temp_button_is_disabled_without_admin() =>
        AssertDisabled(T(admin: false), "Yönetici izni gerekli");

    [Fact]
    public void Temp_button_is_disabled_when_journal_is_broken() =>
        Assert.False(T(systemOk: false).Enabled);

    [Fact]
    public void Temp_button_is_disabled_while_busy_but_keeps_default_tooltip()
    {
        var b = T(busy: true);
        Assert.False(b.Enabled);
        Assert.Equal(MainActions.TempToolTip, b.ToolTip);
    }

    [Fact]
    public void Temp_button_becomes_stop_while_running()
    {
        var b = T(temp: true, files: true);
        Assert.Equal("Geçiciyi durdur", b.Text);
        Assert.True(b.Enabled);
        Assert.False(T(temp: true, busy: true).Enabled);
        // Çalışırken servis ya da dosya durumu durdurmayı engellemez.
        Assert.True(T(temp: true, service: true, files: false).Enabled);
    }

    [Fact]
    public void Temp_start_and_stop_have_different_glyphs() =>
        Assert.NotEqual(T().Glyph, T(temp: true).Glyph);

    private static void AssertDisabled(MainActions.TempButton b, string tip)
    {
        Assert.False(b.Enabled);
        Assert.Equal("Geçici çalıştır", b.Text);
        Assert.Equal(tip, b.ToolTip);
    }

    [Theory]
    [InlineData(false, false, false, StatusKind.NotInstalled)]
    [InlineData(true, false, false, StatusKind.Stopped)]
    [InlineData(true, true, false, StatusKind.Running)]
    [InlineData(false, false, true, StatusKind.Temporary)]
    [InlineData(true, false, true, StatusKind.Temporary)]
    [InlineData(true, true, true, StatusKind.Temporary)]
    public void Status_kind_prefers_temporary(bool installed, bool service, bool temp, StatusKind expected) =>
        Assert.Equal(expected, MainActions.Kind(installed, service, temp));

    [Fact]
    public void Temporary_status_texts()
    {
        Assert.Equal("Geçici çalışıyor", MainActions.TemporaryTitle);
        Assert.Equal("Program kapanınca durur.", MainActions.TemporaryDetail);
    }
}
