using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

public static class HotkeyContext
{
    public static readonly AttachedProperty<string?> NameProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Name", typeof(HotkeyContext));

    public static string? GetName(Control c) => c.GetValue(NameProperty);

    public static void SetName(Control c, string? value) => c.SetValue(NameProperty, value);

    public static string? Resolve(Visual? source)
    {
        for (var v = source; v is not null; v = v.GetVisualParent())
            if (v is Control c && GetName(c) is { } name) return name;
        return null;
    }
}

public static class MainVm
{
    public static MainViewModel? Of(Visual control) => control.FindAncestorOfType<Avalonia.Controls.Window>()?.DataContext as MainViewModel;
}
