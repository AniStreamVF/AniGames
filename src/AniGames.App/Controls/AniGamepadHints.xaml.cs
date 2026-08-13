using System.Windows;
using System.Windows.Controls;
using AniGames.App.Services;

namespace AniGames.App.Controls;

/// <summary>
/// Barre des raccourcis manette (style console) : se met à jour quand une
/// page déclare ses indices via GamepadHintsService. Masquée tant que le
/// clavier virtuel est ouvert.
/// </summary>
public partial class AniGamepadHints : UserControl
{
    private readonly EventHandler _onChanged;

    public AniGamepadHints()
    {
        InitializeComponent();
        _onChanged = (_, _) => Refresh();
        GamepadHintsService.Instance.Changed += _onChanged;
        VirtualKeyboardService.Instance.Opened += Refresh;
        VirtualKeyboardService.Instance.Closed += Refresh;
        Loaded += (_, _) => Refresh();
        Unloaded += (_, _) =>
        {
            GamepadHintsService.Instance.Changed -= _onChanged;
            VirtualKeyboardService.Instance.Opened -= Refresh;
            VirtualKeyboardService.Instance.Closed -= Refresh;
        };
    }

    private void Refresh()
    {
        Dispatcher.BeginInvoke(() =>
        {
            Bar.Visibility = GamepadHintsService.Instance.IsVisible
                             && !VirtualKeyboardService.Instance.IsOpen
                ? Visibility.Visible
                : Visibility.Collapsed;
        });
    }
}