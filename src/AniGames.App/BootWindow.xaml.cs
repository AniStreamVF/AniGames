using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AniGames.App;

public partial class BootWindow : Window
{
    private readonly DispatcherTimer _autoCloseTimer;
    
    public BootWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        
        _autoCloseTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(3500)
        };
        _autoCloseTimer.Tick += OnAutoClose;
    }
    
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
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
            
            // Auto-close after animation
            _autoCloseTimer.Start();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[BOOT] Erreur animation: {ex.Message}");
            _autoCloseTimer.Start();
        }
    }
    
    private void OnAutoClose(object? sender, EventArgs e)
    {
        _autoCloseTimer.Stop();
        
        var fadeOut = new DoubleAnimation
        {
            To = 0,
            Duration = TimeSpan.FromMilliseconds(500)
        };
        fadeOut.Completed += (s, args) =>
        {
            Close();
        };
        BeginAnimation(OpacityProperty, fadeOut);
    }
    
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _autoCloseTimer.Stop();
    }
}
