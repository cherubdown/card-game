using CardGameEngine;

namespace CardGame.Rules;

/// <summary>
/// Placeholder rules: a two-player duel. Gain one more energy each turn, play creatures and spells,
/// and bring the other player from 20 health to 0.
/// </summary>
public static class Duel
{
    public const int StartingHealth = 20, MaxEnergy = 10, HandLimit = 10, BoardLimit = 6;
    private const int OpeningHand = 4;

    public static GameDefinition Game { get; } = new GameBuilder("duel", Cards.All)
        .PlayerZone("deck", ZoneVisibility.Nobody)
        .PlayerZone("hand", ZoneVisibility.Owner, HandLimit)
        .PlayerZone("board", ZoneVisibility.Everyone, BoardLimit)
        .PlayerZone("discard", ZoneVisibility.Everyone)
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
        .Effect("damage", (game, call) => Damage(game, call.Target!.Value, call.Amount))
        .Effect("heal", (game, call) => Heal(game, call.Target!.Value, call.Amount))
        .Effect("fight", Fight)
        .Effect("bury", (game, call) =>
        {
            if (game.State.Card(call.Source!.Value) is { Zone.Name: "board" } card) game.Move(card, "discard", card.Owner, toTop: true);
        })
        .On<CardCounterChanged>((game, e) =>
        {
            if (e.Counter == "damage" && HealthLeft(game.State.Card(e.Card)) <= 0)
                game.Queue(new EffectCall("bury", game.State.ActivePlayer, e.Card));
        })
        .EndsWhen(Winner)
        .Build();

    public static GameCard Printed(CardInstance card) => (GameCard)card.Definition;
    public static int HealthLeft(CardInstance card) => Printed(card).Health - card.Counters["damage"];

    /// <summary>A computer opponent that values health, creatures and cards.</summary>
    public static GreedyBot Bot { get; } = new((state, me) => Worth(state, me) - 1.1 * Worth(state, 1 - me));

    private static double Worth(GameState state, int player) =>
        Math.Min(StartingHealth, state.Players[player].Counters["health"])
        + state.Zone("board", player).Sum(c => 1 + Printed(c).Attack + HealthLeft(c))
        + 1.5 * state.Zone("hand", player).Count;

    // ---- Setup and turns ----

    private static void Setup(RuleContext game, IReadOnlyList<PlayerSetup> players)
    {
        for (var p = 0; p < players.Count; p++)
        {
            game.Set(game.State.Players[p], "health", StartingHealth);
            foreach (var id in players[p].Deck) game.Create(id, "deck", p);
            game.Shuffle("deck", p);
            for (var i = 0; i < OpeningHand + p; i++) Draw(game, p); // going second earns an extra card
        }
    }

    private static void StartTurn(RuleContext game)
    {
        var player = game.State.Players[game.State.ActivePlayer];
        game.Set(player, "max-energy", Math.Min(MaxEnergy, player.Counters["max-energy"] + 1));
        game.Set(player, "energy", player.Counters["max-energy"]);
        foreach (var card in game.State.Zone("board", player.Index)) game.Set(card, "ready", 1);
        game.Queue(new EffectCall("draw", player.Index, Amount: 1));
    }

    private static void Draw(RuleContext game, int player)
    {
        // A full hand discards the drawn card. An empty deck hurts more each time, so no duel lasts forever.
        var to = game.HasRoom("hand", player) ? "hand" : "discard";
        if (game.MoveTop(new("deck", player), new(to, player)) is not null) return;
        game.Add(game.State.Players[player], "fatigue", 1);
        Damage(game, Target.Player(player), game.State.Players[player].Counters["fatigue"]);
    }

    private static GameResult? Winner(GameState state)
    {
        var alive = state.Players.Where(p => p.Counters["health"] > 0).ToList();
        return alive.Count switch
        {
            2 => null,
            1 => GameResult.Win(alive[0].Index, "The other player ran out of health."),
            _ => GameResult.Draw("Both players ran out of health."),
        };
    }

    // ---- Playing cards ----

