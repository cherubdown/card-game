using CardGameEngine;

namespace CardGame.Rules;

/// <summary>
/// A simple computer opponent. It tries each move on a copy of the match and keeps the one that leaves it best
/// off. Apart from adding up its attackers to see if they can win now, it does not plan ahead. Hidden cards do
/// not affect its choice.
/// </summary>
public static class Opponent
{
    /// <summary>The next move for a player the match is waiting for.</summary>
    public static GameAction Decide(Match match, int me)
    {
        var moves = match.LegalActions(me);

        // When the creatures that can still attack are enough to win, they all go for the player.
        var atPlayer = moves.Where(a => a.Type == "attack" && a.Target == Target.Player(1 - me)).ToList();
        if (atPlayer.Sum(a => Duel.Printed(match.State.Card(a.Card!.Value)).Power) >= match.State.Players[1 - me].Counters[Duel.Life])
            return atPlayer[0];

        var best = new GameAction(me, "end");
        var bestScore = Score(match.State, me);
        foreach (var action in moves.Where(a => a.Type != "end"))
        {
            // Ending the turn wins ties, so a move has to improve something.
            var copy = match.Fork();
            copy.Submit(action);
            var score = Score(copy.State, me);
            if (score > bestScore) (best, bestScore) = (action, score);
        }
        return best;
    }

    private static double Score(GameState state, int me) => Worth(state, me) - 1.05 * Worth(state, 1 - me);

    /// <summary>Life counts for half, so the computer fights creatures as well as racing for the player.</summary>
    private static double Worth(GameState state, int player)
    {
        var life = state.Players[player].Counters[Duel.Life];
        var lost = life <= 0 || state.Result is { Winners: [var winner] } && winner != player;
        return (lost ? -1000 : 0) + 0.5 * life
            + state.Zone("board", player).Sum(c => 1 + Duel.Printed(c).Power + Duel.ToughnessLeft(c))
            + 1.5 * state.Zone("hand", player).Count;
    }
}
