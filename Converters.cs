using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace phonetolinux
{
    /// <summary>
    /// Converts outgoing message flag into a theme-aware bubble background brush.
    /// </summary>
    public class MessageBgConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            bool isOutgoing = value is bool flag && flag;
            string key = isOutgoing ? "OutgoingBubbleBrush" : "IncomingBubbleBrush";

            if (Application.Current != null &&
                Application.Current.TryGetResource(key, Application.Current.ActualThemeVariant, out var resource) &&
                resource is IBrush brush)
            {
                return brush;
            }

            return isOutgoing ? Brush.Parse("#0067C0") : Brush.Parse("#F3E5DC");
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Converts outgoing message flag into horizontal alignment (Right for outgoing, Left for incoming).
    /// </summary>
    public class MessageAlignConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is bool isOutgoing && isOutgoing)
            {
                return HorizontalAlignment.Right;
            }
            return HorizontalAlignment.Left;
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Extracts up to two uppercase initials from a contact display name for circular avatars.
    /// </summary>
    public class InitialsConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is not string text || string.IsNullOrWhiteSpace(text))
            {
                return "?";
            }

            string trimmed = text.Trim();
            var parts = trimmed.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length >= 2 && char.IsLetter(parts[0][0]) && char.IsLetter(parts[1][0]))
            {
                return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[1][0])}";
            }

            char firstLetter = trimmed.FirstOrDefault(char.IsLetter);
            if (firstLetter != default)
            {
                return char.ToUpperInvariant(firstLetter).ToString();
            }

            return "#";
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
