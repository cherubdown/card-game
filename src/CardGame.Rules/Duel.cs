using CardGameEngine;

namespace CardGame.Rules;

/// <summary>
/// The rules of a two-player duel, a stripped-down Magic: play creatures and spells, attack once a turn,
/// let the defender block, and bring the other player from 20 life to 0. There are no mana cards.
/// </summary>
public static class Duel
{
    /// <summary>How much each player's mana grows per turn.</summary>
    public const int ManaPerTurn = 1;
    public const int StartingLife = 20, OpeningHand = 5, HandLimit = 10, BoardLimit = 7;

    // Counters, for reading a match. Players:
    public const string Life = "life", Mana = "mana";
    public static readonly string ManaPool = TurnResource.PoolCounterOf(Mana);
    private const string HasAttacked = "has-attacked";
    // Creatures. "Sick" ones arrived this turn. "Attacking" is 1 while attacking and 2 once the defender has
    // decided on a block. "Blocking" holds the attacker's card id.
    public const string Damage = "damage", Tapped = "tapped", Sick = "sick", Attacking = "attacking", Blocking = "blocking";

    public static GameDefinition Game { get; } = new GameBuilder("duel", Cards.All)
        .PlayerZone("deck", ZoneVisibility.Nobody)
        .PlayerZone("hand", ZoneVisibility.Owner, HandLimit)
        .PlayerZone("board", ZoneVisibility.Everyone, BoardLimit)
        .PlayerZone("discard", ZoneVisibility.Everyone)
        .TurnResource(Mana, ManaPerTurn)
        .Phase("main", StartTurn)
        .Setup(Setup)
        .Action("play", new ActionDefinition { Candidates = PlayCandidates, Refuse = RefusePlay, Perform = Play })
        .Action("attack", new ActionDefinition { Candidates = AttackCandidates, Refuse = RefuseAttack, Perform = Attack })
        .Action("end", new ActionDefinition
        {
            Candidates = (_, player) => [new GameAction(player, "end")],
            Refuse = (_, _) => null,
            Perform = (game, _) => game.EndTurn(),
        })
        .Effect("draw", (game, call) => { for (var i = 0; i < call.Amount; i++) Draw(game, call.Player); })
        .Effect("damage", (game, call) => Hurt(game, call.Target!.Value, call.Amount))
        .Effect("gain-life", (game, call) => game.Add(game.State.Players[call.Player], Life, call.Amount))
        .Effect("ask-blocks", AskForNextBlock)
        .Effect("block", Block)
        .Effect("combat", Combat)
        .Effect("die", (game, call) =>
        {
            if (game.State.Card(call.Source!.Value) is { Zone.Name: "board" } card) game.Move(card, "discard", card.Owner, toTop: true);
        })
        .On<CardCounterChanged>((game, e) =>
        {
            if (e.Counter == Damage && ToughnessLeft(game.State.Card(e.Card)) <= 0)
                game.Queue(new EffectCall("die", game.State.ActivePlayer, e.Card));
        })
        .EndsWhen(Winner)
        .Build();

    /// <summary>A new match in which both players use the starter deck. Player 0 goes first.</summary>
    public static Match MirrorMatch(string first, string second, ulong seed) => Match.Start(Game,
        [new(first, Cards.StarterDeck.ToCardIds()), new(second, Cards.StarterDeck.ToCardIds())], seed);

    /// <summary>An attack with several creatures at once.</summary>
    public static GameAction AttackWith(int player, IEnumerable<int> creatures) =>
        new(player, "attack") { Chosen = [.. creatures.Select(Target.Card)] };

    public static GameCard Printed(CardInstance card) => (GameCard)card.Definition;
    public static int ToughnessLeft(CardInstance card) => Printed(card).Toughness - card.Counters[Damage];
    public static bool CanAttack(CardInstance card) => card.Counters[Tapped] == 0 && card.Counters[Sick] == 0;

