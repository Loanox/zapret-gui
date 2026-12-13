# Zapret GUI Uygulama Planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Emir'in Windows 10 bilgisayarı için bir masaüstü programı yazmak. Program seçilen ayarları `.bat` dosyalarına yazar. Bu betiklerle zapret (winws) ve dnscrypt-proxy'yi otomatik başlayan servisler olarak kurar. Yaptığı her değişikliği kaydeder ve tek tuşla hepsini geri alır.

**Architecture:**
- **ZapretGui.Core:** saf mantık kütüphanesi. İçinde ayar modeli, argüman üretimi, bat üretimi, değişiklik kaydı, sistem komutları ve otomatik bulma var. Sistem komutları `ICommandRunner` arkasında durduğu için birim testleriyle sınanabilir.
- **ZapretGui.App:** yalnız WPF arayüzü.
- **`--dry-run` modu:** sistemi değiştirmeden çalıştırılacak komutları listeler.

**Tech Stack:** .NET 10 (SDK 10.0.301 yüklü), C#, WPF, xUnit, System.Text.Json. Harici NuGet paketi yok (test paketleri hariç).

**Spec:** `C:\Users\Emir\Desktop\Avenox 2. Beyin\01 Projeler\Zapret GUI - Yol Haritası.md`

## Global Constraints

- **Kurulum kökü:** `C:\Program Files\ZapretGUI`. Alt klasörler: `engine\`, `dns\`, `lists\`, `scripts\`, `indirilen\`. Dosyalar: `ayarlar.json`, `degisiklikler.json`.
- **zapret kaynağı:** `https://github.com/bol-van/zapret/releases/download/v72.13/zapret-v72.13.zip`. Zip'ten yalnız `zapret-v72.13/binaries/windows-x86_64/` altındaki 4 dosya alınır. Hash'ler koda gömülür:
  - `winws.exe` a14bff1df6234ea555d2e0c61b589f0707c0b12d6c9b7eeccda76012154996e8
  - `WinDivert.dll` c1e060ee19444a259b2162f8af0f3fe8c4428a1c6f694dce20de194ac8d7d9a2
  - `WinDivert64.sys` 8da085332782708d8767bcace5327a6ec7283c17cfb85e40b03cd2323a90ddc2
  - `cygwin1.dll` 103104a52e5293ce418944725df19e2bf81ad9269b9a120d71d39028e821499b
- **dnscrypt-proxy kaynağı:** `https://github.com/DNSCrypt/dnscrypt-proxy/releases/download/2.1.21/dnscrypt-proxy-win64-2.1.21.zip`. Zip sha256: d4eaf32b53ed47351d7d4a92675fecd578f1a47f4fcdda0b31464ee6132ee033. Zip'ten yalnız `win64/dnscrypt-proxy.exe` alınır.
- **Defender:** resmî zapret zip'ini `Trojan:Win32/Suschil!rfn` olarak işaretliyor (2026-12-13'te doğrulandı). Bu yüzden kurulum kökü için `Add-MpPreference -ExclusionPath` **hiçbir dosya yazılmadan önce** eklenir ve `Get-MpPreference` ile doğrulanır. Doğrulanamazsa kurulum durur.
- **Servis adları:** `zapretgui` (winws), `dnscrypt-proxy`. Kaldırmada ek olarak `WinDivert` ve `WinDivert14` durdurulup silinir.
- **Yasaklar:** telemetri yok, arka planda güncelleme yok, TCP timestamps ayarına dokunulmaz, hosts dosyasına dokunulmaz, başka WinDivert araçları (GoodbyeDPI vb.) silinmez, yalnız uyarı verilir.
- **Arayüz:** tüm metinler Türkçe. Her ayarın yanında bir cümlelik sade açıklama olur.
- **Ayar değerleri:** kullanıcı değerleri bat'a yazılmadan önce doğrulanır. Şu karakterler reddedilir: `% & | < > ^ "` ve satır sonu.
- **Çalışma klasörü:** proje `C:\Users\Emir\Projects\zapret-gui` (git). Vault'a kod yazılmaz.

## Review Focus

1. Kurulum yolunda boşluk var (`Program Files`). `sc create binPath=` ve bat içindeki tırnaklar doğru olmalı. → Görev 4 testi `Kur_bat_quotes_program_files_paths`.
2. Kurulum yarıda kesilir (ağ kopar, hash tutmaz). O ana kadarki değişiklikler kayıtlı olmalı, Kaldır kısmi kurulumu da geri almalı. → Görev 9 testi `Install_failure_after_defender_step_is_still_revertible`.
3. Servis elle silinmiş ya da bir geri alma adımı hata veriyor. Kaldırma diğer adımlarla devam etmeli ve hatayı raporlamalı. → Görev 5 testi `Undo_continues_after_failed_step`.
4. DNS bağdaştırıcısı önceden DHCP mi statik mi? Geri almada aynı hale dönmeli. → Görev 6 testi `Dns_revert_restores_dhcp_or_static`.
5. Kullanıcı listesine `https://discord.com/app`, ` Discord.COM `, boş satır ya da `a b.com` yazılır. Normalleştirilmeli ya da reddedilmeli. → Görev 3 testi `User_domains_are_normalized_or_rejected`.

