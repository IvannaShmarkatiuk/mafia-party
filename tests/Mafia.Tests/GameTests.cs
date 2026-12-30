using Mafia.Core;
using Xunit;

namespace Mafia.Tests;

public class GameTests
{
    /// <summary>A game at the start of the first night. Every player's id is "role" or "town1", "town2"...</summary>
    private static Game Night()
    {
        var game = Create(
            ("godfather", Role.Godfather), ("mafia", Role.Mafia), ("sheriff", Role.Sheriff), ("doctor", Role.Doctor),
            ("courtesan", Role.Courtesan), ("killer", Role.SerialKiller), ("fool", Role.Fool), ("immortal", Role.Immortal),
            ("town1", Role.Townsfolk), ("town2", Role.Townsfolk));
        game.Advance();
        return game;
    }

    private static Game Create(params (string Id, Role Role)[] players) => new(players.Select(p => new Player(p.Id, p.Role)));

    private static bool IsAlive(Game game, string id) => game.Players.Single(p => p.Id == id).IsAlive;

    private static void SkipTo(Game game, Phase phase)
    {
        do game.Advance(); while (game.Phase != phase);
    }

    /// <summary>Plays the whole night: wakes the roles one by one, and each does what is listed here.</summary>
    private static void PlayNight(Game game, params (string Id, ActionKind Kind, string Target)[] actions)
    {
        while (game.Phase == Phase.Night)
        {
            foreach (var (id, kind, target) in actions.Where(a => game.ViewFor(a.Id).MyActions.Count > 0))
                game.Act(id, kind, target);
            game.Advance();
        }
    }

    private static void WakeUp(Game game, Role role)
    {
        while (game.AwakeRole != role) game.Advance();
    }

    [Fact]
    public void Host_wakes_the_roles_one_by_one()
    {
        var game = Create(("m", Role.Mafia), ("d", Role.Doctor), ("a", Role.Townsfolk), ("b", Role.Townsfolk));
        game.Advance();
        Assert.Equal(Role.Mafia, game.AwakeRole);
        Assert.Throws<GameRuleException>(() => game.Act("d", ActionKind.Heal, "a"));
        game.Act("m", ActionKind.Kill, "a");

        game.Advance();
        Assert.Equal(Role.Doctor, game.AwakeRole);
        Assert.Throws<GameRuleException>(() => game.Act("m", ActionKind.Kill, "b"));
        game.Act("d", ActionKind.Heal, "b");

        game.Advance();
        Assert.Equal(Phase.Morning, game.Phase);
        Assert.False(IsAlive(game, "a"));
    }

    [Fact]
    public void Godfather_wakes_up_together_with_the_mafia()
    {
        var game = Night();
        Assert.NotEmpty(game.ViewFor("mafia").MyActions);
        Assert.NotEmpty(game.ViewFor("godfather").MyActions);
        Assert.Empty(game.ViewFor("sheriff").MyActions);
    }

    [Fact]
    public void Dead_role_is_still_called()
    {
        var game = Night();
        PlayNight(game, ("killer", ActionKind.Kill, "doctor"));
        SkipTo(game, Phase.Night);
        WakeUp(game, Role.Doctor);
        Assert.Empty(game.ViewForHost().WaitingFor);
    }

    [Fact]
    public void Courtesan_saves_her_guest()
    {
        var game = Night();
        PlayNight(game, ("killer", ActionKind.Kill, "town1"), ("courtesan", ActionKind.Block, "town1"));
        Assert.True(IsAlive(game, "town1"));
        Assert.Equal(Outcome.SavedByCourtesan, game.ViewForHost().Nights.Single(e => e.ActorId == "killer").Outcome);
    }

    [Fact]
    public void Doctor_saves_the_target()
    {
        var game = Night();
        PlayNight(game, ("killer", ActionKind.Kill, "town1"), ("doctor", ActionKind.Heal, "town1"));
        Assert.True(IsAlive(game, "town1"));
    }

    [Fact]
    public void Doctor_cannot_heal_the_same_player_twice_in_a_row()
    {
        var game = Night();
        PlayNight(game, ("doctor", ActionKind.Heal, "town1"));
        SkipTo(game, Phase.Night);
        WakeUp(game, Role.Doctor);
        Assert.Throws<GameRuleException>(() => game.Act("doctor", ActionKind.Heal, "town1"));
        game.Act("doctor", ActionKind.Heal, "town2");
    }

    [Fact]
    public void Courtesan_blocks_the_night_action()
    {
        var game = Night();
        PlayNight(game, ("killer", ActionKind.Kill, "town1"), ("courtesan", ActionKind.Block, "killer"));
        Assert.True(IsAlive(game, "town1"));
    }

    [Fact]
    public void Godfather_decides_for_the_mafia()
    {
        var game = Night();
        PlayNight(game, ("mafia", ActionKind.Kill, "town1"), ("godfather", ActionKind.Kill, "town2"));
        Assert.True(IsAlive(game, "town1"));
        Assert.False(IsAlive(game, "town2"));
    }

