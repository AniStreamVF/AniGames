using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;

namespace AniGames.SwitchLauncher;

/// <summary>
/// Lanceur du moteur Ryujinx headless embarque. Simple exe apphost qui
/// delegue a Ryujinx.Headless.SDL2.Program.Main (les DLL du moteur resident
/// dans le meme dossier). Le handler Resolving charge toutes les assemblies
/// par nom depuis le dossier de l'application (type "xcopy deployment").
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            var defaultContext = AssemblyLoadContext.Default;
            defaultContext.Resolving += (ctx, name) =>
            {
                var candidate = Path.Combine(AppContext.BaseDirectory, name.Name + ".dll");
                return Path.Exists(candidate) ? ctx.LoadFromAssemblyPath(candidate) : null;
            };

            var asm = Assembly.Load("Ryujinx.Headless.SDL2");
            var programType = asm.GetType("Ryujinx.Headless.SDL2.Program", throwOnError: true)
                ?? throw new InvalidOperationException("Program introuvable dans Ryujinx.Headless.SDL2");
            var main = programType.GetMethod("Main", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new InvalidOperationException("Point d'entree Main introuvable");
            main.Invoke(null, new object[] { args });
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[SwitchLauncher] Echec: " + ex);
            return 1;
        }
    }
}
