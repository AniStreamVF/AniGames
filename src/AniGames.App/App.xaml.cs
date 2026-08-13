using System.IO;
using System.Windows;
using System.Windows.Threading;
using AniGames.App.Services;

namespace AniGames.App;

public partial class App : Application
{
    public static string LogPath { get; } =
        Path.Combine(AppContext.BaseDirectory, "anigames.log");

    private MainWindow? _mainWindow;
    private BootWindow? _bootWindow;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        
        try
        {
            AppServices.InitializeCore();
            DispatcherUnhandledException += (s, args) =>
            {
                try
                {
                    File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss}] {args.Exception}\r\n\r\n");
                    ToastService.Instance.Error("Erreur interne", args.Exception.Message);
                }
                catch { }
                args.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                try { File.AppendAllText(LogPath, $"[FATAL] {args.ExceptionObject}\r\n\r\n"); } catch { }
            };

            // Afficher le boot screen d'abord
            _bootWindow = new BootWindow();
            _bootWindow.Show();
            
            // Attendre que le boot screen se termine
            await Task.Delay(3500);
            
            // Fermer le boot screen et afficher la fenêtre principale
            _bootWindow.Close();
            _bootWindow = null;
            
            // Fenêtre principale, affichée puis passée au premier plan de façon fiable.
            _mainWindow = new MainWindow();
            Application.Current.MainWindow = _mainWindow;
            _mainWindow.Show();
            _mainWindow.Activate();
            _mainWindow.Closed += (_, _) => Shutdown();
            _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                try
                {
                    _mainWindow?.ApplyFullscreen(AppServices.Ui.Fullscreen);
                    _mainWindow?.Activate();
                }
                catch { }
            });

            // Scan des ROMs + métadonnées en arrière-plan (non bloquant)
            await Task.Run(() => AppServices.InitializeMetadata());
        }
        catch (Exception ex)
        {
            try
            {
                File.AppendAllText(LogPath, $"[STARTUP ERROR] {ex}\r\n\r\n");
            }
            catch { }
            
            // En cas d'erreur, essayer d'afficher au moins la fenêtre principale
            try
            {
                _bootWindow?.Close();
                _mainWindow = new MainWindow();
                Application.Current.MainWindow = _mainWindow;
                _mainWindow.Show();
                _mainWindow.Closed += (_, _) => Shutdown();
            }
            catch { }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        base.OnExit(e);
    }
}