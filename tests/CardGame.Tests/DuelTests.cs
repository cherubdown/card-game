using CardGame.Rules;
using CardGameEngine;

namespace CardGame.Tests;

public class DuelTests
{
    private static Match Start(params string[] deck) => Match.Start(Duel.Game, [new("A", deck), new("B", deck)], 1);
    private static void EndTurn(Match match) => Assert.True(match.Submit(new(match.State.ActivePlayer, "end")).Accepted);

    private static CardInstance PlayFirst(Match match, string id, Target? target = null)
    {
        var player = match.State.ActivePlayer;
        var card = match.State.Zone("hand", player).First(c => c.Definition.Id == id);
        Assert.Null(match.Submit(new(player, "play", card.Id, target)).Refusal);
        return match.State.Card(card.Id);
    }

    [Fact]
    public void The_starter_deck_is_legal() => Assert.Empty(Cards.DeckRules.Check(Cards.StarterDeck, Cards.All));

    [Fact]
    public void The_second_player_starts_with_an_extra_card()
    {
        var match = Start([.. Cards.StarterDeck.ToCardIds()]);
        Assert.Equal(4 + 1, match.State.Zone("hand", 0).Count); // the extra one is the first turn's draw
        Assert.Equal(5, match.State.Zone("hand", 1).Count);
    }

    [Fact]
    public void Bots_finish_every_duel()
    {
        for (ulong seed = 0; seed < 20; seed++)
        {
            var match = Match.Start(Duel.Game, [new("A", Cards.StarterDeck.ToCardIds()), new("B", Cards.StarterDeck.ToCardIds())], seed);
            for (var i = 0; i < 1000 && match.State.Result is null; i++)
                Assert.Null(match.Submit(Duel.Bot.Decide(match, match.State.ActivePlayer)).Refusal);
            Assert.NotNull(match.State.Result);
        }
    }

    [Fact]
    public void Creatures_wait_a_turn_unless_swift()
    {
        var match = Start([.. Enumerable.Repeat("scout", 20)]);
        var scout = PlayFirst(match, "scout");
        Assert.Equal("This creature is not ready to attack.", match.Submit(new(0, "attack", scout.Id, Target.Player(1))).Refusal);
        EndTurn(match);
        EndTurn(match);
        Assert.True(match.Submit(new(0, "attack", scout.Id, Target.Player(1))).Accepted);
        Assert.Equal(19, match.State.Players[1].Counters["health"]);
        Assert.False(match.Submit(new(0, "attack", scout.Id, Target.Player(1))).Accepted);

        var swift = Start([.. Enumerable.Repeat("runner", 20)]);
        var runner = PlayFirst(swift, "runner");
        Assert.True(swift.Submit(new(0, "attack", runner.Id, Target.Player(1))).Accepted);
    }

    [Fact]
    public void Guard_blocks_and_creatures_trade_damage()
    {
        var match = Start([.. Enumerable.Range(0, 20).Select(i => i % 2 == 0 ? "runner" : "shieldbearer")]);
        EndTurn(match); EndTurn(match);
        EndTurn(match);
        var guard = PlayFirst(match, "shieldbearer"); // player 1 has 2 energy
        EndTurn(match);
        var runner = PlayFirst(match, "runner");

        Assert.Equal("A creature with Guard is in the way.", match.Submit(new(0, "attack", runner.Id, Target.Player(1))).Refusal);
        Assert.True(match.Submit(new(0, "attack", runner.Id, Target.Card(guard.Id))).Accepted);
        Assert.Equal(2, Duel.HealthLeft(match.State.Card(guard.Id)));
        Assert.Equal("discard", match.State.Card(runner.Id).Zone.Name);
    }

    [Fact]
    public void Spells_need_a_target_and_healing_stops_at_the_maximum()
    {
        var match = Start([.. Enumerable.Repeat("spark", 10), .. Enumerable.Repeat("mend", 10)]);
        var spark = match.State.Zone("hand", 0).First(c => c.Definition.Id == "spark");
        Assert.Equal("Pick a creature or player.", match.Submit(new(0, "play", spark.Id)).Refusal);
        PlayFirst(match, "spark", Target.Player(0));
        Assert.Equal(18, match.State.Players[0].Counters["health"]);
        EndTurn(match); EndTurn(match);
        PlayFirst(match, "mend", Target.Player(0));
        Assert.Equal(20, match.State.Players[0].Counters["health"]);
    }
}
