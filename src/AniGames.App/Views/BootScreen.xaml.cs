using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AniGames.App.Views;

public partial class BootScreen : UserControl
{
    public BootScreen()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }
    
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Logo scale animation
        var scaleAnimation = new DoubleAnimation
        {
            From = 0,
            To = 1,
            Duration = TimeSpan.FromMilliseconds(600),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        LogoScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnimation);
        LogoScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnimation);
        
        // Logo text fade in
        var textFadeIn = new DoubleAnimation
        {
            From = 0,
            To = 1,
            Duration = TimeSpan.FromMilliseconds(400),
            BeginTime = TimeSpan.FromMilliseconds(300)
        };
        LogoText.BeginAnimation(OpacityProperty, textFadeIn);
        
        // Loading bar fade in
        var loadingFadeIn = new DoubleAnimation
        {
            From = 0,
            To = 1,
            Duration = TimeSpan.FromMilliseconds(300),
            BeginTime = TimeSpan.FromMilliseconds(600)
        };
        LoadingBarContainer.BeginAnimation(OpacityProperty, loadingFadeIn);
        LoadingText.BeginAnimation(OpacityProperty, loadingFadeIn);
        
        // Loading bar fill animation
        var loadingFill = new DoubleAnimation
        {
            From = 0,
            To = 300,
            Duration = TimeSpan.FromMilliseconds(1500),
            BeginTime = TimeSpan.FromMilliseconds(800),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
        };
        LoadingBar.BeginAnimation(WidthProperty, loadingFill);
        
        // Copyright fade in
        var copyrightFadeIn = new DoubleAnimation
        {
            From = 0,
            To = 1,
            Duration = TimeSpan.FromMilliseconds(400),
            BeginTime = TimeSpan.FromMilliseconds(2000)
        };
        CopyrightText.BeginAnimation(OpacityProperty, copyrightFadeIn);
        
        // Auto-hide after animation
        var hideTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(3000)
        };
        hideTimer.Tick += (s, args) =>
        {
            hideTimer.Stop();
            var fadeOut = new DoubleAnimation
            {
                To = 0,
                Duration = TimeSpan.FromMilliseconds(500)
            };
            BeginAnimation(OpacityProperty, fadeOut);
            
            var timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            timer.Tick += (ts, ta) =>
            {
                timer.Stop();
                Visibility = Visibility.Collapsed;
            };
            timer.Start();
        };
        hideTimer.Start();
    }
}
