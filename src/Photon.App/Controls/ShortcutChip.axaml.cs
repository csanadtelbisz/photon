using Avalonia.Controls;
using Avalonia.Input;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

/// <summary>A small card showing one shortcut. Click it to record new keys, right-click to remove it.</summary>
public partial class ShortcutChip : UserControl
{
    public ShortcutChip()
    {
        InitializeComponent();
        LostFocus += (_, _) =>
        {
            if (Card is { IsEditing: true } card) card.EndEdit();
        };
    }

    private ShortcutCard? Card => DataContext as ShortcutCard;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Card is not { } card || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        card.IsEditing = true;
        Focus();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Card is not { IsEditing: true } card)
        {
            base.OnKeyDown(e);
            return;
        }

        e.Handled = true;
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt
            or Key.LWin or Key.RWin or Key.System or Key.None)
            return;

        card.Gesture = new KeyGesture(e.Key, e.KeyModifiers).ToString();
        card.EndEdit();
    }
}
