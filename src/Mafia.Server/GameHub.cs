using Mafia.Core;
using Microsoft.AspNetCore.SignalR;

namespace Mafia.Server;

/// <summary>The token is the secret that brings a player or the host back after a lost connection.</summary>
public sealed record JoinResult(string Code, string Token);

/// <summary>Sends the host and every player their own view of the room.</summary>
public sealed class RoomNotifier(IHubContext<GameHub> hub)
{
    public Task Push(Room room) => Task.WhenAll(
        room.Snapshots().Select(s => hub.Clients.Client(s.ConnectionId).SendAsync("state", s.View)));
}

public sealed class GameHub(RoomRegistry rooms, RoomNotifier notifier) : Hub
{
    /// <summary>PlayerId is null for the host.</summary>
    private sealed record Session(Room Room, string? PlayerId);

    private Session? Current
    {
        get => Context.Items["session"] as Session;
        set => Context.Items["session"] = value;
    }

    public async Task<JoinResult> CreateRoom(GameSettings settings)
    {
        RequireNoSession();
        var room = rooms.Create(settings);
        var token = room.ConnectHost(Context.ConnectionId);
        Current = new Session(room, null);
        await notifier.Push(room);
        return new JoinResult(room.Code, token);
    }

    public async Task<JoinResult> Join(string code, string name)
    {
        RequireNoSession();
        var room = rooms.Get(code);
        var (id, token) = room.Join(name, Context.ConnectionId);
        Current = new Session(room, id);
        await notifier.Push(room);
        return new JoinResult(room.Code, token);
    }

    public async Task Resume(string code, string token)
    {
        var room = rooms.Get(code);
        Current = new Session(room, room.Resume(token, Context.ConnectionId));
        await notifier.Push(room);
    }

    public Task FillWithBots() => AsHost(room => room.FillWithBots());
    public Task Remove(string playerId) => AsHost(room => room.Remove(playerId));
    public Task Start() => AsHost(room => room.Start());
    public Task Next(Phase phase, string? turn) => AsHost(room => room.Next(phase, turn));
    public Task StartSpeech() => AsHost(room => room.StartSpeech());
    public Task StopGame() => AsHost(room => room.StopGame());
    public Task PlayAgain() => AsHost(room => room.PlayAgain());

    public Task Ready() => AsPlayer((room, me) => room.Ready(me));
    public Task Act(ActionKind kind, string targetId) => AsPlayer((room, me) => room.Act(me, kind, targetId));
    public Task EndSpeech() => AsPlayer((room, me) => room.EndSpeech(me));
    public Task Vote(string? targetId) => AsPlayer((room, me) => room.Vote(me, targetId));

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Current is not { } session) return;
        session.Room.Disconnect(Context.ConnectionId);
        await notifier.Push(session.Room);
    }

    private Task AsHost(Action<Room> command)
    {
        if (Current is not { PlayerId: null } session) throw new GameRuleException("Only the host can do this.");
        command(session.Room);
        return notifier.Push(session.Room);
    }

    private Task AsPlayer(Action<Room, string> command)
    {
        if (Current is not { PlayerId: { } me } session) throw new GameRuleException("Join a room as a player first.");
        command(session.Room, me);
        return notifier.Push(session.Room);
    }

    private void RequireNoSession()
    {
        if (Current is not null) throw new GameRuleException("You are already in a room.");
    }
}

/// <summary>Rule violations reach the player as readable messages; other errors stay hidden.</summary>
public sealed class GameRuleFilter : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext context, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        try { return await next(context); }
        catch (GameRuleException e) { throw new HubException(e.Message); }
    }
}
