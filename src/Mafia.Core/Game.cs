namespace Mafia.Core;

/// <summary>
/// One Mafia game as a state machine:
/// RoleReveal -> Night -> Morning -> Discussion -> Voting -> Evening -> Night ... -> Finished.
/// It knows nothing about networking, timers or UI. It is not thread-safe: the caller
/// must process commands of one game one at a time.
/// </summary>
public sealed class Game
{
    /// <summary>The order in which the host wakes the roles. The Godfather wakes up together with the mafia.</summary>
    private static readonly Role[] WakeOrder = [Role.Mafia, Role.Sheriff, Role.Courtesan, Role.Doctor, Role.SerialKiller];

    private readonly Dictionary<string, Player> _players;
    private readonly List<Role> _wakeOrder;
    private int _wakeStep;
    private readonly List<string> _order;
    private readonly Dictionary<string, NightAction> _nightActions = [];
    private readonly Dictionary<string, string?> _votes = [];
    private readonly List<SheriffCheck> _checks = [];
    private readonly Queue<string> _speakers = [];
    private readonly List<NightEvent> _nights = [];
    private readonly List<DayResult> _days = [];
    private List<string> _killedLastNight = [];
    private string? _votedOut;
    private string? _lastHealed;
    private string? _alibi;

    public Phase Phase { get; private set; } = Phase.RoleReveal;
    public int Round { get; private set; } = 1;
    public Winner Winner { get; private set; }
    public string? SpeakerId => Phase == Phase.Discussion ? _speakers.Peek() : null;
    /// <summary>Whom the host has woken up. The role is called even when its player is dead, so that nobody finds out.</summary>
    public Role? AwakeRole => Phase == Phase.Night ? _wakeOrder[_wakeStep] : null;
    /// <summary>Whose turn it is now: the speaker by day, the awake role at night.</summary>
    public string? Turn => SpeakerId ?? AwakeRole?.ToString();
    public IReadOnlyCollection<Player> Players => _players.Values;

    public Game(IEnumerable<Player> players)
    {
        _players = players.ToDictionary(p => p.Id);
        _order = [.. _players.Keys];

        if (_players.Count < RoleDeck.MinPlayers)
            throw new GameRuleException($"At least {RoleDeck.MinPlayers} players are required.");
        var mafia = _players.Values.Count(p => p.IsMafia);
        if (mafia == 0) throw new GameRuleException("At least one mafia player is required.");
        if (mafia * 2 >= _players.Count) throw new GameRuleException("Mafia must be a minority.");
        if (_players.Values.Where(p => p.Role is not (Role.Townsfolk or Role.Mafia)).GroupBy(p => p.Role).Any(g => g.Count() > 1))
            throw new GameRuleException("Special roles must be unique.");

        _wakeOrder = [.. WakeOrder.Where(role => role == Role.Mafia || _players.Values.Any(p => p.Role == role))];
    }

    /// <summary>Deals the given roles to the players at random.</summary>
    public static Game Deal(IReadOnlyList<string> playerIds, IEnumerable<Role> roles, Random random)
    {
        var deck = roles.ToArray();
        if (deck.Length != playerIds.Count)
            throw new GameRuleException("The number of roles must match the number of players.");
        random.Shuffle(deck);
        return new Game(playerIds.Select((id, i) => new Player(id, deck[i])));
    }

    /// <summary>Submits or changes a night action. Only the role that the host has woken up can act.</summary>
    public void Act(string playerId, ActionKind kind, string targetId)
    {
        RequirePhase(Phase.Night);
        var player = RequireAlive(playerId);
        var target = RequireAlive(targetId);

        if (!player.NightActions.Contains(kind))
            throw new GameRuleException("Your role cannot do this at night.");
        if (!IsAwake(player))
            throw new GameRuleException("The host has not called you. Close your eyes!");
        if (_nightActions.TryGetValue(playerId, out var done) && done.Kind == ActionKind.Check)
            throw new GameRuleException("You have already checked a player tonight.");
        if (player == target && kind != ActionKind.Heal)
            throw new GameRuleException("You cannot choose yourself.");
        if (player.IsMafia && target.IsMafia)
            throw new GameRuleException("Mafia cannot attack its own.");
        if (kind == ActionKind.Heal && targetId == _lastHealed)
            throw new GameRuleException("You already healed this player last night, try again");

        if (kind == ActionKind.Block && targetId == _alibi)
            throw new GameRuleException("You already visited this player previous night, try again.");    
        _nightActions[playerId] = new NightAction(kind, targetId);
        if (kind == ActionKind.Check)
            // The sheriff learns the answer at once. The Godfather looks innocent to him.
            _checks.Add(new SheriffCheck(Round, targetId, target.Role == Role.Mafia));
    }

