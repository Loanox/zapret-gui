using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ZapretGui.App.Infrastructure;
using ZapretGui.App.ViewModels;
using ZapretGui.Core.Logging;

namespace ZapretGui.App;

public partial class MainWindow : Window
{
    private static readonly Duration ColorFade = new(TimeSpan.FromMilliseconds(150));

    private readonly MainViewModel _vm;
    private readonly ThemeManager _theme;
    // Kodda oluşturulan (dondurulmamış) fırça; durum değişiminde rengi 150 ms'de geçer.
    private readonly SolidColorBrush _statusBrush;

    public MainWindow(MainViewModel vm, ThemeManager theme)
    {
        _vm = vm;
        _theme = theme;
        _statusBrush = new SolidColorBrush(StatusColor());
        Resources["StatusBrush"] = _statusBrush;
        InitializeComponent();
        DataContext = vm;

        vm.PropertyChanged += OnViewModelChanged;
        theme.Changed += OnThemeChanged;
        Closed += (_, _) =>
        {
            theme.Changed -= OnThemeChanged;
            vm.Shutdown();
        };
        foreach (var line in vm.Log) LogBox.Document.Blocks.Add(ToParagraph(line));
        ((INotifyCollectionChanged)vm.Log).CollectionChanged += OnLogChanged;
        Loaded += async (_, _) => await vm.InitializeAsync();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _theme.ApplyTitleBar(this);
    }

    private Color StatusColor()
    {
        var s = _theme.Current.Semantic;
        var hex = _vm.StatusTone switch { StatusTone.Good => s.Green, StatusTone.Warn => s.Amber, _ => s.Gray };
        return (Color)ColorConverter.ConvertFromString(hex);
    }

    // Tema değişince durum rengi anında yeni temaya geçer (animasyonsuz).
    private void OnThemeChanged()
    {
        _statusBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
        _statusBrush.Color = StatusColor();
    }

    private bool _closeApproved, _closeAsking;

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_closeApproved || !_vm.IsBusy) return;
        // Tarama/kurulum sürerken kapanmak servisi durmuş, winws'yi yetim bırakabilir: önce onay + geri alma.
        e.Cancel = true;
        if (_closeAsking) return;
        _closeAsking = true;
        try
        {
            if (await _vm.ConfirmCloseAsync())
            {
                _closeApproved = true;
                Close();
            }
        }
        finally { _closeAsking = false; }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.StatusTone))
            _statusBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(StatusColor(), ColorFade));
    }

    // Terminal renkleri sabit: koyu zemin üstünde okunur, tema değişse de aynı kalır.
    private static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    private static readonly SolidColorBrush TimeBrush = Brush("#6E6E6E");
    private static readonly SolidColorBrush InfoBrush = Brush("#D4D4D4");
    private static readonly SolidColorBrush WarnBrush = Brush("#F2C94C");
    private static readonly SolidColorBrush ErrorBrush = Brush("#FF6B6B");
    private static readonly SolidColorBrush CommandBrush = Brush("#2DD4E0");
    private static readonly SolidColorBrush OutputBrush = Brush("#8A8A8A");

    private static SolidColorBrush LevelBrush(LogLevel level) => level switch
    {
        LogLevel.Warn => WarnBrush,
        LogLevel.Error => ErrorBrush,
        LogLevel.Command => CommandBrush,
        LogLevel.Output => OutputBrush,
        _ => InfoBrush,
    };

    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var blocks = LogBox.Document.Blocks;
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewItems is not null:
                foreach (LogLine line in e.NewItems) blocks.Add(ToParagraph(line));
                // Kaydırma, belge yerleşimi bittikten sonra yapılır.
                Dispatcher.BeginInvoke(DispatcherPriority.Background, () => LogBox.ScrollToEnd());
                break;
            case NotifyCollectionChangedAction.Remove when e.OldStartingIndex == 0 && blocks.FirstBlock is { } first:
                blocks.Remove(first);
                break;
            case NotifyCollectionChangedAction.Reset:
                blocks.Clear();
                break;
        }
    }

    private static Paragraph ToParagraph(LogLine line)
    {
        var level = LevelBrush(line.Level);
        var p = new Paragraph { Margin = new Thickness(0), TextIndent = 0 };
        p.Inlines.Add(new Run($"[{line.Time:HH:mm:ss}] ") { Foreground = TimeBrush });
        p.Inlines.Add(new Run(LogFormat.Label(line.Level).PadRight(5) + " ") { Foreground = level, FontWeight = FontWeights.SemiBold });
        p.Inlines.Add(new Run(line.Text) { Foreground = level });
        return p;
    }

    private double? _heightBeforeLog;

    // Kayıt açılınca terminal yeterince yüksek olsun: pencere gerekirse büyür; sonra pencere büyüdükçe kayıt da büyür.
    private void OnLogToggled(object sender, RoutedEventArgs e)
    {
        var open = LogToggle.IsChecked == true;
        if (open)
        {
            TabsRow.MinHeight = 220;
            TabsRow.Height = new GridLength(3, GridUnitType.Star);
            LogRow.MinHeight = 290;
            LogRow.Height = new GridLength(2, GridUnitType.Star);
            const double wanted = 780;
            var room = SystemParameters.WorkArea.Height;
            if (WindowState == WindowState.Normal && Height < wanted)
            {
                _heightBeforeLog = Height;
                Height = Math.Min(wanted, room);
                if (Top + Height > SystemParameters.WorkArea.Bottom) Top = Math.Max(SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Bottom - Height);
            }
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => LogBox.ScrollToEnd());
        }
        else
        {
            TabsRow.MinHeight = 0;
            TabsRow.Height = new GridLength(1, GridUnitType.Star);
            LogRow.MinHeight = 0;
            LogRow.Height = GridLength.Auto;
            if (_heightBeforeLog is { } h && WindowState == WindowState.Normal) Height = h;
            _heightBeforeLog = null;
        }
    }
}
