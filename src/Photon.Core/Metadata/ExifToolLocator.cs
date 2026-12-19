namespace Photon.Core.Metadata;

public static class ExifToolLocator
{
    public static string? Locate(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var p = configured.Trim().Trim('"');
            if (Directory.Exists(p))
                p = Path.Combine(p, OperatingSystem.IsWindows() ? "exiftool.exe" : "exiftool");
            if (File.Exists(p)) return p;
        }

        var names = OperatingSystem.IsWindows() ? new[] { "exiftool.exe", "exiftool.cmd", "exiftool.bat" } : ["exiftool"];
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var n in names)
            {
                try
                {
                    var candidate = Path.Combine(dir.Trim().Trim('"'), n);
                    if (File.Exists(candidate)) return candidate;
                }
                catch
                {
                }
            }
        }

        return null;
    }
}
