using System.Globalization;
using System.Windows.Data;

namespace SacramentalRecords.App;

public sealed class CompactSacramentMinHeightConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var compactMode = MainWindow.FileSettings.GetValueOrDefault(MainWindow.CompactSacramentDisplaySettingKey);
        return string.Equals(compactMode, "true", StringComparison.OrdinalIgnoreCase) ? 50.0 : 118.0;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
