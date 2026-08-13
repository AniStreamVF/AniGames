using System;
using Ryujinx.Common.Logging;
using Ryujinx.Common.Logging.Targets;
using Ryujinx.HLE;
using Ryujinx.HLE.HOS.Applets;
using Ryujinx.HLE.HOS.Services.Am.AppletOE.ApplicationProxyService.ApplicationProxy.Types;
using Ryujinx.HLE.UI;

namespace AniGames.Emulators.Ryujinx;

/// <summary>
/// Cible de logs qui redirige la sortie du coeur Ryujinx vers l'application.
/// </summary>
internal sealed class AniGamesLogTarget : ILogTarget
{
    private readonly Action<string>? _callback;

    public string Name => "AniGames";

    public AniGamesLogTarget(Action<string>? callback)
    {
        _callback = callback;
    }

    public void Log(object sender, LogEventArgs args)
    {
        _callback?.Invoke($"[{args.Level}] {args.Message}");
    }

    public void Dispose()
    {
    }
}

/// <summary>
/// Handler UI embarquee : les dialogs (clavier, messages, erreurs) de la
/// console sont reduits a des reponses par defaut - ici pas de UI a afficher.
/// </summary>
internal sealed class EmbeddedHostUi : IHostUIHandler
{
    public IHostUITheme HostUITheme { get; } = new EmbeddedHostUITheme();

    public bool DisplayInputDialog(SoftwareKeyboardUIArgs args, out string userText)
    {
        userText = string.Empty;
        return false;
    }

    public bool DisplayMessageDialog(string title, string message)
    {
        return false;
    }

    public bool DisplayMessageDialog(ControllerAppletUIArgs args)
    {
        return false;
    }

    public bool DisplayErrorAppletDialog(string title, string message, string[] buttonsText)
    {
        return false;
    }

    public void ExecuteProgram(Switch device, ProgramSpecifyKind kind, ulong value)
    {
    }

    public IDynamicTextInputHandler CreateDynamicTextInputHandler()
    {
        return null!;
    }

    private sealed class EmbeddedHostUITheme : IHostUITheme
    {
        public string FontFamily => string.Empty;

        public ThemeColor DefaultBackgroundColor => new(1.0f, 0.0f, 0.0f, 0.0f);
        public ThemeColor DefaultForegroundColor => new(1.0f, 1.0f, 1.0f, 1.0f);
        public ThemeColor DefaultBorderColor => new(1.0f, 1.0f, 1.0f, 1.0f);
        public ThemeColor SelectionBackgroundColor => new(1.0f, 0.4f, 0.4f, 0.4f);
        public ThemeColor SelectionForegroundColor => new(1.0f, 1.0f, 1.0f, 1.0f);
    }
}