    // ---- Setup and turns ----

    private static void Setup(RuleContext game, IReadOnlyList<PlayerSetup> players)
    {
        for (var p = 0; p < players.Count; p++)
        {
            game.Set(game.State.Players[p], Life, StartingLife);
            foreach (var id in players[p].Deck) game.Create(id, "deck", p);
            game.Shuffle("deck", p);
            for (var i = 0; i < OpeningHand; i++) Draw(game, p);
        }
    }

    private static void StartTurn(RuleContext game)
    {
        var player = game.State.Players[game.State.ActivePlayer];
        game.Set(player, HasAttacked, 0);
        foreach (var other in game.State.Players)
            foreach (var card in game.State.Zone("board", other.Index)) game.Set(card, Damage, 0); // damage wears off each turn
        foreach (var card in game.State.Zone("board", player.Index))
        {
            game.Set(card, Tapped, 0);
            game.Set(card, Sick, 0);
        }
        if (game.State.Turn > 1) game.Queue(new EffectCall("draw", player.Index, Amount: 1)); // going first costs a draw
    }

    private static void Draw(RuleContext game, int player)
    {
        // A full hand discards the drawn card, and drawing from an empty deck loses the duel.
        var to = game.HasRoom("hand", player) ? "hand" : "discard";
        if (game.MoveTop(new("deck", player), new(to, player)) is null)
            game.EndGame(GameResult.Win(1 - player, "The other player ran out of cards."));
    }

    private static GameResult? Winner(GameState state)
    {
        var alive = state.Players.Where(p => p.Counters[Life] > 0).ToList();
        return alive.Count switch
        {
            2 => null,
            1 => GameResult.Win(alive[0].Index, "The other player ran out of life."),
            _ => GameResult.Draw("Both players ran out of life."),
        };
    }

    // ---- Playing cards ----

    private static IEnumerable<GameAction> PlayCandidates(GameState state, int player) =>
        from card in state.Zone("hand", player)
        from target in Printed(card).Spell is { NeedsTarget: true } ? AllTargets(state).Cast<Target?>() : [null]
        select new GameAction(player, "play", card.Id, target);

    private static IEnumerable<Target> AllTargets(GameState state) =>
        state.Players.SelectMany(p => state.Zone("board", p.Index).Select(c => Target.Card(c.Id)).Append(Target.Player(p.Index)));

    private static string? RefusePlay(GameState state, GameAction action)
    {
        if (state.Zone("hand", action.Player).FirstOrDefault(c => c.Id == action.Card) is not { } instance) return "Play a card from your hand.";
        var card = Printed(instance);
        if (card.Cost > state.Players[action.Player].Counters[Mana]) return "You do not have enough mana.";
        if (card.Kind == CardKind.Creature && state.Zone("board", action.Player).Count >= BoardLimit) return "Your board is full.";
        if (card.Spell is { NeedsTarget: true })
            return action.Target is { } target && AllTargets(state).Contains(target) ? null : "Pick a creature or player.";
        return action.Target is null ? null : "This card does not take a target.";
    }

    private static void Play(RuleContext game, GameAction action)
    {
        var instance = game.State.Card(action.Card!.Value);
        var card = Printed(instance);
        game.Pay(game.State.Players[action.Player], Mana, card.Cost);
        game.Move(instance, card.Kind == CardKind.Creature ? "board" : "discard", action.Player, toTop: card.Kind == CardKind.Spell);
        if (card.Kind == CardKind.Creature) game.Set(instance, Sick, 1);
        if (card.Spell is { } spell) game.Queue(new EffectCall(spell.Effect, action.Player, instance.Id, action.Target, spell.Amount));
    }

    // ---- Combat ----

    /// <summary>Attacking with each creature alone, and with everything. Any other group is legal too.</summary>
    private static IEnumerable<GameAction> AttackCandidates(GameState state, int player)
    {
        var ready = state.Zone("board", player).Where(CanAttack).Select(c => c.Id).ToList();
        foreach (var id in ready) yield return AttackWith(player, [id]);
        if (ready.Count > 1) yield return AttackWith(player, ready);
    }

