using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AniGames.App.Controls;

/// <summary>Tuile de jeu en grille (bibliothèque / shop).</summary>
public partial class AniGameTile : UserControl
{
    public static readonly DependencyProperty CommandProperty =
        DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(AniGameTile), new PropertyMetadata(null));

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public AniGameTile()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnTileClick(object sender, RoutedEventArgs e)
    {
        if (Command is { } cmd && cmd.CanExecute(DataContext))
            cmd.Execute(DataContext);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Command handling is now done in OnTileClick
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T typed) return typed;
            if (FindChild<T>(child) is { } nested) return nested;
        }
        return null;
    }
}