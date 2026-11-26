using System;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace phonetolinux
{
    /// <summary>
    /// Converts current selected tab index to active background highlight brush.
    /// </summary>
    public class TabHighlightConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is int selectedIndex && parameter != null && int.TryParse(parameter.ToString(), out int targetIndex))
            {
                if (selectedIndex == targetIndex)
                {
                    if (Application.Current != null &&
                        Application.Current.TryGetResource("TopTabActiveBg", Application.Current.ActualThemeVariant, out var resource) &&
                        resource is IBrush brush)
                    {
                        return brush;
                    }
                    return Brush.Parse("#FFFFFF");
                }
            }
            return Brushes.Transparent;
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
