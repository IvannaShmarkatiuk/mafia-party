using Mafia.Core;
using Mafia.Server;
using Xunit;

namespace Mafia.Tests;

public class RoomTests
{
    private sealed class FakeClock : TimeProvider
    {
        private DateTimeOffset _now = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Wait(double seconds) => _now = _now.AddSeconds(seconds);
    }

    private readonly FakeClock _clock = new();

    private Room Create(int players = 7)
    {
        var room = new Room("1234", new GameSettings(players), _clock, new Random(1));
        room.ConnectHost("host");
        return room;
    }

    private static RoomView View(Room room, string connection) =>
        room.Snapshots().Single(s => s.ConnectionId == connection).View;

    private static HostView Host(Room room) => View(room, "host").Host!;

    private static void Next(Room room) => room.Next(Host(room).Phase, Host(room).SpeakerId ?? Host(room).AwakeRole?.ToString());

    private Room Started()
    {
        var room = Create();
        room.Join("Ivanna", "c1");
        room.FillWithBots();
        room.Start();
        return room;
    }

    [Fact]
    public void Host_sees_all_roles_and_players_do_not()
    {
        var room = Started();
        Assert.All(Host(room).Players, p => Assert.True(p.Role is not null));
        Assert.Null(View(room, "c1").Host);
        Assert.Equal(1, View(room, "c1").Game!.Players.Count(p => p.Role is not null && p.Id == View(room, "c1").You));
        Assert.DoesNotContain(Host(room).Players, p => p.Id == View(room, "host").You);
    }

    [Fact]
    public void Names_are_unique_and_the_room_is_limited()
    {
        var room = Create(players: 7);
        room.Join("Ivanna", "c1");
        Assert.Throws<GameRuleException>(() => room.Join(" ivanna ", "c2"));
        room.FillWithBots();
        Assert.Throws<GameRuleException>(() => room.Join("Late", "c3"));
    }

    [Fact]
    public void Player_comes_back_with_the_token()
    {
        var room = Create();
        var (id, token) = room.Join("Ivanna", "c1");
        room.Disconnect("c1");
        Assert.Single(room.Snapshots());
        Assert.Equal(id, room.Resume(token, "c2"));
        Assert.Equal(id, View(room, "c2").You);
        Assert.Throws<GameRuleException>(() => room.Resume("wrong", "c3"));
    }

    [Fact]
    public void Host_comes_back_with_the_token()
    {
        var room = new Room("1234", new GameSettings(7), _clock, new Random(1));
        var token = room.ConnectHost("h1");
        room.Disconnect("h1");
        Assert.Null(room.Resume(token, "h2"));
        Assert.Null(View(room, "h2").You);
    }

    [Fact]
    public void Late_disconnect_of_the_old_connection_is_ignored()
    {
        var room = Create();
        var (id, token) = room.Join("Ivanna", "c1");
        room.Resume(token, "c2");
        room.Disconnect("c1");
        Assert.Equal(id, View(room, "c2").You);
    }

    [Fact]
    public void Night_begins_when_everyone_has_seen_the_role()
    {
        var room = Create();
        var (first, _) = room.Join("Ivanna", "c1");
        var (second, _) = room.Join("Alex", "c2");
        room.FillWithBots();
        room.Start();
        room.Ready(first);
        Assert.Equal(Phase.RoleReveal, Host(room).Phase);
        room.Ready(second);
        Assert.Equal(Phase.Night, Host(room).Phase);
    }

    [Fact]
    public void Double_tap_does_not_skip_a_step()
    {
        var room = Started();
        room.Next(Phase.RoleReveal, null);
        room.Next(Phase.RoleReveal, null);
        Assert.Equal(Phase.Night, Host(room).Phase);
    }

    [Fact]
    public void Speech_lasts_one_minute_after_the_host_starts_it()
    {
        var room = Create(players: 7);
        for (var i = 1; i <= 7; i++) room.Join($"Player {i}", $"c{i}");
        room.Start();
        while (Host(room).Phase != Phase.Discussion) Next(room);
        var speaker = Host(room).SpeakerId;

        _clock.Wait(300);
        Assert.False(room.Tick());
        room.StartSpeech();
        _clock.Wait(20);
        Assert.False(room.Tick());
        Assert.Equal(40.0, View(room, "host").SecondsLeft);
        _clock.Wait(40);
        Assert.True(room.Tick());
        Assert.True(Host(room).SpeakerId != speaker);
        Assert.False(View(room, "host").TimerRunning);
    }

    [Fact]
    public void Bot_game_reaches_the_end_and_can_be_replayed()
    {
        var room = Started();
        for (var i = 0; i < 5000 && Host(room).Phase != Phase.Finished; i++)
        {
            if (Host(room).Phase == Phase.Discussion) room.StartSpeech();
            else if (i % 5 == 0) Next(room);
            _clock.Wait(4);
            room.Tick();
        }
        Assert.Equal(Phase.Finished, Host(room).Phase);

        room.PlayAgain();
        Assert.Null(View(room, "host").Host);
        room.Start();
        Assert.Equal(Phase.RoleReveal, Host(room).Phase);
    }
}
