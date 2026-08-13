using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AniGames.App.Controls;

/// <summary>Carte de jeu en frise (accueil).</summary>
public partial class AniGameCard : UserControl
{
    public static readonly DependencyProperty CommandProperty =
        DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(AniGameCard), new PropertyMetadata(null));

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public AniGameCard()
    {
        InitializeComponent();
    }
}