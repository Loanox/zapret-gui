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
