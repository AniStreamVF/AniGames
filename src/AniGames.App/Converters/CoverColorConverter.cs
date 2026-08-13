using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using AniGames.App.Services;

namespace AniGames.App.Converters;

/// <summary>Convertit la couleur d'une couverture en ImageSource générée.</summary>
public sealed class CoverColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is string hex ? ArtworkService.GetCover(hex) : ArtworkService.GetCover("#6C8CFF");

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}