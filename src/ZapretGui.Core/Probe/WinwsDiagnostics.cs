namespace ZapretGui.Core.Probe;

public static class WinwsDiagnostics
{
    /// <summary>winws hiç başlayamadığında (hemen çıkış) kullanıcıya söylenecek olası neden ve çare.</summary>
    public const string StartFailedHint =
        "Büyük olasılıkla başka bir WinDivert/VPN/GoodbyeDPI programı çalışıyor ya da antivirüs winws.exe'yi engelledi. " +
        "Onları kapatıp yeniden dene.";
}