    [Fact]
    public void Mafia_acts_without_a_blocked_godfather()
    {
        var game = Night();
        PlayNight(game,
            ("mafia", ActionKind.Kill, "town1"),
            ("godfather", ActionKind.Kill, "town2"),
            ("courtesan", ActionKind.Block, "godfather"));
        Assert.False(IsAlive(game, "town1"));
        Assert.True(IsAlive(game, "town2"));
    }

    [Fact]
    public void Immortal_survives_the_mafia()
    {
        var game = Night();
        PlayNight(game, ("mafia", ActionKind.Kill, "immortal"));
        Assert.True(IsAlive(game, "immortal"));
    }

    [Fact]
    public void Immortal_does_not_survive_the_serial_killer()
    {
        var game = Night();
        PlayNight(game, ("killer", ActionKind.Kill, "immortal"));
        Assert.False(IsAlive(game, "immortal"));
    }

    [Fact]
    public void Sheriff_finds_mafia_but_not_the_godfather()
    {
        var game = Night();
        PlayNight(game, ("sheriff", ActionKind.Check, "mafia"));
        SkipTo(game, Phase.Night);
        PlayNight(game, ("sheriff", ActionKind.Check, "godfather"));

        var checks = game.ViewFor("sheriff").Checks;
        Assert.True(checks[0].IsMafia);
        Assert.False(checks[1].IsMafia);
        Assert.Empty(game.ViewFor("mafia").Checks);
    }

    [Fact]
    public void Sheriff_learns_the_answer_at_once_and_only_one_per_night()
    {
        var game = Night();
        WakeUp(game, Role.Sheriff);
        game.Act("sheriff", ActionKind.Check, "mafia");
        Assert.True(Assert.Single(game.ViewFor("sheriff").Checks).IsMafia);
        Assert.Throws<GameRuleException>(() => game.Act("sheriff", ActionKind.Check, "killer"));
        Assert.Throws<GameRuleException>(() => game.Act("sheriff", ActionKind.Kill, "killer"));
    }

    [Fact]
    public void Courtesan_stops_the_sheriffs_shot_but_not_the_check()
    {
        var game = Night();
        PlayNight(game, ("sheriff", ActionKind.Check, "mafia"), ("courtesan", ActionKind.Block, "sheriff"));
        Assert.Single(game.ViewFor("sheriff").Checks);

        SkipTo(game, Phase.Night);
        PlayNight(game, ("courtesan", ActionKind.Block, "town1"));
        SkipTo(game, Phase.Night);
        PlayNight(game, ("sheriff", ActionKind.Kill, "mafia"), ("courtesan", ActionKind.Block, "sheriff"));
        Assert.True(IsAlive(game, "mafia"));
    }

    [Fact]
    public void Sheriff_can_shoot()
    {
        var game = Night();
        PlayNight(game, ("sheriff", ActionKind.Kill, "mafia"));
        Assert.False(IsAlive(game, "mafia"));
    }

    [Fact]
    public void Role_cannot_use_another_roles_action()
    {
        var game = Night();
        Assert.Throws<GameRuleException>(() => game.Act("doctor", ActionKind.Kill, "town1"));
        Assert.Throws<GameRuleException>(() => game.Act("town1", ActionKind.Kill, "town2"));
    }

    [Fact]
    public void Other_players_roles_are_hidden()
    {
        var game = Night();
        PlayNight(game, ("killer", ActionKind.Kill, "town2"));
        Assert.All(game.ViewFor("town1").Players.Where(p => p.Id != "town1"), p => Assert.Null(p.Role));

        var mafia = game.ViewFor("mafia").Players;
        Assert.Equal(Role.Godfather, mafia.Single(p => p.Id == "godfather").Role);
        Assert.Null(mafia.Single(p => p.Id == "sheriff").Role);
    }

    [Fact]
    public void Mafia_choices_are_visible_only_to_the_mafia()
    {
        var game = Night();
        game.Act("mafia", ActionKind.Kill, "town1");
        Assert.Equal("town1", game.ViewFor("godfather").MafiaChoices["mafia"]);
        Assert.Empty(game.ViewFor("sheriff").MafiaChoices);
    }

    [Fact]
    public void Host_gets_the_exact_story_of_the_night()
    {
        var game = Night();
        PlayNight(game,
            ("mafia", ActionKind.Kill, "town2"),
            ("godfather", ActionKind.Kill, "immortal"),
            ("killer", ActionKind.Kill, "town1"),
            ("doctor", ActionKind.Heal, "town1"),
            ("sheriff", ActionKind.Check, "mafia"),
            ("courtesan", ActionKind.Block, "sheriff"));

        var night = game.ViewForHost().Nights.ToDictionary(e => e.ActorId, e => e.Outcome);
        Assert.Equal(Outcome.Overruled, night["mafia"]);
        Assert.Equal(Outcome.Immortal, night["godfather"]);
        Assert.Equal(Outcome.SavedByDoctor, night["killer"]);
        Assert.Equal(Outcome.IsMafia, night["sheriff"]);
        Assert.Empty(game.ViewFor("town1").KilledLastNight);
    }

