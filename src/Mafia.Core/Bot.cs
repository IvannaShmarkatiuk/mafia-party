namespace Mafia.Core;

/// <summary>A simple computer player. It decides from its own GameView, so it cannot cheat.</summary>
public static class Bot
{
    public static NightAction? ChooseNightAction(GameView view, string me, Random random)
    {
        if (view.MyActions.Count == 0) return null;

        // The sheriff shoots a mafia member he has already found, otherwise he keeps checking.
        if (view.MyActions.Contains(ActionKind.Check))
        {
            if (KnownMafia(view) is { } found) return new NightAction(ActionKind.Kill, found);
            var checkedIds = view.Checks.Select(c => c.TargetId).ToHashSet();
            var fresh = Others(view, me).Where(id => !checkedIds.Contains(id)).ToList();
            return new NightAction(ActionKind.Check, Pick(fresh.Count > 0 ? fresh : Others(view, me), random));
        }

        var kind = view.MyActions[0];
        if (kind == ActionKind.Heal)
            return new NightAction(kind, Pick([.. Alive(view).Where(id => id != view.LastHealed)], random));
        if (kind == ActionKind.Block)
            return new NightAction(kind, Pick([.. Others(view, me).Where(id => id != view.AlibiId)], random));
        // Mafia bots support a teammate who has already chosen.
        if (view.MafiaChoices.Count > 0) return new NightAction(kind, view.MafiaChoices.Values.First());
        return new NightAction(kind, Pick(Others(view, me), random));
    }

    /// <summary>Bots mostly vote for one of today's suspects, otherwise their votes would always be scattered.</summary>
    public static string ChooseVote(GameView view, string me, IReadOnlyList<string> suspects, Random random)
    {
        if (KnownMafia(view) is { } found && found != view.AlibiId) return found;
        var others = Others(view, me).Where(id => id != view.AlibiId).ToList();
        var candidates = others.Intersect(suspects).ToList();
        return Pick(candidates.Count > 0 ? candidates : others, random);
    }

    private static string? KnownMafia(GameView view) =>
        view.Checks.Where(c => c.IsMafia).Select(c => c.TargetId).FirstOrDefault(id => Alive(view).Contains(id));

    private static IEnumerable<string> Alive(GameView view) => view.Players.Where(p => p.IsAlive).Select(p => p.Id);

    /// <summary>Living players except me and, for the mafia, my teammates.</summary>
    private static List<string> Others(GameView view, string me) =>
        [.. view.Players.Where(p => p.IsAlive && p.Id != me && p.Role is not (Role.Mafia or Role.Godfather)).Select(p => p.Id)];

    private static string Pick(IReadOnlyList<string> ids, Random random) => ids[random.Next(ids.Count)];
}
