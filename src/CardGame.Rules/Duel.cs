using CardGameEngine;

namespace CardGame.Rules;

/// <summary>
/// The rules of a two-player duel: play creatures and spells, attack with each creature once a turn, and bring
/// the other player from 20 life to 0. Attackers pick their own target, there is no blocking, and damage to
/// creatures never wears off. There are no mana cards.
/// </summary>
public static class Duel
{
    /// <summary>How much each player's mana grows per turn.</summary>
    public const int ManaPerTurn = 1;
    public const int StartingLife = 20, OpeningHand = 5, HandLimit = 10, BoardLimit = 7;

    // Counters, for reading a match. Players:
    public const string Life = "life", Mana = "mana";
    public static readonly string ManaPool = TurnResource.PoolCounterOf(Mana);
    // Creatures. "Sick" ones arrived this turn, and "attacked" ones have used this turn's attack.
    public const string Damage = "damage", Attacked = "attacked", Sick = "sick";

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

    /// <summary>One creature attacking an enemy creature or the enemy player.</summary>
    public static GameAction AttackWith(int player, int creature, Target target) => new(player, "attack", creature, target);

    public static GameCard Printed(CardInstance card) => (GameCard)card.Definition;
    public static int ToughnessLeft(CardInstance card) => Printed(card).Toughness - card.Counters[Damage];
    public static bool CanAttack(CardInstance card) => card.Counters[Attacked] == 0 && card.Counters[Sick] == 0;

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
        // Only what limits attacking is reset. Damage and any other lasting effect on a creature stays until it dies.
        foreach (var other in game.State.Players)
            foreach (var card in game.State.Zone("board", other.Index)) game.Set(card, Attacked, 0);
        foreach (var card in game.State.Zone("board", player.Index)) game.Set(card, Sick, 0);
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

    private static IEnumerable<GameAction> AttackCandidates(GameState state, int player) =>
        from card in state.Zone("board", player)
        from target in AttackTargets(state, player)
        select AttackWith(player, card.Id, target);

    private static IEnumerable<Target> AttackTargets(GameState state, int player) =>
        state.Zone("board", 1 - player).Select(c => Target.Card(c.Id)).Append(Target.Player(1 - player));

    private static string? RefuseAttack(GameState state, GameAction action)
    {
        if (state.Zone("board", action.Player).FirstOrDefault(c => c.Id == action.Card) is not { } card) return "Attack with a creature on your board.";
        if (!CanAttack(card)) return $"{card.Definition.Name} cannot attack this turn.";
        return action.Target is { } target && AttackTargets(state, action.Player).Contains(target)
            ? null : "Attack an enemy creature or the enemy player.";
    }

    /// <summary>The attacker hits its target. A creature that is attacked hits back at the same time, even if it dies.</summary>
    private static void Attack(RuleContext game, GameAction action)
    {
        var (attacker, target) = (game.State.Card(action.Card!.Value), action.Target!.Value);
        game.Set(attacker, Attacked, 1);
        game.Note(new GameNote("attack", action.Player, attacker.Id, target));
        Hurt(game, target, Printed(attacker).Power);
        if (target.Kind == TargetKind.Card) Hurt(game, Target.Card(attacker.Id), Printed(game.State.Card(target.Id)).Power);
    }

    private static void Hurt(RuleContext game, Target target, int amount)
    {
        if (target.Kind == TargetKind.Player) game.Add(game.State.Players[target.Id], Life, -amount);
        else if (game.State.Card(target.Id) is { Zone.Name: "board" } card) game.Add(card, Damage, amount);
    }
}
