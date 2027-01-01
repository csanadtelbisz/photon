using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photon.App.Services;
using Photon.Core.Settings;

namespace Photon.App.ViewModels;

public sealed partial class ViewerBannerRow : ViewModelBase
{
    private readonly ViewerBannerSetting _setting;
    private readonly Action _changed;
    private readonly Action<ViewerBannerRow> _delete;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _template;
    [ObservableProperty] private string _shortcut;

    public ViewerBannerRow(ViewerBannerSetting setting, Action changed, Action<ViewerBannerRow> delete)
    {
        _setting = setting;
        _changed = changed;
        _delete = delete;
        _name = setting.Name;
        _template = setting.Template;
        _shortcut = setting.Shortcut;
    }

    partial void OnNameChanged(string value) { _setting.Name = value; _changed(); }
    partial void OnTemplateChanged(string value) { _setting.Template = value; _changed(); }
    partial void OnShortcutChanged(string value) { _setting.Shortcut = value; _changed(); }

    [RelayCommand]
    private void Delete() => _delete(this);
}

public sealed partial class ViewerBannerPreference : PreferenceItem
{
    private readonly AppServices _services;

    public ViewerBannerPreference(AppServices services)
        : base("Full screen", "Custom banners", "Create metadata and file information banners shown in the full screen viewer. Use shortcuts to show or hide each banner.", "exif metadata template banner shortcut")
    {
        _services = services;
        if (services.Settings.ViewerBanners is null) services.Settings.ViewerBanners = [];
        foreach (var setting in services.Settings.ViewerBanners) Rows.Add(CreateRow(setting));
    }

    public ObservableCollection<ViewerBannerRow> Rows { get; } = [];

    [RelayCommand]
    private void Add()
    {
        var setting = new ViewerBannerSetting { Name = "New banner", Template = "$FileName", Shortcut = "" };
        _services.Settings.ViewerBanners.Add(setting);
        Rows.Add(CreateRow(setting));
        Save();
    }

    private ViewerBannerRow CreateRow(ViewerBannerSetting setting) => new(setting, Save, row =>
    {
        _services.Settings.ViewerBanners.Remove(setting);
        Rows.Remove(row);
        Save();
    });

    private void Save() => _services.NotifyChanged(nameof(AppSettings.ViewerBanners));
}
