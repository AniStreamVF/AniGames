namespace AniGames.WiiU;

public sealed record WiiUTitleKey
{
    public required string TitleId { get; init; }
    public required string TitleKey { get; init; }
    public string? Name { get; init; }
    public string? Region { get; init; }
    public bool HasTicket { get; init; }
}