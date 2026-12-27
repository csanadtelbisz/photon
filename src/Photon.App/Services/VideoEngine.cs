using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
#if WINDOWS
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Media.Core;
using Windows.Media.Playback;
#endif

namespace Photon.App.Services;

/// <summary>
/// Plays one video through the Windows media player in frame server mode: audio plays by itself,
/// and every video frame is copied into a bitmap that Avalonia can draw. Does nothing on other systems.
/// </summary>
public sealed class VideoEngine : IDisposable
{
    private const int MaxSide = 2560;

    private readonly object _gate = new();
    private int _uploadPending;
    private bool _disposed;
    private byte[] _pixels = [];
    private int _stride;
    private int _width;
    private int _height;

    public WriteableBitmap? Frame { get; private set; }
    public bool IsOpen { get; private set; }
    public TimeSpan Duration { get; private set; }

    public event Action? Opened;
    public event Action? Ended;
    public event Action<string>? Failed;
    public event Action? FrameReady;

#if WINDOWS
    private MediaPlayer? _player;
    private MediaSource? _source;
    private ID3D11Device? _device;
    private ID3D11DeviceContext? _context;
    private ID3D11Texture2D? _texture;
    private ID3D11Texture2D? _staging;
    private IDirect3DSurface? _surface;

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int CreateDirect3D11SurfaceFromDXGISurface(nint dxgiSurface, out nint graphicsSurface);

    private bool _playing;

    public bool IsPlaying => _playing;

    public TimeSpan Position
    {
        get
        {
            try { return _player?.PlaybackSession.Position ?? TimeSpan.Zero; }
            catch { return TimeSpan.Zero; }
        }
        set
        {
            try
            {
                if (_player is { } p) p.PlaybackSession.Position = Clamp(value);
            }
            catch
            {
            }
        }
    }

    public double Volume
    {
        get => _player?.Volume ?? 0;
        set
        {
            if (_player is { } p) p.Volume = Math.Clamp(value, 0, 1);
        }
    }

    public bool Muted
    {
        get => _player?.IsMuted ?? false;
        set
        {
            if (_player is { } p) p.IsMuted = value;
        }
    }

    public bool Loop
    {
        get => _player?.IsLoopingEnabled ?? false;
        set
        {
            if (_player is { } p) p.IsLoopingEnabled = value;
        }
    }

    public async void Open(string path, double volume, bool muted, bool loop)
    {
        try
        {
            var file = await global::Windows.Storage.StorageFile.GetFileFromPathAsync(path);
            var player = new MediaPlayer { IsVideoFrameServerEnabled = true, AutoPlay = false, Volume = volume, IsMuted = muted, IsLoopingEnabled = loop };
            lock (_gate)
            {
                if (_disposed)
                {
                    player.Dispose();
                    return;
                }

                _player = player;
            }
            player.MediaOpened += OnMediaOpened;
            player.MediaFailed += (_, e) => Failed?.Invoke(e.ErrorMessage);
            player.MediaEnded += (_, _) =>
            {
                _playing = false;
                Dispatcher.UIThread.Post(() => Ended?.Invoke());
            };
            player.VideoFrameAvailable += OnFrameAvailable;
            _source = MediaSource.CreateFromStorageFile(file);
            player.Source = _source;
        }
        catch (Exception ex)
        {
            Failed?.Invoke(ex.Message);
        }
    }

    public void Play()
    {
        _playing = true;
        _player?.Play();
    }

    public void Pause()
    {
        _playing = false;
        _player?.Pause();
    }

    public void StepFrame(bool forward)
    {
        if (_player is not { } p) return;
        _playing = false;
        p.Pause();
        try
        {
            if (forward) p.StepForwardOneFrame();
            else p.StepBackwardOneFrame();
        }
        catch
        {
        }
    }

    private TimeSpan Clamp(TimeSpan t) => t < TimeSpan.Zero ? TimeSpan.Zero : t > Duration && Duration > TimeSpan.Zero ? Duration : t;

    private void OnMediaOpened(MediaPlayer sender, object args)
    {
        try
        {
            var session = sender.PlaybackSession;
            int w = (int)session.NaturalVideoWidth, h = (int)session.NaturalVideoHeight;
            if (w <= 0 || h <= 0)
            {
                Failed?.Invoke("This file has no video.");
                return;
            }

            var scale = Math.Min(1.0, MaxSide / (double)Math.Max(w, h));
            w = Math.Max(2, (int)Math.Round(w * scale) & ~1);
            h = Math.Max(2, (int)Math.Round(h * scale) & ~1);

            D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0, FeatureLevel.Level_10_0],
                out ID3D11Device? device, out ID3D11DeviceContext? context).CheckError();

