using System.Windows;

namespace WinDeviceInspector.App.Helpers;

/// <summary>
/// Freezable binding proxy so non-visual elements (such as DataGridColumn.Header)
/// can bind directly to the ViewModel cleanly and react to language updates.
/// </summary>
public sealed class BindingProxy : Freezable
{
    public static readonly DependencyProperty DataProperty =
        DependencyProperty.Register(nameof(Data), typeof(object), typeof(BindingProxy), new UIPropertyMetadata(null));

    public object? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    protected override Freezable CreateInstanceCore() => new BindingProxy();
}