---

### Task 1: İskelet, yollar, ayar modeli

**Files:**
- Create: `ZapretGui.sln`, `src/ZapretGui.Core/ZapretGui.Core.csproj` (net10.0-windows), `src/ZapretGui.Core/Paths.cs`, `src/ZapretGui.Core/Settings/AppSettings.cs`, `src/ZapretGui.Core/Settings/SettingsStore.cs`, `tests/ZapretGui.Core.Tests/ZapretGui.Core.Tests.csproj` (xUnit, net10.0-windows), `.gitignore` (dotnet şablonu)
- Test: `tests/ZapretGui.Core.Tests/SettingsTests.cs`

**Interfaces:**
- Produces: `record Paths(string Root)` ve özellikleri: `Engine`, `Dns`, `Lists`, `Scripts`, `Downloads`, `SettingsFile`, `JournalFile`, `WinwsExe`. `Paths.Default` → `C:\Program Files\ZapretGUI`.
- Produces: `enum Scope { AllSites, ListedOnly }`, `enum SiteGroup { Discord, DiscordVoice, Steam, Pornhub, Wattpad, OnlyFans, YouTube }`.
- Produces: `class AppSettings`:
  - `string PresetId = "vodafone-1"`, `Scope Scope = AllSites`
  - `HashSet<SiteGroup> Groups = {Discord, DiscordVoice, Steam, Pornhub, Wattpad, OnlyFans}`
  - `List<string> UserDomains = []`, `bool AutoStart = true`, `bool Quic = false`, `bool DnsCrypt = true`
  - `CustomStrategy? Custom = null` (Görev 2)
- Produces: `static class SettingsStore { AppSettings Load(string path); void Save(string path, AppSettings s); }`. Dosya yoksa varsayılanlar döner. Bozuk JSON'da `SettingsCorruptException` atılır.

- [ ] Step 1: Test yaz: `Defaults_match_spec`, `Roundtrip_preserves_values`, `Missing_file_returns_defaults`, `Corrupt_file_throws`.
- [ ] Step 2: `dotnet test` → FAIL (tipler yok).
- [ ] Step 3: Kodu yaz. Enum'lar JSON'a metin olarak yazılır (`JsonStringEnumConverter`), dosya UTF-8 ve girintili olur.
- [ ] Step 4: `dotnet test` → PASS.
- [ ] Step 5: Commit `iskelet ve ayar modeli`.

### Task 2: Hazır ayarlar, doğrulama, argüman üretimi

**Files:**
- Create: `src/ZapretGui.Core/Strategy/Preset.cs`, `PresetCatalog.cs`, `ArgValidator.cs`, `ArgumentBuilder.cs`
- Test: `tests/ZapretGui.Core.Tests/ArgumentBuilderTests.cs`

**Interfaces:**
- Produces: `record Preset(string Id, string Name, string Description, string Method, string? SplitPos = null, int? SplitSeqOvl = null, int? Ttl = null, int? AutoTtl = null, string? Fooling = null, int? Repeats = null)`. `CustomStrategy` aynı alanlara sahip ama Id/Name/Description taşımaz.
- Produces: `PresetCatalog.All` (sıra önemli, otomatik bul bu sırayla dener) ve `PresetCatalog.Get(string id)`:

| Id | Name | Method | Diğer |
|---|---|---|---|
| vodafone-1 | Vodafone 1 | multisplit | SplitPos=2 |
| vodafone-2 | Vodafone 2 | fake,multisplit | SplitPos=2, Ttl=5 |
| genel-1 | Genel (çoğu ISS) | multidisorder | SplitPos=2, SplitSeqOvl=1 |
| telekom | Türk Telekom | fake | Ttl=4 |
| superonline | Superonline | fake | Fooling=md5sig |
| guclu-1 | Güçlü 1 | fake,multidisorder | SplitPos=midsld, Repeats=6, Fooling=badseq,md5sig |
| guclu-2 | Güçlü 2 | fake,fakedsplit | AutoTtl=2, Fooling=md5sig |

  Açıklamalar Türkçe ve tek cümle olur. Örnek: "Vodafone ev internetinde paylaşılmış yöntem: isteği 2. bayttan ikiye böler."
