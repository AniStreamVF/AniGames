using System.Globalization;
using System.Windows.Data;

namespace AniGames.App.Converters;

/// <summary>
/// Rend la fraction (current - min) / (max - min) entre 0 et 1 pour piloter
/// la largeur de la barre de remplissage d'un Slider. Bindings: Value, Minimum, Maximum.
/// </summary>
public sealed class SliderFractionConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length >= 3 &&
            values[0] is double value &&
            values[1] is double min &&
            values[2] is double max)
        {
            if (max <= min) return 0d;
            return Math.Clamp((value - min) / (max - min), 0, 1);
        }
        return 0d;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}