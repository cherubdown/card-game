using CardGame.Rules;
using CardGameEngine;

namespace CardGame.Tests;

public class DuelTests
{
    private static Match Start(params string[] deck) => Match.Start(Duel.Game, [new("A", deck), new("B", deck)], 1);
    private static Match StartWith(string onlyCard) => Start([.. Enumerable.Repeat(onlyCard, 30)]);
    private static void Submit(Match match, GameAction action) => Assert.Null(match.Submit(action).Refusal);
    private static void EndTurns(Match match, int turns) { for (var i = 0; i < turns; i++) Submit(match, new(match.State.ActivePlayer, "end")); }
    private static int Life(Match match, int player) => match.State.Players[player].Counters[Duel.Life];
    private static string Zone(Match match, int card) => match.State.Card(card).Zone.Name;

    private static int Play(Match match, string id, Target? target = null)
    {
        var player = match.State.ActivePlayer;
        var card = match.State.Zone("hand", player).First(c => c.Definition.Id == id).Id;
        Submit(match, new(player, "play", card, target));
        return card;
    }

    [Fact]
    public void The_starter_deck_is_legal() => Assert.Empty(Cards.DeckRules.Check(Cards.StarterDeck, Cards.All));

    [Fact]
    public void Both_players_get_one_more_mana_each_turn()
    {
        var match = StartWith("dragon");
        for (var turn = 0; turn < 10; turn++)
        {
            Assert.Equal(turn / 2 + 1, match.State.Players[turn % 2].Counters[Duel.Mana]);
            EndTurns(match, 1);
        }
    }

    [Fact]
    public void Going_first_costs_a_draw()
    {
        var match = StartWith("scout");
        Assert.Equal(5, match.State.Zone("hand", 0).Count);
        EndTurns(match, 1);
        Assert.Equal(6, match.State.Zone("hand", 1).Count);
    }

    [Fact]
    public void A_creature_waits_a_turn_then_attacks_once()
    {
        var match = StartWith("scout");
        var scout = Play(match, "scout");
        Assert.Equal("Scout cannot attack this turn.", match.Submit(Duel.AttackWith(0, scout, Target.Player(1))).Refusal);
        EndTurns(match, 2);
        Submit(match, Duel.AttackWith(0, scout, Target.Player(1)));
        Assert.Equal(18, Life(match, 1));
        Assert.Equal("Scout cannot attack this turn.", match.Submit(Duel.AttackWith(0, scout, Target.Player(1))).Refusal);
        EndTurns(match, 2);
        Submit(match, Duel.AttackWith(0, scout, Target.Player(1)));
        Assert.Equal(16, Life(match, 1));
    }

    [Fact]
    public void Each_attacker_picks_any_enemy_creature_or_the_player()
    {
        var match = StartWith("scout");
        var first = Play(match, "scout");
        EndTurns(match, 1);
        var enemy = Play(match, "scout");
        EndTurns(match, 1);
        var second = Play(match, "scout");
        EndTurns(match, 1);
        var otherEnemy = Play(match, "scout");
        EndTurns(match, 1);

        Assert.Equal([Target.Card(enemy), Target.Card(otherEnemy), Target.Player(1)],
            match.LegalActions(0).Where(a => a.Type == "attack" && a.Card == first).Select(a => a.Target!.Value));
        foreach (var target in new Target?[] { Target.Player(0), Target.Card(second), null })
            Assert.Equal("Attack an enemy creature or the enemy player.", match.Submit(new(0, "attack", first, target)).Refusal);

        Submit(match, Duel.AttackWith(0, first, Target.Card(otherEnemy)));
        Assert.Equal(("discard", "discard", "board"), (Zone(match, first), Zone(match, otherEnemy), Zone(match, enemy)));
        Submit(match, Duel.AttackWith(0, second, Target.Player(1)));
        Assert.Equal((20, 18), (Life(match, 0), Life(match, 1)));
    }

    [Fact]
    public void Both_creatures_take_damage_and_keep_it_in_later_turns()
    {
        var match = StartWith("shieldbearer");
        EndTurns(match, 2);
        var mine = Play(match, "shieldbearer");
        EndTurns(match, 1);
        var theirs = Play(match, "shieldbearer");
        EndTurns(match, 1);
        for (var hits = 1; hits <= 3; hits++)
        {
            Submit(match, Duel.AttackWith(0, mine, Target.Card(theirs)));
            EndTurns(match, 2);
            Assert.Equal((4 - hits, 4 - hits), (Duel.ToughnessLeft(match.State.Card(mine)), Duel.ToughnessLeft(match.State.Card(theirs))));
        }
        Submit(match, Duel.AttackWith(0, mine, Target.Card(theirs)));
        Assert.Equal(("discard", "discard"), (Zone(match, mine), Zone(match, theirs)));
        Assert.Equal((20, 20), (Life(match, 0), Life(match, 1)));
    }

    [Fact]
    public void Spells_do_what_they_say()
    {
        var match = StartWith("spark");
        Assert.Equal("Pick a creature or player.", match.Submit(new(0, "play", match.State.Zone("hand", 0)[0].Id)).Refusal);
        Play(match, "spark", Target.Player(1));
        Assert.Equal(18, Life(match, 1));

        match = StartWith("mend");
        EndTurns(match, 2);
        Play(match, "mend");
        Assert.Equal(25, Life(match, 0));

        match = StartWith("insight");
        EndTurns(match, 4);
        Play(match, "insight");
        Assert.Equal(5 + 2 - 1 + 2, match.State.Zone("hand", 0).Count);
    }

    [Fact]
    public void Drawing_from_an_empty_deck_loses()
    {
        var match = Start([.. Enumerable.Repeat("dragon", 5)]);
        EndTurns(match, 1);
        Assert.Equal([0], match.State.Result!.Winners);
    }

    [Fact]
    public void The_computer_can_play_both_sides_to_the_end()
    {
        var firstWins = 0;
        for (ulong seed = 0; seed < 20; seed++)
        {
            var match = Duel.MirrorMatch("A", "B", seed);
            for (var i = 0; i < 1000 && match.State.Result is null; i++)
                Submit(match, Opponent.Decide(match, match.State.ActivePlayer));
            Assert.NotNull(match.State.Result);
            if (match.State.Result.Winners.Contains(0)) firstWins++;
        }
        Assert.InRange(firstWins, 1, 19);
    }

    [Fact]
    public void The_computer_makes_good_trades_but_takes_a_win_first()
    {
        var match = Start([.. Enumerable.Range(0, 30).Select(i => i % 2 == 0 ? "scout" : "wolf")]);
        EndTurns(match, 4);
        var wolf = Play(match, "wolf");
        EndTurns(match, 1);
        var scout = Play(match, "scout");
        EndTurns(match, 1);
        Assert.Equal(Target.Card(scout), FirstAttack(match).Target);

        while (Life(match, 1) > 3)
        {
            Submit(match, Duel.AttackWith(0, wolf, Target.Player(1)));
            EndTurns(match, 2);
        }
        Assert.Equal(Target.Player(1), FirstAttack(match).Target);
    }

    /// <summary>The first attack the computer makes this turn, tried on a copy of the match.</summary>
    private static GameAction FirstAttack(Match match)
    {
        var copy = match.Fork();
        while (true)
        {
            var move = Opponent.Decide(copy, copy.State.ActivePlayer);
            if (move.Type == "attack") return move;
            Assert.NotEqual("end", move.Type);
            Submit(copy, move);
        }
    }
}
