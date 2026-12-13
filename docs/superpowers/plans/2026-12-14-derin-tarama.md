# Derin tarama, otomatik kurulum ve dağıtım — Uygulama planı

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:subagent-driven-development. Steps use checkbox (`- [ ]`) syntax.

**Goal:** Program kendi başına çalışan yöntemi bulsun (önce hazır ayarlar, sonra blockcheck benzeri derin tarama), bulduğunu kendisi uygulasın; arkadaşlara verilecek tek dosyalık paket çıksın.

**Architecture:** Core'a aday üreten `StrategyMatrix` eklenir; `AutoFinder` iki aşamalı olur (hazır ayarlar → matris). Bulunan yöntem `AppSettings.Custom` olarak kaydedilir ve uygulanır. Arayüz Kur'dan sonra Otomatik bul'u kendisi başlatır, ilerleme ve İptal gösterir. Dağıtım self-contained tek exe + kullanım notu zip'i.

**Tech Stack:** C# .NET 10, WPF, xUnit (mevcut çözüm `ZapretGui.slnx`).

**Spec:** `C:\Users\Emir\Desktop\Avenox 2. Beyin\01 Projeler\Zapret GUI - Yol Haritası.md` §13-14.

## Global Constraints

- Kullanıcı hiçbir şey yapıştırmaz, PowerShell çalıştırmaz: tarama ve uygulama programın içinde (Emir, 2026-12-13).
- Kur bitince Otomatik bul kendiliğinden çalışır ve bulduğunu uygular (Emir).
- Dağıtım: en optimize yol = self-contained, tek dosya, sıkıştırılmış win-x64 exe (.NET kurulumu gerekmez). Trimming kapalı (WPF desteklemez).
- Ev testinde Vodafone'da çalışan tek aile (2026-12-13): `fake,multidisorder` + `split-pos=1,midsld` + `fooling=badseq` (6 tekrar + `badseq,md5sig` hali de). Kısmi: `fake` + `fake-tls-mod=rnd,dupsid,sni=www.google.com`. Matris bu aileleri ilk sıraya koyar.
- Tüm argümanlar `ArgValidator`'dan geçer; kullanıcı/ağdan gelen hiçbir metin doğrudan bat'a yazılmaz.
- Testler sahte runner/probe ile; gerçek winws/ağ/sistem yalnız kullanıcının kendi denemesinde. Uygulama yalnız `--dry-run` ile açılabilir, yönetici olarak hiç.
- Telemetri yok. Türkçe, sade metinler.

## Review Focus

1. Hiçbir aday tüm siteleri açmazsa: program eski ayarı geri yükler, servisi eski haliyle çalıştırır, açık bir Türkçe mesaj verir (asla servis kapalı kalmaz).
2. Zapret kapalıyken tüm siteler zaten açılıyorsa ("engel yok"): tarama durur, ayar değişmez.
3. Tarama sırasında İptal: çalışan winws süreci öldürülür, servis eski haliyle yeniden başlar.
4. Kısmi başarı (bazı siteler açılıyor): en çok siteyi açan aday önerilir ama "tam" sayılmaz; kullanıcıya hangi sitelerin açılmadığı söylenir.
5. Derin tarama süresi: aday sayısı ve site başına zaman aşımı sınırlı; toplam süre ve kalan aday ilerlemede görünür.

---

### Task 1: Özel yöntemde sahte TLS değişikliği + StrategyMatrix

**Files:** Modify `src/ZapretGui.Core/Strategy/CustomStrategy.cs`, `Preset.cs`, `ArgValidator.cs`, `ArgumentBuilder.cs`, `CustomStrategyForm.cs`; Create `src/ZapretGui.Core/Strategy/StrategyMatrix.cs`; Test `tests/ZapretGui.Core.Tests/StrategyMatrixTests.cs` (+ mevcut ArgumentBuilder testlerine ekleme).

**Interfaces — Produces:**
- `Preset` ve `CustomStrategy`'ye `string? FakeTlsMod = null` alanı; ArgumentBuilder `--dpi-desync-fake-tls-mod=<v>` ekler (fooling'den sonra). ArgValidator izinli belirteçler: `none, rnd, rndsni, dupsid, padencap, sni=<geçerli alan adı>`, virgülle ayrılmış.
- `public static class StrategyMatrix { public static IReadOnlyList<Preset> Deep(); }` — id `deep-NNN`, ad "Tarama NNN", açıklama yöntemin sade Türkçe özeti.

