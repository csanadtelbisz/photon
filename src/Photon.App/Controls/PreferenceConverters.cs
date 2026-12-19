using Avalonia.Data.Converters;

namespace Photon.App.Controls;

public static class PreferenceConverters
{
    public static readonly IValueConverter MultilineHeight =
        new FuncValueConverter<bool, double>(multiline => multiline ? 220 : 0);
}
