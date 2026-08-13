using Microsoft.EntityFrameworkCore;
using AniGames.Core.Models;

namespace AniGames.Data;

/// <summary>Accès aux données pour la maquette (SQLite / EF Core).</summary>
public sealed class GameRepository
{
    private readonly AniGamesDbContext _db;

    public GameRepository(AniGamesDbContext db)
    {
        _db = db;
    }

    public static string DefaultDbPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AniGames", "anigames.db");

    public static AniGamesDbContext CreateContext(string? path = null)
    {
        var dbPath = path ?? DefaultDbPath;
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        var options = new DbContextOptionsBuilder<AniGamesDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;
        return new AniGamesDbContext(options);
    }

    public void EnsureSeed()
    {
        var created = _db.Database.EnsureCreated();
        if (created)
        {
            Seed();
            return;
        }

        try
        {
            _ = _db.Games.Take(1).ToList();
            RemoveLegacyProfile();
        }
        catch
        {
            EnsureSchemaUpToDate();
        }
    }

    private void EnsureSchemaUpToDate()
    {
        try
        {
            // Vérifier si la colonne RomPath existe déjà via PRAGMA
            bool hasRomPath = false;
            using (var connection = _db.Database.GetDbConnection())
            {
                connection.Open();
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "PRAGMA table_info(Games);";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    if (string.Equals(reader.GetString(1), "RomPath", StringComparison.OrdinalIgnoreCase))
                    { hasRomPath = true; break; }
                }
            }
            if (!hasRomPath)
                _db.Database.ExecuteSqlRaw("ALTER TABLE Games ADD COLUMN RomPath TEXT NULL;");
            _ = _db.Games.Take(1).ToList();
            RemoveLegacyProfile();
        }
        catch (Exception ex)
        {
            // Migration impossible : on ne détruit PAS la base de données.
            System.Diagnostics.Debug.WriteLine($"[DB] Migration impossible : {ex.Message}");
        }
    }

    /// <summary>
    /// Propose l'écran de création de compte même sur les BDD créées avant le
    /// système de comptes : le profil par défaut du seed ("Mouns") est retiré
    /// une seule fois, le joueur pourra créer le sien.
    /// </summary>
    private void RemoveLegacyProfile()
    {
        var legacy = _db.Profiles.FirstOrDefault(p =>
            p.DisplayName == "Mouns" && p.AvatarColor == "#6C8CFF" && p.Level == 12);
        if (legacy is null) return;

        _db.Profiles.Remove(legacy);
        _db.SaveChanges();
    }

    public void Seed()
    {
        var games = GameSeeder.BuildGames();
        // AddRange ajoute le graphe complet (jeux + achievements) — pas d'ajout explicite des achievements.
        _db.Games.AddRange(games);
        // Plus de profil par défaut : le joueur doit créer son compte.
        _db.SaveChanges();
    }

    public List<Game> GetAllGames()
    {
        return _db.Games
            .Include(g => g.Achievements)
            .OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue)
            .ToList();
    }

    public PlayerProfile? GetProfile()
    {
        return _db.Profiles.FirstOrDefault();
    }

    /// <summary>Supprime tous les profils (utilisé par la réinitialisation de l'OOBE).</summary>
    public void ClearProfiles()
    {
        _db.Profiles.RemoveRange(_db.Profiles);
        _db.SaveChanges();
    }

    public void SaveProfile(PlayerProfile profile)
    {
        if (profile.Id == 0)
            _db.Profiles.Add(profile);
        else
            _db.Profiles.Update(profile);
        _db.SaveChanges();
    }

    public List<Achievement> GetAllAchievements()
    {
        return _db.Achievements.ToList();
    }

    public void UpdateGame(Game game)
    {
        _db.Games.Update(game);
        _db.SaveChanges();
    }

    public void AddGame(Game game)
    {
        _db.Games.Add(game);
        _db.SaveChanges();
    }

    public Game? GetGameById(int id)
    {
        return _db.Games
            .Include(g => g.Achievements)
            .FirstOrDefault(g => g.Id == id);
    }
}
