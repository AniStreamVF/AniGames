using System.Windows;
using System.Windows.Controls;

namespace AniGames.App.Services;

/// <summary>
/// Clavier virtuel à l'écran, piloté 100 % à la manette (croix directionnelle
/// + A pour valider un caractère, B pour effacer/fermer). Attaché à un champ
/// de saisie (TextBox ou PasswordBox) ; il a toujours la priorité sur le
/// clavier physique pour rester fidèle à l'expérience console.
/// </summary>
public sealed class VirtualKeyboardService
{
    public static VirtualKeyboardService Instance { get; } = new();

    private Control? _target;
    private bool _shift;
    private bool _symbols;

    /// <summary>Ligne de saisie affichée au-dessus des touches (défilante).</summary>
    public string PreviewText { get; private set; } = string.Empty;

    public bool IsOpen => _target != null;
    public bool IsPassword => _target is PasswordBox;

    /// <summary>Le champ de saisie actuellement édité.</summary>
    public Control? Target => _target;

    /// <summary>Rangées de touches (AZERTY, chiffres, symboles, actions).</summary>
    public string[][] LayoutRows { get; } =
    {
        new[] { "a", "z", "e", "r", "t", "y", "u", "i", "o", "p" },
        new[] { "q", "s", "d", "f", "g", "h", "j", "k", "l", "m" },
        new[] { "w", "x", "c", "v", "b", "n", "1", "2", "3", "4" },
        new[] { "5", "6", "7", "8", "9", "0", "-", "_", " ", "." },
    };

    /// <summary>Ligne de chiffres/punctuation en mode symboles.</summary>
    public string[] SymbolRow { get; } = { "@", "#", "$", "%", "&", "(", ")", "!", "?", "/" };

    public event Action? LayoutChanged;
    public event Action? Opened;
    public event Action? Closed;

    private VirtualKeyboardService() { }

    public bool Shift
    {
        get => _shift;
        set { _shift = value; LayoutChanged?.Invoke(); }
    }

    public bool Symbols
    {
        get => _symbols;
        set { _symbols = value; LayoutChanged?.Invoke(); }
    }

    /// <summary>Ouvre le clavier sur le champ donné.</summary>
    public void Open(Control target)
    {
        _target = target;
        PreviewText = GetText();
        if (target is TextBox tb)
        {
            tb.CaretIndex = tb.Text.Length;
            tb.Focus();
        }
        LayoutChanged?.Invoke();
        Opened?.Invoke();
    }

    public void Close()
    {
        var wasOpen = IsOpen;
        _target = null;
        _shift = false;
        _symbols = false;
        if (wasOpen)
        {
            LayoutChanged?.Invoke();
            Closed?.Invoke();
        }
    }

    /// <summary>Renvoie le texte actuel du champ, quelle que soit sa nature.</summary>
    private string GetText() => _target switch
    {
        TextBox tb => tb.Text,
        PasswordBox pb => pb.Password,
        _ => string.Empty,
    };

    private void SetText(string value)
    {
        if (_target is TextBox tb)
        {
            tb.Text = value;
            tb.CaretIndex = value.Length;
        }
        else if (_target is PasswordBox pb)
        {
            pb.Password = value;
        }
        PreviewText = value;
        LayoutChanged?.Invoke();
    }

    /// <summary>Insère un caractère (ou applique MAJ / chiffres).</summary>
    public void TypeChar(string c)
    {
        if (_target == null) return;

        if (c == "SHIFT")
        {
            Shift = !Shift;
            return;
        }
        if (c == "SYMB")
        {
            Symbols = !Symbols;
            return;
        }

        var text = GetText();
        if (_target is TextBox tb)
        {
            var idx = tb.CaretIndex;
            if (idx < 0) idx = 0;
            if (idx > text.Length) idx = text.Length;
            var ch = Shift ? c.ToUpperInvariant() : c;
            text = text.Insert(idx, ch);
            SetText(text);
            tb.CaretIndex = idx + ch.Length;
        }
        else if (_target is PasswordBox pb)
        {
            pb.Password = text + (Shift ? c.ToUpperInvariant() : c);
            PreviewText = new string('●', pb.Password.Length);
            LayoutChanged?.Invoke();
        }
    }

    public void Backspace()
    {
        if (_target == null) return;
        if (_target is TextBox tb)
        {
            var idx = tb.CaretIndex;
            if (idx <= 0) return;
            var text = tb.Text.Remove(idx - 1, 1);
            tb.Text = text;
            tb.CaretIndex = idx - 1;
            PreviewText = text;
        }
        else if (_target is PasswordBox pb)
        {
            var text = pb.Password;
            if (text.Length == 0) return;
            pb.Password = text[..^1];
            PreviewText = new string('●', pb.Password.Length);
        }
        LayoutChanged?.Invoke();
    }

    /// <summary>Valide (Entrée) : ferme le clavier. Les actions (confirmer, etc.)
    /// restent accessibles à la manette via les boutons de la boîte de dialogue.</summary>
    public void Enter()
    {
        if (_target == null) return;
        Close();
    }
}