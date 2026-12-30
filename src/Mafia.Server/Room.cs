using Mafia.Core;

namespace Mafia.Server;

public sealed record SeatView(string Id, string Name, bool IsBot, bool IsOnline);

/// <summary>
/// Everything one screen needs. Players get Game, the host gets Host and You is null.
/// Version lets the client drop messages that arrive out of order.
/// </summary>
public sealed record RoomView(
    long Version, string Code, string? You, GameSettings Settings, IReadOnlyList<SeatView> Seats,
    GameView? Game, HostView? Host, bool TimerRunning, double SecondsLeft);

/// <summary>
/// A room: the host, the players' seats, the speech timer and the current game.
/// The host does not play and leads the game: moves it on and starts the timer for each speaker.
/// Requests and the clock come from different threads, so every public method takes the lock.
/// </summary>
public sealed class Room(string code, GameSettings settings, TimeProvider clock, Random random)
{
    private sealed class Seat(string id, string name, string? token)
    {
        public string Id { get; } = id;
        public string Name { get; } = name;
        /// <summary>The player's secret for reconnecting. Null for bots. Never sent to other players.</summary>
        public string? Token { get; } = token;
        public string? ConnectionId { get; set; }
        public bool IsReady { get; set; }
        public bool IsBot => Token is null;
    }

    public static readonly TimeSpan SpeechTime = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan BotDelay = TimeSpan.FromSeconds(3);

    private readonly Lock _lock = new();
    private readonly string _hostToken = NewToken();
    private readonly List<Seat> _seats = [];
    private string? _hostConnection;
    private Game? _game;
    private long _version;
    private int _nextId = 1;
    private (Phase, int, string?)? _stage;
    private DateTimeOffset _stageStarted;
    private DateTimeOffset? _speechStarted;
    private bool _botsDone;
    private DateTimeOffset _lastActivity = clock.GetUtcNow();

    public string Code { get; } = code;

    public bool IsAbandoned
    {
        get { lock (_lock) return clock.GetUtcNow() - _lastActivity > TimeSpan.FromHours(3); }
    }

    // ---------- Joining ----------

    /// <summary>Called once by whoever created the room. Returns the host's secret for reconnecting.</summary>
    public string ConnectHost(string connectionId)
    {
        lock (_lock)
        {
            if (_hostConnection is not null) throw new GameRuleException("The room already has a host.");
            _hostConnection = connectionId;
            Touch();
            return _hostToken;
        }
    }

