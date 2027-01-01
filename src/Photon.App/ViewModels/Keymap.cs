using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photon.App.Services;
using Photon.Core.Settings;

namespace Photon.App.ViewModels;

public static class ShortcutText
{
    public static string Pretty(string gesture)
    {
        if (gesture.StartsWith("symbol:", StringComparison.OrdinalIgnoreCase)) return gesture[7..];
        var parts = gesture.Split('+');
        if (parts.Length > 1 && parts[^1].Length == 0)
        {
            parts = [.. parts[..^2], "+"];
        }

        parts[^1] = parts[^1] switch
        {
            "OemPlus" => "+",
            "OemMinus" => "-",
            "Add" => "Num +",
            "Subtract" => "Num -",
            "Back" => "Backspace",
            ['D', var d] when char.IsDigit(d) => d.ToString(),
            ['N', 'u', 'm', 'P', 'a', 'd', var d] when char.IsDigit(d) => $"Num {d}",
            var other => other,
        };
        return string.Join('+', parts);
    }
}

/// <summary>One shortcut chip of a command. An empty gesture is a chip still waiting for its keys.</summary>
public sealed partial class ShortcutCard : ObservableObject
{
    [ObservableProperty] private string _gesture;
    [ObservableProperty] private bool _isEditing;

    public ShortcutCard(string gesture) => _gesture = gesture;

    public string Display => IsEditing || Gesture.Length == 0 ? "Press keys..." : ShortcutText.Pretty(Gesture);
    public IRelayCommand? RemoveCommand { get; set; }

    public void EndEdit()
    {
        IsEditing = false;
        if (Gesture.Length == 0) RemoveCommand?.Execute(null);
    }

    partial void OnGestureChanged(string value) => OnPropertyChanged(nameof(Display));

    partial void OnIsEditingChanged(bool value) => OnPropertyChanged(nameof(Display));
}

public sealed class ActionRow
{
    public ActionRow(string command)
    {
        Command = command;
        Title = HotkeyService.TitleOf(command);
        Contexts = HotkeyService.ContextsOf(command);
        ContextText = string.Join(", ", Contexts.Select(HotkeyService.ContextLabel));
    }

    public string Command { get; }
    public string Title { get; }
    public IReadOnlyList<string> Contexts { get; }
    public string ContextText { get; }
    public ObservableCollection<ShortcutCard> Shortcuts { get; } = [];
    public IRelayCommand? AddCommand { get; set; }

    public bool Matches(string query) =>
        Title.Contains(query, StringComparison.OrdinalIgnoreCase)
        || ContextText.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Shortcuts.Any(s => ShortcutText.Pretty(s.Gesture).Contains(query, StringComparison.OrdinalIgnoreCase)
                              || s.Gesture.Contains(query, StringComparison.OrdinalIgnoreCase));
}

public sealed record DynamicShortcutRow(string Name, string Kind, string Shortcut);

public sealed class KeymapPreference : PreferenceItem
{
    private readonly AppServices _services;
    private readonly List<ActionRow> _rows = [];
    private string _query = "";
    private bool _loading;

    public KeymapPreference(AppServices services)
        : base("Keyboard", "Keyboard shortcuts",
            "Click a shortcut and press the new keys. Right-click a shortcut to remove it. The same key can mean different things in different places.",
            "hotkeys keymap keys bindings")
    {
        _services = services;
        Load(services.Hotkeys.CurrentBindings());
        ResetCommand = new RelayCommand(() =>
        {
            Load(HotkeyService.DefaultBindings);
            Commit();
        });
        ApplyFilter("");
        RefreshDynamic();
    }

    public ObservableCollection<ActionRow> VisibleRows { get; } = [];
    public ObservableCollection<DynamicShortcutRow> DynamicRows { get; } = [];
    public IRelayCommand ResetCommand { get; }

    public void RefreshDynamic()
    {
        DynamicRows.Clear();
        foreach (var banner in _services.Settings.ViewerBanners.Where(item => !string.IsNullOrWhiteSpace(item.Shortcut)))
            DynamicRows.Add(new DynamicShortcutRow(banner.Name, "Full screen banner", banner.Shortcut));
        foreach (var app in _services.Settings.ExternalApplications.Where(item => !string.IsNullOrWhiteSpace(item.Shortcut)))
            DynamicRows.Add(new DynamicShortcutRow(app.Name, "External app", app.Shortcut));
    }

    public override bool Matches(string query) => base.Matches(query) || _rows.Any(r => r.Matches(query));

    public void ApplyFilter(string query)
    {
        _query = query;
        var rows = query.Length == 0 ? _rows : _rows.Where(r => r.Matches(query)).ToList();
        if (rows.Count == 0) rows = _rows;
        VisibleRows.Clear();
        foreach (var r in rows) VisibleRows.Add(r);
    }

    private void Load(IEnumerable<KeyBindingSetting> bindings)
    {
        _loading = true;
        var list = bindings.ToList();
        _rows.Clear();
        var commands = HotkeyService.AllCommands.Concat(list.Select(b => b.Command)).Distinct();
        foreach (var command in commands)
        {
            var row = new ActionRow(command);
            foreach (var gesture in list.Where(b => b.Command == command && b.Gesture.Length > 0).Select(b => b.Gesture).Distinct())
                row.Shortcuts.Add(NewCard(row, gesture));
            row.AddCommand = new RelayCommand(() => row.Shortcuts.Add(NewCard(row, "", editing: true)));
            _rows.Add(row);
        }

        _loading = false;
        ApplyFilter(_query);
    }

    private ShortcutCard NewCard(ActionRow row, string gesture, bool editing = false)
    {
        var card = new ShortcutCard(gesture) { IsEditing = editing };
        card.RemoveCommand = new RelayCommand(() =>
        {
            row.Shortcuts.Remove(card);
            Commit();
        });
        card.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShortcutCard.Gesture) && !_loading) Commit();
        };
        return card;
    }

    private void Commit()
    {
        var defaults = HotkeyService.DefaultBindings;
        var overrides = new List<KeyBindingSetting>();
        foreach (var row in _rows)
        {
            var current = row.Shortcuts.Select(s => s.Gesture).Where(g => g.Length > 0).Distinct().ToList();
            var original = defaults.Where(d => d.Command == row.Command).Select(d => d.Gesture).Distinct().ToList();
            if (current.Count == original.Count && !current.Except(original).Any()) continue;

            IReadOnlyList<string> contexts = row.Contexts.Count > 0 ? row.Contexts : [Services.Contexts.Global];
            if (current.Count == 0)
                overrides.Add(new KeyBindingSetting { Command = row.Command, Gesture = "", Context = contexts[0] });
            else
                overrides.AddRange(contexts.SelectMany(c => current.Select(g => new KeyBindingSetting { Command = row.Command, Gesture = g, Context = c })));
        }

        _services.Settings.KeyBindings = overrides;
        _services.Hotkeys.ApplyOverrides(overrides);
        _services.NotifyChanged(nameof(AppSettings.KeyBindings));
    }
}
