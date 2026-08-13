using AniGames.Core.Models;

namespace AniGames.Data;

/// <summary>
/// Données fictives désactivées - Utilise maintenant le scanner de ROMs réel.
/// </summary>
public static class GameSeeder
{
    public static List<Game> BuildGames() => new();
}
