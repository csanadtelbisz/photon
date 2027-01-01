using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photon.App.Services;
using Photon.Core.Settings;

namespace Photon.App.ViewModels;

public sealed partial class VideoPlayerViewModel : ViewModelBase, IDisposable
{
    private static double s_volume = 0.8;
    private static bool s_muted;

    private readonly AppServices _services;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private bool _syncing;
    private bool _playWhenOpen;

    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private double _position;
    [ObservableProperty] private double _duration = 1;
    [ObservableProperty] private double _volume = s_volume * 100;
    [ObservableProperty] private bool _isMuted = s_muted;
    [ObservableProperty] private bool _autoStart;
    [ObservableProperty] private bool _loop;
    [ObservableProperty] private string? _message = "Opening video...";
    [ObservableProperty] private string _positionText = "0:00";
    [ObservableProperty] private string _durationText = "0:00";

    public VideoPlayerViewModel(AppServices services, string path)
    {
        _services = services;
        _autoStart = services.Settings.AutoStartVideos;
        _loop = services.Settings.LoopVideos;
        Engine = new VideoEngine();
        Engine.Opened += OnOpened;
        Engine.Failed += OnFailed;
        Engine.Ended += OnEnded;
        _timer.Tick += (_, _) => Poll();
        services.ActiveVideo = this;
        services.SettingsChanged += OnSettingsChanged;
        Engine.Open(path, s_volume, s_muted, _loop);
    }

    public VideoEngine Engine { get; }
    public bool IsScrubbing { get; set; }

    private void OnSettingsChanged(string key)
    {
        if (key == nameof(AppSettings.AutoStartVideos)) AutoStart = _services.Settings.AutoStartVideos;
        else if (key == nameof(AppSettings.LoopVideos)) Loop = _services.Settings.LoopVideos;
    }

    partial void OnAutoStartChanged(bool value)
    {
        if (_services.Settings.AutoStartVideos == value) return;
        _services.Settings.AutoStartVideos = value;
        _services.NotifyChanged(nameof(AppSettings.AutoStartVideos));
    }

    partial void OnLoopChanged(bool value)
    {
        Engine.Loop = value;
        if (_services.Settings.LoopVideos == value) return;
        _services.Settings.LoopVideos = value;
        _services.NotifyChanged(nameof(AppSettings.LoopVideos));
    }

    private void OnOpened()
    {
        Message = null;
        _syncing = true;
        Duration = Math.Max(0.01, Engine.Duration.TotalSeconds);
        DurationText = VideoInfo.FormatTime(Engine.Duration);
        _syncing = false;
        Engine.Position = TimeSpan.Zero;
        Engine.Loop = Loop;
        _timer.Start();
        if (AutoStart != _playWhenOpen) Engine.Play();
        Poll();
    }

    private void OnFailed(string error) =>
        Dispatcher.UIThread.Post(() => Message = "This video cannot be played.");

    private void OnEnded()
    {
        IsPlaying = false;
        Poll();
    }

    private void Poll()
    {
        IsPlaying = Engine.IsPlaying;
        if (IsScrubbing) return;
        var position = Engine.Position;
        _syncing = true;
        Position = position.TotalSeconds;
        _syncing = false;
        PositionText = VideoInfo.FormatTime(position);
    }

    partial void OnPositionChanged(double value)
    {
        if (_syncing) return;
        Engine.Position = TimeSpan.FromSeconds(value);
        PositionText = VideoInfo.FormatTime(TimeSpan.FromSeconds(value));
    }

    partial void OnVolumeChanged(double value)
    {
        s_volume = value / 100;
        Engine.Volume = s_volume;
        if (value > 0 && IsMuted) IsMuted = false;
    }

    partial void OnIsMutedChanged(bool value)
    {
        s_muted = value;
        Engine.Muted = value;
    }

    [RelayCommand]
    public void TogglePlay()
    {
        if (!Engine.IsOpen)
        {
            _playWhenOpen = !_playWhenOpen;
            return;
        }

        if (Engine.IsPlaying)
        {
            Engine.Pause();
        }
        else
        {
            if (Engine.Position >= Engine.Duration - TimeSpan.FromMilliseconds(100)) Engine.Position = TimeSpan.Zero;
            Engine.Play();
        }

        Poll();
    }

    public void Pause()
    {
        Engine.Pause();
        Poll();
    }

    public void SetPlaying(bool playing)
    {
        if (!Engine.IsOpen)
        {
            _playWhenOpen = AutoStart != playing;
            return;
        }
        if (playing && Engine.Position >= Engine.Duration - TimeSpan.FromMilliseconds(100)) Engine.Position = TimeSpan.Zero;
        if (playing) Engine.Play(); else Engine.Pause();
        Poll();
    }

    [RelayCommand]
    public void ToggleMute() => IsMuted = !IsMuted;

    [RelayCommand]
    public void StepBack() => Step(false);

    [RelayCommand]
    public void StepForward() => Step(true);

    [RelayCommand]
    public void JumpToStart()
    {
        if (!Engine.IsOpen) return;
        Engine.Position = TimeSpan.Zero;
        Poll();
    }

    [RelayCommand]
    public void JumpToEnd()
    {
        if (!Engine.IsOpen) return;
        Engine.Pause();
        Engine.Position = Engine.Duration - TimeSpan.FromMilliseconds(60);
        Poll();
    }

    private void Step(bool forward)
    {
        if (!Engine.IsOpen) return;
        Engine.StepFrame(forward);
        Poll();
    }

    public void SeekBy(double seconds)
    {
        if (!Engine.IsOpen) return;
        Engine.Position = Engine.Position + TimeSpan.FromSeconds(seconds);
        Poll();
    }

    public void ChangeVolume(double delta) => Volume = Math.Clamp(Volume + delta, 0, 100);

    public void Dispose()
    {
        _timer.Stop();
        _services.SettingsChanged -= OnSettingsChanged;
        if (ReferenceEquals(_services.ActiveVideo, this)) _services.ActiveVideo = null;
        Engine.Opened -= OnOpened;
        Engine.Failed -= OnFailed;
        Engine.Ended -= OnEnded;
        Engine.Dispose();
    }
}
