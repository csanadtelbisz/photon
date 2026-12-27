namespace Photon.App.ViewModels;

public sealed record KeyValueRow(string Key, string Value, bool IsHeader = false, bool IsToggle = false, bool IsExpanded = false, bool IsGps = false)
{
    public bool IsItem => !IsHeader && !IsToggle;
}
