using System.Collections.ObjectModel;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photon.App.Services;
using Photon.Core.Settings;

namespace Photon.App.ViewModels;

public abstract class PreferenceItem : ViewModelBase
{
    protected PreferenceItem(string category, string title, string description, string keywords = "")
    {
        Category = category;
        Title = title;
        Description = description;
        Keywords = keywords;
    }

    public string Category { get; }
    public string Title { get; }
    public string Description { get; }
    public string Keywords { get; }
    public string? HelpUrl { get; protected set; }
    public bool HasHelpUrl => !string.IsNullOrEmpty(HelpUrl);

    public virtual bool Matches(string query) =>
        query.Length == 0 || new[] { Title, Description, Keywords, Category }.Any(s => s.Contains(query, StringComparison.OrdinalIgnoreCase));
}

public sealed partial class BoolPreference : PreferenceItem
{
    private readonly Action<bool> _apply;

    [ObservableProperty] private bool _value;

    private bool _quiet;

    public BoolPreference(string category, string title, string description, bool initial, Action<bool> apply, string? settingKey = null)
        : base(category, title, description)
    {
        _value = initial;
        _apply = apply;
        SettingKey = settingKey;
    }

    public string? SettingKey { get; }

    /// <summary>Shows a value changed elsewhere without applying it again.</summary>
    public void Show(bool value)
    {
        _quiet = true;
        Value = value;
        _quiet = false;
    }

    partial void OnValueChanged(bool value)
    {
        if (!_quiet) _apply(value);
    }
}

public sealed partial class NumberPreference : PreferenceItem
{
    private readonly Action<double> _apply;

    [ObservableProperty] private decimal? _value;

    public NumberPreference(string category, string title, string description, double initial, double min, double max, double step, Action<double> apply)
        : base(category, title, description)
    {
        _value = (decimal)initial;
        Minimum = (decimal)min;
        Maximum = (decimal)max;
        Increment = (decimal)step;
        _apply = apply;
    }

    public decimal Minimum { get; }
    public decimal Maximum { get; }
    public decimal Increment { get; }

    partial void OnValueChanged(decimal? value)
    {
        if (value is { } v) _apply((double)Math.Clamp(v, Minimum, Maximum));
    }
}

public sealed partial class ChoicePreference : PreferenceItem
{
    private readonly Action<string> _apply;

    [ObservableProperty] private string? _value;

    public ChoicePreference(string category, string title, string description, IReadOnlyList<string> options, string initial, Action<string> apply)
        : base(category, title, description)
    {
        Options = options;
        _value = initial;
        _apply = apply;
    }

    public IReadOnlyList<string> Options { get; }

    partial void OnValueChanged(string? value)
    {
        if (value is not null) _apply(value);
    }
}

public sealed partial class TextPreference : PreferenceItem
{
    private readonly Action<string> _apply;

    [ObservableProperty] private string _value;

    public TextPreference(string category, string title, string description, string initial, Action<string> apply,
        bool multiline = false, Func<string>? defaultValue = null, string keywords = "", string? helpUrl = null)
        : base(category, title, description, keywords)
    {
        _value = initial;
        _apply = apply;
        IsMultiline = multiline;
        HasReset = defaultValue is not null;
        HelpUrl = helpUrl;
        ResetCommand = new RelayCommand(() => Value = defaultValue?.Invoke() ?? "");
    }

    public bool IsMultiline { get; }
    public bool HasReset { get; }
    public IRelayCommand ResetCommand { get; }

    partial void OnValueChanged(string value) => _apply(value);
}

