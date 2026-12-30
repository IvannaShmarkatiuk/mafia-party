using Mafia.Core;

// Plays many bot-only games to find crashes, endless games and balance problems.
var count = args.Length > 0 ? int.Parse(args[0]) : 10_000;
var random = new Random(42);

foreach (var players in new[] { 7, 10, 16 })
{
    var roles = RoleDeck.Build(players, new GameSettings(players, SerialKiller: players > 7));
    var ids = Enumerable.Range(1, players).Select(i => $"bot{i}").ToArray();
    var wins = new Dictionary<Winner, int>();
    var rounds = 0;

    for (var i = 0; i < count; i++)
    {
        var game = Game.Deal(ids, roles, random);
        while (game.Phase != Phase.Finished)
        {
            if (game.Round > 200) throw new InvalidOperationException("The game does not end.");
            Play(game);
        }
        wins[game.Winner] = wins.GetValueOrDefault(game.Winner) + 1;
        rounds += game.Round;
    }

    Console.WriteLine($"{players} players, {count} games, {(double)rounds / count:F1} rounds on average");
    foreach (var (winner, n) in wins.OrderByDescending(w => w.Value))
        Console.WriteLine($"  {winner,-12} {100.0 * n / count,5:F1}%");
}

void Play(Game game)
{
    var phase = game.Phase;
    var alive = game.Players.Where(p => p.IsAlive).Select(p => p.Id).ToArray();
    var suspects = random.GetItems(alive, 2);

    foreach (var id in alive)
    {
        if (game.Phase != phase) return;
        var view = game.ViewFor(id);
        if (phase == Phase.Night && Bot.ChooseNightAction(view, id, random) is { } action) game.Act(id, action.Kind, action.TargetId);
        if (phase == Phase.Voting) game.Vote(id, Bot.ChooseVote(view, id, suspects, random));
    }
    if (game.Phase == phase) game.Advance();
}