    private static IEnumerable<GameAction> PlayCandidates(GameState state, int player)
    {
        foreach (var card in state.Zone("hand", player))
        {
            if (Printed(card).OnPlay is { NeedsTarget: true })
                foreach (var target in AllTargets(state)) yield return new GameAction(player, "play", card.Id, target);
            else yield return new GameAction(player, "play", card.Id);
        }
    }

    private static IEnumerable<Target> AllTargets(GameState state) =>
        state.Players.SelectMany(p => state.Zone("board", p.Index).Select(c => Target.Card(c.Id)).Append(Target.Player(p.Index)));

    private static string? RefusePlay(GameState state, GameAction action)
    {
        if (action.Card is not { } id || state.Card(id).Zone != new ZoneKey("hand", action.Player)) return "Play a card from your hand.";
        var card = Printed(state.Card(id));
        if (card.Cost > state.Players[action.Player].Counters["energy"]) return "You do not have enough energy.";
        if (card.Kind == CardKind.Creature && state.Zone("board", action.Player).Count >= BoardLimit) return "Your board is full.";
        if (card.OnPlay is { NeedsTarget: true })
            return action.Target is { } target && AllTargets(state).Contains(target) ? null : "Pick a creature or player.";
        return action.Target is null ? null : "This card does not take a target.";
    }

    private static void Play(RuleContext game, GameAction action)
    {
        var instance = game.State.Card(action.Card!.Value);
        var card = Printed(instance);
        game.Add(game.State.Players[action.Player], "energy", -card.Cost);
        game.Move(instance, card.Kind == CardKind.Creature ? "board" : "discard", action.Player, toTop: card.Kind == CardKind.Spell);
        if (card.Swift) game.Set(instance, "ready", 1);
        if (card.OnPlay is { } effect) game.Queue(new EffectCall(effect.Effect, action.Player, instance.Id, action.Target, effect.Amount));
    }

    // ---- Combat ----

    private static IEnumerable<GameAction> AttackCandidates(GameState state, int player) =>
        from card in state.Zone("board", player)
        from target in AllTargets(state)
        select new GameAction(player, "attack", card.Id, target);

    private static string? RefuseAttack(GameState state, GameAction action)
    {
        var enemy = 1 - action.Player;
        if (action.Card is not { } id || state.Card(id).Zone != new ZoneKey("board", action.Player)) return "Attack with a creature on your board.";
        if (state.Card(id).Counters["ready"] == 0) return "This creature is not ready to attack.";

        var defenders = state.Zone("board", enemy);
        var target = defenders.FirstOrDefault(c => action.Target == Target.Card(c.Id));
        if (target is null && action.Target != Target.Player(enemy)) return "Pick an enemy to attack.";
        return defenders.Any(c => Printed(c).Guard) && (target is null || !Printed(target).Guard) ? "A creature with Guard is in the way." : null;
    }

    private static void Attack(RuleContext game, GameAction action)
    {
        var attacker = game.State.Card(action.Card!.Value);
        game.Set(attacker, "ready", 0);
        game.Note(new GameNote("attack", action.Player, attacker.Id, action.Target));
        game.Queue(new EffectCall("fight", action.Player, attacker.Id, action.Target));
    }

    private static void Fight(RuleContext game, EffectCall call)
    {
        var attacker = game.State.Card(call.Source!.Value);
        var target = call.Target!.Value;
        Damage(game, target, Printed(attacker).Attack);
        if (target.Kind == TargetKind.Card) Damage(game, Target.Card(attacker.Id), Printed(game.State.Card(target.Id)).Attack);
    }

    private static void Damage(RuleContext game, Target target, int amount)
    {
        if (target.Kind == TargetKind.Player) game.Add(game.State.Players[target.Id], "health", -amount);
        else if (game.State.Card(target.Id) is { Zone.Name: "board" } card) game.Add(card, "damage", amount);
    }

    private static void Heal(RuleContext game, Target target, int amount)
    {
        if (target.Kind == TargetKind.Player)
        {
            var player = game.State.Players[target.Id];
            game.Set(player, "health", Math.Min(StartingHealth, player.Counters["health"] + amount));
        }
        else if (game.State.Card(target.Id) is { Zone.Name: "board" } card)
        {
            game.Set(card, "damage", Math.Max(0, card.Counters["damage"] - amount));
        }
    }
}
