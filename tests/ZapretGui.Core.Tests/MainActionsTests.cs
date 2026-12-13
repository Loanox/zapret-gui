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
}
