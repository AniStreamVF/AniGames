using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AniGames.App.Services;

/// <summary>
/// Nœud navigable à la manette. S'appuie sur le focus clavier WPF pour la
/// représentation visuelle (triggers IsKeyboardFocused dans les styles).
/// </summary>
public sealed class FocusNode
{
    public required FrameworkElement Target { get; init; }

    /// <summary>Action de remplacement si l'élément n'est pas un Button.</summary>
    public Action? ActivateAction { get; init; }

    /// <summary>L'élément peut être ajusté (gauche/droite) : slider, etc.</summary>
    public bool IsAdjustable { get; init; }

    /// <summary>Callback d'ajustement (delta -1/+1).</summary>
    public Action<int>? AdjustAction { get; init; }

    public bool IsEnabled => Target.IsVisible && Target.IsEnabled;

    public bool IsActive { get; set; }

    /// <summary>Rectangle de l'élément dans le repère racine.</summary>
    public Rect GetBounds(Visual root)
    {
        try
        {
            var transform = Target.TransformToAncestor(root);
            var bounds = new Rect(0, 0, Target.ActualWidth, Target.ActualHeight);
            return transform.TransformBounds(bounds);
        }
        catch
        {
            return Rect.Empty;
        }
    }
}