- [ ] Test: `Deep()` boş değil, 120–300 aday, id'ler benzersiz, her aday `ArgValidator.Validate`'ten geçer, ilk aday `fake,multidisorder`/`1,midsld`/`badseq`, ikinci aynı + `badseq,md5sig` + 6 tekrar; argüman dizileri tekrar etmez.
- [ ] Test: FakeTlsMod `rnd,dupsid,sni=www.google.com` geçerli; `sni=a b`, `rm -rf`, `;` geçersiz.
- [ ] Uygula. Matris içeriği: `strateji-tara.ps1`'deki 30 yöntem + TTL 1–12 (fake), autottl 1–3, split-pos {1, 2, midsld, sniext+1, 1,midsld, 1,sniext+1,host+1,midsld}, fooling {badseq, md5sig, badsum, badseq,md5sig}, repeats {1, 6}, seqovl {1, 652, 681}, fake-tls-mod {rnd,dupsid,sni=www.google.com}. Bilinen iyi aileler önde, basitten karmaşığa.
- [ ] `dotnet test` → PASS. Commit.

### Task 2: İki aşamalı AutoFinder

**Files:** Modify `src/ZapretGui.Core/Probe/AutoFinder.cs`; Test `tests/ZapretGui.Core.Tests/AutoFinderTests.cs`.

**Interfaces — Produces:** `FindAsync(AppSettings s, bool deep, IProgress<FindProgress>? progress, CancellationToken ct)`; `record FindProgress(int Done, int Total, string CurrentName, string Phase)`; sonuç `FindResult` en iyi adayı (`Preset`), açılan/açılmayan siteleri, `NoBlock` ve `Complete` bayraklarını içerir.

- [ ] Testler (sahte runner/probe): (a) önce baz ölçüm, hepsi açıksa `NoBlock=true`, aday denenmez; (b) hazır ayar tutarsa matrise geçilmez; (c) hiçbir hazır ayar tutmazsa `deep=true` ise matris denenir, ilk tam başarıda durur; (d) tam başarı yoksa en çok siteyi açan döner, `Complete=false`; (e) İptal → OperationCanceledException, runner kapatılır; (f) progress Total = hazır ayar + matris.
- [ ] Uygula. Site başına zaman aşımı mevcut HttpsProbe değeri; adaylar arası runner kapanışı beklenir.
- [ ] `dotnet test` → PASS. Commit.

### Task 3: Arayüz — otomatik akış, ilerleme, derin tarama

**Files:** Modify `src/ZapretGui.App` (MainViewModel, MainWindow.xaml, Explanations, DryRun bileşenleri).

- [ ] Kur başarıyla bitince Otomatik bul (`deep=true`) kendiliğinden başlar. Bulunan yöntem tam başarıysa `Custom` olarak kaydedilip Uygula çalışır; kısmiyse kullanıcıya hangi sitelerin açılmadığı yazılır ve "Yine de uygula / Vazgeç" sorulur; hiç yoksa eski ayar korunur, servis eski haliyle çalışır.
- [ ] Ana ekranda tarama sırasında ilerleme çubuğu ("Tarama 37/214 · fake, TTL 4"), kalan süre tahmini, İptal düğmesi.
- [ ] Gelişmiş sekmede "Derin tarama (blockcheck gibi, 15-30 dk)" düğmesi: hazır ayarları atlayıp doğrudan matrisi dener; bulunanı aynı şekilde uygular. Sade açıklama metni.
- [ ] Ayarlar'da seçili yöntem "Tarama ile bulundu: <özet>" olarak görünür; hazır ayara geri dönülebilir.
- [ ] Dry-run: sahte ağ yalnız matristeki belirli bir adayda (ör. 5. aday) tüm siteleri açar; akış uçtan uca kuru çalışmayla doğrulanır (yönetici değil).
- [ ] `dotnet build` 0 hata/uyarı, `dotnet test` PASS. Commit.

### Task 4: Dağıtım paketi

**Files:** Create `tools/dagit.ps1`, `dagitim/KULLANIM.txt`; Modify `src/ZapretGui.App/ZapretGui.App.csproj` (Version 0.2.0, uygulama içinde sürüm görünür).

- [ ] `dagit.ps1`: `dotnet publish src/ZapretGui.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dagitim\out`, sonra `ZapretGUI-0.2.zip` (exe + KULLANIM.txt) ve zip'in SHA256'sı `ZapretGUI-0.2.sha256.txt`.
- [ ] KULLANIM.txt (sade Türkçe): indir → zip'i çıkar → exe'ye çift tık → SmartScreen "Ek bilgi → Yine de çalıştır" (imzasız olduğu için) → Yönetici olarak yeniden başlat → Kur → bekle (tarama birkaç dakika–30 dk) → kaldırmak için Tamamen kaldır. İnternet giderse DNS sıfırlama komutu.
- [ ] Betiği çalıştır, zip boyutunu ve exe'nin `--dry-run` ile açıldığını doğrula. Commit (zip/out commit edilmez, .gitignore).