    [Fact]
    public void Every_living_player_speaks_once()
    {
        var game = Night();
        PlayNight(game, ("killer", ActionKind.Kill, "mafia"));
        game.Advance();
        var speakers = new List<string>();
        while (game.Phase == Phase.Discussion)
        {
            speakers.Add(game.SpeakerId!);
            game.EndSpeech(game.SpeakerId!);
        }
        Assert.Equal(9, speakers.Distinct().Count());
        Assert.Equal(9, speakers.Count);
        Assert.DoesNotContain("mafia", speakers);
    }

    [Fact]
    public void Only_the_speaker_can_end_the_speech()
    {
        var game = Night();
        SkipTo(game, Phase.Discussion);
        Assert.Throws<GameRuleException>(() => game.EndSpeech("town2"));
    }

    [Fact]
    public void Tied_vote_exiles_nobody()
    {
        var game = Night();
        SkipTo(game, Phase.Voting);
        game.Vote("town1", "mafia");
        game.Vote("mafia", "town1");
        game.Advance();
        Assert.Equal(Phase.Evening, game.Phase);
        Assert.Null(game.ViewFor("town1").VotedOut);
    }

    [Fact]
    public void Fool_wins_when_voted_out()
    {
        var game = Night();
        SkipTo(game, Phase.Voting);
        game.Vote("town1", "fool");
        game.Advance();
        Assert.Equal(Winner.Fool, game.Winner);
    }

    [Fact]
    public void Fool_does_not_win_when_killed_at_night()
    {
        var game = Night();
        PlayNight(game, ("killer", ActionKind.Kill, "fool"));
        Assert.Equal(Winner.None, game.Winner);
    }

    [Fact]
    public void Town_wins_when_all_killers_are_out()
    {
        var game = Create(("m", Role.Mafia), ("a", Role.Townsfolk), ("b", Role.Townsfolk), ("c", Role.Townsfolk));
        SkipTo(game, Phase.Voting);
        game.Vote("a", "m");
        game.Advance();
        Assert.Equal(Winner.Town, game.Winner);
    }

    [Fact]
    public void Mafia_wins_at_parity()
    {
        var game = Create(("m", Role.Mafia), ("a", Role.Townsfolk), ("b", Role.Townsfolk), ("c", Role.Townsfolk));
        game.Advance();
        PlayNight(game, ("m", ActionKind.Kill, "a"));
        SkipTo(game, Phase.Voting);
        game.Vote("m", "b");
        game.Advance();
        Assert.Equal(Winner.Mafia, game.Winner);
    }

    [Fact]
    public void Host_can_end_the_game_at_any_moment()
    {
        var game = Night();
        game.Act("mafia", ActionKind.Kill, "town1");
        game.Stop();
        Assert.Equal(Phase.Finished, game.Phase);
        Assert.Equal(Winner.None, game.Winner);
        Assert.True(IsAlive(game, "town1"));
        Assert.All(game.ViewFor("town1").Players, p => Assert.NotNull(p.Role));
        Assert.Throws<GameRuleException>(() => game.Stop());
    }

    [Fact]
    public void Deck_rejects_more_roles_than_players() =>
        Assert.Throws<GameRuleException>(() => RoleDeck.Build(5, new GameSettings()));

    [Fact]
    public void Courtesan_cannot_block_the_same_player_twice_in_a_row()
    {
        var game = Night();
        PlayNight(game, ("courtesan", ActionKind.Block, "killer"));
        SkipTo(game, Phase.Night);
        WakeUp(game, Role.Courtesan);
        Assert.Throws<GameRuleException>(() => game.Act("courtesan", ActionKind.Block, "killer"));
        game.Act("courtesan", ActionKind.Block, "mafia");
    }

    [Fact]
    public void Players_with_alibis_cannot_be_voted_out()
    {
        var game = Night();
        PlayNight(game, ("courtesan", ActionKind.Block, "mafia"));
        SkipTo(game, Phase.Voting);
        Assert.Throws<GameRuleException>(() => game.Vote("town1", "mafia"));
        game.Vote("town1", "killer");
    }

    [Fact]
    public void Courtesan_is_killed_and_chosen_player_dies_with_her()
    {
        var game = Night();
        PlayNight(game, ("courtesan", ActionKind.Block, "town1"), ("killer", ActionKind.Kill, "courtesan"));
        Assert.False(IsAlive(game, "courtesan"));
        Assert.False(IsAlive(game, "town1"));
    }

}
