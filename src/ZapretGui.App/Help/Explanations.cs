using ZapretGui.Core.Journal;
using ZapretGui.Core.Settings;

namespace ZapretGui.App.Help;

/// <summary>Her ayarın yanındaki tek cümlelik açıklama. Yol Haritası 5. bölümdeki cümleler aynen kullanılır.</summary>
public static class Explanations
{
    // Yol Haritası 5. bölüm (aynen)
    public const string Preset = "İnternet sağlayıcına göre denenmiş yöntem.";
    public const string ScopeListed = "Yalnız listedekiler seçilirse diğer siteler hiç etkilenmez.";
    public const string Method = "fake = önce sahte istek yollar; multisplit = isteği parçalara böler; multidisorder = parçaları ters sırayla yollar.";
    public const string SplitPos = "İsteğin nereden kesileceği; 2 veya 'midsld' (site adının ortası) yaygındır.";
    public const string Ttl = "Sahte paket engelleyiciye ulaşsın ama siteye varmadan ölsün. Otomatik seçeneği mesafeyi kendisi tahmin eder.";
    public const string Fooling = "Sahte pakete, sitenin atacağı ama engelleyicinin yutacağı bir kusur ekler: md5sig, badseq...";
    public const string Repeats = "Sahte paketi kaç kez yollayacağı; fazlası daha güçlü ama daha yavaş.";
    public const string Quic = "YouTube'un hızlı bağlantı türü. Yavaşlarsa açılır.";

    // 5. bölümde cümlesi olmayan ayarlar
    public const string ScopeAll = "Tüm siteler seçilirse banka ve devlet siteleri dışındaki her siteye uygulanır.";
    public const string Groups = "İşaretlenen sitelerin alan adları listeye eklenir.";
    public const string UserDomains = "Listeye eklemek istediğin siteler; her satıra bir alan adı yaz.";
    public const string AutoStart = "Açıksa servis Windows her açıldığında kendiliğinden çalışır.";
    public const string DnsCrypt = "DNS sorgularını şifreler; açıksa Kur, internete bağlı ağ bağdaştırıcılarının DNS'ini 127.0.0.1 (bu bilgisayardaki dnscrypt-proxy) yapar, Tamamen kaldır eski haline döndürür.";
    public const string DeepScan = "Hazır ayarları atlayıp yüzlerce yöntemi tek tek dener ve siteleri açan ilkini uygular. Uzun sürer; İptal ile durdurabilirsin, eski ayar korunur.";
    public const string UseCustom = "Açıksa hazır ayar yerine aşağıdaki alanlarla kendi yöntemini kullanırsın.";

    public static string GroupLabel(SiteGroup g) => g switch
    {
        SiteGroup.Discord => "Discord (yazı)",
        SiteGroup.DiscordVoice => "Discord (sesli sohbet)",
        SiteGroup.Steam => "Steam",
        SiteGroup.Pornhub => "Pornhub",
        SiteGroup.Wattpad => "Wattpad",
        SiteGroup.OnlyFans => "OnlyFans",
        SiteGroup.YouTube => "YouTube",
        _ => g.ToString(),
    };

    /// <summary>Tamamen kaldır onayında geri alınacak adımın Türkçe anlatımı.</summary>
    public static string UndoStep(Change c) => c switch
    {
        ServiceCreated s => $"Servis silinecek: {s.Name}",
        WinDivertUsed => "WinDivert sürücü servisleri silinecek",
        DnsChanged d => $"DNS eski haline dönecek (arayüz {d.IfIndex}: " +
            (d.WasDhcp ? "otomatik/DHCP" : string.Join(", ", d.PreviousV4.Concat(d.PreviousV6))) + ")",
        DefenderExclusionAdded e => $"Defender istisnası kaldırılacak: {e.Path}",
        FilesCreated f => $"Klasör silinecek: {f.Root}",
        _ => c.GetType().Name,
    };
}
