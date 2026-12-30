namespace Mafia.Core;

public enum Role { Townsfolk, Mafia, Godfather, Sheriff, Doctor, Courtesan, SerialKiller, Immortal, Fool }

public enum Phase { RoleReveal, Night, Morning, Discussion, Voting, Evening, Finished }

public enum Winner { None, Town, Mafia, SerialKiller, Fool, Draw }

public enum ActionKind { Kill, Check, Heal, Block }

public sealed record NightAction(ActionKind Kind, string TargetId);

/// <summary>Thrown when a player tries something the rules do not allow. The message is shown to the player.</summary>
public sealed class GameRuleException(string message) : Exception(message);

public sealed class Player(string id, Role role)
{
    public string Id { get; } = id;
    public Role Role { get; } = role;
    public bool IsAlive { get; internal set; } = true;
    public bool IsMafia => Role is Role.Mafia or Role.Godfather;

    public IReadOnlyList<ActionKind> NightActions => Role switch
    {
        Role.Mafia or Role.Godfather or Role.SerialKiller => [ActionKind.Kill],
        Role.Sheriff => [ActionKind.Check, ActionKind.Kill],
        Role.Doctor => [ActionKind.Heal],
        Role.Courtesan => [ActionKind.Block],
        _ => []
    };
}

public sealed record SheriffCheck(int Round, string TargetId, bool IsMafia);

/// <summary>What one player may see. Role is null when it is hidden from the viewer.</summary>
public sealed record PlayerView(string Id, bool IsAlive, Role? Role);

public sealed record GameView(
    Phase Phase,
    int Round,
    Winner Winner,
    IReadOnlyList<PlayerView> Players,
    string? SpeakerId,
    IReadOnlyList<string> KilledLastNight,
    string? VotedOut,
    IReadOnlyList<ActionKind> MyActions,
    bool HasActed,
    string? LastHealed,
    IReadOnlyList<SheriffCheck> Checks,
    string? AlibiId,
    IReadOnlyDictionary<string, string> MafiaChoices);

public enum Outcome { Killed, SavedByDoctor, SavedByCourtesan, Immortal, Blocked, Overruled, IsMafia, NotMafia, Done }

/// <summary>What really happened with one night action. Only the host sees these.</summary>
public sealed record NightEvent(int Round, string ActorId, ActionKind Kind, string TargetId, Outcome Outcome);

public sealed record DayResult(int Round, IReadOnlyDictionary<string, string?> Votes, string? VotedOut);

/// <summary>The host does not play, so the host sees everything.</summary>
public sealed record HostView(
    Phase Phase,
    int Round,
    Winner Winner,
    IReadOnlyList<PlayerView> Players,
    string? SpeakerId,
    Role? AwakeRole,
    IReadOnlyList<Role> WakeOrder,
    IReadOnlyList<string> KilledLastNight,
    string? VotedOut,
    IReadOnlyDictionary<string, NightAction> NightActions,
    IReadOnlyDictionary<string, string?> Votes,
    IReadOnlyList<string> WaitingFor,
    IReadOnlyList<NightEvent> Nights,
    IReadOnlyList<DayResult> Days);
