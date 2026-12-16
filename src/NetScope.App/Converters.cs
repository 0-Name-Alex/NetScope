using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using NetScope.Core.Models;

namespace NetScope.App;

public sealed class OnlineColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(34, 197, 94))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class RiskColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value switch
        {
            RiskLevel.High => new SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68)),
            RiskLevel.Medium => new SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 158, 11)),
            RiskLevel.Low => new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248)),
            _ => new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184))
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class DeviceGlyphConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value switch
        {
            DeviceType.Router => "🌐",
            DeviceType.Desktop => "🖥",
            DeviceType.Laptop => "💻",
            DeviceType.Phone => "📱",
            DeviceType.Tablet => "📱",
            DeviceType.SmartTv => "📺",
            DeviceType.IoT => "🔌",
            DeviceType.Printer => "🖨",
            DeviceType.NasServer => "🗄",
            DeviceType.Console => "🎮",
            DeviceType.Speaker => "🔊",
            DeviceType.NetworkSwitch => "🔀",
            _ => "🖧"
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