- Produces: `static class ArgValidator { void Validate(Preset p); }` → hata varsa `ArgumentException`:
  - Method: virgülle ayrılmış ve şu kümeden: {fake, multisplit, multidisorder, fakedsplit, fakeddisorder, hostfakesplit}.
  - SplitPos: ^[a-z0-9+,-]+$. Ttl ve AutoTtl 1–64 arası, Repeats 1–20 arası.
  - Fooling ⊂ {md5sig, badseq, badsum, datanoack}.
  - Ttl ile AutoTtl aynı anda verilemez.
- Produces: `static class ArgumentBuilder { IReadOnlyList<string> Build(AppSettings s, Preset p, Paths paths); }`. Profil sırası kesindir:
  1. `--wf-tcp=80,443`. Ek olarak `--wf-udp=` alır: Quic açıksa `443`, DiscordVoice seçiliyse `19294-19344,50000-50100`, ikisi de seçiliyse virgülle birleşik. İkisi de kapalıysa `--wf-udp` hiç yazılmaz.
  2. `--filter-tcp=80` + kapsam argümanı + `--dpi-desync=fake,multisplit --dpi-desync-autottl=2 --dpi-desync-fooling=md5sig --new`
  3. `--filter-tcp=443` + kapsam argümanı + preset argümanları (`--dpi-desync=`, `--dpi-desync-split-pos=`, `--dpi-desync-split-seqovl=`, `--dpi-desync-ttl=`, `--dpi-desync-autottl=`, `--dpi-desync-fooling=`, `--dpi-desync-repeats=`; yalnız dolu olanlar) + varsa `--new`
  4. Quic açıksa: `--filter-udp=443 --filter-l7=quic` + kapsam argümanı + `--dpi-desync=fake --dpi-desync-repeats=6` (+ `--new`)
  5. DiscordVoice seçiliyse: `--filter-udp=19294-19344,50000-50100 --filter-l7=discord,stun --dpi-desync=fake --dpi-desync-repeats=6`
  - Kapsam argümanı: AllSites ise `--hostlist-exclude=<Lists>\haric.txt`, ListedOnly ise `--hostlist=<Lists>\secili.txt`. Ses profiline kapsam argümanı eklenmez.
  - Son profilde sonda `--new` olmaz. `s.Custom` doluysa preset yerine o kullanılır ve o da doğrulanır.

- [ ] Step 1: Test yaz:
  - `Every_preset_validates`
  - `Wf_filter_always_present`
  - `Vodafone1_all_sites_exact_args`: tam liste karşılaştırması, Groups yalnız Discord, Quic kapalı.
  - `Voice_adds_udp_filter_and_profile`
  - `Quic_and_voice_udp_ports_merged`
  - `Listed_only_uses_hostlist`
  - `Validator_rejects_bad_values`: `%`, `&`, Ttl=0, Ttl+AutoTtl birlikte, bilinmeyen fooling.
  - `No_trailing_new`
- [ ] Step 2: `dotnet test` → FAIL.
- [ ] Step 3: Kodu yaz.
- [ ] Step 4: `dotnet test` → PASS.
- [ ] Step 5: Commit `hazır ayarlar ve argüman üretimi`.

### Task 3: Site grupları ve liste dosyaları

**Files:**
- Create: `src/ZapretGui.Core/Sites/SiteGroups.cs`, `src/ZapretGui.Core/Sites/ListWriter.cs`
- Test: `tests/ZapretGui.Core.Tests/ListWriterTests.cs`

**Interfaces:**
- Produces: `SiteGroups.Domains(SiteGroup g)`:
  - **Discord:** discord.com, discord.gg, discordapp.com, discordapp.net, discord.media, discordcdn.com, discord.dev, discord.new, discord.gift, discordstatus.com, dis.gd
  - **DiscordVoice:** Discord ile aynı liste.
  - **Steam:** steampowered.com, steamcommunity.com, steamstatic.com, steamcontent.com, steamserver.net, steam-chat.com, steamusercontent.com
  - **Pornhub:** pornhub.com, phncdn.com, pornhub.org
  - **Wattpad:** wattpad.com, wattpad.dev
  - **OnlyFans:** onlyfans.com, ofcdn.net
  - **YouTube:** youtube.com, googlevideo.com, ytimg.com, youtubei.googleapis.com, ggpht.com, youtu.be
