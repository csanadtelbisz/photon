using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

public partial class TabHost : UserControl
{
    private readonly DispatcherTimer _dropClearTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly HashSet<Border> _dropHeaders = [];
    private Border? _dropTarget;
    public static readonly StyledProperty<object?> HeaderContentProperty =
        AvaloniaProperty.Register<TabHost, object?>(nameof(HeaderContent));

    public TabHost()
    {
        InitializeComponent();
        _dropClearTimer.Tick += (_, _) => ClearDropTarget();
    }

    public object? HeaderContent
    {
        get => GetValue(HeaderContentProperty);
        set => SetValue(HeaderContentProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HeaderContentProperty) HeaderHost.Content = HeaderContent;
    }

    public event EventHandler<TabItemViewModel>? CloseRequested;

    private void OnHeaderPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: TabItemViewModel tab } || DataContext is not TabSet set) return;
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsMiddleButtonPressed && tab.CanClose)
            CloseRequested?.Invoke(this, tab);
        else if (props.IsLeftButtonPressed)
            set.Selected = tab;
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TabItemViewModel tab })
            CloseRequested?.Invoke(this, tab);
        e.Handled = true;
    }

    private void OnTabHeaderLoaded(object? sender, RoutedEventArgs e)
    {
        if (sender is not Border header || !_dropHeaders.Add(header)) return;
        DragDrop.SetAllowDrop(header, true);
        DragDrop.AddDragOverHandler(header, OnTabDragOver);
        DragDrop.AddDragLeaveHandler(header, OnTabDragLeave);
        DragDrop.AddDropHandler(header, OnTabDrop);
    }

    private void OnTabDragOver(object? sender, DragEventArgs e)
    {
        var target = sender as Border;
        var tab = target?.DataContext as BrowserTabViewModel;
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        if (target is null || tab is null || paths is null || main is null || !main.CanTransferThumbnails(paths, tab.Path))
        {
            e.DragEffects = DragDropEffects.None;
            _dropClearTimer.Start();
            return;
        }
        _dropClearTimer.Stop();
        if (!ReferenceEquals(_dropTarget, target))
        {
            ClearDropTarget();
            _dropTarget = target;
            target.Classes.Add("drop-target");
        }
        e.DragEffects = e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnTabDragLeave(object? sender, DragEventArgs e) => _dropClearTimer.Start();

    private async void OnTabDrop(object? sender, DragEventArgs e)
    {
        var tab = (sender as Border)?.DataContext as BrowserTabViewModel;
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        if (tab is null || paths is null || main is null) return;
        var move = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        await main.TransferThumbnailsAsync(paths, tab.Path, move);
        e.DragEffects = move ? DragDropEffects.Move : DragDropEffects.Copy;
        ClearDropTarget();
        e.Handled = true;
    }

    private void ClearDropTarget()
    {
        _dropClearTimer.Stop();
        if (_dropTarget is not null) _dropTarget.Classes.Remove("drop-target");
        _dropTarget = null;
    }
}
