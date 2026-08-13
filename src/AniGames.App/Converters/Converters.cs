using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace AniGames.App.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool v = value is bool b && b;
        if (Invert) v = !v;
        return v ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is Visibility vis && vis == Visibility.Visible;
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b && !b;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b && !b;
}

/// <summary>Convertit une chaîne vide en Visibility.Collapsed (affiche le watermark seulement si le TextBox est vide).</summary>
public sealed class StringEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => string.IsNullOrEmpty(value as string) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Convertit % (0-100) en fraction 0-1 pour les ProgressBar.</summary>
public sealed class PercentToFractionConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is double d ? d / 100.0 : 0.0;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Null à vide (garde la case).</summary>
public sealed class NullToEmptyConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => string.IsNullOrEmpty(value as string) ? "-" : value;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value;
}

/// <summary>Vérifie si un téléchargement est en cours de téléchargement pour activer le bouton pause.</summary>
public sealed class IsDownloadingConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is AniGames.Downloader.DownloadStatus status && status == AniGames.Downloader.DownloadStatus.Downloading;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Vérifie si un téléchargement est en pause pour activer le bouton reprise.</summary>
public sealed class IsPausedConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is AniGames.Downloader.DownloadStatus status && status == AniGames.Downloader.DownloadStatus.Paused;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Largeur de la barre de batterie en px (35 px pour 100 %).</summary>
public sealed class BatteryBarWidthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is int p ? Math.Clamp(p, 0, 100) * 0.35 : 26.0;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Blanc si état actif, gris si inactif (WiFi, Bluetooth...).</summary>
public sealed class StateBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b && b
            ? new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5))
            : new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3E));

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Null → Collapsed, non-null → Visible.</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value != null ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Ajoute 1 a un entier (pour affichage page 1-indexed).</summary>
public sealed class PagePlusOneConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is int i ? i + 1 : 1;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Vert si en ligne, rouge si hors ligne.</summary>
public sealed class OnlineStatusColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool online = value is bool b && b;
        return online
            ? new SolidColorBrush(Color.FromRgb(0x2E, 0xCC, 0x71))   // vert
            : new SolidColorBrush(Color.FromRgb(0xE7, 0x4C, 0x3C));  // rouge
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Convertit une fraction (0..1) en largeur de pixels pour la barre de progression XP.</summary>
public sealed class ProgressWidthConverter : IValueConverter
{
    /// <summary>Largeur maximale de la barre en pixels (par defaut 400).</summary>
    public double MaxWidth { get; set; } = 400;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double fraction = value is double d ? Math.Clamp(d, 0, 1) : 0;
        return fraction * MaxWidth;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}