using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Photon.App.Services;
using Photon.App.Views;
using Photon.App.ViewModels;
using Photon.Core.IO;
using System.Diagnostics;

namespace Photon.App.Controls;

public partial class ThumbnailView : UserControl
{
    public static readonly StyledProperty<bool> IsStripProperty =
        AvaloniaProperty.Register<ThumbnailView, bool>(nameof(IsStrip));
    public static readonly StyledProperty<bool> IsCompactGridProperty =
        AvaloniaProperty.Register<ThumbnailView, bool>(nameof(IsCompactGrid));

    private const double StripSpacing = 4;
    private const double GridSpacing = 4;

    private readonly DispatcherTimer _tipTimer = new();
    private readonly DispatcherTimer _dragScrollTimer = new() { Interval = TimeSpan.FromMilliseconds(45) };
    private readonly DispatcherTimer _dropClearTimer = new() { Interval = TimeSpan.FromMilliseconds(160) };
    private ThumbnailListViewModel? _model;
    private ThumbnailTile? _tipTile;
    private bool _tipOpen;
    private Point _lastPos;
    private Point _dragStart;
    private PointerPressedEventArgs? _dragPressEvent;
    private ThumbnailItemViewModel? _dragCandidate;
    private ThumbnailItemViewModel? _collapseToItem;
    private bool _dragStarted;
    private readonly HashSet<ThumbnailTile> _dragTiles = [];
    private ThumbnailItemViewModel? _dropItem;
    private ThumbnailTile? _orderDropTile;
    private bool _orderDropAfter;
    private bool _panelDropTarget;
    private string? _validationKey;
    private bool _validationResult;
    private int _dragScrollDirection;

    public ThumbnailView()
    {
        InitializeComponent();
        Repeater.ElementPrepared += (_, e) =>
        {
            if (e.Element is ThumbnailTile tile)
            {
                if (_dragTiles.Add(tile))
                {
                    DragDrop.SetAllowDrop(tile, true);
                    DragDrop.AddDragOverHandler(tile, OnTileDragOver);
                    DragDrop.AddDragLeaveHandler(tile, OnTileDragLeave);
                    DragDrop.AddDropHandler(tile, OnTileDrop);
                }
                tile.ApplyCompact(IsStrip, IsCompactGrid);
                tile.Activate();
                if (!IsStrip && !IsCompactGrid) Dispatcher.UIThread.Post(() => MeasureRow(tile), DispatcherPriority.Loaded);
            }
        };
        Repeater.ElementClearing += (_, e) =>
        {
            if (e.Element is ThumbnailTile tile) tile.Deactivate();
        };
        Scroller.PointerPressed += OnPointerPressed;
        Scroller.PointerWheelChanged += OnWheel;
        Scroller.PointerMoved += OnPointerMoved;
        Scroller.PointerReleased += OnPointerReleased;
        DragDrop.SetAllowDrop(Scroller, true);
        DragDrop.AddDragOverHandler(Scroller, OnPanelDragOver);
        DragDrop.AddDragLeaveHandler(Scroller, OnPanelDragLeave);
        DragDrop.AddDropHandler(Scroller, OnPanelDrop);
        Scroller.PointerExited += (_, _) => HideTip();
        Scroller.SizeChanged += (_, _) => UpdateColumns();
        _tipTimer.Tick += OnTipTick;
        _dragScrollTimer.Tick += (_, _) => ScrollAtDragEdge();
        _dropClearTimer.Tick += (_, _) => ClearDropTarget();
        ApplyMode();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThumbnailMetrics.Changed += OnMetricsChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThumbnailMetrics.Changed -= OnMetricsChanged;
        HideTip();
    }

