namespace ZapretGui.Core.Strategy;

public static class PresetCatalog
{
    public static IReadOnlyList<Preset> All { get; } =
    [
        new("vodafone-1", "Vodafone 1", "Vodafone evde ölçüldü (2026-12-13): sahte paket yollar, isteği parçalayıp ters sırada gönderir. Discord, Wattpad, Pornhub açıldı.", "fake,multidisorder", SplitPos: "1,midsld", Fooling: "badseq"),
        new("vodafone-2", "Vodafone 2", "Vodafone 1'in güçlü hali: sahte paketi 6 kez yollar, iki bozma yöntemi kullanır. Vodafone 1 bir gün çalışmazsa bunu dene.", "fake,multidisorder", SplitPos: "1,midsld", Fooling: "badseq,md5sig", Repeats: 6),
        new("genel-1", "Genel (çoğu ISS)", "Çoğu sağlayıcıda işe yarayan yöntem: parçaları ters sırada gönderir.", "multidisorder", SplitPos: "2", SplitSeqOvl: 1),
        new("telekom", "Türk Telekom", "Türk Telekom için yöntem: kısa ömürlü sahte paket gönderir.", "fake", Ttl: 4),
        new("superonline", "Superonline", "Superonline için yöntem: sağlama toplamı hilesiyle sahte paket gönderir.", "fake", Fooling: "md5sig"),
        new("guclu-1", "Güçlü 1", "Zorlu engeller için: sahte paketleri tekrarlar ve isteği alan adının ortasından böler.", "fake,multidisorder", SplitPos: "midsld", Fooling: "badseq,md5sig", Repeats: 6),
        new("guclu-2", "Güçlü 2", "Zorlu engeller için: ömrü otomatik ayarlanan sahte paketle isteği böler.", "fake,fakedsplit", AutoTtl: 2, Fooling: "md5sig"),
    ];

    public static Preset Get(string id) =>
        All.FirstOrDefault(p => p.Id == id) ?? throw new ArgumentException($"Bilinmeyen hazır ayar: {id}", nameof(id));
}