    public void EndSpeech(string playerId)
    {
        RequirePhase(Phase.Discussion);
        if (playerId != SpeakerId) throw new GameRuleException("It is not your turn to speak.");
        NextSpeaker();
    }

    /// <summary>Casts or changes a vote. A null target means "skip".</summary>
    public void Vote(string playerId, string? targetId)
    {
        RequirePhase(Phase.Voting);
        RequireAlive(playerId);
        if (targetId is not null) RequireAlive(targetId);
        if (playerId == targetId) throw new GameRuleException("You cannot vote against yourself.");
        if (targetId is not null && targetId == _alibi) throw new GameRuleException("This player has an alibi today.");

        _votes[playerId] = targetId;
        if (!_order.Any(IsAwaited)) ResolveVoting();
    }

    /// <summary>Moves on when the host says so or the timer runs out. Missing actions and votes count as skipped.</summary>
    public void Advance()
    {
        switch (Phase)
        {
            case Phase.RoleReveal: StartNight(); break;
            case Phase.Night: WakeNext(); break;
            case Phase.Morning: StartDiscussion(); break;
            case Phase.Discussion: NextSpeaker(); break;
            case Phase.Voting: ResolveVoting(); break;
            case Phase.Evening: Round++; StartNight(); break;
        }
    }

    /// <summary>The host ends the game early. Nobody wins, and all roles are revealed.</summary>
    public void Stop()
    {
        if (Phase == Phase.Finished) throw new GameRuleException("The game is already over.");
        _nightActions.Clear();
        _votes.Clear();
        Finish(Winner.None);
    }

    /// <summary>The only game state that may be sent to a player. Hidden roles never leave the server.</summary>
    public GameView ViewFor(string viewerId)
    {
        if (!_players.TryGetValue(viewerId, out var me)) throw new GameRuleException("Unknown player.");

        return new GameView(
            Phase, Round, Winner,
            [.. _order.Select(id => _players[id]).Select(p => new PlayerView(p.Id, p.IsAlive, CanSee(me, p) ? p.Role : null))],
            SpeakerId,
            [.. _killedLastNight],
            _votedOut,
            IsAwake(me) ? me.NightActions : [],
            Phase == Phase.Night ? _nightActions.ContainsKey(me.Id) : _votes.ContainsKey(me.Id),
            me.Role == Role.Doctor ? _lastHealed : null,
            me.Role == Role.Sheriff ? [.. _checks] : [],
            _alibi,
            me.IsMafia ? _nightActions.Where(a => _players[a.Key].IsMafia).ToDictionary(a => a.Key, a => a.Value.TargetId) : new());
    }

    public HostView ViewForHost() => new(
        Phase, Round, Winner,
        [.. _order.Select(id => _players[id]).Select(p => new PlayerView(p.Id, p.IsAlive, p.Role))],
        SpeakerId, AwakeRole, [.. _wakeOrder], [.. _killedLastNight], _votedOut,
        new Dictionary<string, NightAction>(_nightActions),
        new Dictionary<string, string?>(_votes),
        [.. _order.Where(IsAwaited)],
        [.. _nights], [.. _days]);

    private bool IsAwaited(string id) => _players[id].IsAlive && Phase switch
    {
        Phase.Night => IsAwake(_players[id]) && !_nightActions.ContainsKey(id),
        Phase.Voting => !_votes.ContainsKey(id),
        _ => false
    };

    private bool IsAwake(Player player) =>
        player.IsAlive && AwakeRole is { } role && (role == Role.Mafia ? player.IsMafia : player.Role == role);

    private bool CanSee(Player viewer, Player other) =>
        viewer == other || Phase == Phase.Finished || (viewer.IsMafia && other.IsMafia);

    private void StartNight()
    {
        _wakeStep = 0;
        Phase = Phase.Night;
    }

    private void WakeNext()
    {
        if (_wakeStep < _wakeOrder.Count - 1) _wakeStep++;
        else ResolveNight();
    }

