using System.Diagnostics;
using System.Windows;

namespace AniGames.App.Services;

/// <summary>Actions système réelles : redémarrer ou arrêter l'application.</summary>
public static class AppRuntime
{
    public static void Restart()
    {
        try
        {
            if (Environment.ProcessPath is { } exe)
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        }
        catch
        {
            // Impossible de relancer : on ferme quand même.
        }
        Application.Current.Shutdown();
    }

    public static void Shutdown() => Application.Current.Shutdown();
}