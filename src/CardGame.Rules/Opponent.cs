using CardGameEngine;

namespace CardGame.Rules;

/// <summary>
/// A simple computer opponent. It tries moves on a copy of the match and keeps the one that leaves it best off,
/// expecting the other side to block well. It does not plan ahead or look at hidden cards.
/// </summary>
public static class Opponent
{
    /// <summary>The next move for a player the match is waiting for.</summary>
    public static GameAction Decide(Match match, int me)
    {
        if (match.State.PendingChoice is not null) return BestBlock(match, me);

        var best = new GameAction(me, "end");
        var bestScore = Score(match.State, me);
        foreach (var action in match.LegalActions(me).Where(a => a.Type == "play").Concat(Attacks(match, me)))
        {
            // Ending the turn wins ties, so a move has to improve something.
            var score = ScoreAfter(match, action, me);
            if (score > bestScore) (best, bestScore) = (action, score);
        }
        return best;
    }

    /// <summary>
    /// Everything at once, and a group built up by adding whichever creature helps most. Trying every
    /// possible group would be slow on a full board.
    /// </summary>
    private static IEnumerable<GameAction> Attacks(Match match, int me)
    {
        var ready = match.LegalActions(me).Where(a => a.Type == "attack" && a.Chosen.Count == 1).Select(a => a.Chosen[0].Id).ToList();
        if (ready.Count == 0) yield break;
        yield return Duel.AttackWith(me, ready);

        List<int> group = [];
        var groupScore = Score(match.State, me);
        while (ready.Count > 0)
        {
            var (id, score) = ready.Select(id => (id, ScoreAfter(match, Duel.AttackWith(me, [.. group, id]), me))).MaxBy(x => x.Item2);
            if (score <= groupScore) break;
            group.Add(id);
            ready.Remove(id);
            groupScore = score;
        }
        if (group.Count > 0) yield return Duel.AttackWith(me, group);
    }

    /// <summary>The best answer for the current attacker, assuming the attackers after it are not blocked.</summary>
    private static GameAction BestBlock(Match match, int me) =>
        match.State.PendingChoice!.Options.Select(option => GameAction.Choose(me, option)).Prepend(GameAction.Choose(me)).MaxBy(answer =>
        {
            var copy = match.Fork();
            copy.Submit(answer);
            while (copy.State.PendingChoice is { } later) copy.Submit(GameAction.Choose(later.Player));
            return Score(copy.State, me);
        })!;

    private static double ScoreAfter(Match match, GameAction action, int me)
    {
        var copy = match.Fork();
        if (!copy.Submit(action).Accepted) return double.NegativeInfinity;
        while (copy.State.PendingChoice is { } choice) copy.Submit(BestBlock(copy, choice.Player));
        return Score(copy.State, me);
    }

    private static double Score(GameState state, int me) => Worth(state, me) - 1.05 * Worth(state, 1 - me);

    private static double Worth(GameState state, int player)
    {
        var life = state.Players[player].Counters[Duel.Life];
        var lost = life <= 0 || state.Result is { Winners: [var winner] } && winner != player;
        return (lost ? -1000 : 0) + life
            + state.Zone("board", player).Sum(c => 1 + Duel.Printed(c).Power + Duel.Printed(c).Toughness)
            + 1.5 * state.Zone("hand", player).Count;
    }
}
