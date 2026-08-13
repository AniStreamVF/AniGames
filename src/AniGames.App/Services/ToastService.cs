using System.Collections.Generic;

namespace AniGames.App.Services;

public enum ToastKind { Info, Success, Warning, Error }

public sealed record ToastMessage(ToastKind Kind, string Title, string? Description = null, double Progress = 0, bool HasProgress = false, string? ActionText = null, System.Action? ActionCallback = null);

/// <summary>Notifications éphémères avancées avec progression et actions.</summary>
public sealed class ToastService
{
    public event Action<ToastMessage>? Requested;
    public static ToastService Instance { get; } = new();
    
    private readonly List<ToastMessage> _history = new();
    public IReadOnlyList<ToastMessage> History => _history.AsReadOnly();

    /// <summary>Mode « Ne pas déranger » : supprime les notifications visuelles et sonores.</summary>
    public bool Muted { get; set; }

    private ToastService() { }

    public void Show(string title, ToastKind kind = ToastKind.Info, string? description = null)
    {
        var message = new ToastMessage(kind, title, description);
        _history.Add(message);
        if (_history.Count > 50) _history.RemoveAt(0);
        if (!Muted) Requested?.Invoke(message);
    }

    public void Info(string title, string? desc = null) => Show(title, ToastKind.Info, desc);
    public void Success(string title, string? desc = null) => Show(title, ToastKind.Success, desc);
    public void Warning(string title, string? desc = null) => Show(title, ToastKind.Warning, desc);
    public void Error(string title, string? desc = null) => Show(title, ToastKind.Error, desc);
    
    public void ShowProgress(string title, double progress, string? description = null)
    {
        var message = new ToastMessage(ToastKind.Info, title, description, progress, true);
        if (!Muted) Requested?.Invoke(message);
    }
    
    public void ShowWithAction(string title, string actionText, System.Action actionCallback, ToastKind kind = ToastKind.Info, string? description = null)
    {
        var message = new ToastMessage(kind, title, description, 0, false, actionText, actionCallback);
        _history.Add(message);
        if (_history.Count > 50) _history.RemoveAt(0);
        if (!Muted) Requested?.Invoke(message);
    }
    
    public void ClearHistory() => _history.Clear();
}
