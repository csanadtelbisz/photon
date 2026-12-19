using Photon.Core.Metadata;

namespace Photon.App.Services;

public sealed class ExifToolHolder : IDisposable
{
    public ExifToolService? Service { get; private set; }
    public event EventHandler? Changed;

    public bool Configure(string? configuredPath)
    {
        var exe = ExifToolLocator.Locate(configuredPath);
        Service?.Dispose();
        Service = exe is null ? null : new ExifToolService(exe);
        Changed?.Invoke(this, EventArgs.Empty);
        return Service is not null;
    }

    public void Dispose() => Service?.Dispose();
}
