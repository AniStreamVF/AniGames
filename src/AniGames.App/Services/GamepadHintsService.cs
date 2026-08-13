using System.Collections.ObjectModel;

namespace AniGames.App.Services;

/// <summary>Représente un bouton de manette affiché dans la barre d'indices.</summary>
public sealed class GamepadHint
{
    public required string Button { get; init; }   // "A", "B", "X", "Y", "LB", "RB", "START", "⌫"
    public required string Label { get; init; }    // action associée
    public string Color { get; init; } = "#FFFFFF";
}

/// <summary>
/// Barre des raccourcis manette affichée en bas de l'écran (style console) :
/// chaque page déclare ses indices [A] Sélectionner — [B] Retour — [X] ...
/// </summary>
public sealed class GamepadHintsService
{
    public static GamepadHintsService Instance { get; } = new();

    public ObservableCollection<GamepadHint> Hints { get; } = new();

    public bool IsVisible => Hints.Count > 0;

    public event EventHandler? Changed;

    private GamepadHintsService() { }

    public void Set(params GamepadHint[] hints)
    {
        Hints.Clear();
        foreach (var h in hints)
            Hints.Add(h);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear() => Set();
}

/// <summary>Fabrique rapide d'indices avec les couleurs standard de la manette.</summary>
public static class GamepadHints
{
    private const string Green = "#2ECC71";
    private const string Red = "#E74C3C";
    private const string Blue = "#3498DB";
    private const string Yellow = "#F1C40F";
    private const string Gray = "#9E9EA6";

    public static GamepadHint A(string label) => new() { Button = "A", Label = label, Color = Green };
    public static GamepadHint B(string label) => new() { Button = "B", Label = label, Color = Red };
    public static GamepadHint X(string label) => new() { Button = "X", Label = label, Color = Blue };
    public static GamepadHint Y(string label) => new() { Button = "Y", Label = label, Color = Yellow };
    public static GamepadHint LB(string label) => new() { Button = "LB", Label = label, Color = Gray };
    public static GamepadHint RB(string label) => new() { Button = "RB", Label = label, Color = Gray };
    public static GamepadHint Start(string label) => new() { Button = "START", Label = label, Color = Gray };
    public static GamepadHint Back(string label) => new() { Button = "⌫", Label = label, Color = Gray };
}