using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Photon.App.Services;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

public partial class ThumbnailView : UserControl
{
    public static readonly StyledProperty<bool> IsStripProperty =
        AvaloniaProperty.Register<ThumbnailView, bool>(nameof(IsStrip));

    private const double StripSpacing = 4;
    private const double GridSpacing = 4;

    private readonly DispatcherTimer _tipTimer = new();
    private ThumbnailListViewModel? _model;
    private ThumbnailTile? _tipTile;
    private bool _tipOpen;
    private Point _lastPos;

    public ThumbnailView()
    {
        InitializeComponent();
        Repeater.ElementPrepared += (_, e) =>
        {
            if (e.Element is ThumbnailTile tile)
            {
                tile.ApplyCompact(IsStrip);
                tile.Activate();
                if (!IsStrip) Dispatcher.UIThread.Post(() => MeasureRow(tile), DispatcherPriority.Loaded);
            }
        };
        Repeater.ElementClearing += (_, e) =>
        {
            if (e.Element is ThumbnailTile tile) tile.Deactivate();
        };
        Scroller.PointerPressed += OnPointerPressed;
        Scroller.PointerWheelChanged += OnWheel;
        Scroller.PointerMoved += OnPointerMoved;
        Scroller.PointerExited += (_, _) => HideTip();
        Scroller.SizeChanged += (_, _) => UpdateColumns();
        _tipTimer.Tick += OnTipTick;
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
        if (IsStrip) { HideTip(); return; }
        var pos = e.GetPosition(this);
        var moved = Math.Abs(pos.X - _lastPos.X) + Math.Abs(pos.Y - _lastPos.Y) >= 3;
        var tile = (e.Source as Visual)?.FindAncestorOfType<ThumbnailTile>(true);
        if (!moved && tile == _tipTile) return;
        _lastPos = pos;
        if (_tipOpen && tile == _tipTile) return;
        HideTip();
        _tipTile = tile;
        if (_tipTile?.DataContext is not ThumbnailItemViewModel) return;
        var delay = MainVm.Of(this)?.Services.Settings.TooltipDelayMs ?? 300;
        if (_tipTile is null || delay < 0) return;
        _tipTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, delay));
        _tipTimer.Start();
    }

    private async void OnTipTick(object? sender, EventArgs e)
    {
        _tipTimer.Stop();
        if (_tipTile is not { IsPointerOver: true } tile || tile.DataContext is not ThumbnailItemViewModel item) return;
        if (item.IsVideo) await item.EnsureDurationAsync();
        if (MainVm.Of(this)?.Services is { } services) await item.EnsureTimeAsync(services.TimeInfos);
        if (!tile.IsPointerOver || !ReferenceEquals(tile, _tipTile)) return;
        TipText.Text = item.Tooltip;
        TipPopup.IsOpen = true;
        _tipOpen = true;
    }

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

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsStripProperty) ApplyMode();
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
                MinItemWidth = ThumbnailMetrics.TileWidth,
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
        var width = Scroller.Bounds.Width - 12 - 14;
        _model.Columns = Math.Max(1, (int)((width + 4) / (ThumbnailMetrics.TileWidth + 4)));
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
            return;
        }

        if (e.ClickCount >= 2)
        {
            _model.Activate(item);
            return;
        }

        _model.Select(item, e.KeyModifiers.HasFlag(KeyModifiers.Control), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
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
