using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Photon.App.ViewModels;

public abstract partial class TabItemViewModel : ViewModelBase
{
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string? _tooltip;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _canClose;
    [ObservableProperty] private bool _isActive;

    public TabSet? Owner { get; internal set; }

    internal void UpdateActive() => IsActive = IsSelected && (Owner?.IsShown ?? true);

    partial void OnIsSelectedChanged(bool value) => UpdateActive();

    partial void OnIsActiveChanged(bool value) => ActiveChanged(value);

    protected virtual void ActiveChanged(bool active)
    {
    }
}

public partial class TabSet : ViewModelBase
{
    [ObservableProperty] private TabItemViewModel? _selected;
    [ObservableProperty] private bool _isShown = true;

    public TabSet()
    {
        Items.CollectionChanged += OnItemsChanged;
    }

    public ObservableCollection<TabItemViewModel> Items { get; } = [];

    partial void OnSelectedChanged(TabItemViewModel? oldValue, TabItemViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
    }

    partial void OnIsShownChanged(bool value)
    {
        foreach (var i in Items) i.UpdateActive();
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (TabItemViewModel i in e.OldItems)
            {
                i.Owner = null;
                i.IsSelected = false;
            }
        }

        if (e.NewItems is not null)
        {
            foreach (TabItemViewModel i in e.NewItems)
            {
                i.Owner = this;
                i.IsSelected = ReferenceEquals(i, Selected);
            }
        }

        if (Selected is not null && !Items.Contains(Selected))
            Selected = Items.FirstOrDefault();
    }
}

public abstract class PanelViewModel : TabItemViewModel
{
    protected PanelViewModel(string id, string title)
    {
        Id = id;
        Title = title;
    }

    public string Id { get; }
}

public sealed class PanelGroupViewModel : TabSet
{
    private readonly List<PanelViewModel> _all;

    public PanelGroupViewModel(IEnumerable<PanelViewModel> panels)
    {
        _all = [.. panels];
        foreach (var p in _all) Items.Add(p);
    }

    public IReadOnlyList<PanelViewModel> AllPanels => _all;

    public bool IsOpen(PanelViewModel panel) => Items.Contains(panel);

    public void SetOpen(PanelViewModel panel, bool open)
    {
        if (open == IsOpen(panel)) return;
        if (open)
        {
            var index = 0;
            foreach (var p in _all)
            {
                if (ReferenceEquals(p, panel)) break;
                if (IsOpen(p)) index++;
            }

            Items.Insert(index, panel);
            Selected = panel;
        }
        else
        {
            Items.Remove(panel);
        }
    }

    public void Reveal(PanelViewModel panel)
    {
        SetOpen(panel, true);
        Selected = panel;
    }
}
