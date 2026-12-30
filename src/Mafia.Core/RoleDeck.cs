namespace Mafia.Core;

public sealed record GameSettings(
    int Players = 10,
    bool Sheriff = true,
    bool Doctor = true,
    bool SerialKiller = false,
    bool Courtesan = true,
    bool Fool = true,
    bool Immortal = true);

public static class RoleDeck
{
    public const int MinPlayers = 4;
    public const int MaxPlayers = 20;

    /// <summary>One mafia member per four players; from two members on, one of them is the Godfather.</summary>
    public static IReadOnlyList<Role> Build(int players, GameSettings settings)
    {
        if (players is < MinPlayers or > MaxPlayers)
            throw new GameRuleException($"The game needs {MinPlayers} to {MaxPlayers} players.");

        var mafia = players / 4;
        var deck = Enumerable.Repeat(Role.Mafia, mafia).ToList();
        if (mafia > 1) deck[0] = Role.Godfather;

        if (settings.Sheriff) deck.Add(Role.Sheriff);
        if (settings.Doctor) deck.Add(Role.Doctor);
        if (settings.SerialKiller) deck.Add(Role.SerialKiller);
        if (settings.Courtesan) deck.Add(Role.Courtesan);
        if (settings.Fool) deck.Add(Role.Fool);
        if (settings.Immortal) deck.Add(Role.Immortal);

        if (deck.Count > players)
            throw new GameRuleException($"Too many roles for {players} players. At least {deck.Count} are needed.");

        deck.AddRange(Enumerable.Repeat(Role.Townsfolk, players - deck.Count));
        return deck;
    }
}
