namespace Photon.Core.Settings;

public sealed class ExternalApplicationSetting
{
    public string Name { get; set; } = "";
    public string ExecutablePath { get; set; } = "";
    public string Parameters { get; set; } = "\"$FilePath\"";
    public string Shortcut { get; set; } = "";
    public string? IconBase64 { get; set; }
}
