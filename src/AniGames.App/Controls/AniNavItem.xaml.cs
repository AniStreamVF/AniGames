using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AniGames.App.Controls;

/// <summary>
/// Élément de la barre de navigation moderne : icône, label au survol et
/// indicateur actif quand Section == CurrentSection.
/// </summary>
public partial class AniNavItem : UserControl
{
    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(AniNavItem), new PropertyMetadata(string.Empty));

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(AniNavItem), new PropertyMetadata(string.Empty));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public static readonly DependencyProperty SectionProperty =
        DependencyProperty.Register(nameof(Section), typeof(string), typeof(AniNavItem), new PropertyMetadata(string.Empty, OnStateChanged));

    public string Section
    {
        get => (string)GetValue(SectionProperty);
        set => SetValue(SectionProperty, value);
    }

    public static readonly DependencyProperty CurrentSectionProperty =
        DependencyProperty.Register(nameof(CurrentSection), typeof(string), typeof(AniNavItem), new PropertyMetadata(string.Empty, OnStateChanged));

    public string CurrentSection
    {
        get => (string)GetValue(CurrentSectionProperty);
        set => SetValue(CurrentSectionProperty, value);
    }

    public static readonly DependencyProperty ActiveProperty =
        DependencyProperty.Register(nameof(Active), typeof(bool), typeof(AniNavItem), new PropertyMetadata(false));

    public bool Active
    {
        get => (bool)GetValue(ActiveProperty);
        set => SetValue(ActiveProperty, value);
    }

    public static readonly DependencyProperty CommandProperty =
        DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(AniNavItem), new PropertyMetadata(null));

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public static readonly DependencyProperty CommandParameterProperty =
        DependencyProperty.Register(nameof(CommandParameter), typeof(object), typeof(AniNavItem), new PropertyMetadata(null));

    public object? CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    public AniNavItem()
    {
        InitializeComponent();
    }

    private static void OnStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AniNavItem item)
            item.Active = !string.IsNullOrEmpty(item.Section) && item.Section == item.CurrentSection;
    }
}