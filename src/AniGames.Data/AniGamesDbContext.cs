using Microsoft.EntityFrameworkCore;
using AniGames.Core.Models;

namespace AniGames.Data;

public class AniGamesDbContext : DbContext
{
    public AniGamesDbContext(DbContextOptions<AniGamesDbContext> options) : base(options)
    {
    }

    public DbSet<Game> Games => Set<Game>();
    public DbSet<Achievement> Achievements => Set<Achievement>();
    public DbSet<PlayerProfile> Profiles => Set<PlayerProfile>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Game>(g =>
        {
            g.ToTable("Games");
            g.HasKey(x => x.Id);
            g.Property(x => x.Platform).HasConversion<int>();
            g.HasMany(x => x.Achievements)
                .WithOne()
                .HasForeignKey(a => a.GameId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Achievement>(a =>
        {
            a.ToTable("Achievements");
            a.HasKey(x => x.Id);
            a.Property(x => x.Rarity).HasConversion<int>();
        });

        modelBuilder.Entity<PlayerProfile>(p =>
        {
            p.ToTable("Profiles");
            p.HasKey(x => x.Id);
        });
    }
}