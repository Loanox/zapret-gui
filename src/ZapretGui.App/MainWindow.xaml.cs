using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ZapretGui.App.ViewModels;

namespace ZapretGui.App;

public partial class MainWindow : Window
{
    private static readonly Duration ColorFade = new(TimeSpan.FromMilliseconds(150));

    private readonly MainViewModel _vm;
    // Kodda oluşturulan (dondurulmamış) fırça; durum değişiminde rengi 150 ms'de geçer.
    private readonly SolidColorBrush _statusBrush;

    public MainWindow(MainViewModel vm)
    {
        _vm = vm;
        _statusBrush = new SolidColorBrush(vm.StatusColor);
        Resources["StatusBrush"] = _statusBrush;
        InitializeComponent();
        DataContext = vm;

        vm.PropertyChanged += OnViewModelChanged;
        ((INotifyCollectionChanged)vm.Log).CollectionChanged += OnLogChanged;
        Loaded += async (_, _) => await vm.InitializeAsync();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.StatusColor))
            _statusBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(_vm.StatusColor, ColorFade));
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
