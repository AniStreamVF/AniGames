using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AniGames.App.Services;

namespace AniGames.App.Controls;

/// <summary>Tuile carrée façon console (Switch) : artwork ou disque d'app, ring blanc au focus.</summary>
public partial class AniConsoleTile : UserControl
{
    public static readonly DependencyProperty CommandProperty =
        DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(AniConsoleTile), new PropertyMetadata(null));

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public static readonly DependencyProperty TileSizeProperty =
        DependencyProperty.Register(nameof(TileSize), typeof(double), typeof(AniConsoleTile), new PropertyMetadata(132.0));

    public double TileSize
    {
        get => (double)GetValue(TileSizeProperty);
        set => SetValue(TileSizeProperty, value);
    }

    /// <summary>Command exécutée quand la tuile reçoit le focus clavier (aperçu héro).</summary>
    public static readonly DependencyProperty SelectCommandProperty =
        DependencyProperty.Register(nameof(SelectCommand), typeof(ICommand), typeof(AniConsoleTile), new PropertyMetadata(null));

    public ICommand? SelectCommand
    {
        get => (ICommand?)GetValue(SelectCommandProperty);
        set => SetValue(SelectCommandProperty, value);
    }

    /// <summary>Si cette tuile doit recevoir le focus par défaut à l'ouverture (façon console).</summary>
    public static readonly DependencyProperty IsDefaultProperty =
        DependencyProperty.Register(nameof(IsDefault), typeof(bool), typeof(AniConsoleTile), new PropertyMetadata(false, OnIsDefaultChanged));

    public bool IsDefault
    {
        get => (bool)GetValue(IsDefaultProperty);
        set => SetValue(IsDefaultProperty, value);
    }

    private static void OnIsDefaultChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AniConsoleTile tile && (bool)e.NewValue)
            tile.Loaded += (s, _) => InjectDefault(tile);
    }

    private static void InjectDefault(AniConsoleTile tile)
    {
        var button = FindVisualChild<Button>(tile);
        if (button != null)
            FocusService.SetIsDefault(button, true);
    }

    public AniConsoleTile()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var button = FindVisualChild<Button>(this);
        if (button != null)
            button.GotKeyboardFocus += OnInnerFocus;
    }

    private void OnInnerFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (SelectCommand is { } cmd && cmd.CanExecute(DataContext))
            cmd.Execute(DataContext);
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typed) return typed;
            if (FindVisualChild<T>(child) is { } nested) return nested;
        }
        return null;
    }
}