    private void ResolveNight()
    {
        // Whoever the courtesan visits does nothing this night. Only the sheriff's check still works.
        var blocked = TargetOf(Role.Courtesan, null);
        var healed = TargetOf(Role.Doctor, blocked);

        var killed = new HashSet<string>();
        // The Godfather decides for the mafia. Without his choice the majority does.
        var mafiaTarget = TargetOf(Role.Godfather, blocked)
            ?? Leader(_nightActions.Where(a => _players[a.Key].Role == Role.Mafia && a.Key != blocked).Select(a => a.Value.TargetId));
        if (mafiaTarget is not null && _players[mafiaTarget].Role != Role.Immortal) killed.Add(mafiaTarget);
        if (TargetOf(Role.SerialKiller, blocked) is { } victim) killed.Add(victim);

        var sheriff = ActionOf(Role.Sheriff, blocked);
        if (sheriff is { Kind: ActionKind.Kill }) killed.Add(sheriff.TargetId);

        if (healed is not null) killed.Remove(healed);
        if (blocked is not null)
        {
            // Her guest survives the night, but if she is killed, he dies with her.
            var courtesan = _players.Values.First(p => p.Role == Role.Courtesan).Id;
            if (killed.Contains(courtesan)) killed.Add(blocked);
            else killed.Remove(blocked);
        }
        _alibi = blocked;
        foreach (var id in killed) _players[id].IsAlive = false;
        foreach (var (actor, action) in _nightActions)
            _nights.Add(new NightEvent(Round, actor, action.Kind, action.TargetId, OutcomeOf(actor, action, blocked, healed, mafiaTarget)));

        _lastHealed = healed;
        _killedLastNight = [.. killed];
        _votedOut = null;
        _nightActions.Clear();
        Phase = Phase.Morning;
        CheckWinner();
    }

    private Outcome OutcomeOf(string actor, NightAction action, string? blocked, string? healed, string? mafiaTarget)
    {
        if (action.Kind == ActionKind.Check)
            return _players[action.TargetId].Role == Role.Mafia ? Outcome.IsMafia : Outcome.NotMafia;
        if (actor == blocked) return Outcome.Blocked;
        if (action.Kind != ActionKind.Kill) return Outcome.Done;
        if (_players[actor].IsMafia)
        {
            if (action.TargetId != mafiaTarget) return Outcome.Overruled;
            if (_players[action.TargetId].Role == Role.Immortal) return Outcome.Immortal;
        }
        if (!_players[action.TargetId].IsAlive) return Outcome.Killed;
        return action.TargetId == healed ? Outcome.SavedByDoctor : Outcome.SavedByCourtesan;
    }

    private void StartDiscussion()
    {
        // A different player starts every day.
        var shift = (Round - 1) % _order.Count;
        foreach (var id in _order.Skip(shift).Concat(_order.Take(shift)))
            if (_players[id].IsAlive && id != _alibi) _speakers.Enqueue(id);
        Phase = Phase.Discussion;
    }

    private void NextSpeaker()
    {
        _speakers.Dequeue();
        if (_speakers.Count == 0) Phase = Phase.Voting;
    }

    private void ResolveVoting()
    {
        _votedOut = Leader(_votes.Values);
        _days.Add(new DayResult(Round, new Dictionary<string, string?>(_votes), _votedOut));
        _votes.Clear();
        Phase = Phase.Evening;
        if (_votedOut is null) return;

        _players[_votedOut].IsAlive = false;
        if (_players[_votedOut].Role == Role.Fool) Finish(Winner.Fool);
        else CheckWinner();
    }

    private void CheckWinner()
    {
        var alive = _players.Values.Where(p => p.IsAlive).ToList();
        var mafia = alive.Count(p => p.IsMafia);
        var serialKiller = alive.Any(p => p.Role == Role.SerialKiller);

        if (alive.Count == 0) Finish(Winner.Draw);
        else if (mafia == 0 && !serialKiller) Finish(Winner.Town);
        else if (mafia == 0 && alive.Count <= 2) Finish(Winner.SerialKiller);
        else if (!serialKiller && mafia * 2 >= alive.Count) Finish(Winner.Mafia);
    }

    private void Finish(Winner winner)
    {
        Winner = winner;
        Phase = Phase.Finished;
    }

    private NightAction? ActionOf(Role role, string? blocked)
    {
        var (actor, action) = _nightActions.FirstOrDefault(a => _players[a.Key].Role == role);
        return actor == blocked ? null : action;
    }

    private string? TargetOf(Role role, string? blocked) => ActionOf(role, blocked)?.TargetId;

    /// <summary>The target with the most votes, or null on a tie or when skips lead.</summary>
    private static string? Leader(IEnumerable<string?> votes)
    {
        var top = votes.GroupBy(v => v ?? "").OrderByDescending(g => g.Count()).Take(2).ToList();
        if (top.Count == 0 || (top.Count == 2 && top[0].Count() == top[1].Count())) return null;
        return top[0].Key == "" ? null : top[0].Key;
    }

    private void RequirePhase(Phase phase)
    {
        if (Phase != phase) throw new GameRuleException("Too late, the game has moved on.");
    }

    private Player RequireAlive(string id)
    {
        if (!_players.TryGetValue(id, out var player)) throw new GameRuleException("Unknown player.");
        return player.IsAlive ? player : throw new GameRuleException("This player is out of the game.");
    }
}
