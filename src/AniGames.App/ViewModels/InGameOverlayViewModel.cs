using AniGames.App.Services;
using AniGames.Core.Models;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AniGames.App.ViewModels;

public sealed partial class InGameOverlayViewModel : ObservableObject
{
    public Game Game { get; private set; } = new();
    public string Title => Game.Title;
    public string Platform => PlatformCatalog.GetDisplayName(Game.Platform);
    public string ProgressText => $"{(int)Game.Progress} %";
    public double Progress => Game.Progress / 100.0;
    public string AchievementsScore
    {
        get
        {
            var total = Game.Achievements.Count;
            var unlocked = Game.Achievements.Count(a => a.IsUnlocked);
            return total > 0 ? $"{unlocked} / {total}" : "—";
        }
    }

    public string PlayingSince { get; private set; } = string.Empty;

    private readonly System.Windows.Threading.DispatcherTimer _session;
    private DateTime _started;

    public InGameOverlayViewModel()
    {
        _session = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _session.Tick += (s, e) => UpdateSession();
    }

    public void Attach(Game game)
    {
        Game = game;
        _started = DateTime.Now;
        UpdateSession();
        _session.Start();
    }

    public void Detach()
    {
        _session.Stop();
    }

    private void UpdateSession()
    {
        var elapsed = DateTime.Now - _started;
        PlayingSince = $"{(int)elapsed.TotalHours:D2}:{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";
        OnPropertyChanged(nameof(PlayingSince));
    }

    [RelayCommand]
    private void ResumeGame() => AppServices.Navigation.CloseOverlay();

    [RelayCommand]
    private void QuitToMenu()
    {
        RecordPlayTime();
        Detach();
        AppServices.Navigation.StopGame();
        ToastService.Instance.Info("Back to menu", $"{Game.Title} was closed.");
    }

    [RelayCommand]
    private void QuitGame()
    {
        RecordPlayTime();
        Detach();
        AppServices.Navigation.StopGame();
        ToastService.Instance.Success("Game exited", $"{Game.Title} — see you next time!");
    }

    /// <summary>Enregistre le temps de jeu réel de la session dans le profil.</summary>
    private void RecordPlayTime()
    {
        var minutes = (int)(DateTime.Now - _started).TotalMinutes;
        if (minutes > 0)
            AppServices.UserProfile.UpdatePlayTime(minutes);
    }
}
