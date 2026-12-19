using System.ComponentModel;

namespace Photon.App.ViewModels;

public interface ICurrentFileSource : INotifyPropertyChanged
{
    ThumbnailItemViewModel? CurrentItem { get; }
}
