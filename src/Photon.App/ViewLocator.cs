using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Photon.App.ViewModels;

namespace Photon.App;

public sealed class ViewLocator : IDataTemplate
{
    public Control? Build(object? param)
    {
        if (param is null) return null;
        var name = param.GetType().FullName!.Replace("ViewModels", "Views").Replace("ViewModel", "");
        var type = Type.GetType(name);
        return type is null ? new TextBlock { Text = "View not found: " + name } : (Control)Activator.CreateInstance(type)!;
    }

    public bool Match(object? data) => data is ViewModelBase;
}