- Produces: `SiteGroups.ProbeTargets(SiteGroup g)`: Discord → https://discord.com/, https://gateway.discord.gg/; Steam → https://steamcommunity.com/; Pornhub → https://www.pornhub.com/; Wattpad → https://www.wattpad.com/; OnlyFans → https://onlyfans.com/; YouTube → https://www.youtube.com/; DiscordVoice → boş.
- Produces: `static class ListWriter`:
  - `string? NormalizeDomain(string raw)`: şema, yol ve port atılır, küçük harfe çevrilir, kırpılır. Geçersizse null döner. Geçerli olma şartı: ^[a-z0-9-]+(\.[a-z0-9-]+)+$.
  - `void Write(AppSettings s, Paths p)`: `secili.txt` (seçili grupların ve kullanıcı alan adlarının birleşimi, tekrarsız ve sıralı) ve `haric.txt` dosyalarını yazar. haric.txt şu sabit listedir: turkiye.gov.tr, gib.gov.tr, sgk.gov.tr ve bankalar: ziraatbank.com.tr, isbank.com.tr, garantibbva.com.tr, akbank.com, yapikredi.com.tr, vakifbank.com.tr, halkbank.com.tr, qnb.com.tr. Bunlar Türkiye'de engelsiz ve hassas sitelerdir, dokunulmaz.

- [ ] Step 1: Test yaz:
  - `User_domains_are_normalized_or_rejected`: `https://discord.com/app` → discord.com; ` Discord.COM ` → discord.com; `""` ve `a b.com` → null.
  - `Secili_contains_groups_and_user_domains_deduped`
  - `Haric_contains_banks`
- [ ] Step 2: FAIL.
- [ ] Step 3: Kodu yaz.
- [ ] Step 4: PASS.
- [ ] Step 5: Commit `site listeleri`.

### Task 4: Bat tırnaklama ve betik üretimi

**Files:**
- Create: `src/ZapretGui.Core/Scripts/BatQuoting.cs`, `src/ZapretGui.Core/Scripts/ScriptWriter.cs`
- Test: `tests/ZapretGui.Core.Tests/ScriptWriterTests.cs`

