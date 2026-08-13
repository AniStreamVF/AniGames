using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AniGames.App.Services;
using AniGames.App.ViewModels;

namespace AniGames.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private readonly GamepadInputService _input;
    private readonly FocusService _focus;
    private readonly ToastHostControl _toastHost;
    private readonly VirtualKeyboardService _vk = VirtualKeyboardService.Instance;
    private bool _keyboardOpen;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        AppServices.Shell = this;

        AppServices.Focus.SetRoot(RootGrid);
        _focus = AppServices.Focus;
        _input = AppServices.Input;
        _input.AttachWindow(this);

        _toastHost = new ToastHostControl();
        RootGrid.Children.Add(_toastHost);
        Grid.SetRow(_toastHost, 0);
        Panel.SetZIndex(_toastHost, 55);
        ToastService.Instance.Requested += m => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => _toastHost.Show(m));

        _vk.Opened += OnVirtualKeyboardOpened;
        _vk.Closed += OnVirtualKeyboardClosed;
        KeyboardLayer.Visibility = Visibility.Collapsed;

        // Curseur souris masqué dès qu'une manette est branchée (100 % console).
        var cursorWatch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        cursorWatch.Tick += (s, e) => UpdateCursor();
        cursorWatch.Start();

        WireInput();
        WireShell();

        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _vm.PropertyChanged += (s, e2) =>
        {
            if (e2.PropertyName == nameof(MainViewModel.QuickSettingsOpen))
                SetQuickSettings(_vm.QuickSettingsOpen);
            else if (e2.PropertyName == nameof(MainViewModel.GameOverlayOpen))
                SetOverlay(_vm.GameOverlayOpen);
            else if (e2.PropertyName == nameof(MainViewModel.HomeMenuOpen))
                SetHomeMenu(_vm.HomeMenuOpen);
            else if (e2.PropertyName == nameof(MainViewModel.SleepMode))
                SetSleep(_vm.SleepMode);
            else if (e2.PropertyName == nameof(MainViewModel.OobeActive))
                SetOobe(_vm.OobeActive);
        };

        if (_vm.Oobe is { } oobe)
        {
            oobe.Completed += OnOobeCompleted;
            oobe.PropertyChanged += (s, e2) =>
            {
                // Chaque étape change le contenu focusable de l'OOBE.
                if (e2.PropertyName == nameof(OobeViewModel.CurrentStep))
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, RebuildFocus);
            };
        }

        _focus.PushLayer(new FocusLayer(RootGrid));
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => _focus.Rebuild(_focus.CurrentLayer!));

        // Écouter les changements de navigation pour le loading screen (après l'initialisation complète)
        AppServices.Navigation.Changed += OnNavigationChangedForLaunch;

        // ---- Plein écran selon le réglage sauvegardé ----
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => ApplyFullscreen(AppServices.Ui.Fullscreen));

        // Champ de saisie focusé (clic souris, dialogue…) => clavier virtuel.
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.GotKeyboardFocusEvent,
            new KeyboardFocusChangedEventHandler(OnAnyTextBoxFocused), true);
        EventManager.RegisterClassHandler(typeof(PasswordBox), UIElement.GotKeyboardFocusEvent,
            new KeyboardFocusChangedEventHandler(OnAnyTextBoxFocused), true);
    }

    private DateTime _vkClosedAt;

    private void UpdateCursor()
        => Mouse.OverrideCursor = AppServices.Input.IsGamepadConnected ? Cursors.None : null;

    private void OnAnyTextBoxFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (sender is not TextBox tb || !tb.IsKeyboardFocused) return;
            // Évite la réouverture juste après une fermeture (le focus revient
            // sur le champ à la fermeture).
            if (DateTime.UtcNow - _vkClosedAt < TimeSpan.FromMilliseconds(500)) return;
            if (_vk.Target == tb) return;
            _vk.Open(tb);
        });
    }

    private void OnNavigationChangedForLaunch(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var nav = AppServices.Navigation;
            if (nav.IsLaunching)
            {
                // Affiche l'overlay UNE SEULE fois par lancement (état InProgress).
                // Sur "Ready" on ne touche à rien : la barre se termine seule à 100 %.
                if (nav.LaunchState == LaunchPhase.InProgress && nav.LaunchingGame != null)
                    ShowLaunchOverlay(nav.LaunchingGame);
            }
            else
            {
                HideLaunchOverlay();
            }
        });
    }

    /// <summary>
    /// L'OOBE demande la sortie : fondu au noir puis transition vers l'accueil.
    /// </summary>
    private void OnOobeCompleted()
    {
        var anim = new System.Windows.Media.Animation.DoubleAnimation(
            0, 1, TimeSpan.FromMilliseconds(500))
        {
            EasingFunction = new System.Windows.Media.Animation.CubicEase
            {
                EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn
            }
        };
        anim.Completed += (s, e) =>
        {
            _vm.FinishOobe();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                OobeFade.Opacity = 0;
                SetOobe(false);
                RebuildFocus();
            });
        };
        OobeFade.BeginAnimation(System.Windows.UIElement.OpacityProperty, anim);
    }

    private void SetOobe(bool open)
    {
        if (open)
        {
            OobeLayer.Visibility = Visibility.Visible;
            OobeLayer.IsHitTestVisible = true;
            PageHost.IsHitTestVisible = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                var layer = new FocusLayer(OobeLayer);
                _focus.PushLayer(layer);
                AppServices.Navigation.CloseQuickSettings();
            });
        }
        else
        {
            _focus.PopLayer();
            OobeLayer.Visibility = Visibility.Collapsed;
            OobeLayer.IsHitTestVisible = false;
            PageHost.IsHitTestVisible = true;
            OobeFade.Opacity = 0;
            RebuildFocus();
        }
    }

    /// <summary>
    /// Applique le mode plein écran (ou fenêtré si le réglage l'exige),
    /// puis passe la fenêtre au premier plan de façon fiable.
    /// </summary>
    public void ApplyFullscreen(bool fullscreen)
    {
        try
        {
            if (fullscreen)
            {
                if (WindowState != WindowState.Maximized)
                    WindowState = WindowState.Maximized;
            }
            else
            {
                if (WindowState == WindowState.Maximized)
                {
                    WindowState = WindowState.Normal;
                    Width = 1280;
                    Height = 720;
                    WindowStartupLocation = WindowStartupLocation.CenterScreen;
                }
            }

            Topmost = true;
            Activate();
            Focus();
            ShowInTaskbar = true;
            Topmost = false;

            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                try
                {
                    Activate();
                    Focus();
                }
                catch { }
            });
        }
        catch { }
    }

    private void WireShell()
    {
        AppServices.Navigation.Changed += (s, e) =>
        {
            GamepadHintsService.Instance.Clear();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, RebuildFocus);
        };

        AppServices.Focus.RebuildRequested += (s, e) =>
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, RebuildFocus);
    }

    private void RebuildFocus()
    {
        if (_focus.CurrentLayer is {} layer)
            _focus.Rebuild(layer);
        if (_focus.Root is Visual)
        {
            // binaire mais stable : reconstruit à la volée après le layout
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
            {
                if (_focus.CurrentLayer is {} l2)
                    _focus.Rebuild(l2);
            });
        }
    }

    private void WireInput()
    {
        _input.OnUp += () =>
        {
            AppServices.Ui.RegisterActivity();
            if (_vm.OobeActive) { _focus.Move(FocusDirection.Up); return; }
            _focus.Move(FocusDirection.Up);
        };
        _input.OnDown += () =>
        {
            AppServices.Ui.RegisterActivity();
            if (_vm.OobeActive) { _focus.Move(FocusDirection.Down); return; }
            _focus.Move(FocusDirection.Down);
        };
        _input.OnLeft += () =>
        {
            AppServices.Ui.RegisterActivity();
            if (_vm.OobeActive) { _focus.Move(FocusDirection.Left); return; }
            _focus.Move(FocusDirection.Left);
        };
        _input.OnRight += () =>
        {
            AppServices.Ui.RegisterActivity();
            if (_vm.OobeActive) { _focus.Move(FocusDirection.Right); return; }
            _focus.Move(FocusDirection.Right);
        };

        _input.OnActivate += () =>
        {
            AppServices.Ui.RegisterActivity();
            if (_vm.OobeActive) { _focus.Activate(); return; }
            _focus.Activate();
        };

        _input.OnBack += () =>
        {
            AppServices.Ui.RegisterActivity();
            if (_vm.OobeActive)
            {
                if (_vm.Oobe is { } ob && ob.CurrentStep > 0)
                    ob.BackCommand.Execute(null);
                return;
            }
            // Clavier virtuel ouvert : B ferme le clavier (priorité absolue)
            if (_keyboardOpen)
            {
                _vk.Close();
                return;
            }
            if (_vm.SleepMode)
            {
                _vm.WakeCommandCommand.Execute(null);
                return;
            }
            if (_vm.GameOverlayOpen)
            {
                _vm.CloseOverlayCommandCommand.Execute(null);
                return;
            }
            if (_vm.HomeMenuOpen)
            {
                _vm.HomeMenuOpen = false;
                return;
            }
            if (_vm.QuickSettingsOpen)
            {
                AppServices.Navigation.ToggleQuickSettings(false);
                return;
            }
            // La vue active peut gérer le retour elle-même (sous-menu, sélecteur…).
            if (AppServices.BackInterceptor is { } interceptor && interceptor())
                return;
            AppServices.Navigation.Back();
        };

        _input.OnQuick += () =>
        {
            AppServices.Ui.RegisterActivity();
            if (_vm.OobeActive) return;
            if (_vm.SleepMode) { _vm.WakeCommandCommand.Execute(null); return; }
            if (_vm.GameOverlayOpen) return;
            AppServices.Navigation.ToggleQuickSettings();
        };

        _input.OnOverlay += () =>
        {
            AppServices.Ui.RegisterActivity();
            if (_vm.OobeActive) return;
            if (_vm.QuickSettingsOpen) return;
            if (_vm.HomeMenuOpen) { _vm.HomeMenuOpen = false; return; }
            if (AppServices.Navigation.RunningGame != null)
            {
                // retour au jeu : cache l'overlay
                _vm.CloseOverlayCommandCommand.Execute(null);
                return;
            }
            // Si aucun jeu en cours, ouvrir le home menu
            _vm.HomeMenuOpen = !_vm.HomeMenuOpen;
        };

        _input.OnHomeHold += () =>
        {
            AppServices.Ui.RegisterActivity();
            if (_vm.OobeActive) return;
            if (_vm.SleepMode) return;
            // Maintien Home = ouvrir le panneau lateral
            _vm.HomeMenuOpen = true;
        };

        _input.OnAdjust += delta =>
        {
            AppServices.Ui.RegisterActivity();
            if (_vm.OobeActive) return;
            AdjustCurrentSlider(delta);
        };
    }

    private void AdjustCurrentSlider(int delta)
    {
        var layer = _focus.CurrentLayer;
        var current = layer?.Current;
        if (current == null) return;
        current.AdjustAction?.Invoke(delta);
    }

    // ------------------------------------------------------------------
    //  CLAVIER VIRTUEL (manette)
    // ------------------------------------------------------------------

    private void OnVirtualKeyboardOpened()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _keyboardOpen = true;
            KeyboardLayer.Visibility = Visibility.Visible;
            KeyboardLayer.IsHitTestVisible = true;
            PageHost.IsHitTestVisible = false;
            if (_vk.Target is { } t)
                t.Focus();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                var layer = new FocusLayer(KeyboardLayer);
                _focus.PushLayer(layer);
            });
        });
    }

    private void OnVirtualKeyboardClosed()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _vkClosedAt = DateTime.UtcNow;
            _keyboardOpen = false;
            _focus.PopLayer();
            KeyboardLayer.Visibility = Visibility.Collapsed;
            KeyboardLayer.IsHitTestVisible = false;
            PageHost.IsHitTestVisible = true;
            RebuildFocus();
        });
    }

    private void SetQuickSettings(bool open)
    {
        if (open)
        {
            QuickSystemLayer.Visibility = Visibility.Visible;
            QuickSystemLayer.IsHitTestVisible = true;
            PageHost.IsHitTestVisible = false;
            AnimateQuickPanel(0);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                var layer = new FocusLayer(QuickSystemLayer);
                _focus.PushLayer(layer);
            });
        }
        else
        {
            _focus.PopLayer();
            QuickSystemLayer.Visibility = Visibility.Collapsed;
            QuickSystemLayer.IsHitTestVisible = false;
            PageHost.IsHitTestVisible = true;
            RebuildFocus();
        }
    }

    private void AnimateQuickPanel(double fromX)
    {
        if (QuickSystemTranslate == null) return;
        var anim = new System.Windows.Media.Animation.DoubleAnimation(
            fromX, 0, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new System.Windows.Media.Animation.CubicEase
            {
                EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
            }
        };
        QuickSystemTranslate.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, anim);
    }

    private void SetOverlay(bool open)
    {
        if (open)
        {
            GameOverlayLayer.Visibility = Visibility.Visible;
            GameOverlayLayer.IsHitTestVisible = true;
            PageHost.IsHitTestVisible = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                var layer = new FocusLayer(GameOverlayLayer);
                _focus.PushLayer(layer);
            });
        }
        else
        {
            _focus.PopLayer();
            GameOverlayLayer.Visibility = Visibility.Collapsed;
            GameOverlayLayer.IsHitTestVisible = false;
            PageHost.IsHitTestVisible = true;
            RebuildFocus();
        }
    }

    private void SetHomeMenu(bool open)
    {
        if (open)
        {
            HomeMenuLayer.Visibility = Visibility.Visible;
            HomeMenuLayer.IsHitTestVisible = true;
            // Animer le panneau depuis la droite
            AnimateHomePanel(400, 0);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                var layer = new FocusLayer(HomeMenuLayer);
                _focus.PushLayer(layer);
            });
        }
        else
        {
            _focus.PopLayer();
            // Animer la sortie vers la droite
            AnimateHomePanel(0, 400, () =>
            {
                HomeMenuLayer.Visibility = Visibility.Collapsed;
                HomeMenuLayer.IsHitTestVisible = false;
            });
            RebuildFocus();
        }
    }

    private void AnimateHomePanel(double fromX, double toX, Action? onCompleted = null)
    {
        if (HomeMenuTranslate == null) return;
        var anim = new System.Windows.Media.Animation.DoubleAnimation(
            fromX, toX, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new System.Windows.Media.Animation.CubicEase
            {
                EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
            }
        };
        if (onCompleted != null)
            anim.Completed += (s, e) => onCompleted();
        HomeMenuTranslate.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, anim);
    }

    private void SetSleep(bool sleep)
    {
        if (sleep)
        {
            SleepLayer.Visibility = Visibility.Visible;
            SleepLayer.IsHitTestVisible = true;
            PageHost.IsHitTestVisible = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                var layer = new FocusLayer(SleepLayer);
                _focus.PushLayer(layer);
            });
        }
        else
        {
            _focus.PopLayer();
            SleepLayer.Visibility = Visibility.Collapsed;
            SleepLayer.IsHitTestVisible = false;
            PageHost.IsHitTestVisible = true;
            RebuildFocus();
        }
    }

    private void ShowLaunchOverlay(AniGames.Core.Models.Game game)
    {
        try
        {
            if (LaunchOverlay != null && LaunchOverlayLayer != null && PageHost != null)
            {
                LaunchOverlay.Stop();
                LaunchOverlay.OnLoadingComplete -= OnLaunchLoadingComplete;
                LaunchOverlay.OnLoadingComplete += OnLaunchLoadingComplete;
                LaunchOverlay.SetGame(game);
                LaunchOverlayLayer.Visibility = Visibility.Visible;
                LaunchOverlayLayer.IsHitTestVisible = true;
                PageHost.IsHitTestVisible = false;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[SHELL] Erreur ShowLaunchOverlay: {ex.Message}");
        }
    }

    private void OnLaunchLoadingComplete()
    {
        Dispatcher.BeginInvoke(() =>
        {
            var game = AppServices.Navigation.LaunchingGame;
            HideLaunchOverlay();

            if (game != null)
            {
                AppServices.Navigation.FinishLaunch(game);
            }
        });
    }

    private void HideLaunchOverlay()
    {
        try
        {
            if (LaunchOverlayLayer != null && PageHost != null)
            {
                LaunchOverlay.Stop();
                LaunchOverlayLayer.Visibility = Visibility.Collapsed;
                LaunchOverlayLayer.IsHitTestVisible = false;
                PageHost.IsHitTestVisible = true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[SHELL] Erreur HideLaunchOverlay: {ex.Message}");
        }
    }

    public void HideLaunchOverlayForced()
    {
        HideLaunchOverlay();
    }
}

/// <summary>Hôte de toasts empilés en bas de l'écran.</summary>
public sealed class ToastHostControl : StackPanel
{
    private readonly DispatcherTimer _cleanup;

    public ToastHostControl()
    {
        Orientation = Orientation.Vertical;
        VerticalAlignment = VerticalAlignment.Bottom;
        HorizontalAlignment = HorizontalAlignment.Right;
        Margin = new Thickness(0, 0, 40, 60);
        _cleanup = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _cleanup.Tick += (s, e) => { _cleanup.Stop(); }; // géré par chaque toast
    }

    public void Show(ToastMessage toast)
    {
        var t = new AniToast(toast);
        Children.Add(t);
        t.Closed += () => Children.Remove(t);
    }
}