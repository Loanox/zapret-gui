using ZapretGui.Core.Theming;
using ZapretGui.App.Infrastructure;

namespace ZapretGui.App.ViewModels;

/// <summary>Seçilebilir tek bir değer (yöntem, fooling ya da site grubu).</summary>
public sealed class SelectableOption(string value, string label, Action changed) : ObservableObject
{
    private bool _isSelected;

    public string Value { get; } = value;
    public string Label { get; } = label;

    public bool IsSelected
    {
        get => _isSelected;
        set { if (Set(ref _isSelected, value)) changed(); }
    }

    /// <summary>Değişiklik bildirimini tetiklemeden yükleme sırasında kullanılır.</summary>
    public void Load(bool selected)
    {
        _isSelected = selected;
        OnPropertyChanged(nameof(IsSelected));
    }
}

/// <summary>Palet kutucuğu: ad, renk noktaları ve seçili mi. Seçilince <paramref name="selected"/> çağrılır.</summary>
public sealed class PaletteOption(Palette palette, Action<PaletteOption> selected) : ObservableObject
{
    private bool _isSelected;

    public string Id { get; } = palette.Id;
    public string Name { get; } = palette.Name;
    public IReadOnlyList<System.Windows.Media.Brush> Dots { get; } =
        [.. palette.Swatches.Select(h => { var b = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(h)); b.Freeze(); return (System.Windows.Media.Brush)b; })];

    public bool IsSelected
    {
        get => _isSelected;
        set { if (Set(ref _isSelected, value) && value) selected(this); }
    }

    public void Load(bool value)
    {
        _isSelected = value;
        OnPropertyChanged(nameof(IsSelected));
    }
}