    private static string? RefuseAttack(GameState state, GameAction action)
    {
        if (state.Players[action.Player].Counters[HasAttacked] > 0) return "You already attacked this turn.";
        if (action.Chosen.Count == 0 || action.Chosen.Distinct().Count() != action.Chosen.Count) return "Pick the creatures to attack with.";
        var mine = state.Zone("board", action.Player);
        foreach (var chosen in action.Chosen)
        {
            if (mine.FirstOrDefault(c => Target.Card(c.Id) == chosen) is not { } card) return "Attack with creatures on your board.";
            if (!CanAttack(card)) return $"{card.Definition.Name} cannot attack this turn.";
        }
        return null;
    }

    private static void Attack(RuleContext game, GameAction action)
    {
        game.Set(game.State.Players[action.Player], HasAttacked, 1);
        foreach (var chosen in action.Chosen)
        {
            var card = game.State.Card(chosen.Id);
            game.Set(card, Tapped, 1);
            game.Set(card, Attacking, 1);
            game.Note(new GameNote("attack", action.Player, card.Id));
        }
        game.Queue(new EffectCall("ask-blocks", 1 - action.Player));
    }

    /// <summary>Asks the defender about one attacker at a time, then fights. Each attacker takes one blocker at most.</summary>
    private static void AskForNextBlock(RuleContext game, EffectCall call)
    {
        var defender = call.Player;
        var next = game.State.Zone("board", 1 - defender).FirstOrDefault(c => c.Counters[Attacking] == 1);
        var blockers = game.State.Zone("board", defender).Where(c => c.Counters[Tapped] == 0 && c.Counters[Blocking] == 0).ToList();
        if (next is null || blockers.Count == 0)
        {
            game.Queue(new EffectCall("combat", 1 - defender));
            return;
        }
        game.Set(next, Attacking, 2);
        game.Choose(defender, $"Block {next.Definition.Name}?", [.. blockers.Select(c => Target.Card(c.Id))], 0, 1,
            new EffectCall("block", defender, next.Id));
    }

    private static void Block(RuleContext game, EffectCall call)
    {
        if (call.Chosen is [var blocker])
        {
            game.Set(game.State.Card(blocker.Id), Blocking, call.Source!.Value);
            game.Note(new GameNote("block", call.Player, blocker.Id, Target.Card(call.Source.Value)));
        }
        game.Queue(new EffectCall("ask-blocks", call.Player));
    }

    /// <summary>All creatures strike at the same time. The dead leave the board afterwards.</summary>
    private static void Combat(RuleContext game, EffectCall call)
    {
        var attackers = game.State.Zone("board", call.Player).Where(c => c.Counters[Attacking] > 0).ToList();
        var blockers = game.State.Zone("board", 1 - call.Player).Where(c => c.Counters[Blocking] > 0).ToList();
        foreach (var attacker in attackers)
        {
            game.Set(attacker, Attacking, 0);
            if (blockers.FirstOrDefault(b => b.Counters[Blocking] == attacker.Id) is { } blocker)
            {
                Hurt(game, Target.Card(blocker.Id), Printed(attacker).Power);
                Hurt(game, Target.Card(attacker.Id), Printed(blocker).Power);
            }
            else Hurt(game, Target.Player(1 - call.Player), Printed(attacker).Power);
        }
        foreach (var blocker in blockers) game.Set(blocker, Blocking, 0);
    }

    private static void Hurt(RuleContext game, Target target, int amount)
    {
        if (target.Kind == TargetKind.Player) game.Add(game.State.Players[target.Id], Life, -amount);
        else if (game.State.Card(target.Id) is { Zone.Name: "board" } card) game.Add(card, Damage, amount);
    }
}
