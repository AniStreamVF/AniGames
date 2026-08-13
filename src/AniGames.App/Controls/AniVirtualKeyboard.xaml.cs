using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AniGames.App.Services;

namespace AniGames.App.Controls;

/// <summary>
/// Clavier virtuel à l'écran : chaque touche est focusable à la manette
/// (croix directionnelle + A). Le clavier est reconstruit à chaque
/// changement de mode (MAJ / 123) et réclame un rebuild du focus.
/// </summary>
public partial class AniVirtualKeyboard : UserControl
{
    private readonly VirtualKeyboardService _vk = VirtualKeyboardService.Instance;

    public AniVirtualKeyboard()
    {
        InitializeComponent();
        _vk.LayoutChanged += Rebuild;
        _vk.Closed += () => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, AppServices.Focus.RequestRebuild);
        Loaded += (_, _) => Rebuild();
        Unloaded += (_, _) => _vk.LayoutChanged -= Rebuild;
    }

    private void Rebuild()
    {
        RowsPanel.Children.Clear();
        PreviewText.Text = _vk.PreviewText;

        // Touches de contrôle toujours présentes : [123] [MAJ] [⌫]
        var controlRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        controlRow.Children.Add(MakeKey("123", "SYMB", 120, true));
        controlRow.Children.Add(MakeKey(_vk.Shift ? "MAJ ✓" : "MAJ", "SHIFT", 120, true));
        controlRow.Children.Add(MakeKey("⌫", "BACK", 120, true));
        RowsPanel.Children.Add(controlRow);

        var layout = _vk.Symbols ? BuildSymbolRows() : BuildLetterRows();

        // 3 rangées de 10/10/6 touches
        var rows3 = new List<(string Label, string Value)>[3];
        for (int r = 0; r < 3; r++)
        {
            rows3[r] = layout.Where((_, i) => i >= r * 10 && i < r * 10 + 10).ToList();
            if (rows3[r].Count == 0) break;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
            foreach (var (label, value) in rows3[r])
                sp.Children.Add(MakeKey(label, value, 76, false));
            RowsPanel.Children.Add(sp);
        }

        // Espace
        var spaceRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        spaceRow.Children.Add(MakeKey("Espace", " ", 420, true));
        spaceRow.Children.Add(MakeKey("Valider ✓", "ENTER", 180, true, accent: true));
        RowsPanel.Children.Add(spaceRow);

        // Rebuild du focus pour inclure les nouvelles touches
        AppServices.Focus.RequestRebuild();
    }

    private static List<(string Label, string Value)> BuildLetterRows()
    {
        string[][] rows =
        {
            new[] { "a", "z", "e", "r", "t", "y", "u", "i", "o", "p" },
            new[] { "q", "s", "d", "f", "g", "h", "j", "k", "l", "m" },
            new[] { "w", "x", "c", "v", "b", "n" },
        };
        var result = new List<(string Label, string Value)>();
        foreach (var row in rows)
        {
            foreach (var c in row)
                result.Add((c.ToUpperInvariant(), c));
        }
        return result;
    }

    private static List<(string Label, string Value)> BuildSymbolRows()
    {
        string[][] rows =
        {
            new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" },
            new[] { "!", "\"", "#", "$", "%", "&", "(", ")", "*", "?" },
            new[] { "@", "'", "-", "_", "=", "+", "/", "\\", ".", "," },
        };
        var result = new List<(string Label, string Value)>();
        foreach (var row in rows)
        {
            foreach (var c in row)
                result.Add((c, c));
        }
        return result;
    }

    private Button MakeKey(string label, string value, double width, bool wide, bool accent = false)
    {
        var btn = new Button
        {
            Tag = value,
            Width = width,
            Height = wide ? 62 : 58,
            Margin = new Thickness(4, 0, 4, 0),
            Style = (Style)FindResource("VkKeyStyle"),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        if (accent)
            btn.Background = (Brush)FindResource("AccentBrush");
        btn.Click += Key_Click;
        btn.SetValue(FocusService.IsFocusableProperty, true);
        btn.Content = accent
            ? new TextBlock
            {
                Text = label,
                FontFamily = (FontFamily)FindResource("DisplayFont"),
                FontSize = wide ? 21 : 24,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("OnAccentBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            }
            : new TextBlock
            {
                Text = label,
                FontFamily = (FontFamily)FindResource("DisplayFont"),
                FontSize = wide ? 21 : 24,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        return btn;
    }

    private void Key_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag })
        {
            switch (tag)
            {
                case "SHIFT": _vk.Shift = !_vk.Shift; break;
                case "SYMB": _vk.Symbols = !_vk.Symbols; break;
                case "BACK": _vk.Backspace(); break;
                case "ENTER": _vk.Enter(); break;
                default: _vk.TypeChar(tag); break;
            }
        }
    }
}