**Interfaces:**
- Consumes: `ArgumentBuilder.Build`, `Paths`.
- Produces: `BatQuoting.Arg(string a)`: içinde boşluk varsa `"..."` ile sarar. `BatQuoting.ForScBinPath(string exe, IReadOnlyList<string> args)`: sc'nin beklediği tek dize. Exe ve boşluklu argümanlar `\"...\"` ile sarılır, dizenin tamamı dış `"..."` içindedir. `--hostlist=C:\Program Files\...` gibi argümanlarda tırnak değerin etrafına gelir: `--hostlist=\"C:\Program Files\ZapretGUI\lists\secili.txt\"`.
- Produces: `ScriptWriter.WriteAll(AppSettings s, Preset p, Paths paths)`: `scripts\` içine şu dosyaları yazar. Hepsi `@echo off` + `chcp 65001 >nul` ile başlar ve CRLF satır sonu kullanır.
  - **kur.bat:** `sc stop zapretgui`, `sc delete zapretgui` (hata yutulur), `sc create zapretgui binPath= <ForScBinPath> DisplayName= "Zapret GUI" start= <auto|demand>` (AutoStart'a göre), `sc description zapretgui "Zapret GUI - DPI aşma"`, `sc start zapretgui`.
  - **baslat.bat:** `sc start zapretgui`. **durdur.bat:** `sc stop zapretgui`.
  - **dene.bat:** winws.exe'yi doğrudan argümanlarla ön planda çalıştırır (`"<WinwsExe>" <Arg>...`).
- Produces: `ScriptWriter.BinPathLength(...)`: < 8000 değilse `InvalidOperationException`.

- [ ] Step 1: Test yaz:
  - `Kur_bat_quotes_program_files_paths`: binPath dizesi tam olarak beklenen kaçışlarla.
  - `AutoStart_false_uses_demand`
  - `Scripts_start_with_utf8_codepage_and_crlf`
  - `Too_long_binpath_throws`: 400 kullanıcı alan adı listeye yazılır, argümana değil. Bu yüzden uzunluk sabit kalmalı. Ayrıca yapay olarak 8000+ karakterlik bir argüman listesiyle throw edildiği test edilir.
- [ ] Step 2: FAIL.
- [ ] Step 3: Kodu yaz.
- [ ] Step 4: PASS.
- [ ] Step 5: Commit `bat üretimi`.

### Task 5: Değişiklik kaydı ve kaldırma

**Files:**
- Create: `src/ZapretGui.Core/Journal/Change.cs`, `src/ZapretGui.Core/Journal/ChangeJournal.cs`
- Test: `tests/ZapretGui.Core.Tests/JournalTests.cs`

**Interfaces:**
- Produces: `abstract record Change`. JSON'da `kind` alanıyla polimorfik saklanır. Alt türler:
  - `DefenderExclusionAdded(string Path)`
  - `ServiceCreated(string Name)`
  - `WinDivertUsed`
  - `DnsChanged(string InterfaceGuid, int IfIndex, bool WasDhcp, string[] PreviousV4, string[] PreviousV6)`
  - `FilesCreated(string Root)`
- Produces: `class ChangeJournal(string path)`:
  - `void Record(Change c)`: her kayıtta dosyaya hemen yazar.
  - `IReadOnlyList<Change> Entries`
  - `UndoReport UndoAll(ISystemOps ops)`: sondan başa her girişi geri alır. Bir adım hata verirse sonrakilerle devam eder. Başarılı girişleri kayıttan siler.
- `record UndoReport(List<string> Done, List<string> Failed)`. Metinler Türkçedir, örnek: "Servis silindi: zapretgui".
- Undo eşlemesi:
  - ServiceCreated → `ops.DeleteService(name)`
  - WinDivertUsed → `ops.DeleteService("WinDivert")` + `ops.DeleteService("WinDivert14")` (yoksa hata sayılmaz)
  - DnsChanged → `ops.RestoreDns(...)`
  - DefenderExclusionAdded → `ops.RemoveDefenderExclusion(path)`
  - FilesCreated → `ops.DeleteFolderOrScheduleOnReboot(root)`
- Consumes: Görev 6'daki `ISystemOps`. Bu görevin testleri için `FakeSystemOps` yazılır (`tests/.../Fakes/FakeSystemOps.cs`); çağrıları kaydeder ve istenen çağrıda hata fırlatabilir.

- [ ] Step 1: Test yaz:
  - `Undo_runs_in_reverse_order`
  - `Undo_continues_after_failed_step`
  - `Journal_persists_after_each_record`: yeni bir `ChangeJournal` aynı dosyadan aynı girişleri okur.
  - `Successful_entries_removed_after_undo`
- [ ] Step 2: FAIL.
- [ ] Step 3: Kodu yaz. `ISystemOps` arayüzünü bu görevde tanımla, imzaları Görev 6'daki gibi olsun.
- [ ] Step 4: PASS.
- [ ] Step 5: Commit `değişiklik kaydı`.

### Task 6: Sistem işlemleri (komut çalıştırıcı arkasında)

**Files:**
- Create: `src/ZapretGui.Core/SystemOps/ICommandRunner.cs`, `ProcessRunner.cs`, `DryRunRunner.cs`, `ISystemOps.cs`, `WindowsSystemOps.cs`
- Test: `tests/ZapretGui.Core.Tests/SystemOpsTests.cs`

**Interfaces:**
- Produces: `record CommandResult(int ExitCode, string Output)`; `interface ICommandRunner { CommandResult Run(string file, string args, string? workDir = null); }`. `ProcessRunner` gerçek komutu çalıştırır, çıktıyı UTF-8 okur, 60 sn zaman aşımı vardır. `DryRunRunner` her çağrıyı `Log` listesine `"<file> <args>"` olarak ekler ve 0 döner.
- Produces: `interface ISystemOps`:
  - `void AddDefenderExclusion(string path)`, `bool HasDefenderExclusion(string path)`, `void RemoveDefenderExclusion(string path)`
  - `CommandResult RunBat(string batPath)`
  - `void DeleteService(string name)`, `string? ServiceState(string name)` (yoksa null)
  - `IReadOnlyList<string> ConflictingWinDivertServices()`: GoodbyeDPI, zapret, winws1, winws2, Monkey gibi bilinen servis adlarından var olanlar. `zapretgui` hariç.
  - `IReadOnlyList<DnsChanged> CaptureDns()`: varsayılan ağ geçidi olan bağdaştırıcılar.
  - `void SetDnsLocal(int ifIndex)`: v4 için 127.0.0.1, v6 için ::1.
  - `void RestoreDns(DnsChanged d)`
  - `void InstallDnsCrypt(string dnsDir)`, `void UninstallDnsCrypt(string dnsDir)`
  - `void DeleteFolderOrScheduleOnReboot(string path)`
- `WindowsSystemOps(ICommandRunner r)`. Komutlar kesindir:
  - **Defender:** `powershell -NoProfile -NonInteractive -Command "Add-MpPreference -ExclusionPath '<path>'"`. Has: `(Get-MpPreference).ExclusionPath -contains '<path>'` çıktısı `True` mu. Remove: `Remove-MpPreference`.
  - **Servis:** `sc stop <n>` sonra `sc delete <n>`. Çıkış kodu 1060 (servis yok) başarı sayılır.
  - **DNS:**
    - Yakalama: `powershell ... Get-NetIPConfiguration | Where IPv4DefaultGateway | Select InterfaceIndex, @{n='Guid';e={$_.NetAdapter.InterfaceGuid}} | ConvertTo-Json`, ardından her biri için `Get-DnsClientServerAddress -InterfaceIndex <i> | ConvertTo-Json`.
    - DHCP tespiti: kayıt defterinde `HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\<guid>` altındaki `NameServer` değeri boşsa WasDhcp=true.
    - Set: `Set-DnsClientServerAddress -InterfaceIndex <i> -ServerAddresses ('127.0.0.1','::1')`.
    - Restore: WasDhcp ise `-ResetServerAddresses`, değilse eski v4+v6 listesi.
  - **dnscrypt:** önce `dns\dnscrypt-proxy.toml` yazılır:
    ```
    listen_addresses = ['127.0.0.1:53', '[::1]:53']
    server_names = ['cloudflare', 'cloudflare-ipv6', 'quad9-doh-ip4-port443-filter-pri']
    ipv6_servers = true
    doh_servers = true
    require_dnssec = false
    bootstrap_resolvers = ['9.9.9.11:53', '1.1.1.1:53']
    [sources.public-resolvers]
    urls = ['https://raw.githubusercontent.com/DNSCrypt/dnscrypt-resolvers/master/v3/public-resolvers.md', 'https://download.dnscrypt.info/resolvers-list/v3/public-resolvers.md']
    cache_file = 'public-resolvers.md'
    minisign_key = 'RWQf6LRCGA9i53mlYecO4IzT51TGPpvWucNSCh1CBM0QTaLn73Y7GFO3'
    ```
    Sonra `dnscrypt-proxy.exe -service install` ve `-service start` (workDir=dnsDir). Uninstall: `-service stop`, `-service uninstall`.

- [ ] Step 1: Test yaz. Hepsi `DryRunRunner`/sahte runner ile, komut dizeleri birebir karşılaştırılır:
  - `Defender_add_command_exact`
  - `Delete_service_treats_1060_as_success`
  - `Dns_revert_restores_dhcp_or_static`: iki durum.
  - `DnsCrypt_toml_written_and_service_installed`
  - `Conflicts_exclude_own_service`
- [ ] Step 2: FAIL.
- [ ] Step 3: Kodu yaz. Kayıt defteri okuması `IRegistryReader` arkasında olsun ki test edilebilsin.
- [ ] Step 4: PASS.
- [ ] Step 5: Commit `sistem işlemleri`.

### Task 7: İndirme ve hash doğrulama

**Files:**
- Create: `src/ZapretGui.Core/Download/PinnedArtifacts.cs`, `src/ZapretGui.Core/Download/ArtifactFetcher.cs`
- Test: `tests/ZapretGui.Core.Tests/FetcherTests.cs`

**Interfaces:**
- Produces: `record PinnedFile(string ZipEntry, string TargetName, string Sha256)`; `record Artifact(string Url, string? ZipSha256, IReadOnlyList<PinnedFile> Files)`. `PinnedArtifacts.Zapret` ve `PinnedArtifacts.DnsCrypt` Global Constraints'teki değerlerle tanımlanır.
- Produces: `class ArtifactFetcher(HttpMessageHandler handler)`; `Task FetchAsync(Artifact a, string downloadDir, string targetDir, CancellationToken ct)`:
  - Zip `downloadDir` altına indirilir. ZipSha256 doluysa doğrulanır.
  - Yalnız listedeki girişler çıkarılır, her biri hash ile doğrulanır, sonra `targetDir` içine kopyalanır.
  - Herhangi bir uyuşmazlıkta `HashMismatchException(string name)` atılır ve targetDir'e hiçbir dosya yazılmaz (önce geçici alt klasöre çıkar, hepsi doğrulanınca taşı).
  - Zip her durumda sonunda silinir.

- [ ] Step 1: Test yaz. Bellekte üretilen bir zip ve sahte `HttpMessageHandler` kullanılır:
  - `Extracts_only_pinned_files`
  - `Wrong_file_hash_throws_and_writes_nothing`
  - `Wrong_zip_hash_throws`
  - `Zip_deleted_after_fetch`
- [ ] Step 2: FAIL.
- [ ] Step 3: Kodu yaz.
- [ ] Step 4: PASS.
- [ ] Step 5: Commit `doğrulamalı indirme`.

### Task 8: Bağlantı testi ve otomatik bul

**Files:**
- Create: `src/ZapretGui.Core/Probe/IProbe.cs`, `HttpsProbe.cs`, `AutoFinder.cs`
- Test: `tests/ZapretGui.Core.Tests/AutoFinderTests.cs`

**Interfaces:**
- Produces: `interface IProbe { Task<bool> CheckAsync(Uri target, CancellationToken ct); }`. `HttpsProbe` 8 sn zaman aşımıyla GET yapar. Başarı şartı: yanıt kodu ne olursa olsun TLS tamamlanmış ve gövdenin en az `min(gövde, 32 KB)` kısmı okunmuş olmalı. Bu, 16–20 KB'ta donan bağlantıları yakalar.
- Produces: `interface IStrategyRunner { IDisposable Start(IReadOnlyList<string> args); }`. Gerçek uygulama winws.exe'yi gizli alt süreç olarak başlatır, Dispose'da öldürür. 1,5 sn bekledikten sonra döner.
- Produces: `class AutoFinder(IStrategyRunner runner, IProbe probe)`; `Task<AutoFindResult> FindAsync(AppSettings s, Paths p, IProgress<string> progress, CancellationToken ct)`:
  - PresetCatalog sırasıyla her preset için ArgumentBuilder → runner.Start → seçili grupların ProbeTargets'ları paralel test edilir → skor.
  - Tüm hedefler geçen ilk preset'te durur. Hiçbiri tam geçmezse en yüksek skorlu preset döner.
  - `record AutoFindResult(string PresetId, int Passed, int Total, IReadOnlyList<(string PresetId, int Passed)> All)`.
  - Başlamadan önce baz ölçüm yapılır (strateji yokken). Baz ölçümde zaten açılan hedefler skora katılmaz; hepsi açıksa sonuç "engel yok" olur (`Total=0`).

- [ ] Step 1: Test yaz. Sahte runner ve preset'e göre sonuç dönen sahte probe kullanılır:
  - `Stops_at_first_full_pass`
  - `Falls_back_to_best_score`
  - `Baseline_open_targets_excluded`
  - `No_block_returns_total_zero`
  - `Runner_disposed_after_each_preset`
- [ ] Step 2: FAIL.
- [ ] Step 3: Kodu yaz.
- [ ] Step 4: PASS.
- [ ] Step 5: Commit `otomatik bul`.

### Task 9: Kurulum yöneticisi (akışlar)

**Files:**
- Create: `src/ZapretGui.Core/Install/Installer.cs`
- Test: `tests/ZapretGui.Core.Tests/InstallerTests.cs`

**Interfaces:**
- Consumes: Görev 1–8'deki tüm tipler.
- Produces: `class Installer(Paths p, ISystemOps ops, ArtifactFetcher fetcher, ChangeJournal journal)`:
  - `Task InstallAsync(AppSettings s, IProgress<string> progress, CancellationToken ct)`. Adım sırası kesindir:
    1. Çakışma kontrolü: çakışan bir servis varsa `ConflictException(list)` atılır.
    2. Klasör oluşturulur, kayda `FilesCreated` yazılır.
    3. Defender istisnası eklenir, `HasDefenderExclusion` ile doğrulanır. Doğrulanamazsa `DefenderException` atılır. Kayda `DefenderExclusionAdded` yazılır.
    4. zapret indirilir (Engine).
    5. DnsCrypt açıksa: dnscrypt indirilir (Dns), kurulur, kayda `ServiceCreated("dnscrypt-proxy")` yazılır. Ardından CaptureDns → her bağdaştırıcı için SetDnsLocal ve kayda o bağdaştırıcının `DnsChanged` girişi yazılır.
    6. Ayarlar kaydedilir, ListWriter.Write ve ScriptWriter.WriteAll çalışır.
    7. `RunBat(kur.bat)`; kayda `ServiceCreated("zapretgui")` ve `WinDivertUsed` yazılır.
    8. ServiceState == "RUNNING" kontrol edilir, değilse `InstallException` atılır.
  - `Task ApplyAsync(AppSettings s, ...)`: ayarları kaydeder, liste ve betikleri yeniden yazar, `kur.bat` çalıştırır. Bu sırada DnsCrypt açılıp kapandıysa 5. adım uygulanır ya da o adımın girişleri geri alınır.
  - `void Stop()` / `void Start()`: durdur.bat / baslat.bat.
  - `UndoReport Uninstall()`: `journal.UndoAll(ops)`.
  - `InstallStatus Status()`: `record InstallStatus(bool Installed, string? ServiceState, bool DnsCryptRunning, bool DefenderExcluded, string? PresetId)`.

- [ ] Step 1: Test yaz. FakeSystemOps ve sahte fetcher (`HashMismatchException` fırlatabilir) kullanılır:
  - `Install_steps_in_order_and_journaled`
  - `Install_failure_after_defender_step_is_still_revertible`: fetch hata verir, Uninstall istisnayı ve klasörü geri alır.
  - `Defender_not_verified_aborts_before_download`
  - `Conflict_aborts_before_any_change`
  - `Apply_toggling_dnscrypt_off_reverts_dns`
- [ ] Step 2: FAIL.
- [ ] Step 3: Kodu yaz.
- [ ] Step 4: PASS.
- [ ] Step 5: Commit `kurulum akışları`.

### Task 10: WPF arayüzü

**Files:**
- Create: `src/ZapretGui.App/ZapretGui.App.csproj` (net10.0-windows, UseWPF, single-file publish ayarları), `app.manifest` (asInvoker), `App.xaml(.cs)`, `MainWindow.xaml(.cs)`, `ViewModels/MainViewModel.cs`, `Help/Explanations.cs`, `Theme.xaml`

**Interfaces:**
- Consumes: `Installer`, `AutoFinder`, `SettingsStore`, `PresetCatalog`, `SiteGroups`, `Explanations`.
- Davranış:
  - **Açılış:** yönetici değilse ve `--dry-run` verilmemişse üstte bir uyarı bandı ve "Yönetici olarak yeniden başlat" düğmesi görünür (`ProcessStartInfo{Verb="runas", UseShellExecute=true}`), sistem düğmeleri pasif olur. `--dry-run` ile açılırsa `DryRunRunner` ve sahte fetcher kullanılır, çalıştırılacak komutlar alt paneldeki "Kayıt" listesinde gösterilir.
  - **Ana sekme:**
    - Büyük durum kartı: yeşil "Çalışıyor · Ayar: Vodafone 1", gri "Kurulu değil", sarı "Durduruldu".
    - Düğmeler: **Kur** (kurulu değilse), **Uygula**, **Durdur/Başlat**, **Otomatik bul**, **Tamamen kaldır** (onay penceresiyle).
    - Ayrıca DNS, Defender ve servis için üç küçük durum rozeti.
  - **Ayarlar > Basit:** hazır ayar açılır listesi (altında açıklaması), kapsam seçimi (iki seçenek, her birinin açıklamasıyla), site grubu onay kutuları, "Kendi sitelerim" metin kutusu (satır başına bir alan adı; geçersiz satırlar kırmızıyla listelenir), "Windows açılınca çalışsın", "Şifreli DNS (dnscrypt-proxy)", "QUIC (UDP 443)".
  - **Ayarlar > Gelişmiş:** "Özel yöntem kullan" anahtarı. Açıksa Method (çoklu seçim), SplitPos, Ttl/AutoTtl, Fooling (çoklu seçim) ve Repeats alanları görünür. Her alanın yanında ⓘ simgesi ve ToolTip olarak `Explanations` metni durur. Kaydetmeden önce `ArgValidator` çalışır ve hata alanın altında gösterilir. Alt kısımda üretilen tam argüman satırı salt okunur bir kutuda "Önizleme" olarak görünür.
  - **Explanations metinleri:** Yol Haritası 5. bölümdeki cümleler aynen kullanılır.
  - **Tema:** koyu lacivert zemin (#0F172A), kartlar #1E293B, vurgu #22C55E (çalışıyor), #F59E0B (uyarı), #EF4444 (kaldır). Köşeler 12 px yuvarlatılır, Segoe UI Variable kullanılır, durum değişiminde 150 ms renk geçişi olur.
- Uzun işlemler `async` çalışır. İlerleme mesajları "Kayıt" paneline yazılır. Hata olursa Türkçe mesaj kutusu çıkar, ayrıntı panelde kalır.

- [ ] Step 1: `dotnet build` → 0 hata, 0 uyarı.
- [ ] Step 2: `ZapretGui.App.exe --dry-run` ile aç.
  - Kur'a bas, Kayıt panelinde sırasıyla Defender, indirme (sahte), dnscrypt, DNS ve `kur.bat` adımları görünmeli.
  - Gelişmiş sekmede Ttl=0 gir, alan hatası görünmeli.
  - Ekran görüntüsü al.
- [ ] Step 3: Commit `arayüz`.

### Task 11: Son kontrol ve ev testi hazırlığı

- [ ] Step 1: `dotnet test` → tüm testler PASS. `dotnet publish src/ZapretGui.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish` → `publish\ZapretGui.App.exe`.
- [ ] Step 2: Bütün dal için kod incelemesi (`code-review` skill'i, yüksek etkili model). Önemli bulgular düzeltilir.
- [ ] Step 3: Yol Haritası'na "Ev testi kontrol listesi" eklenir:
  1. Exe'yi aç, yönetici olarak yeniden başlat.
  2. Kur.
  3. Otomatik bul.
  4. Discord, Steam ve Wattpad'i aç.
  5. Yeniden başlat ve kontrol et.
  6. Tamamen kaldır ve kontrol et: `sc query zapretgui`, `sc query WinDivert`, `Get-MpPreference`, DNS ayarları eski haline döndü mü.
- [ ] Step 4: Commit `sürüm 0.1`.