    public (string PlayerId, string Token) Join(string name, string connectionId)
    {
        lock (_lock)
        {
            name = name.Trim();
            if (name.Length is 0 or > 14) throw new GameRuleException("The name must be 1 to 14 characters long.");
            if (_game is not null) throw new GameRuleException("The game has already started.");
            if (_seats.Count >= settings.Players) throw new GameRuleException("The room is full.");
            if (_seats.Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                throw new GameRuleException("This name is taken.");

            var seat = new Seat($"p{_nextId++}", name, NewToken()) { ConnectionId = connectionId };
            _seats.Add(seat);
            Touch();
            return (seat.Id, seat.Token!);
        }
    }

    /// <summary>Returns the player's id, or null for the host.</summary>
    public string? Resume(string token, string connectionId)
    {
        lock (_lock)
        {
            if (token == _hostToken)
            {
                _hostConnection = connectionId;
                Touch();
                return null;
            }
            var seat = _seats.Find(s => s.Token is not null && s.Token == token)
                ?? throw new GameRuleException("You are not in this room.");
            seat.ConnectionId = connectionId;
            Touch();
            return seat.Id;
        }
    }

    /// <summary>The seat is kept: phones lose connection all the time.</summary>
    public void Disconnect(string connectionId)
    {
        lock (_lock)
        {
            if (_hostConnection == connectionId) _hostConnection = null;
            else if (_seats.Find(s => s.ConnectionId == connectionId) is { } seat) seat.ConnectionId = null;
            else return;
            Touch();
        }
    }

    // ---------- Host commands ----------

    public void FillWithBots()
    {
        lock (_lock)
        {
            RequireLobby();
            for (var n = 1; _seats.Count < settings.Players; n++)
                if (_seats.All(s => s.Name != $"Bot {n}")) _seats.Add(new Seat($"p{_nextId++}", $"Bot {n}", null));
            Touch();
        }
    }

    public void Remove(string playerId)
    {
        lock (_lock)
        {
            RequireLobby();
            _seats.Remove(Find(playerId));
            Touch();
        }
    }

    public void Start()
    {
        lock (_lock)
        {
            RequireLobby();
            _game = Game.Deal([.. _seats.Select(s => s.Id)], RoleDeck.Build(_seats.Count, settings), random);
            Touch();
        }
    }

    /// <summary>
    /// Moves the game to the next step. The host says which step they are looking at, so a double tap
    /// or a tap in the moment when the game moves on by itself does not skip anything.
    /// </summary>
    public void Next(Phase phase, string? turn) => Play(game =>
    {
        if (game.Phase == phase && game.Turn == turn) game.Advance();
    });

    public void StartSpeech() => Play(game =>
    {
        if (game.Phase != Phase.Discussion) throw new GameRuleException("Nobody is speaking now.");
        _speechStarted ??= clock.GetUtcNow();
    });

    public void StopGame() => Play(game => game.Stop());

    public void PlayAgain()
    {
        lock (_lock)
        {
            if (_game?.Phase != Phase.Finished) throw new GameRuleException("The game is not over yet.");
            _game = null;
            foreach (var seat in _seats) seat.IsReady = false;
            Touch();
        }
    }

    // ---------- Player commands ----------

    /// <summary>The player has seen the role card. When everyone has, the first night begins.</summary>
    public void Ready(string playerId) => Play(game =>
    {
        if (game.Phase != Phase.RoleReveal) return;
        Find(playerId).IsReady = true;
        if (_seats.All(s => s.IsBot || s.IsReady)) game.Advance();
    });

    public void Act(string playerId, ActionKind kind, string targetId) => Play(g => g.Act(playerId, kind, targetId));

    public void EndSpeech(string playerId) => Play(g => g.EndSpeech(playerId));

    public void Vote(string playerId, string? targetId) => Play(g => g.Vote(playerId, targetId));

    // ---------- Time ----------

    /// <summary>Called by the clock. Returns true when something has changed.</summary>
    public bool Tick()
    {
        lock (_lock)
        {
            if (_game is null) return false;
            var now = clock.GetUtcNow();

            if (now - _speechStarted >= SpeechTime)
                _game.Advance();
            else if (!_botsDone && BotsMayMove(now))
                MoveBots(_game);
            else
                return false;

            Update();
            return true;
        }
    }

    private bool BotsMayMove(DateTimeOffset now) => _game!.Phase switch
    {
        Phase.Night or Phase.Voting => _seats.Any(s => s.IsBot) && now - _stageStarted >= BotDelay,
        Phase.Discussion => Find(_game.SpeakerId!).IsBot && now - _speechStarted >= BotDelay,
        _ => false
    };

    private void MoveBots(Game game)
    {
        _botsDone = true;
        var stage = Stage(game);
        var alive = game.Players.Where(p => p.IsAlive).Select(p => p.Id).ToArray();
        var suspects = random.GetItems(alive, 2);

        foreach (var bot in _seats.Where(s => s.IsBot && alive.Contains(s.Id)))
        {
            if (Stage(game) != stage) return;
            var view = game.ViewFor(bot.Id);
            if (game.Phase == Phase.Night && Bot.ChooseNightAction(view, bot.Id, random) is { } action)
                game.Act(bot.Id, action.Kind, action.TargetId);
            else if (game.Phase == Phase.Discussion && game.SpeakerId == bot.Id)
                game.EndSpeech(bot.Id);
            else if (game.Phase == Phase.Voting)
                game.Vote(bot.Id, Bot.ChooseVote(view, bot.Id, suspects, random));
        }
    }

    // ---------- Views ----------

    public IReadOnlyList<(string ConnectionId, RoomView View)> Snapshots()
    {
        lock (_lock)
        {
            var seats = _seats.Select(s => new SeatView(s.Id, s.Name, s.IsBot, s.IsBot || s.ConnectionId is not null)).ToList();
            var left = _speechStarted is { } started ? SpeechTime - (clock.GetUtcNow() - started) : SpeechTime;

            RoomView View(string? you, GameView? game, HostView? host) => new(
                _version, Code, you, settings, seats, game, host, _speechStarted is not null, Math.Max(0, left.TotalSeconds));

            var result = _seats.Where(s => s.ConnectionId is not null)
                .Select(s => (s.ConnectionId!, View(s.Id, _game?.ViewFor(s.Id), null))).ToList();
            if (_hostConnection is not null) result.Add((_hostConnection, View(null, null, _game?.ViewForHost())));
            return result;
        }
    }

    // ---------- Helpers ----------

    private void Play(Action<Game> command)
    {
        lock (_lock)
        {
            command(_game ?? throw new GameRuleException("The game has not started yet."));
            Touch();
        }
    }

    private void Touch()
    {
        _lastActivity = clock.GetUtcNow();
        Update();
    }

    private void Update()
    {
        _version++;
        var stage = _game is null ? null : ((Phase, int, string?)?)Stage(_game);
        if (stage == _stage) return;
        _stage = stage;
        _stageStarted = clock.GetUtcNow();
        _speechStarted = null;
        _botsDone = false;
    }

    private static (Phase, int, string?) Stage(Game game) => (game.Phase, game.Round, game.Turn);

    private static string NewToken() => Guid.NewGuid().ToString("N");

    private void RequireLobby()
    {
        if (_game is not null) throw new GameRuleException("The game has already started.");
    }

    private Seat Find(string playerId) =>
        _seats.Find(s => s.Id == playerId) ?? throw new GameRuleException("You are not in this room.");
}
