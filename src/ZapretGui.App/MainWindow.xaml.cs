using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ZapretGui.App.Infrastructure;
using ZapretGui.App.ViewModels;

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

    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add) return;
        // ListBox'ın kendi CollectionChanged işlemesi bitmeden kaydırmak oluşturucuyu bozar; sonraya bırakılır.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (LogList.Items.Count > 0) LogList.ScrollIntoView(LogList.Items[^1]);
        });
    }
}
