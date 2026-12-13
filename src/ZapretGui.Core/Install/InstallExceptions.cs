namespace ZapretGui.Core.Install;

public class ConflictException(IReadOnlyList<string> services)
    : Exception("Çakışan WinDivert servisleri bulundu: " + string.Join(", ", services))
{
    public IReadOnlyList<string> Services { get; } = services;
}

public class DefenderException()
    : Exception("Windows Defender istisnası doğrulanamadı; kurulum durduruldu.");

public class InstallException(string message) : Exception(message);
