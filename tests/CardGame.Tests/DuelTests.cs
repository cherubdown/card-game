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
        Assert.Equal("Scout cannot attack this turn.", match.Submit(Duel.AttackWith(0, [scout])).Refusal);
        EndTurns(match, 2);
        Submit(match, Duel.AttackWith(0, [scout]));
        Assert.Equal(18, Life(match, 1));
        Assert.Equal("You already attacked this turn.", match.Submit(Duel.AttackWith(0, [scout])).Refusal);
    }

    [Fact]
    public void The_defender_picks_blocks_one_attacker_at_a_time()
    {
        var match = StartWith("scout");
        var first = Play(match, "scout");
        EndTurns(match, 1);
        var blocker = Play(match, "scout");
        EndTurns(match, 1);
        var second = Play(match, "scout");
        EndTurns(match, 2);
        Submit(match, Duel.AttackWith(0, [first, second]));

        Assert.Equal((1, "Block Scout?"), (match.State.PendingChoice!.Player, match.State.PendingChoice.Prompt));
        Assert.Equal([Target.Card(blocker)], match.State.PendingChoice.Options);
        Submit(match, GameAction.Choose(1, Target.Card(blocker)));

        // The only blocker is used up, so the fight happens without another question.
        Assert.Null(match.State.PendingChoice);
        Assert.Equal(("discard", "discard", "board"), (Zone(match, first), Zone(match, blocker), Zone(match, second)));
        Assert.Equal(18, Life(match, 1));
    }

    [Fact]
    public void Attackers_stay_tapped_and_cannot_block()
    {
        var match = StartWith("scout");
        var mine = Play(match, "scout");
        EndTurns(match, 1);
        var theirs = Play(match, "scout");
        EndTurns(match, 1);
        Submit(match, Duel.AttackWith(0, [mine]));
        Submit(match, GameAction.Choose(1));
        EndTurns(match, 1);
        Submit(match, Duel.AttackWith(1, [theirs]));
        Assert.Null(match.State.PendingChoice);
        Assert.Equal((18, 18), (Life(match, 0), Life(match, 1)));
    }

    [Fact]
    public void Damage_wears_off_at_the_next_turn()
    {
        var match = Start([.. Enumerable.Range(0, 30).Select(i => i % 2 == 0 ? "spark" : "shieldbearer")]);
        EndTurns(match, 2);
        var wall = Play(match, "shieldbearer");
        EndTurns(match, 2);
        Play(match, "spark", Target.Card(wall));
        Assert.Equal(2, Duel.ToughnessLeft(match.State.Card(wall)));
        EndTurns(match, 1);
        Assert.Equal(4, Duel.ToughnessLeft(match.State.Card(wall)));
        Play(match, "spark", Target.Card(wall));
        Play(match, "spark", Target.Card(wall));
        Assert.Equal("discard", Zone(match, wall));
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
                Submit(match, Opponent.Decide(match, match.State.PendingChoice?.Player ?? match.State.ActivePlayer));
            Assert.NotNull(match.State.Result);
            if (match.State.Result.Winners.Contains(0)) firstWins++;
        }
        Assert.InRange(firstWins, 1, 19);
    }

    [Fact]
    public void The_computer_takes_a_win_and_blocks_to_survive()
    {
        var match = StartWith("scout");
        var scout = Play(match, "scout");
        EndTurns(match, 1);
        Play(match, "scout");
        // Trade hits until player 1 has 2 life left, then let the computer finish and defend.
        while (Life(match, 1) > 2)
        {
            EndTurns(match, 1);
            Submit(match, Duel.AttackWith(0, [scout]));
            Submit(match, GameAction.Choose(1));
            EndTurns(match, 1);
        }
        EndTurns(match, 1);
        var attack = Opponent.Decide(match.Fork(), 0);
        Submit(match, Duel.AttackWith(0, [scout]));
        Assert.Single(Opponent.Decide(match, 1).Chosen);
        Assert.NotEqual("end", attack.Type);
    }
}
