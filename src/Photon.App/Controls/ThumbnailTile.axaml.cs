using Avalonia;
using Avalonia.Controls;
using Photon.App.Services;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

public partial class ThumbnailTile : UserControl
{
    private ThumbnailItemViewModel? _attached;
    private bool _active;
    private bool _compact;
    private bool _compactGrid;

    public ThumbnailTile()
    {
        InitializeComponent();
        ApplyCompact(false);
    }

    public void ApplyCompact(bool compact, bool compactGrid = false)
    {
        _compact = compact;
        _compactGrid = compactGrid;
        ThumbBox.Width = compact ? ThumbnailMetrics.StripThumbWidth : compactGrid ? ThumbnailMetrics.CompactThumbWidth : ThumbnailMetrics.ThumbWidth;
        ThumbBox.Height = compact ? ThumbnailMetrics.StripThumbHeight : compactGrid ? ThumbnailMetrics.CompactThumbHeight : ThumbnailMetrics.ThumbHeight;
        InfoRow.IsVisible = !compact && !compactGrid;
        NameText.MaxLines = compact ? 2 : 1;
        NameText.TextWrapping = compact ? Avalonia.Media.TextWrapping.Wrap : Avalonia.Media.TextWrapping.NoWrap;
        Width = compact ? ThumbnailMetrics.StripTileWidth : compactGrid ? ThumbnailMetrics.CompactTileWidth : ThumbnailMetrics.TileWidth;
        Height = double.NaN;
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
    }

    public void Activate()
    {
        _active = true;
        Sync();
    }

    public void Deactivate()
    {
        _active = false;
        Sync();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Sync();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThumbnailMetrics.Changed += OnMetricsChanged;
        Sync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThumbnailMetrics.Changed -= OnMetricsChanged;
        Sync();
    }

    private void OnMetricsChanged() => ApplyCompact(_compact, _compactGrid);

    private void Sync()
    {
        var wanted = _active && TopLevel.GetTopLevel(this) is not null ? DataContext as ThumbnailItemViewModel : null;
        if (ReferenceEquals(wanted, _attached)) return;
        _attached?.DetachView();
        _attached = wanted;
        _attached?.AttachView();
    }
}