    private void OnMetricsChanged()
    {
        ApplyMode();
        UpdateColumns();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!IsStrip && _dragCandidate is not null && !_dragStarted && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            && IsDragDistance(e.GetPosition(this) - _dragStart))
        {
            _dragStarted = true;
            if (_dragPressEvent is { } press) StartDrag(press, _dragCandidate);
        }
        var pos = e.GetPosition(this);
        var moved = Math.Abs(pos.X - _lastPos.X) + Math.Abs(pos.Y - _lastPos.Y) >= 3;
        var tile = (e.Source as Visual)?.FindAncestorOfType<ThumbnailTile>(true);
        if (!moved && tile == _tipTile) return;
        _lastPos = pos;
        if (_tipOpen && tile == _tipTile) return;
        HideTip();
        _tipTile = tile;
        if (_tipTile?.DataContext is not ThumbnailItemViewModel) return;
        var delay = CurrentServices()?.Settings.TooltipDelayMs ?? 300;
        if (_tipTile is null || delay < 0) return;
        _tipTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, delay));
        _tipTimer.Start();
    }

    private async void OnTipTick(object? sender, EventArgs e)
    {
        _tipTimer.Stop();
        if (_tipTile is not { IsPointerOver: true } tile || tile.DataContext is not ThumbnailItemViewModel item) return;
        var services = CurrentServices();
        if (item.IsVideo) await item.EnsureDurationAsync();
        if (services is not null) await item.EnsureTimeAsync(services.TimeInfos);
        if (!tile.IsPointerOver || !ReferenceEquals(tile, _tipTile)) return;
        TipText.Text = item.Tooltip;
        TipPopup.IsOpen = true;
        _tipOpen = true;
    }

    private AppServices? CurrentServices() => MainVm.Of(this)?.Services
        ?? (TopLevel.GetTopLevel(this)?.DataContext as FullScreenViewModel)?.Services;

    private void HideTip()
    {
        _tipTimer.Stop();
        if (!_tipOpen) return;
        TipPopup.IsOpen = false;
        _tipOpen = false;
    }

    private void MeasureRow(ThumbnailTile tile)
    {
        if (IsStrip || tile.Bounds.Height < 20) return;
        if (Math.Abs(ThumbnailMetrics.MeasuredTileHeight - tile.Bounds.Height) > 0.5)
            ThumbnailMetrics.MeasuredTileHeight = tile.Bounds.Height;
    }

    public bool IsStrip
    {
        get => GetValue(IsStripProperty);
        set => SetValue(IsStripProperty, value);
    }

    public bool IsCompactGrid
    {
        get => GetValue(IsCompactGridProperty);
        set => SetValue(IsCompactGridProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsStripProperty) ApplyMode();
        else if (change.Property == IsCompactGridProperty) ApplyMode();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null) _model.PropertyChanged -= OnModelChanged;
        _model = DataContext as ThumbnailListViewModel;
        UpdateSource();
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
            Dispatcher.UIThread.Post(() => ScrollToCurrent(), DispatcherPriority.Loaded);
        }
    }

    private void UpdateSource()
    {
        Repeater.ItemsSource = _model is null ? null : IsStrip ? _model.Items : _model.Tiles;
    }

    private void ApplyMode()
    {
        UpdateSource();
        if (IsStrip)
        {
            Repeater.Layout = new StackLayout { Orientation = Orientation.Horizontal, Spacing = StripSpacing };
            Scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Repeater.Margin = new Thickness(6, 2);
        }
        else
        {
            Repeater.Layout = new UniformGridLayout
            {
                MinItemWidth = IsCompactGrid ? ThumbnailMetrics.CompactTileWidth : ThumbnailMetrics.TileWidth,
                MinColumnSpacing = GridSpacing,
                MinRowSpacing = GridSpacing,
                ItemsStretch = UniformGridLayoutItemsStretch.None,
            };
            Scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            Repeater.Margin = new Thickness(6);
        }
    }

    private void UpdateColumns()
    {
        if (_model is null || IsStrip) return;
        var width = Repeater.Bounds.Width;
        if (width <= 0) width = Scroller.Viewport.Width - Repeater.Margin.Left - Repeater.Margin.Right;
        var tileWidth = IsCompactGrid ? ThumbnailMetrics.CompactTileWidth : ThumbnailMetrics.TileWidth;
        _model.Columns = Math.Max(1, (int)Math.Floor((width + GridSpacing) / (tileWidth + GridSpacing)));
    }

    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ThumbnailListViewModel.Items) or nameof(ThumbnailListViewModel.Tiles))
            UpdateSource();
        else if (e.PropertyName == nameof(ThumbnailListViewModel.CurrentItem))
            Dispatcher.UIThread.Post(() => ScrollToCurrent(), DispatcherPriority.Background);
    }

    public void ScrollToCurrent() => ScrollToCurrent(true);

    // Scrolls only when the tile is not fully visible, and then only by the missing amount.
    private void ScrollToCurrent(bool refine)
    {
        if (_model is not { CurrentIndex: >= 0 } m || !IsEffectivelyVisible) return;
        if (Scroller.Viewport.Width <= 0 || Scroller.Viewport.Height <= 0) return;
        var index = IsStrip ? m.CurrentIndex : m.FolderCount + m.CurrentIndex;
        var realized = Repeater.TryGetElement(index);
        double start, end, offset, view;
        if (IsStrip)
        {
            var slot = ThumbnailMetrics.StripTileWidth + StripSpacing;
            start = Repeater.Margin.Left + index * slot;
            end = start + ThumbnailMetrics.StripTileWidth;
            offset = Scroller.Offset.X;
            view = Scroller.Viewport.Width;
        }
        else
        {
            if (realized is not null)
            {
                start = Repeater.Margin.Top + realized.Bounds.Y;
                end = start + realized.Bounds.Height;
            }
            else
            {
                var rowHeight = ThumbnailMetrics.RowHeight + GridSpacing;
                start = Repeater.Margin.Top + index / Math.Max(1, m.Columns) * rowHeight;
                end = start + rowHeight - GridSpacing;
            }
            offset = Scroller.Offset.Y;
            view = Scroller.Viewport.Height;
        }

        double? target = null;
        if (start < offset) target = start;
        else if (end > offset + view) target = end - view;
        if (target is { } t)
        {
            t = Math.Max(0, t);
            Scroller.Offset = IsStrip ? new Vector(t, 0) : new Vector(0, t);
        }

        if (!IsStrip && realized is null && refine)
            Dispatcher.UIThread.Post(() => ScrollToCurrent(false), DispatcherPriority.Loaded);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        HideTip();
        Focus();
        if (_model is null) return;
        var props = e.GetCurrentPoint(this).Properties;
        if (!props.IsLeftButtonPressed && !props.IsRightButtonPressed) return;

        var tile = (e.Source as Visual)?.FindAncestorOfType<ThumbnailTile>(true);
        if (tile?.DataContext is not ThumbnailItemViewModel item || item.IsFolder)
        {
            if (props.IsLeftButtonPressed && e.ClickCount >= 2 && tile?.DataContext is ThumbnailItemViewModel { IsFolder: true } folder)
                _model.Activate(folder);
            else if (props.IsLeftButtonPressed && e.KeyModifiers == KeyModifiers.None)
                _model.DeselectAll();
            return;
        }

        if (props.IsRightButtonPressed)
        {
            if (!item.IsSelected) _model.SelectOnly(item);
            if (!IsStrip) _ = ShowThumbnailMenuAsync(tile, item);
            return;
        }

        if (props.IsLeftButtonPressed)
        {
            _dragCandidate = item;
            _dragStart = e.GetPosition(this);
            _dragPressEvent = e;
            _dragStarted = false;
        }

        if (e.ClickCount >= 2)
        {
            _model.Activate(item);
            return;
        }

        if (!item.IsSelected || e.KeyModifiers != KeyModifiers.None)
            _model.Select(item, e.KeyModifiers.HasFlag(KeyModifiers.Control), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        else if (_model.SelectedItems.Skip(1).Any())
            _collapseToItem = item;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var collapse = _collapseToItem;
        var dragged = _dragStarted;
        _collapseToItem = null;
        _dragCandidate = null;
        _dragStarted = false;
        if (collapse is null || dragged || _model is null) return;
        var tile = (e.Source as Visual)?.FindAncestorOfType<ThumbnailTile>(true);
        if (ReferenceEquals(tile?.DataContext, collapse)) _model.SelectOnly(collapse);
    }

    private static bool IsDragDistance(Vector delta) => delta.X * delta.X + delta.Y * delta.Y >= 64;

    private async void StartDrag(PointerPressedEventArgs e, ThumbnailItemViewModel item)
    {
        if (MainVm.Of(this) is null || item.IsFolder) return;
        var paths = _model?.SelectedItems.Where(i => !i.IsFolder).Select(i => i.Entry.Path).ToArray() ?? [item.Entry.Path];
        if (paths.Length == 0) paths = [item.Entry.Path];
        await DragDrop.DoDragDropAsync(e, ThumbnailDragData.Create(paths), DragDropEffects.Copy | DragDropEffects.Move);
        _dragCandidate = null;
        _dragStarted = false;
    }

    private void OnPanelDragOver(object? sender, DragEventArgs e)
    {
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        if (paths is not null && _model is not null && _orderDropTile is not null
            && paths.All(path => PathKey.Equal(Path.GetDirectoryName(path), _model.Path)))
        {
            _dropClearTimer.Stop();
            UpdateDragAutoScroll(e);
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
            return;
        }
        if (paths is null || main is null || _model is null || !main.CanTransferThumbnails(paths, _model.Path))
        {
            e.DragEffects = DragDropEffects.None;
            ScheduleDropTargetClear();
            return;
        }
        _dropClearTimer.Stop();
        UpdateDragAutoScroll(e);
        SetPanelDropTarget();
        e.DragEffects = e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnPanelDragLeave(object? sender, DragEventArgs e)
    {
        StopDragAutoScroll();
        ScheduleDropTargetClear();
    }

    private async void OnPanelDrop(object? sender, DragEventArgs e)
    {
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        if (paths is not null && _model is not null && _orderDropTile?.DataContext is ThumbnailItemViewModel target
            && paths.All(path => PathKey.Equal(Path.GetDirectoryName(path), _model.Path)))
        {
            await _model.ReorderFilesAsync(paths, target.Entry.Path, _orderDropAfter);
            ClearDropTarget();
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
            return;
        }
        if (paths is null || main is null || _model is null) return;
        var move = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        e.DragEffects = move ? DragDropEffects.Move : DragDropEffects.Copy;
        await main.TransferThumbnailsAsync(paths, _model.Path, move);
        ClearDropTarget();
    }

    private void OnTileDragOver(object? sender, DragEventArgs e)
    {
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        var target = (sender as Control)?.DataContext as ThumbnailItemViewModel;
        if (paths is not null && _model is not null && target is { IsFolder: false }
            && paths.All(path => PathKey.Equal(Path.GetDirectoryName(path), _model.Path)))
        {
            _dropClearTimer.Stop();
            UpdateDragAutoScroll(e);
            if (sender is ThumbnailTile tile)
                SetOrderDropTarget(tile, e.GetPosition(tile).X >= tile.Bounds.Width / 2);
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
            return;
        }
        if (paths is null || main is null || target is not { IsFolder: true } || !CanTransfer(paths, target.Entry.Path, main))
        {
            e.DragEffects = DragDropEffects.None;
            ScheduleDropTargetClear();
            return;
        }
        _dropClearTimer.Stop();
        UpdateDragAutoScroll(e);
        SetDropTarget(target);
        e.DragEffects = e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnTileDragLeave(object? sender, DragEventArgs e) => ScheduleDropTargetClear();

    private async void OnTileDrop(object? sender, DragEventArgs e)
    {
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        var target = (sender as Control)?.DataContext as ThumbnailItemViewModel;
        if (paths is not null && _model is not null && target is { IsFolder: false }
            && paths.All(path => PathKey.Equal(Path.GetDirectoryName(path), _model.Path)))
        {
            await _model.ReorderFilesAsync(paths, target.Entry.Path, _orderDropAfter);
            ClearDropTarget();
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
            return;
        }
        if (paths is null || main is null || target is not { IsFolder: true }) return;
        var move = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        e.DragEffects = move ? DragDropEffects.Move : DragDropEffects.Copy;
        await main.TransferThumbnailsAsync(paths, target.Entry.Path, move);
        ClearDropTarget();
        e.Handled = true;
    }

    private void SetDropTarget(ThumbnailItemViewModel? item)
    {
        if (ReferenceEquals(_dropItem, item) && !_panelDropTarget) return;
        _dropClearTimer.Stop();
        HideOrderDropTarget();
        if (_dropItem is not null) _dropItem.IsDropTarget = false;
        _dropItem = item;
        _panelDropTarget = false;
        if (_dropItem is not null) _dropItem.IsDropTarget = true;
        DropFrame.BorderThickness = new Thickness(0);
        DropFrame.BorderBrush = Brushes.Transparent;
    }

    private void SetPanelDropTarget()
    {
        if (_panelDropTarget) return;
        HideOrderDropTarget();
        if (_dropItem is not null) _dropItem.IsDropTarget = false;
        _dropItem = null;
        _panelDropTarget = true;
        DropFrame.BorderThickness = new Thickness(2);
        DropFrame.BorderBrush = Brushes.DodgerBlue;
    }

    private void ScheduleDropTargetClear() => _dropClearTimer.Start();

    private void ClearDropTarget()
    {
        _dropClearTimer.Stop();
        StopDragAutoScroll();
        HideOrderDropTarget();
        if (_dropItem is not null) _dropItem.IsDropTarget = false;
        _dropItem = null;
        _panelDropTarget = false;
        DropFrame.BorderThickness = new Thickness(0);
        DropFrame.BorderBrush = Brushes.Transparent;
    }

    private void UpdateDragAutoScroll(DragEventArgs e)
    {
        var point = e.GetPosition(Scroller);
        const double edge = 38;
        var size = Scroller.Bounds.Size;
        if (IsStrip)
            _dragScrollDirection = point.X < edge ? -1 : point.X > size.Width - edge ? 1 : 0;
        else
            _dragScrollDirection = point.Y < edge ? -1 : point.Y > size.Height - edge ? 1 : 0;
        if (_dragScrollDirection == 0) _dragScrollTimer.Stop();
        else if (!_dragScrollTimer.IsEnabled) _dragScrollTimer.Start();
    }

    private void ScrollAtDragEdge()
    {
        if (_dragScrollDirection == 0) return;
        var offset = Scroller.Offset;
        var extent = Scroller.Extent;
        var viewport = Scroller.Viewport;
        if (IsStrip)
            Scroller.Offset = new Vector(Math.Clamp(offset.X + _dragScrollDirection * 24, 0, Math.Max(0, extent.Width - viewport.Width)), offset.Y);
        else
            Scroller.Offset = new Vector(offset.X, Math.Clamp(offset.Y + _dragScrollDirection * 24, 0, Math.Max(0, extent.Height - viewport.Height)));
    }

    private void StopDragAutoScroll()
    {
        _dragScrollDirection = 0;
        _dragScrollTimer.Stop();
    }

    private void SetOrderDropTarget(ThumbnailTile tile, bool after)
    {
        if (ReferenceEquals(_orderDropTile, tile) && _orderDropAfter == after) return;
        if (_dropItem is not null) _dropItem.IsDropTarget = false;
        _dropItem = null;
        _panelDropTarget = false;
        DropFrame.BorderThickness = new Thickness(0);
        DropFrame.BorderBrush = Brushes.Transparent;
        _orderDropTile = tile;
        _orderDropAfter = after;
        if (tile.TranslatePoint(new Point(after ? tile.Bounds.Width : 0, 0), this) is { } point)
        {
            var gapCenter = point.X + (after ? GridSpacing / 2 : -GridSpacing / 2);
            Canvas.SetLeft(OrderDropIndicator, gapCenter - OrderDropIndicator.Width / 2);
            Canvas.SetTop(OrderDropIndicator, point.Y);
            OrderDropIndicator.Height = tile.Bounds.Height;
            OrderDropIndicator.IsVisible = true;
        }
    }

    private void HideOrderDropTarget()
    {
        _orderDropTile = null;
        OrderDropIndicator.IsVisible = false;
    }

    private bool CanTransfer(string[] paths, string destination, MainViewModel main)
    {
        var key = destination + "\0" + string.Join("\0", paths);
        if (key == _validationKey) return _validationResult;
        _validationKey = key;
        return _validationResult = main.CanTransferThumbnails(paths, destination);
    }

    private async Task ShowThumbnailMenuAsync(Control anchor, ThumbnailItemViewModel item)
    {
        var main = MainVm.Of(this);
        if (main is null) return;
        var openMap = new MenuItem { Header = "Open in map", IsEnabled = false };
        openMap.Click += (_, _) => main.Services.RequestMap(item.Entry.Path);
        var selectedPhotos = _model?.SelectedItems.Select(i => i.Entry).Take(3).ToList() ?? [];
        var toggleTag = new MenuItem { Header = item.IsTagged ? "Untag" : "Tag" };
        toggleTag.Click += async (_, _) =>
        {
            if (_model is { } model) await model.ToggleTagAsync(item);
        };
        var openDiff = new MenuItem { Header = "Open diff viewer", IsEnabled = selectedPhotos.Count <= 2 };
        openDiff.Click += (_, _) =>
        {
            var top = TopLevel.GetTopLevel(this) as Window;
            if (top is null) return;
            var folder = _model?.Path;
            new ImageCompareWindow(main.Services, selectedPhotos.ElementAtOrDefault(0), selectedPhotos.ElementAtOrDefault(1), folder).Show(top);
        };
        var imageResources = new List<IDisposable>();
        var openWith = CreateOpenWithMenu(main, item, imageResources);
        var menu = new ContextMenu
        {
            ItemsSource = new Control[]
            {
                Menu("Rename", async () => { if (main.ActiveTab is { } tab) await tab.RenameCurrentFileAsync(); }),
                Menu("Copy to...", async () => await TransferAsync(item, true)),
                Menu("Move to directory...", async () => await TransferAsync(item, false)),
                toggleTag,
                Menu("Delete", async () => await main.DeleteFilesAsync(_model?.SelectedItems.Select(i => i.Entry.Path) ?? [item.Entry.Path])),
                openWith,
                new Separator(), openMap, openDiff,
            },
        };
        menu.Closed += (_, _) =>
        {
            foreach (var resource in imageResources) resource.Dispose();
        };
        menu.Open(anchor);
        if (main.Services.ExifTool.Service is not { } exif) return;
        try
        {
            var tags = await exif.ReadAllAsync(item.Entry.Path);
            openMap.IsEnabled = Photon.Core.Metadata.MetadataValueFormatter.TryGetPosition(tags, out _, out _);
        }
        catch { }
    }

    private static MenuItem CreateOpenWithMenu(MainViewModel main, ThumbnailItemViewModel item, List<IDisposable> resources)
    {
        var entries = new List<Control>();
        var explorer = new MenuItem { Header = "System file explorer" };
        explorer.Click += (_, _) => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.Entry.Path}\"") { UseShellExecute = true });
        entries.Add(explorer);

        foreach (var app in main.Services.Settings.ExternalApplications)
        {
            Image? icon = null;
            if (!string.IsNullOrWhiteSpace(app.IconBase64))
            {
                try
                {
                    var stream = new MemoryStream(Convert.FromBase64String(app.IconBase64));
                    var bitmap = new Bitmap(stream);
                    resources.Add(stream);
                    resources.Add(bitmap);
                    icon = new Image { Source = bitmap, Width = 20, Height = 20, Stretch = Stretch.Uniform };
                }
                catch { }
            }
            var menuItem = new MenuItem { Header = app.Name, Icon = icon };
            menuItem.Click += async (_, _) => await ExternalApplicationRunner.LaunchAsync(main.Services, app, item.Entry, 0, 1);
            entries.Add(menuItem);
        }

        return new MenuItem { Header = "Open with", ItemsSource = entries };
    }

    private async Task TransferAsync(ThumbnailItemViewModel clicked, bool copy)
    {
        var top = TopLevel.GetTopLevel(this);
        var main = MainVm.Of(this);
        if (top is null || main is null) return;
        var paths = (clicked.IsSelected ? _model?.SelectedItems.Where(i => !i.IsFolder).Select(i => i.Entry.Path).ToList() : null)
                    ?? [clicked.Entry.Path];
        if (paths.Count == 0) paths = [clicked.Entry.Path];
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = copy ? "Copy to directory" : "Move to directory",
            AllowMultiple = false,
        });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } destination) return;
        await main.TransferFilesAsync(paths, destination, !copy);
    }

    private static MenuItem Menu(string title, Func<Task> action)
    {
        var item = new MenuItem { Header = title };
        item.Click += async (_, _) => await action();
        return item;
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        HideTip();
        if (!IsStrip) return;
        var delta = e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X;
        Scroller.Offset = new Vector(Math.Max(0, Scroller.Offset.X - delta * 120), 0);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_model is null || e.Handled) return;
        UpdateColumns();
        var extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var cols = IsStrip ? 1 : _model.Columns;
        var page = IsStrip ? 8 : Math.Max(1, (int)(Scroller.Viewport.Height / ThumbnailMetrics.RowHeight)) * cols;

        switch (e.Key)
        {
            case Key.Left: _model.MoveCurrent(-1, extend); break;
            case Key.Right: _model.MoveCurrent(1, extend); break;
            case Key.Up when !IsStrip: _model.MoveCurrent(-cols, extend); break;
            case Key.Down when !IsStrip: _model.MoveCurrent(cols, extend); break;
            case Key.PageUp: _model.MoveCurrent(-page, extend); break;
            case Key.PageDown: _model.MoveCurrent(page, extend); break;
            case Key.Home: _model.MoveTo(0, extend); break;
            case Key.End: _model.MoveTo(int.MaxValue, extend); break;
            default: return;
        }

        e.Handled = true;
    }
}
