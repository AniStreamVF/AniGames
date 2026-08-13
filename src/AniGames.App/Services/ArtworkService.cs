using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AniGames.App.Services;

/// <summary>
/// Génère des jaquettes visuellement attrayantes avec dégradés colorés,
/// halos lumineux, formes géométriques décoratives et textures subtiles.
/// </summary>
public static class ArtworkService
{
    private static readonly Dictionary<string, ImageSource> Cache = new();

    public static ImageSource GetCover(string? pathOrHex, string? title = null)
    {
        if (string.IsNullOrWhiteSpace(pathOrHex))
            pathOrHex = "#57B8C9";

        System.Diagnostics.Debug.WriteLine($"[ARTWORK] GetCover appelé pour {title ?? "unknown"}: {pathOrHex}");

        if (Application.Current != null && !Application.Current.Dispatcher.CheckAccess())
        {
            return (ImageSource)Application.Current.Dispatcher.Invoke(() => GetCover(pathOrHex, title));
        }

        // PRIORITÉ 1: Fichier local (y compris dossier Covers)
        if (System.IO.File.Exists(pathOrHex))
        {
            try
            {
                var fileImg = new BitmapImage();
                fileImg.BeginInit();
                fileImg.UriSource = new Uri(pathOrHex);
                fileImg.CacheOption = BitmapCacheOption.OnLoad;
                fileImg.DecodePixelWidth = 320;
                fileImg.EndInit();
                fileImg.Freeze();
                System.Diagnostics.Debug.WriteLine($"[ARTWORK] Fichier local chargé: {pathOrHex}");
                return fileImg;
            }
            catch { }
        }

        // PRIORITÉ 1.5: Chercher dans le dossier local de covers
        var localCoverPath = GetLocalCoverPath(title);
        if (!string.IsNullOrEmpty(localCoverPath) && System.IO.File.Exists(localCoverPath))
        {
            try
            {
                var fileImg = new BitmapImage();
                fileImg.BeginInit();
                fileImg.UriSource = new Uri(localCoverPath);
                fileImg.CacheOption = BitmapCacheOption.OnLoad;
                fileImg.DecodePixelWidth = 320;
                fileImg.EndInit();
                fileImg.Freeze();
                System.Diagnostics.Debug.WriteLine($"[ARTWORK] Cover locale trouvée: {localCoverPath}");
                return fileImg;
            }
            catch { }
        }

        // PRIORITÉ 2: URL HTTP/HTTPS — chargement asynchrone (ne bloque pas l'UI)
        if (pathOrHex.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            pathOrHex.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"[ARTWORK] Tentative chargement URL: {pathOrHex}");
                var webImg = new BitmapImage();
                webImg.BeginInit();
                webImg.UriSource = new Uri(pathOrHex);
                webImg.CacheOption = BitmapCacheOption.Default; // Chargement asynchrone, ne gèle pas l'UI
                webImg.DecodePixelWidth = 320;
                webImg.EndInit();
                // Pas de Freeze() : l'image est encore en téléchargement asynchrone
                webImg.DownloadFailed += (s, e) =>
                    System.Diagnostics.Debug.WriteLine($"[ARTWORK] Échec téléchargement URL {pathOrHex}: {e.ErrorException?.Message}");
                System.Diagnostics.Debug.WriteLine($"[ARTWORK] URL en chargement asynchrone: {pathOrHex}");
                return webImg;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ARTWORK] Erreur chargement URL {pathOrHex}: {ex.Message}");
            }
        }

        // PRIORITÉ 3: Fallback sur les couleurs générées avec texte du titre
        var colorHex = pathOrHex.StartsWith("#") ? pathOrHex : "#57B8C9";
        System.Diagnostics.Debug.WriteLine($"[ARTWORK] Fallback couleur avec titre: {colorHex}");

        var cacheKey = $"{colorHex}|{title}";
        if (Cache.TryGetValue(cacheKey, out var cached)) return cached;

        try
        {
            var img = BuildColoredCoverWithText(colorHex, title);
            Cache[cacheKey] = img;
            return img;
        }
        catch
        {
            if (!Cache.ContainsKey("#57B8C9"))
            {
                try { Cache["#57B8C9"] = BuildColoredCover("#57B8C9"); } catch { }
            }
            return Cache.TryGetValue("#57B8C9", out var fb) ? fb : null!;
        }
    }

    private static string? GetLocalCoverPath(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return null;

        try
        {
            var appData = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AniGames", "Covers");

            if (!System.IO.Directory.Exists(appData))
                return null;

            // Chercher différents formats
            var safeTitle = string.Join("_", title.Split(System.IO.Path.GetInvalidFileNameChars()));
            var possibleFiles = new[]
            {
                System.IO.Path.Combine(appData, $"{safeTitle}.png"),
                System.IO.Path.Combine(appData, $"{safeTitle}.jpg"),
                System.IO.Path.Combine(appData, $"{safeTitle}.jpeg"),
                System.IO.Path.Combine(appData, $"{safeTitle}.bmp")
            };

            return possibleFiles.FirstOrDefault(System.IO.File.Exists);
        }
        catch
        {
            return null;
        }
    }

    private static BitmapImage BuildColoredCoverWithText(string colorHex, string? title)
    {
        int size = 640;
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();

        var baseColor = (Color)ColorConverter.ConvertFromString(colorHex);
        var lightColor = LightenColor(baseColor, 0.35);
        var darkColor = DarkenColor(baseColor, 0.45);
        var accentColor = LightenColor(baseColor, 0.5);

        using (var dc = visual.RenderOpen())
        {
            var root = new Rect(0, 0, size, size);
            var white = Colors.White;

            dc.DrawRectangle(new LinearGradientBrush(lightColor, darkColor, new Point(0, 0), new Point(1, 1)),
                null, root);

            var blob1 = new RadialGradientBrush(WithAlpha(white, 50), Transparent(white))
            {
                Center = new Point(0.2, 0.2), GradientOrigin = new Point(0.2, 0.2),
                RadiusX = 0.55, RadiusY = 0.55
            };
            dc.DrawEllipse(blob1, null, new Point(size * 0.2, size * 0.2), size * 0.7, size * 0.6);

            var glow = new RadialGradientBrush(WithAlpha(accentColor, 100), Transparent(accentColor))
            {
                Center = new Point(0.75, 0.15), GradientOrigin = new Point(0.75, 0.15),
                RadiusX = 0.5, RadiusY = 0.45
            };
            dc.DrawEllipse(glow, null, new Point(size * 0.75, size * 0.15), size * 0.55, size * 0.45);

            // Ajouter le titre du jeu
            if (!string.IsNullOrWhiteSpace(title))
            {
                var truncatedTitle = title.Length > 20 ? title.Substring(0, 20) + "..." : title;
                var formattedText = new FormattedText(
                    truncatedTitle.ToUpper(),
                    System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    32,
                    new SolidColorBrush(WithAlpha(white, 220)),
                    96);

                var textX = (size - formattedText.Width) / 2;
                var textY = size * 0.7;
                dc.DrawText(formattedText, new Point(textX, textY));
            }

            var vign = new RadialGradientBrush(Transparent(darkColor), WithAlpha(darkColor, 140))
            {
                Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5),
                RadiusX = 0.92, RadiusY = 0.92
            };
            dc.DrawRectangle(vign, null, root);
        }
        bitmap.Render(visual);

        var img = new BitmapImage();
        img.BeginInit();
        img.StreamSource = ToPngStream(bitmap);
        img.DecodePixelWidth = 320;
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.EndInit();
        img.Freeze();
        return img;
    }

    private static BitmapImage BuildColoredCover(string colorHex)
    {
        int size = 640;
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();

        var baseColor = (Color)ColorConverter.ConvertFromString(colorHex);
        var lightColor = LightenColor(baseColor, 0.35);
        var darkColor = DarkenColor(baseColor, 0.45);
        var accentColor = LightenColor(baseColor, 0.5);

        using (var dc = visual.RenderOpen())
        {
            var root = new Rect(0, 0, size, size);
            var white = Colors.White;

            dc.DrawRectangle(new LinearGradientBrush(lightColor, darkColor, new Point(0, 0), new Point(1, 1)),
                null, root);

            var blob1 = new RadialGradientBrush(WithAlpha(white, 50), Transparent(white))
            {
                Center = new Point(0.2, 0.2), GradientOrigin = new Point(0.2, 0.2),
                RadiusX = 0.55, RadiusY = 0.55
            };
            dc.DrawEllipse(blob1, null, new Point(size * 0.2, size * 0.2), size * 0.7, size * 0.6);

            var glow = new RadialGradientBrush(WithAlpha(accentColor, 100), Transparent(accentColor))
            {
                Center = new Point(0.75, 0.15), GradientOrigin = new Point(0.75, 0.15),
                RadiusX = 0.5, RadiusY = 0.45
            };
            dc.DrawEllipse(glow, null, new Point(size * 0.75, size * 0.15), size * 0.55, size * 0.45);

            var glow2 = new RadialGradientBrush(WithAlpha(baseColor, 120), Transparent(baseColor))
            {
                Center = new Point(0.25, 0.85), GradientOrigin = new Point(0.25, 0.85),
                RadiusX = 0.45, RadiusY = 0.4
            };
            dc.DrawEllipse(glow2, null, new Point(size * 0.25, size * 0.85), size * 0.5, size * 0.45);

            var discPen = new Pen(new SolidColorBrush(WithAlpha(white, 70)), 6);
            dc.DrawEllipse(null, discPen, new Point(size * 0.55, size * 0.55), size * 0.28, size * 0.28);
            discPen = new Pen(new SolidColorBrush(WithAlpha(accentColor, 90)), 3);
            dc.DrawEllipse(null, discPen, new Point(size * 0.55, size * 0.55), size * 0.32, size * 0.32);
            discPen = new Pen(new SolidColorBrush(WithAlpha(white, 40)), 1.5);
            dc.DrawEllipse(null, discPen, new Point(size * 0.55, size * 0.55), size * 0.36, size * 0.36);

            dc.DrawEllipse(new SolidColorBrush(WithAlpha(white, 90)), null,
                new Point(size * 0.55, size * 0.55), size * 0.025, size * 0.025);

            dc.PushTransform(new RotateTransform(-25));
            dc.DrawRectangle(new LinearGradientBrush(
                WithAlpha(white, 40), WithAlpha(white, 15),
                new Point(0, 0), new Point(1, 0)), null,
                new Rect(-size * 0.3, size * 0.44, size * 1.7, size * 0.08));
            dc.Pop();

            var gridPen = new Pen(new SolidColorBrush(WithAlpha(darkColor, 60)), 0.75);
            for (int i = -4; i <= 12; i++)
            {
                double y = size * 0.44 + i * size * 0.04;
                dc.DrawLine(gridPen, new Point(0, y), new Point(size, y));
            }

            var vign = new RadialGradientBrush(Transparent(darkColor), WithAlpha(darkColor, 140))
            {
                Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5),
                RadiusX = 0.92, RadiusY = 0.92
            };
            dc.DrawRectangle(vign, null, root);

            dc.DrawRectangle(new LinearGradientBrush(
                WithAlpha(white, 40), Transparent(white),
                new Point(0, 0), new Point(0, 1)), null, new Rect(0, 0, size, size * 0.38));
        }
        bitmap.Render(visual);

        var img = new BitmapImage();
        img.BeginInit();
        img.StreamSource = ToPngStream(bitmap);
        img.DecodePixelWidth = 320;
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.EndInit();
        img.Freeze();
        return img;
    }

    private static Color LightenColor(Color color, double amount)
    {
        return Color.FromRgb(
            (byte)Math.Min(255, color.R + (255 - color.R) * amount),
            (byte)Math.Min(255, color.G + (255 - color.G) * amount),
            (byte)Math.Min(255, color.B + (255 - color.B) * amount));
    }

    private static Color DarkenColor(Color color, double amount)
    {
        return Color.FromRgb(
            (byte)(color.R * (1 - amount)),
            (byte)(color.G * (1 - amount)),
            (byte)(color.B * (1 - amount)));
    }

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    private static Color Transparent(Color c) => Color.FromArgb(0, c.R, c.G, c.B);

    private static System.IO.Stream ToPngStream(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        var ms = new System.IO.MemoryStream();
        encoder.Save(ms);
        ms.Position = 0;
        return ms;
    }
}
