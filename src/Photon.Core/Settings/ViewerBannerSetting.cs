namespace Photon.Core.Settings;

public sealed class ViewerBannerSetting
{
    public string Name { get; set; } = "";
    public string Template { get; set; } = "";
    public string Shortcut { get; set; } = "";
    public bool IsVisible { get; set; }
}