            var desc = new Texture2DDescription
            {
                Width = (uint)w,
                Height = (uint)h,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource,
            };
            var texture = device!.CreateTexture2D(desc);
            var staging = device.CreateTexture2D(desc with
            {
                Usage = ResourceUsage.Staging,
                BindFlags = BindFlags.None,
                CPUAccessFlags = CpuAccessFlags.Read,
            });

            using var dxgi = texture.QueryInterface<IDXGISurface>();
            Marshal.ThrowExceptionForHR(CreateDirect3D11SurfaceFromDXGISurface(dxgi.NativePointer, out var inspectable));
            var surface = WinRT.MarshalInterface<IDirect3DSurface>.FromAbi(inspectable);
            Marshal.Release(inspectable);

            var duration = session.NaturalDuration;
            Dispatcher.UIThread.Post(() =>
            {
                lock (_gate)
                {
                    if (_disposed)
                    {
                        surface.Dispose();
                        staging.Dispose();
                        texture.Dispose();
                        context!.Dispose();
                        device.Dispose();
                        return;
                    }

                    _width = w;
                    _height = h;
                    _stride = w * 4;
                    _pixels = new byte[_stride * h];
                    Frame = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
                    _device = device;
                    _context = context;
                    _texture = texture;
                    _staging = staging;
                    _surface = surface;
                    Duration = duration;
                    IsOpen = true;
                }

                Opened?.Invoke();
            });
        }
        catch (Exception ex)
        {
            Failed?.Invoke(ex.Message);
        }
    }

    private void OnFrameAvailable(MediaPlayer sender, object args)
    {
        lock (_gate)
        {
            if (_disposed || _surface is null || _context is null || _texture is null || _staging is null) return;
            try
            {
                sender.CopyFrameToVideoSurface(_surface);
                _context.CopyResource(_staging, _texture);
                var map = _context.Map(_staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
                try
                {
                    var rowBytes = _stride;
                    for (var y = 0; y < _height; y++)
                        Marshal.Copy(IntPtr.Add(map.DataPointer, y * (int)map.RowPitch), _pixels, y * rowBytes, rowBytes);
                }
                finally
                {
                    _context.Unmap(_staging, 0);
                }
            }
            catch
            {
                return;
            }
        }

        if (Interlocked.Exchange(ref _uploadPending, 1) == 0)
            Dispatcher.UIThread.Post(Upload, DispatcherPriority.Render);
    }

    private void Upload()
    {
        Interlocked.Exchange(ref _uploadPending, 0);
        lock (_gate)
        {
            if (_disposed || Frame is not { } frame) return;
            using var fb = frame.Lock();
            for (var y = 0; y < _height; y++)
                Marshal.Copy(_pixels, y * _stride, fb.Address + y * fb.RowBytes, _stride);
        }

        FrameReady?.Invoke();
    }

    public void Dispose()
    {
        MediaPlayer? player;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            player = _player;
            _player = null;
        }

        if (player is not null)
        {
            player.VideoFrameAvailable -= OnFrameAvailable;
            player.MediaOpened -= OnMediaOpened;
            try { player.Pause(); } catch { }
            try { player.Source = null; } catch { }
            player.Dispose();
        }

        try { _source?.Dispose(); } catch { }
        _source = null;

        lock (_gate)
        {
            _surface?.Dispose();
            _staging?.Dispose();
            _texture?.Dispose();
            _context?.Dispose();
            _device?.Dispose();
            _surface = null;
            _staging = null;
            _texture = null;
            _context = null;
            _device = null;
        }

        var frame = Frame;
        Frame = null;
        if (frame is not null) Dispatcher.UIThread.Post(frame.Dispose, DispatcherPriority.Background);
    }
#else
    public bool IsPlaying => false;
    public TimeSpan Position { get; set; }
    public double Volume { get; set; }
    public bool Muted { get; set; }
    public bool Loop { get; set; }

    public void Open(string path, double volume, bool muted, bool loop) => Failed?.Invoke("Video playback needs Windows.");

    public void Play()
    {
    }

    public void Pause()
    {
    }

    public void StepFrame(bool forward)
    {
    }

    public void Dispose() => _disposed = true;
#endif
}
