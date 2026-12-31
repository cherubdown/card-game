using CardGameEngine;
using CardGameEngine.Collecting;

namespace CardGame.Rules;

public enum CardKind { Creature, Spell }

/// <summary>What a card does when it is played. <paramref name="Effect"/> is an effect named in <see cref="Duel"/>.</summary>
public sealed record OnPlay(string Effect, int Amount, bool NeedsTarget = false);

public sealed record GameCard(string Id, string Name, CardKind Kind, int Cost) : CardDefinition(Id, Name)
{
    public int Attack { get; init; }
    public int Health { get; init; }
    /// <summary>Enemies must attack this creature first.</summary>
    public bool Guard { get; init; }
    /// <summary>Can attack on the turn it is played.</summary>
    public bool Swift { get; init; }
    public OnPlay? OnPlay { get; init; }
}

/// <summary>Placeholder cards that exercise the rules. Replace them with the real set.</summary>
public static class Cards
{
    public static CardCatalog All { get; } = new(
    [
        Creature("scout", "Scout", 1, 1, 2),
        Creature("runner", "Runner", 1, 2, 1) with { Swift = true, Text = "Swift" },
        Creature("shieldbearer", "Shieldbearer", 2, 1, 4) with { Guard = true, Text = "Guard" },
        Creature("soldier", "Soldier", 2, 3, 2),
        Creature("scholar", "Scholar", 3, 2, 3) with { OnPlay = new("draw", 1), Text = "Draw a card." },
        Creature("brute", "Brute", 4, 5, 4),
        Creature("archer", "Archer", 4, 3, 3) with { Rarity = "rare", OnPlay = new("damage", 2, NeedsTarget: true), Text = "Deal 2 damage." },
        Creature("wall", "Living Wall", 5, 3, 8) with { Rarity = "rare", Guard = true, Text = "Guard" },
        Creature("colossus", "Colossus", 7, 8, 8) with { Rarity = "legendary", Guard = true, Text = "Guard" },
        Spell("spark", "Spark", 1, new("damage", 2, NeedsTarget: true), "Deal 2 damage."),
        Spell("mend", "Mend", 2, new("heal", 5, NeedsTarget: true), "Restore 5 health."),
        Spell("insight", "Insight", 3, new("draw", 2), "Draw 2 cards."),
        Spell("fireball", "Fireball", 5, new("damage", 6, NeedsTarget: true), "Deal 6 damage.") with { Rarity = "rare" },
    ]);

    public static DeckRules DeckRules { get; } = new(MinCards: 20, MaxCards: 20, MaxCopies: 2)
    {
        MaxCopiesByRarity = new Dictionary<string, int> { ["legendary"] = 1 },
    };

    public static CardCounts StarterDeck { get; } = new(new Dictionary<string, int>
    {
        ["scout"] = 2, ["runner"] = 2, ["shieldbearer"] = 2, ["soldier"] = 2, ["scholar"] = 2,
        ["brute"] = 2, ["spark"] = 2, ["mend"] = 2, ["insight"] = 2, ["archer"] = 1, ["fireball"] = 1,
    });

    public static BoosterPack StandardPack { get; } = new("Standard pack",
    [
        PackSlot.Always("common"), PackSlot.Always("common"), PackSlot.Always("common"), PackSlot.Always("common"),
        new(new Dictionary<string, int> { ["rare"] = 85, ["legendary"] = 15 }),
    ], All);

    private static GameCard Creature(string id, string name, int cost, int attack, int health) =>
        new(id, name, CardKind.Creature, cost) { Attack = attack, Health = health };

    private static GameCard Spell(string id, string name, int cost, OnPlay onPlay, string text) =>
        new(id, name, CardKind.Spell, cost) { OnPlay = onPlay, Text = text };
}
