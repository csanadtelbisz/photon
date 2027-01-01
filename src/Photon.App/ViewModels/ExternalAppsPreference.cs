using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photon.App.Services;
using Photon.Core.Settings;

namespace Photon.App.ViewModels;

public sealed partial class ExternalApplicationRow : ViewModelBase
{
    private readonly ExternalApplicationSetting _setting;
    private readonly Action _changed;
    private readonly Action<ExternalApplicationRow> _delete;
    private MemoryStream? _iconStream;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _executablePath;
    [ObservableProperty] private string _parameters;
    [ObservableProperty] private string _shortcut;
    [ObservableProperty] private Bitmap? _icon;

    public ExternalApplicationRow(ExternalApplicationSetting setting, Action changed, Action<ExternalApplicationRow> delete)
    {
        _setting = setting;
        _changed = changed;
        _delete = delete;
        _name = setting.Name;
        _executablePath = setting.ExecutablePath;
        _parameters = setting.Parameters;
        _shortcut = setting.Shortcut;
        if (!string.IsNullOrEmpty(setting.IconBase64))
        {
            try
            {
                _iconStream = new MemoryStream(Convert.FromBase64String(setting.IconBase64));
                Icon = new Bitmap(_iconStream);
            }
            catch { }
        }
    }

    partial void OnNameChanged(string value) { _setting.Name = value; _changed(); }
    partial void OnExecutablePathChanged(string value) { _setting.ExecutablePath = value; _changed(); }
    partial void OnParametersChanged(string value) { _setting.Parameters = value; _changed(); }
    partial void OnShortcutChanged(string value) { _setting.Shortcut = value; _changed(); }

    [RelayCommand]
    private void Delete() => _delete(this);
}

public sealed partial class ExternalAppsPreference : PreferenceItem
{
    private readonly AppServices _services;

    public ExternalAppsPreference(AppServices services)
        : base("External Apps", "External applications", "Launch an application with the current file using its shortcut. Parameters use the same $variable and fallback template syntax as full screen banners.", "external app executable parameters shortcut")
    {
        _services = services;
        services.Settings.ExternalApplications ??= [];
        foreach (var setting in services.Settings.ExternalApplications) Rows.Add(CreateRow(setting));
    }

    public ObservableCollection<ExternalApplicationRow> Rows { get; } = [];
    public AppServices Services => _services;

    public void Add(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var setting = new ExternalApplicationSetting
        {
            Name = Path.GetFileNameWithoutExtension(fullPath),
            ExecutablePath = fullPath,
            Parameters = "\"$FilePath\"",
            IconBase64 = ExternalIconExtractor.ExtractPngBase64(fullPath),
        };
        _services.Settings.ExternalApplications.Add(setting);
        Rows.Add(CreateRow(setting));
        Save();
    }

    private ExternalApplicationRow CreateRow(ExternalApplicationSetting setting) => new(setting, Save, row =>
    {
        _services.Settings.ExternalApplications.Remove(setting);
        Rows.Remove(row);
        row.Icon?.Dispose();
        Save();
    });

    private void Save() => _services.NotifyChanged(nameof(AppSettings.ExternalApplications));

}
