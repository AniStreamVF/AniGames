using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AniGames.App.Services;

/// <summary>Tuile de notification auto-fermante avec animation d'entrée/sortie.</summary>
public sealed class AniToast : Border
{
    public event Action? Closed;

    private readonly DispatcherTimer _life;
    private const double LifeSeconds = 3.5;
    private readonly ToastMessage _message;

    public AniToast(ToastMessage toast)
    {
        _message = toast;
        Margin = new Thickness(0, 0, 0, 12);
        MinWidth = 340;
        MaxWidth = 520;
        CornerRadius = new CornerRadius(12);
        Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(245, 38, 38, 38));
        BorderBrush = new System.Windows.Media.SolidColorBrush(ColorFromKind(toast));
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(18, 14, 18, 14);
        RenderTransformOrigin = new Point(0.5, 0.5);

        var glyph = toast.Kind switch
        {
            ToastKind.Success => "\uE73E",
            ToastKind.Warning => "\uE7BA",
            ToastKind.Error => "\uE711",
            _ => "\uE946",
        };
        var glyphColor = toast.Kind switch
        {
            ToastKind.Success => "#FFFFFF",
            ToastKind.Warning => "#C9C9CE",
            ToastKind.Error => "#FFFFFF",
            _ => "#B7B7BC",
        };

        var panel = new StackPanel();
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new TextBlock
        {
            Text = glyph,
            FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
            FontSize = 18,
            Foreground = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(glyphColor)),
            VerticalAlignment = VerticalAlignment.Center,
        });
        line.Children.Add(new TextBlock
        {
            Text = toast.Title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = System.Windows.Media.Brushes.White,
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        panel.Children.Add(line);

        if (!string.IsNullOrEmpty(toast.Description))
        {
            panel.Children.Add(new TextBlock
            {
                Text = toast.Description,
                FontSize = 12.5,
                Foreground = new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#AAAAAA")),
                Margin = new Thickness(30, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        Child = panel;

        _life = new DispatcherTimer { Interval = TimeSpan.FromSeconds(LifeSeconds) };

        Loaded += (s, e) =>
        {
            Opacity = 0;
            var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }
            };
            BeginAnimation(OpacityProperty, anim);
            _life.Start();
        };
        _life.Tick += (s, e) =>
        {
            _life.Stop();
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200));
            fade.Completed += (s2, e2) =>
            {
                Closed?.Invoke();
                if (Parent is Panel p) p.Children.Remove(this);
            };
            BeginAnimation(OpacityProperty, fade);
        };
    }

    private static System.Windows.Media.Color ColorFromKind(ToastMessage t) => t.Kind switch
    {
        ToastKind.Success => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#E8E8EC"),
        ToastKind.Warning => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#C9C9CE"),
        ToastKind.Error => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FFFFFF"),
        _ => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#B7B7BC"),
    };
}