namespace Photon.App.ViewModels;

public abstract class CurrentFilePanelViewModel : PanelViewModel
{
    private readonly ICurrentFileSource _source;
    private CancellationTokenSource? _cts;
    private bool _dirty = true;

    protected CurrentFilePanelViewModel(string id, string title, ICurrentFileSource source)
        : base(id, title)
    {
        _source = source;
        source.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ICurrentFileSource.CurrentItem)) MarkDirty();
        };
    }

    protected virtual int DebounceMs => 120;

    protected ThumbnailItemViewModel? Current => _source.CurrentItem;

    protected void MarkDirty()
    {
        _dirty = true;
        if (IsActive) Schedule();
    }

    protected override void ActiveChanged(bool active)
    {
        if (active && _dirty) Schedule();
    }

    private void Schedule()
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        _dirty = false;
        _ = RunAsync(_source.CurrentItem, cts.Token);
    }

    private async Task RunAsync(ThumbnailItemViewModel? item, CancellationToken ct)
    {
        try
        {
            if (item is not null) await Task.Delay(DebounceMs, ct);
            await LoadAsync(item, ct);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) OnLoadFailed(ex);
        }
    }

    protected abstract Task LoadAsync(ThumbnailItemViewModel? item, CancellationToken ct);

    protected abstract void OnLoadFailed(Exception ex);
}
