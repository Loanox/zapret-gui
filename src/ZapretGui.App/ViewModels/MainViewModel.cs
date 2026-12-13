using ThemeMode = ZapretGui.Core.Settings.ThemeMode; // System.Windows.ThemeMode ile çakışmasın
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ZapretGui.App.Help;
using ZapretGui.App.Infrastructure;
using ZapretGui.Core.Download;
using ZapretGui.Core.Install;
using ZapretGui.Core.Journal;
using ZapretGui.Core.Logging;
using ZapretGui.Core.Probe;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Theming;
using ZapretGui.Core.Sites;
using ZapretGui.Core.Strategy;
using ZapretGui.Core.SystemOps;

namespace ZapretGui.App.ViewModels;

/// <summary>Durum kartının anlamsal rengi; gerçek renk temadan çözülür (bkz. MainWindow).</summary>
public enum StatusTone { Neutral, Good, Warn }

public sealed class MainViewModel : ObservableObject
{
    private readonly AppServices _svc;
    private readonly LogSink _log;
    private bool _loading;

    public MainViewModel(AppServices svc, LogSink log, ThemeManager? theme = null,
        ThemeMode persistedMode = ThemeMode.System, string persistedPalette = Palettes.DefaultId)
    {
        _svc = svc;
        _log = log;
        _theme = theme;
        _persistedMode = persistedMode;
        _persistedPalette = persistedPalette;
        _themeMode = theme?.Mode ?? persistedMode;
        _paletteId = theme?.PaletteId ?? Palettes.Get(persistedPalette).Id;
        PaletteOptions = [.. Palettes.All.Select(p => new PaletteOption(p, o => SelectPalette(o.Id)))];
        SyncPaletteSelection();

        Methods = [.. CustomStrategyForm.MethodOptions.Select(m => new SelectableOption(m, m, OnAdvancedChanged))];
        Foolings = [.. CustomStrategyForm.FoolingOptions.Select(f => new SelectableOption(f, f, OnAdvancedChanged))];

        InstallCommand = new AsyncRelayCommand(InstallAsync, () => CanAct && !IsInstalled);
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, () => CanAct && IsInstalled);
        ToggleRunCommand = new AsyncRelayCommand(ToggleRunAsync, () => CanAct && IsInstalled);
        PrimaryCommand = new AsyncRelayCommand(PrimaryAsync, () => CanAct);
        AutoFindCommand = new AsyncRelayCommand(() => AutoFindAsync(deep: true, skipPresets: false), () => CanAct);
        DeepScanCommand = new AsyncRelayCommand(() => AutoFindAsync(deep: true, skipPresets: true), () => CanAct);
        TempCommand = new AsyncRelayCommand(ToggleTempAsync, () => Temp.Enabled);
        ShortcutCommand = new RelayCommand(CreateShortcut);
        _tempTimer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => _ = CheckTempAsync(), Dispatcher.CurrentDispatcher);
        _tempTimer.Stop();
        CancelFindCommand = new RelayCommand(() => _findCts?.Cancel(), () => IsFinding);
        UninstallCommand = new AsyncRelayCommand(UninstallAsync, () => CanAct && HasJournal);
        RefreshCommand = new AsyncRelayCommand(() => { _forceStatusLog = true; return RunAsync("Durum okunuyor…", () => Task.CompletedTask); }, () => !IsBusy);
        ElevateCommand = new RelayCommand(Elevate);
        ClearLogCommand = new RelayCommand(() => _log.Lines.Clear());
        CopyLogCommand = new RelayCommand(CopyLog);
    }

    // ---- Mod ----
    public bool IsDryRun => _svc.DryRun;
    public bool NeedsElevation => !_svc.IsAdmin && !_svc.DryRun;
    public bool CanUseSystem => (_svc.IsAdmin || _svc.DryRun) && _svc.JournalError is null;
    public bool HasJournalError => _svc.JournalError is not null;
    public string JournalErrorText => _svc.JournalError is { } p
        ? $"Değişiklik kaydı okunamadı ya da bozuk: {p}. Dosyaya dokunulmadı; sistem düğmeleri kapalı."
        : "";
    public string WindowTitle => _svc.DryRun ? "Zapret GUI · DENEME MODU" : "Zapret GUI";
    public string VersionText { get; } = "Sürüm " + (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "?");
    public ObservableCollection<LogLine> Log => _log.Lines;

    // ---- Meşguliyet ----
    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set { if (Set(ref _isBusy, value)) { OnPropertyChanged(nameof(Temp)); CommandManager.InvalidateRequerySuggested(); } }
    }

    private string _busyText = "";
    public string BusyText { get => _busyText; private set => Set(ref _busyText, value); }

    // Geçici çalışırken Kur/Başlat/Otomatik bul/Uygula/Kaldır kapalı: winws zaten çalışıyor, ikinci bir WinDivert süreci çakışır.
    private bool CanAct => CanUseSystem && !IsBusy && !IsTemp;

    // ---- Durum ----
    private StatusKind _status = StatusKind.Unknown;
    public StatusKind Status { get => _status; private set => Set(ref _status, value); }

    private string _statusTitle = "Durum okunuyor…";
    public string StatusTitle { get => _statusTitle; private set => Set(ref _statusTitle, value); }

    private string _statusDetail = "";
    public string StatusDetail { get => _statusDetail; private set => Set(ref _statusDetail, value); }

    private string _statusGlyph = "";
    public string StatusGlyph { get => _statusGlyph; private set => Set(ref _statusGlyph, value); }

    private StatusTone _statusTone = StatusTone.Neutral;
    public StatusTone StatusTone { get => _statusTone; private set => Set(ref _statusTone, value); }

    private bool _isInstalled;
    public bool IsInstalled { get => _isInstalled; private set { if (Set(ref _isInstalled, value)) OnPrimaryChanged(); } }

    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        private set { if (Set(ref _isRunning, value)) { OnPropertyChanged(nameof(ToggleRunText)); OnPrimaryChanged(); } }
    }

    // ---- Geçici çalıştırma (servis kurmadan; program kapanınca biter) ----
    private bool _isTemp;
    /// <summary>winws şu an geçici olarak (bu programın çocuğu olarak) çalışıyor.</summary>
    public bool IsTemp
    {
        get => _isTemp;
        private set { if (Set(ref _isTemp, value)) OnPrimaryChanged(); }
    }

    private bool _filesPresent;
    private bool _forceStatusLog;
    private string? _lastStatusLine;

    public MainActions.TempButton Temp => MainActions.Temporary(_svc.IsAdmin || _svc.DryRun, _svc.JournalError is null,
        IsBusy, _filesPresent, IsRunning, IsTemp);

    private readonly DispatcherTimer _tempTimer;

    // Tek ana düğme: kurulu değilse Kur, kurulu ve duruyorsa Başlat, çalışıyorsa Durdur.
    public PrimaryAction PrimaryKind => MainActions.Primary(IsInstalled, IsRunning);
    public string PrimaryText => MainActions.PrimaryText(PrimaryKind);
    public string PrimaryGlyph => MainActions.PrimaryGlyph(PrimaryKind);

    private void OnPrimaryChanged()
    {
        OnPropertyChanged(nameof(PrimaryKind));
        OnPropertyChanged(nameof(PrimaryText));
        OnPropertyChanged(nameof(PrimaryGlyph));
        OnPropertyChanged(nameof(ShowApply));
        OnPropertyChanged(nameof(Temp));
        CommandManager.InvalidateRequerySuggested();
    }

    // Ayarlar sekmesinde yapılıp servise henüz yazılmamış değişiklik var mı (Uygula düğmesi buna bağlı).
    private bool _hasPendingChanges;
    public bool HasPendingChanges
    {
        get => _hasPendingChanges;
        private set { if (Set(ref _hasPendingChanges, value)) OnPropertyChanged(nameof(ShowApply)); }
    }
    public bool ShowApply => MainActions.ShowApply(IsInstalled, HasPendingChanges);

    private string _statusSummary = "";
    public string StatusSummary { get => _statusSummary; private set => Set(ref _statusSummary, value); }

    public string ToggleRunText => IsRunning ? "Durdur" : "Başlat";

    private bool _hasJournal;
    public bool HasJournal { get => _hasJournal; private set => Set(ref _hasJournal, value); }

    private string _dnsBadge = "—";
    public string DnsBadge { get => _dnsBadge; private set => Set(ref _dnsBadge, value); }
    private bool _dnsOk;
    public bool DnsOk { get => _dnsOk; private set => Set(ref _dnsOk, value); }

    private string _defenderBadge = "—";
    public string DefenderBadge { get => _defenderBadge; private set => Set(ref _defenderBadge, value); }
    private bool _defenderOk;
    public bool DefenderOk { get => _defenderOk; private set => Set(ref _defenderOk, value); }

    private string _serviceBadge = "—";
    public string ServiceBadge { get => _serviceBadge; private set => Set(ref _serviceBadge, value); }
    private bool _serviceOk;
    public bool ServiceOk { get => _serviceOk; private set => Set(ref _serviceOk, value); }

    private string _autoFindResult = "";
    public string AutoFindResult { get => _autoFindResult; private set => Set(ref _autoFindResult, value); }

    // ---- Basit ayarlar ----
    public IReadOnlyList<Preset> Presets => PresetCatalog.All;

    private Preset _selectedPreset = PresetCatalog.All[0];
    public Preset SelectedPreset
    {
        get => _selectedPreset;
        set { if (value is not null && Set(ref _selectedPreset, value)) OnSettingsChanged(); }
    }

    private bool _scopeListed;
    public bool ScopeListed
    {
        get => _scopeListed;
        set
        {
            if (!Set(ref _scopeListed, value)) return;
            OnPropertyChanged(nameof(ScopeAll));
            OnSettingsChanged();
        }
    }

    public bool ScopeAll
    {
        get => !_scopeListed;
        set => ScopeListed = !value;
    }

    private string _userDomainsText = "";
    public string UserDomainsText
    {
        get => _userDomainsText;
        set { if (Set(ref _userDomainsText, value)) OnSettingsChanged(); }
    }

    public ObservableCollection<string> InvalidDomains { get; } = [];

    private bool _autoStart;
    public bool AutoStart { get => _autoStart; set { if (Set(ref _autoStart, value)) OnSettingsChanged(); } }

    private bool _dnsCrypt;
    public bool DnsCrypt { get => _dnsCrypt; set { if (Set(ref _dnsCrypt, value)) OnSettingsChanged(); } }

    private bool _quic;
    public bool Quic { get => _quic; set { if (Set(ref _quic, value)) OnSettingsChanged(); } }

    // ---- Görünüm (anında uygulanır; servisle ilgisi yok, "Uygula"yı açmaz) ----
    private readonly ThemeManager? _theme;
    private readonly object _appearanceLock = new();
    // Dosyaya yazılacak seçim; komut satırıyla verilen geçici tema buna karışmaz.
    private ThemeMode _persistedMode;
    private string _persistedPalette;
    private ThemeMode _themeMode;
    private string _paletteId;

    public IReadOnlyList<PaletteOption> PaletteOptions { get; }

    public bool ThemeLight { get => _themeMode == ThemeMode.Light; set { if (value) SelectTheme(ThemeMode.Light); } }
    public bool ThemeDark { get => _themeMode == ThemeMode.Dark; set { if (value) SelectTheme(ThemeMode.Dark); } }
    public bool ThemeSystem { get => _themeMode == ThemeMode.System; set { if (value) SelectTheme(ThemeMode.System); } }

    /// <summary>Açılır tema seçimi: 0 Açık, 1 Koyu, 2 Windows'a uy (ThemeMode sırası).</summary>
    public int ThemeIndex
    {
        get => (int)_themeMode;
        set { if (value is >= 0 and <= 2) SelectTheme((ThemeMode)value); }
    }

    /// <summary>Açılır palet seçimi.</summary>
    public PaletteOption? SelectedPalette
    {
        get => PaletteOptions.FirstOrDefault(o => o.Id == _paletteId);
        set { if (value is not null) SelectPalette(value.Id); }
    }

    private void SelectTheme(ThemeMode mode)
    {
        if (_themeMode == mode) return;
        _themeMode = mode;
        _persistedMode = mode;
        OnPropertyChanged(nameof(ThemeLight));
        OnPropertyChanged(nameof(ThemeDark));
        OnPropertyChanged(nameof(ThemeSystem));
        OnPropertyChanged(nameof(ThemeIndex));
        ApplyAppearance();
    }

    private void SelectPalette(string id)
    {
        if (_paletteId == id) return;
        _paletteId = id;
        _persistedPalette = id;
        SyncPaletteSelection();
        OnPropertyChanged(nameof(SelectedPalette));
        ApplyAppearance();
    }

    private void SyncPaletteSelection()
    {
        foreach (var o in PaletteOptions) o.Load(o.Id == _paletteId);
    }

    private void ApplyAppearance()
    {
        _theme?.Apply(_themeMode, _paletteId);
        var (mode, palette) = (_persistedMode, _persistedPalette);
        _ = Task.Run(() => SaveAppearance(mode, palette));
    }

    private void SaveAppearance(ThemeMode mode, string palette)
    {
        try
        {
            lock (_appearanceLock)
            {
                AppearanceStore.Save(_svc.AppearanceFile, new Appearance(mode, palette));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Warn("Görünüm seçimi dosyaya yazılamadı (bu oturumda geçerli): " + e.Message);
        }
    }

    // ---- Gelişmiş ----
    private bool _useCustom;
    public bool UseCustom { get => _useCustom; set { if (Set(ref _useCustom, value)) OnAdvancedChanged(); } }

    public ObservableCollection<SelectableOption> Methods { get; }
    public ObservableCollection<SelectableOption> Foolings { get; }

    private string _splitPos = "";
    public string SplitPos { get => _splitPos; set { if (Set(ref _splitPos, value)) OnAdvancedChanged(); } }

    private string _ttl = "";
    public string Ttl { get => _ttl; set { if (Set(ref _ttl, value)) OnAdvancedChanged(); } }

    private string _autoTtl = "";
    public string AutoTtl { get => _autoTtl; set { if (Set(ref _autoTtl, value)) OnAdvancedChanged(); } }

    private string _repeats = "";
    public string Repeats { get => _repeats; set { if (Set(ref _repeats, value)) OnAdvancedChanged(); } }

    private int? _splitSeqOvl;
    private string? _fakeTlsMod;

    private string? _customNote;
    /// <summary>Özel yöntem tarama ile bulunduysa "Tarama ile bulundu: ..."; elle değiştirilince silinir.</summary>
    public string CustomNote => UseCustom ? _customNote ?? "" : "";
    public ICommand BackToPresetCommand => _backToPreset ??= new RelayCommand(() => UseCustom = false);
    private ICommand? _backToPreset;

    // ---- Tarama ilerlemesi ----
    private CancellationTokenSource? _findCts;
    private bool _isFinding;
    public bool IsFinding
    {
        get => _isFinding;
        private set { if (Set(ref _isFinding, value)) CommandManager.InvalidateRequerySuggested(); }
    }
    private double _findPercent;
    public double FindPercent { get => _findPercent; private set => Set(ref _findPercent, value); }
    private string _findText = "";
    public string FindText { get => _findText; private set => Set(ref _findText, value); }
    private string _findEta = "";
    public string FindEta { get => _findEta; private set => Set(ref _findEta, value); }

    private IReadOnlyDictionary<string, string> _errors = new Dictionary<string, string>();
    public string MethodError => _errors.GetValueOrDefault(CustomStrategyForm.MethodField, "");
    public string SplitPosError => _errors.GetValueOrDefault(CustomStrategyForm.SplitPosField, "");
    public string TtlError => _errors.GetValueOrDefault(CustomStrategyForm.TtlField, "");
    public string AutoTtlError => _errors.GetValueOrDefault(CustomStrategyForm.AutoTtlField, "");
    public string FoolingError => _errors.GetValueOrDefault(CustomStrategyForm.FoolingField, "");
    public string RepeatsError => _errors.GetValueOrDefault(CustomStrategyForm.RepeatsField, "");

    private string _preview = "";
    public string Preview { get => _preview; private set => Set(ref _preview, value); }

    private bool _previewOk = true;
    public bool PreviewOk { get => _previewOk; private set => Set(ref _previewOk, value); }

    // ---- Komutlar ----
    public ICommand InstallCommand { get; }
    public ICommand ApplyCommand { get; }
    public ICommand ToggleRunCommand { get; }
    public ICommand PrimaryCommand { get; }
    public ICommand AutoFindCommand { get; }
    public ICommand DeepScanCommand { get; }
    public ICommand TempCommand { get; }
    public ICommand ShortcutCommand { get; }
    public ICommand CancelFindCommand { get; }
    public ICommand UninstallCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ElevateCommand { get; }
    public ICommand ClearLogCommand { get; }
    public ICommand CopyLogCommand { get; }

    // =====================================================================

    public async Task InitializeAsync()
    {
        _log.Write(_svc.DryRun
            ? $"Deneme modu: sisteme dokunulmuyor. Dosyalar {_svc.Paths.Root} altına yazılır."
            : "Zapret GUI açıldı.");
        if (NeedsElevation) _log.Warn("Yönetici izni yok: sistem düğmeleri pasif.");
        if (HasJournalError) _log.Error(JournalErrorText);

        await RunAsync("Ayarlar okunuyor…", async () =>
        {
            AppSettings s;
            try { s = await Task.Run(() => SettingsStore.Load(_svc.Paths.SettingsFile)); }
            catch (SettingsCorruptException e)
            {
                _log.Error(e.ToString());
                MessageBox.Show(e.Message + "\nVarsayılan ayarlarla devam ediliyor.", "Zapret GUI",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                s = new AppSettings();
            }
            LoadSettings(s);
        });
    }

    private void LoadSettings(AppSettings s)
    {
        _loading = true;
        try
        {
            SelectedPreset = PresetCatalog.All.FirstOrDefault(p => p.Id == s.PresetId) ?? PresetCatalog.All[0];
            ScopeListed = s.Scope == Scope.ListedOnly;
            UserDomainsText = string.Join(Environment.NewLine, s.UserDomains);
            AutoStart = s.AutoStart;
            DnsCrypt = s.DnsCrypt;
            Quic = s.Quic;

            var form = s.Custom is { } c ? CustomStrategyForm.From(c) : CustomStrategyForm.From(new CustomStrategy(SelectedPreset.Method,
                SelectedPreset.SplitPos, SelectedPreset.SplitSeqOvl, SelectedPreset.Ttl, SelectedPreset.AutoTtl, SelectedPreset.Fooling, SelectedPreset.Repeats, SelectedPreset.FakeTlsMod));
            foreach (var m in Methods) m.Load(form.Methods.Contains(m.Value));
            foreach (var f in Foolings) f.Load(form.Fooling.Contains(f.Value));
            SplitPos = form.SplitPos;
            Ttl = form.Ttl;
            AutoTtl = form.AutoTtl;
            Repeats = form.Repeats;
            _splitSeqOvl = form.SplitSeqOvl;
            _fakeTlsMod = form.FakeTlsMod;
            _customNote = s.Custom is not null ? s.CustomNote : null;
            UseCustom = s.Custom is not null;
        }
        finally { _loading = false; }
        _noteForm = FormKey();
        OnAdvancedChanged();
        HasPendingChanges = false; // yüklenen ayar servise yazılanla aynı kabul edilir
    }

    private void OnSettingsChanged()
    {
        if (_loading) return;
        HasPendingChanges = true;
        UpdateInvalidDomains();
        UpdatePreview();
    }

    private void OnAdvancedChanged()
    {
        if (_loading) return;
        _errors = UseCustom ? Form().Parse().Errors : new Dictionary<string, string>();
        // Alanlar elle değiştiyse "tarama ile bulundu" notu artık doğru değil (açma/kapama notu silmez).
        if (_customNote is not null && UseCustom && _noteForm is not null && _noteForm != FormKey()) _customNote = null;
        OnPropertyChanged(nameof(CustomNote));
        foreach (var n in new[] { nameof(MethodError), nameof(SplitPosError), nameof(TtlError), nameof(AutoTtlError), nameof(FoolingError), nameof(RepeatsError) })
            OnPropertyChanged(n);
        OnSettingsChanged();
    }

    private string? _noteForm;

    private string FormKey() => string.Join("|", Methods.Where(m => m.IsSelected).Select(m => m.Value)) + "#" + SplitPos + "#" + Ttl +
        "#" + AutoTtl + "#" + string.Join(",", Foolings.Where(f => f.IsSelected).Select(f => f.Value)) + "#" + Repeats;

    private CustomStrategyForm Form() => new()
    {
        Methods = Methods.Where(m => m.IsSelected).Select(m => m.Value).ToList(),
        SplitPos = SplitPos,
        Ttl = Ttl,
        AutoTtl = AutoTtl,
        Fooling = Foolings.Where(f => f.IsSelected).Select(f => f.Value).ToList(),
        Repeats = Repeats,
        SplitSeqOvl = _splitSeqOvl,
        FakeTlsMod = _fakeTlsMod,
    };

    private IEnumerable<string> DomainLines() =>
        UserDomainsText.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);

    private void UpdateInvalidDomains()
    {
        InvalidDomains.Clear();
        foreach (var l in DomainLines().Where(l => ListWriter.NormalizeDomain(l) is null)) InvalidDomains.Add(l);
    }

    private void UpdatePreview()
    {
        var s = BuildSettings(out var error);
        if (s is null)
        {
            Preview = error;
            PreviewOk = false;
            return;
        }
        try
        {
            Preview = "winws.exe " + string.Join(" ", ArgumentBuilder.Build(s, PresetCatalog.Get(s.PresetId), _svc.Paths));
            PreviewOk = true;
        }
        catch (ArgumentException e)
        {
            Preview = e.Message;
            PreviewOk = false;
        }
    }

    /// <summary>Formdaki değerlerden ayar üretir; Gelişmiş alanlarda hata varsa null döner.</summary>
    private AppSettings? BuildSettings(out string error)
    {
        error = "";
        CustomStrategy? custom = null;
        if (UseCustom)
        {
            var r = Form().Parse();
            if (r.Strategy is null)
            {
                error = "Gelişmiş sekmedeki hatalı alanları düzeltin.";
                return null;
            }
            custom = r.Strategy;
        }
        return new AppSettings
        {
            PresetId = SelectedPreset.Id,
            Scope = ScopeListed ? Scope.ListedOnly : Scope.AllSites,
            Groups = SiteGroups.Default(),
            UserDomains = [.. DomainLines().Select(ListWriter.NormalizeDomain).Where(d => d is not null).Select(d => d!).Distinct()],
            AutoStart = AutoStart,
            DnsCrypt = DnsCrypt,
            Quic = Quic,
            Custom = custom,
            CustomNote = custom is null ? null : _customNote,
        };
    }

    private AppSettings? SettingsOrWarn()
    {
        var s = BuildSettings(out var error);
        if (s is null)
            MessageBox.Show(error, "Zapret GUI", MessageBoxButton.OK, MessageBoxImage.Warning);
        return s;
    }

    // ---- İşlemler ----

    private async Task RunAsync(string busyText, Func<Task> op)
    {
        if (IsBusy) return;
        IsBusy = true;
        BusyText = busyText;
        try { await op(); }
        catch (Exception e)
        {
            _log.Error("Hata: " + e);
            MessageBox.Show(Friendly(e), "Zapret GUI · Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            await RefreshStatusAsync();
            IsBusy = false;
            BusyText = "";
        }
    }

    private static string Friendly(Exception e) => e switch
    {
        ConflictException c => "Başka bir WinDivert aracı çalışıyor: " + string.Join(", ", c.Services) +
            ".\nÖnce o programı kapatın ya da kaldırın; Zapret GUI onu silmez.",
        DefenderException => "Windows Defender istisnası eklenemedi ya da doğrulanamadı. Kurulum durduruldu; " +
            "yapılan adımları Tamamen kaldır ile geri alabilirsiniz.",
        HashMismatchException h => $"İndirilen dosya doğrulanamadı ({h.Name}). Güvenlik için kurulum durduruldu.",
        HttpRequestException => "İndirme başarısız oldu. İnternet bağlantınızı denetleyip yeniden deneyin.",
        InstallException => e.Message,
        OperationCanceledException => "İşlem iptal edildi.",
        _ => "Beklenmeyen hata: " + e.Message + "\nAyrıntı Kayıt panelinde.",
    };

    private async Task RefreshStatusAsync()
    {
        if (_svc.JournalError is { } bad)
        {
            // Kayıt okunamadığı için kurulu olup olmadığı bilinemez; durum tahmin edilmez.
            Status = StatusKind.Unknown;
            StatusTitle = "Değişiklik kaydı bozuk";
            StatusDetail = $"{bad} okunamadı. Dosya silinmedi; düzeltilene kadar işlemler kapalı.";
            StatusGlyph = "\uE7BA";
            StatusTone = StatusTone.Warn;
            StatusSummary = "";
            return;
        }
        try
        {
            var (st, custom, files) = await Task.Run(() =>
            {
                using var _ = LogScope.Silence(); // durum okumasının sc/powershell komutları kayda yazılmaz
                var file = _svc.Paths.SettingsFile;
                return (_svc.Installer.Status(), System.IO.File.Exists(file) && SettingsStore.Load(file).Custom is not null,
                    System.IO.File.Exists(_svc.Paths.WinwsExe));
            });
            _filesPresent = files;
            HasJournal = _svc.Journal.Entries.Count > 0;
            ApplyStatus(st, custom);
            var line = $"Durum okundu: kurulum {(st.Installed ? "var" : "yok")} · servis {st.ServiceState ?? "yok"} · " +
                $"şifreli DNS (dnscrypt-proxy) {(st.DnsCryptRunning ? "çalışıyor" : "çalışmıyor")} · " +
                $"Defender istisnası {(st.DefenderExcluded ? "var" : "yok")} · hazır ayar {st.PresetId ?? "—"}" +
                (IsTemp ? " · geçici çalışıyor" : "");
            // Yalnız sonuç öncekinden farklıysa ya da kullanıcı Yenile'ye bastıysa yazılır.
            if (_forceStatusLog || line != _lastStatusLine) _log.Info(line);
            _lastStatusLine = line;
            _forceStatusLog = false;
        }
        catch (Exception e)
        {
            _log.Error("Durum okunamadı: " + e.Message);
            HasJournal = _svc.Journal.Entries.Count > 0;
            Status = StatusKind.Unknown;
            StatusTitle = "Durum okunamadı";
            StatusDetail = e.Message;
            StatusSummary = "";
            StatusGlyph = "";
            StatusTone = StatusTone.Warn;
        }
    }

    private void ApplyStatus(InstallStatus st, bool custom)
    {
        IsInstalled = st.Installed;
        IsRunning = st.ServiceState == "RUNNING";

        switch (MainActions.Kind(st.Installed, IsRunning, IsTemp))
        {
            case StatusKind.Temporary:
                Status = StatusKind.Temporary;
                StatusTitle = MainActions.TemporaryTitle;
                StatusDetail = MainActions.TemporaryDetail;
                StatusGlyph = "\uE916";
                StatusTone = StatusTone.Good;
                break;
            case StatusKind.NotInstalled:
                Status = StatusKind.NotInstalled;
                StatusTitle = "Kurulu değil";
                StatusDetail = HasJournal
                    ? "Yarım kalmış bir kurulum var. Kur ile tamamlayın ya da Tamamen kaldır ile geri alın."
                    : "Başlamak için Kur'a basın. Sonra hazır ayarı Otomatik bul ile seçebilirsiniz.";
                StatusGlyph = "\uE896";
                StatusTone = StatusTone.Neutral;
                break;
            case StatusKind.Running:
                var name = custom ? "Özel" : PresetName(st.PresetId);
                Status = StatusKind.Running;
                StatusTitle = $"Çalışıyor · Ayar: {name}";
                StatusDetail = "zapret servisi arka planda çalışıyor; seçili siteler açık olmalı.";
                StatusGlyph = "\uE73E";
                StatusTone = StatusTone.Good;
                break;
            default:
                Status = StatusKind.Stopped;
                StatusTitle = "Durduruldu";
                StatusDetail = st.ServiceState is null
                    ? "Kurulum tamamlanmadı. Uygula ya da Tamamen kaldır'ı kullanın."
                    : "Servis durdu. Başlat'a basın ya da Uygula ya da Tamamen kaldır'ı kullanın.";
                StatusGlyph = "\uE769";
                StatusTone = StatusTone.Warn;
                break;
        }

        StatusSummary = MainActions.Summary(st.DnsCryptRunning, st.DefenderExcluded, st.ServiceState);
        DnsOk = st.DnsCryptRunning;
        DnsBadge = st.DnsCryptRunning ? "Şifreli" : "Normal";
        DefenderOk = st.DefenderExcluded;
        DefenderBadge = st.DefenderExcluded ? "İstisna var" : "İstisna yok";
        ServiceOk = IsRunning;
        ServiceBadge = st.ServiceState switch
        {
            "RUNNING" => "Çalışıyor",
            "STOPPED" => "Durdu",
            null => "Yok",
            var other => other,
        };
    }

    private static string PresetName(string? id) =>
        PresetCatalog.All.FirstOrDefault(p => p.Id == id)?.Name ?? id ?? "?";

    private async Task InstallAsync()
    {
        var s = SettingsOrWarn();
        if (s is null) return;
        var installedOk = false;
        await RunAsync("Kuruluyor…", async () =>
        {
            if (!await ConfirmDnsChangeAsync(s)) return;
            _log.Write("Kurulum başlıyor.");
            await Task.Run(() => _svc.Installer.InstallAsync(s, _log.Progress(), CancellationToken.None));
            _log.Info("Kurulum tamamlandı.");
            installedOk = true;
        });
        // Kullanıcı hiçbir şey yapıştırmaz: Kur bitince çalışan yöntem kendiliğinden aranır ve uygulanır.
        if (installedOk)
        {
            HasPendingChanges = false;
            _log.Write("Kurulum bitti; çalışan yöntem otomatik aranıyor.");
            await AutoFindAsync(deep: true, skipPresets: false, auto: true);
        }
    }

    private Task ApplyAsync()
    {
        var s = SettingsOrWarn();
        if (s is null) return Task.CompletedTask;
        return RunAsync("Uygulanıyor…", async () =>
        {
            if (!await ConfirmDnsChangeAsync(s)) return;
            _log.Write("Ayarlar uygulanıyor.");
            await Task.Run(() => _svc.Installer.ApplyAsync(s, _log.Progress(), CancellationToken.None));
            _log.Info("Ayarlar uygulandı.");
            HasPendingChanges = false;
        });
    }

    private async Task ToggleTempAsync()
    {
        if (IsTemp)
        {
            StopTemp("Geçici çalıştırma durduruldu.");
            await RefreshStatusAsync();
            return;
        }
        var s = SettingsOrWarn();
        if (s is null) return;
        await RunAsync("Geçici çalıştırılıyor…", async () =>
        {
            _log.Write("Geçici çalıştırma başlıyor: servis kurulmayacak, program kapanınca durur.");
            try
            {
                await Task.Run(() => _svc.Temp.Start(s));
                IsTemp = true;
                _tempTimer.Start();
                _log.Info("Geçici çalışıyor.");
            }
            catch (InvalidOperationException e)
            {
                _log.Error("Geçici çalıştırma başlamadı: " + e.Message);
                MessageBox.Show(e.Message + ".\n\n" + WinwsDiagnostics.StartFailedHint, "Zapret GUI · Geçici çalıştırma",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        });
    }

    private void StopTemp(string message)
    {
        _tempTimer.Stop();
        try { _svc.Temp.Stop(); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            _log.Error("winws durdurulamadı: " + e.Message);
        }
        IsTemp = false;
        _log.Write(message);
    }

    /// <summary>winws kendiliğinden kapandıysa (çökme, başka program) durumu geri alır.</summary>
    private async Task CheckTempAsync()
    {
        if (!IsTemp || !_svc.Temp.CheckExited()) return;
        _tempTimer.Stop();
        IsTemp = false;
        _log.Error("Geçici çalışan winws beklenmedik şekilde kapandı.");
        await RefreshStatusAsync();
    }

    /// <summary>Pencere kapanırken: geçici winws'yi açıkça durdurur (iş nesnesi de yedek olarak öldürür).</summary>
    public void Shutdown()
    {
        _tempTimer.Stop();
        try { _svc.Temp.Stop(); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
    }

    private Task PrimaryAsync() => PrimaryKind == PrimaryAction.Install ? InstallAsync() : ToggleRunAsync();

    private Task ToggleRunAsync()
    {
        var stop = IsRunning;
        return RunAsync(stop ? "Durduruluyor…" : "Başlatılıyor…", async () =>
        {
            _log.Write(stop ? "Servis durduruluyor." : "Servis başlatılıyor.");
            await Task.Run(stop ? _svc.Installer.Stop : _svc.Installer.Start);
        });
    }

    private Task AutoFindAsync(bool deep, bool skipPresets, bool auto = false)
    {
        var s = SettingsOrWarn();
        if (s is null) return Task.CompletedTask;
        if (!_svc.DryRun && !System.IO.File.Exists(_svc.Paths.WinwsExe))
        {
            MessageBox.Show("Otomatik bul için önce Kur'u kullanın.", "Zapret GUI", MessageBoxButton.OK, MessageBoxImage.Information);
            return Task.CompletedTask;
        }
        var installed = IsInstalled || auto;

        return RunAsync(skipPresets ? "Derin tarama…" : "Otomatik bulunuyor…", async () =>
        {
            AutoFindResult = "";
            if (installed && !auto && !await ConfirmDnsChangeAsync(s)) return;
            _log.Write(skipPresets ? "Derin tarama başlıyor." : "Otomatik bul başlıyor.");

            using var cts = new CancellationTokenSource();
            _findCts = cts;
            FindPercent = 0;
            FindText = "Engelsiz durum ölçülüyor…";
            FindEta = "";
            IsFinding = true;
            var clock = Stopwatch.StartNew();
            var progress = new Progress<FindProgress>(p =>
            {
                FindPercent = p.Total == 0 ? 0 : 100.0 * p.Done / p.Total;
                if (p.Phase == "Ölçüm") { FindText = "Engelsiz durum ölçülüyor…"; return; }
                if (p.Phase == "Bitti")
                {
                    // Tarama bitti; uygulama aşaması iptal edilemez (yarım kalmış servis kurulumu olmasın).
                    IsFinding = false;
                    BusyText = "Uygulanıyor…";
                    return;
                }
                var desc = p.CurrentName.Contains(" · ") ? p.CurrentName[(p.CurrentName.IndexOf(" · ", StringComparison.Ordinal) + 3)..] : p.CurrentName;
                FindText = $"Tarama {Math.Min(p.Done + 1, p.Total)}/{p.Total} · {desc}";
                FindEta = p.Done == 0 ? "" : "Kalan süre en çok ~" + FormatEta(TimeSpan.FromTicks(clock.Elapsed.Ticks / p.Done * (p.Total - p.Done)));
            });

            AutoSetupResult r;
            try
            {
                r = await Task.Run(() => _svc.Setup.RunAsync(s, installed, deep, skipPresets, ConfirmPartialAsync, progress, _log.Progress(), cts.Token));
            }
            catch (OperationCanceledException)
            {
                AutoFindResult = "İptal edildi";
                _log.Warn("Tarama iptal edildi.");
                return;
            }
            finally
            {
                IsFinding = false;
                _findCts = null;
            }

            AutoFindResult = r.Message;
            _log.Write(r.Message, r.ServiceRunning ? LogLevel.Info : LogLevel.Error);
            if (r.Outcome is AutoSetupOutcome.AppliedFull or AutoSetupOutcome.AppliedPartial)
            {
                // Uygulanan yöntem alanlara ve Ayarlar'daki etikete yansısın.
                var saved = await Task.Run(() => SettingsStore.Load(_svc.Paths.SettingsFile));
                LoadSettings(saved);
            }
            if (r.Outcome is AutoSetupOutcome.NothingFound or AutoSetupOutcome.NoInternet or AutoSetupOutcome.StartFailed || !r.ServiceRunning)
                MessageBox.Show(r.Message, "Zapret GUI", MessageBoxButton.OK,
                    r.ServiceRunning ? MessageBoxImage.Information : MessageBoxImage.Warning);
        });
    }

    /// <summary>Pencere kapanırken çağrılır: true = kapanabilir. Tarama sürüyorsa onay ister, iptal eder ve servis geri gelene dek bekler.</summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        if (!IsBusy) return true;
        if (!_findCts?.IsCancellationRequested ?? false)
        {
            var ans = MessageBox.Show(
                "Tarama sürüyor. Kapatırsan tarama iptal edilir ve zapret servisi eski haline döndürülür (birkaç saniye sürer).\n\nKapatılsın mı?",
                "Zapret GUI", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (ans != MessageBoxResult.Yes) return false;
            _findCts?.Cancel();
        }
        else if (!IsFinding)
        {
            var ans = MessageBox.Show(
                "Bir işlem sürüyor (" + BusyText + "). Şimdi kapatmak yarım kalmış bir kuruluma yol açabilir.\n\nYine de kapatılsın mı?",
                "Zapret GUI", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            return ans == MessageBoxResult.Yes;
        }
        // Servis geri gelene (RunAsync bitene) kadar bekle; en çok ~2 dk.
        for (var i = 0; i < 1200 && IsBusy; i++) await Task.Delay(100);
        return true;
    }

    private static string FormatEta(TimeSpan t) =>
        t.TotalMinutes >= 1 ? $"{(int)Math.Ceiling(t.TotalMinutes)} dk" : $"{Math.Max(1, (int)t.TotalSeconds)} sn";

    private Task<bool> ConfirmPartialAsync(FindResult r) =>
        Application.Current.Dispatcher.InvokeAsync(() => MessageBox.Show(
            $"Hiçbir yöntem tüm siteleri açamadı. En iyisi {r.Passed}/{r.Total} siteyi açtı.\n\n" +
            $"Açılmayan siteler: {AutoSetup.NotOpenedText(r)}\n\n" +
            "Yine de bu yöntem uygulansın mı? Hayır dersen eski ayar korunur.",
            "Zapret GUI · Kısmi sonuç", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes).Task;

    /// <summary>
    /// Şifreli DNS açıksa ve DNS henüz değiştirilmediyse, hangi bağdaştırıcıların DNS'inin 127.0.0.1 olacağını gösterip onay ister.
    /// </summary>
    private async Task<bool> ConfirmDnsChangeAsync(AppSettings s)
    {
        if (!s.DnsCrypt || _svc.Journal.Entries.Any(c => c is DnsChanged)) return true;

        string adapters;
        try
        {
            var list = await Task.Run(_svc.Ops.CaptureDns);
            adapters = list.Count == 0
                ? "• (internete bağlı bağdaştırıcı bulunamadı)"
                : string.Join("\n", list.Select(d => $"• {(string.IsNullOrEmpty(d.Name) ? $"Arayüz {d.IfIndex}" : d.Name)} · şu anki DNS: " +
                    (d.WasDhcp ? "otomatik (DHCP)" : string.Join(", ", d.PreviousV4.Concat(d.PreviousV6))) ));
        }
        catch (Exception e)
        {
            _log.Error("Bağdaştırıcılar okunamadı: " + e.Message);
            adapters = "• İnternete bağlı (varsayılan ağ geçidi olan) tüm bağdaştırıcılar";
        }

        var answer = MessageBox.Show(
            "Şifreli DNS açık. Bu işlem şu ağ bağdaştırıcılarının DNS sunucusunu 127.0.0.1 ve ::1 " +
            "(bu bilgisayarda çalışan dnscrypt-proxy) yapacak:\n\n" + adapters +
            "\n\nEski DNS ayarları kaydedilir; Tamamen kaldır onları geri yükler. " +
            "İstemiyorsan Hayır'a bas ve Ayarlar > Basit'ten Şifreli DNS'i kapat.\n\nDevam edilsin mi?",
            "Zapret GUI · DNS değişecek", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes) return true;
        _log.Warn("DNS değişikliği onaylanmadı; işlem yapılmadı.");
        return false;
    }

    private Task UninstallAsync()
    {
        var steps = _svc.Journal.Entries.Reverse().Select(Explanations.UndoStep).ToList();
        if (steps.Count == 0) return Task.CompletedTask;
        var answer = MessageBox.Show(
            "Şunlar geri alınacak:\n\n• " + string.Join("\n• ", steps) + "\n\nDevam edilsin mi?",
            "Tamamen kaldır", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return Task.CompletedTask;

        return RunAsync("Kaldırılıyor…", async () =>
        {
            _log.Write("Tamamen kaldırma başlıyor.");
            var report = await Task.Run(_svc.Installer.Uninstall);
            foreach (var d in report.Done) _log.Info(d);
            foreach (var f in report.Failed) _log.Error(f);

            var text = "Geri alınanlar:\n" + (report.Done.Count > 0 ? "• " + string.Join("\n• ", report.Done) : "(yok)");
            if (report.Failed.Count > 0) text += "\n\nGeri alınamayanlar:\n• " + string.Join("\n• ", report.Failed);
            if (report.RebootPending)
                text += "\n\nKilitli dosyalar yeniden başlatmada silinecek. Bilgisayarı yeniden başlatmadan Kur'a basmayın.";
            MessageBox.Show(text, "Tamamen kaldır", MessageBoxButton.OK,
                report.Failed.Count > 0 || report.RebootPending ? MessageBoxImage.Warning : MessageBoxImage.Information);
        });
    }

    private void CopyLog()
    {
        if (_log.Lines.Count == 0) return;
        var text = string.Join("\r\n", _log.Lines.Select(l => l.ToString()));
        try
        {
            Clipboard.SetText(text);
            _log.Info($"Kayıt panoya kopyalandı ({_log.Lines.Count} satır).");
        }
        catch (System.Runtime.InteropServices.ExternalException e)
        {
            // Pano başka bir program tarafından kilitliyse ExternalException (CLIPBRD_E_CANT_OPEN) gelir.
            _log.Error("Pano açılamadı, kopyalanamadı: " + e.Message);
        }
    }

    private void CreateShortcut()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(desktop) || string.IsNullOrEmpty(exe))
        {
            _log.Error("Masaüstü ya da program yolu bulunamadı; kısayol oluşturulamadı.");
            return;
        }
        var lnk = DesktopShortcut.PathOn(desktop);
        if (_svc.DryRun)
        {
            _log.Command($"kısayol oluşturulurdu: {lnk} (hedef: {exe})");
            return;
        }
        try
        {
            DesktopShortcut.Create(lnk, exe);
            _log.Info($"Kısayol oluşturuldu: {lnk}");
            MessageBox.Show("Masaüstüne kısayol oluşturuldu:\n" + lnk, "Zapret GUI", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
                                      or System.Runtime.InteropServices.COMException)
        {
            _log.Error("Kısayol oluşturulamadı: " + e.Message);
            MessageBox.Show("Kısayol oluşturulamadı: " + e.Message, "Zapret GUI", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Elevate()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { Verb = "runas", UseShellExecute = true });
            Application.Current.Shutdown();
        }
        catch (Win32Exception)
        {
            _log.Error("Yönetici izni verilmedi.");
        }
    }
}
