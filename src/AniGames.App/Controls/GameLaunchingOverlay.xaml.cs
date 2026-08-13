using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace AniGames.App.Controls;

public partial class GameLaunchingOverlay : UserControl
{
    private Storyboard? _loadingAnimation;
    private Storyboard? _pulseAnimation;

    public GameLaunchingOverlay()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        StartAnimations();
    }

    public void SetGameInfo(string title, string? coverUrl, string? backgroundUrl)
    {
        GameTitle.Text = title;

        // Charger l'image de couverture
        if (!string.IsNullOrEmpty(coverUrl))
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(coverUrl, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                CoverImage.Source = bitmap;
            }
            catch
            {
                // Image par défaut si erreur
                CoverImage.Source = null;
            }
        }

        // Charger l'image de fond
        if (!string.IsNullOrEmpty(backgroundUrl))
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(backgroundUrl, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                BackgroundImage.Source = bitmap;
            }
            catch
            {
                BackgroundImage.Source = null;
            }
        }
    }

    public void SetStatus(string status)
    {
        StatusText.Text = status;
    }

    private void StartAnimations()
    {
        // Animation de la barre de progression
        _loadingAnimation = new Storyboard();
        var widthAnimation = new DoubleAnimation
        {
            From = 0,
            To = 400,
            Duration = TimeSpan.FromSeconds(2),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
        };
        Storyboard.SetTarget(widthAnimation, LoadingBar);
        Storyboard.SetTargetProperty(widthAnimation, new PropertyPath(WidthProperty));
        _loadingAnimation.Children.Add(widthAnimation);

        // Animation du texte (fade in/out)
        var textFade = new DoubleAnimation
        {
            From = 0.5,
            To = 1.0,
            Duration = TimeSpan.FromSeconds(1),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever
        };
        Storyboard.SetTarget(textFade, StatusText);
        Storyboard.SetTargetProperty(textFade, new PropertyPath(OpacityProperty));
        _loadingAnimation.Children.Add(textFade);

        // Animation pulsante du cercle
        _pulseAnimation = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
        
        var pulseOpacity = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds(3),
            KeyFrames =
            {
                new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)),
                new EasingDoubleKeyFrame(0.15, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1))),
                new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2)))
            }
        };
        Storyboard.SetTarget(pulseOpacity, PulseCircle);
        Storyboard.SetTargetProperty(pulseOpacity, new PropertyPath(OpacityProperty));
        _pulseAnimation.Children.Add(pulseOpacity);

        var pulseScale = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds(3),
            KeyFrames =
            {
                new EasingDoubleKeyFrame(0.5, KeyTime.FromTimeSpan(TimeSpan.Zero)),
                new EasingDoubleKeyFrame(1.5, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2)))
            }
        };
        Storyboard.SetTarget(pulseScale, PulseScale);
        Storyboard.SetTargetProperty(pulseScale, new PropertyPath("ScaleX"));
        _pulseAnimation.Children.Add(pulseScale);

        var pulseScaleY = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds(3),
            KeyFrames =
            {
                new EasingDoubleKeyFrame(0.5, KeyTime.FromTimeSpan(TimeSpan.Zero)),
                new EasingDoubleKeyFrame(1.5, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2)))
            }
        };
        Storyboard.SetTarget(pulseScaleY, PulseScale);
        Storyboard.SetTargetProperty(pulseScaleY, new PropertyPath("ScaleY"));
        _pulseAnimation.Children.Add(pulseScaleY);

        _loadingAnimation.Begin();
        _pulseAnimation.Begin();
    }

    public void StopAnimations()
    {
        _loadingAnimation?.Stop();
        _pulseAnimation?.Stop();
    }
}
