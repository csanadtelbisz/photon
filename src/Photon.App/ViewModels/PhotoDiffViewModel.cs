using Photon.App.Services;

namespace Photon.App.ViewModels;

public sealed class PhotoDiffViewModel
{
    public PhotoDiffViewModel(AppServices services)
    {
        Left = new PhotoDiffSideViewModel(services);
        Right = new PhotoDiffSideViewModel(services);
    }

    public PhotoDiffSideViewModel Left { get; }
    public PhotoDiffSideViewModel Right { get; }
}
