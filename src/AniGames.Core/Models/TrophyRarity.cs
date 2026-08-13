namespace AniGames.Core.Models;

public enum TrophyRarity
{
    Bronze,
    Silver,
    Gold,
    Platinum
}

public static class RarityCatalog
{
    public static string GetColor(TrophyRarity rarity) => rarity switch
    {
        TrophyRarity.Bronze => "#8A6F4E",
        TrophyRarity.Silver => "#B7B7BC",
        TrophyRarity.Gold => "#D9C79A",
        TrophyRarity.Platinum => "#E8E8EC",
        _ => "#6E6E72"
    };

    public static string GetLabel(TrophyRarity rarity) => rarity switch
    {
        TrophyRarity.Bronze => "Bronze",
        TrophyRarity.Silver => "Argent",
        TrophyRarity.Gold => "Or",
        TrophyRarity.Platinum => "Platine",
        _ => ""
    };
}