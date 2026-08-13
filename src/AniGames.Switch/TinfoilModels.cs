namespace AniGames.Switch;

// Modèles pour désérialiser la structure JSON Tinfoil
public sealed record TinfoilIndex
{
    public List<TinfoilLocation>? Locations { get; init; }
}

public sealed record TinfoilLocation
{
    public string? Name { get; init; }
    public string? Url { get; init; }
    public bool RequiresAuth { get; init; }
    public string? Username { get; init; }
    public string? Password { get; init; }
}

public sealed record TinfoilShopCatalog
{
    public List<TinfoilFile>? Files { get; init; }
}

public sealed record TinfoilFile
{
    public string? Name { get; init; }
    public string? Url { get; init; }
    public long Size { get; init; }
    public string? Type { get; init; } // NSP, XCI, etc.
}