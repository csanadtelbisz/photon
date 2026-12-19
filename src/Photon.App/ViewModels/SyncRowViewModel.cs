using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.IO;
using Photon.Core.Sync;

namespace Photon.App.ViewModels;

// One result row: left cell | middle toolbox | right cell. The thumbnail VMs are
// created on demand and driven by AttachView/DetachView from the realized list item.
public sealed partial class SyncRowViewModel : ViewModelBase
{
    private readonly ThumbnailService _thumbnails;

    [ObservableProperty] private SyncPair _pair;

    public SyncRowViewModel(SyncPair pair, ThumbnailService thumbnails)
    {
        _thumbnails = thumbnails;
        _pair = pair;
    }

    public FileEntry? Left => Pair.Left;
    public FileEntry? Right => Pair.Right;
    public SyncCategory Category => Pair.Category;
    public string RelativePath => Pair.RelativePath;

    public ThumbnailItemViewModel? LeftThumb { get; private set; }
    public ThumbnailItemViewModel? RightThumb { get; private set; }

    public bool HasLeft => Pair.HasLeft;
    public bool HasRight => Pair.HasRight;

    public string LeftName => Pair.Left?.Name ?? "";
    public string RightName => Pair.Right?.Name ?? "";
    public string LeftDate => DateText(Pair.Left);
    public string RightDate => DateText(Pair.Right);

    // Copy needs the source side; metadata copy needs both sides.
    public bool CanCopyLtr => HasLeft && !IsEqual;
    public bool CanCopyRtl => HasRight && !IsEqual;
    public bool CanMetaLtr => HasLeft && HasRight && !IsEqual;
    public bool CanMetaRtl => HasLeft && HasRight && !IsEqual;
    public bool CanCompare => HasLeft && HasRight && !IsEqual;
    public bool IsEqual => Category == SyncCategory.Equal;

    public string CategoryLabel => Category switch
    {
        SyncCategory.OnlyLeft => "Only left",
        SyncCategory.OnlyRight => "Only right",
        SyncCategory.Equal => "Equal",
        SyncCategory.SameImageDifferentMetadata => "Same pixels, different metadata",
        SyncCategory.SameImageDifferentCompression => "Same image, different compression",
        _ => "Different",
    };

    public IBrush CategoryTint => new SolidColorBrush(Category switch
    {
        SyncCategory.OnlyLeft => Color.FromArgb(0x30, 0x4C, 0xAF, 0x50),
        SyncCategory.OnlyRight => Color.FromArgb(0x30, 0x21, 0x96, 0xF3),
        SyncCategory.Equal => Colors.Transparent,
        SyncCategory.SameImageDifferentMetadata => Color.FromArgb(0x30, 0xFF, 0xC1, 0x07),
        SyncCategory.SameImageDifferentCompression => Color.FromArgb(0x30, 0xFF, 0x98, 0x00),
        _ => Color.FromArgb(0x30, 0xF4, 0x43, 0x36),
    });

    public void Attach()
    {
        LeftThumb = Pair.Left is { } l ? new ThumbnailItemViewModel(l, _thumbnails) : null;
        RightThumb = Pair.Right is { } r ? new ThumbnailItemViewModel(r, _thumbnails) : null;
        OnPropertyChanged(nameof(LeftThumb));
        OnPropertyChanged(nameof(RightThumb));
        LeftThumb?.AttachView();
        RightThumb?.AttachView();
    }

    public void Detach()
    {
        LeftThumb?.DetachView();
        RightThumb?.DetachView();
        LeftThumb = null;
        RightThumb = null;
        OnPropertyChanged(nameof(LeftThumb));
        OnPropertyChanged(nameof(RightThumb));
    }

    public void UpdatePair(SyncPair pair)
    {
        var wasAttached = LeftThumb is not null || RightThumb is not null;
        Detach();
        Pair = pair;
        RaiseAll();
        if (wasAttached) Attach();
    }

    private void RaiseAll()
    {
        foreach (var n in new[]
        {
            nameof(Left), nameof(Right), nameof(Category), nameof(RelativePath), nameof(HasLeft), nameof(HasRight),
            nameof(LeftName), nameof(RightName), nameof(LeftDate), nameof(RightDate),
            nameof(CanCopyLtr), nameof(CanCopyRtl), nameof(CanMetaLtr), nameof(CanMetaRtl), nameof(CanCompare), nameof(IsEqual),
            nameof(CategoryLabel), nameof(CategoryTint),
        })
            OnPropertyChanged(n);
    }

    private static string DateText(FileEntry? e) =>
        e is null ? "" : e.Created.ToString("g", CultureInfo.CurrentCulture);
}
