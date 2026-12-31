using CardGameEngine;
using CardGameEngine.Collecting;

namespace CardGame.Rules;

public enum CardKind { Creature, Spell }

/// <summary>What a spell does. <paramref name="Effect"/> is an effect named in <see cref="Duel"/>.</summary>
public sealed record SpellEffect(string Effect, int Amount, bool NeedsTarget = false);

public sealed record GameCard(string Id, string Name, CardKind Kind, int Cost) : CardDefinition(Id, Name)
{
    public int Power { get; init; }
    public int Toughness { get; init; }
    /// <summary>Set on spells only. Creatures have no abilities yet.</summary>
    public SpellEffect? Spell { get; init; }
}

/// <summary>Placeholder cards. Replace them with the real set.</summary>
public static class Cards
{
    public static CardCatalog All { get; } = new(
    [
        Creature("scout", "Scout", 1, 2, 1),
        Creature("shieldbearer", "Shieldbearer", 2, 1, 4),
        Creature("soldier", "Soldier", 2, 3, 2),
        Creature("wolf", "Wolf", 3, 3, 3),
        Creature("knight", "Knight", 4, 4, 4),
        Creature("ogre", "Ogre", 5, 6, 4),
        Creature("giant", "Giant", 6, 6, 6),
        Creature("dragon", "Dragon", 7, 8, 7),
        Spell("spark", "Spark", 1, new("damage", 2, NeedsTarget: true), "Deal 2 damage to any target."),
        Spell("mend", "Mend", 2, new("gain-life", 5), "Gain 5 life."),
        Spell("insight", "Insight", 3, new("draw", 2), "Draw 2 cards."),
        Spell("fireball", "Fireball", 4, new("damage", 5, NeedsTarget: true), "Deal 5 damage to any target."),
    ]);

    public static DeckRules DeckRules { get; } = new(MinCards: 30, MaxCards: 30, MaxCopies: 3);

    /// <summary>The one deck, used by both sides of the mirror match.</summary>
    public static CardCounts StarterDeck { get; } = new(new Dictionary<string, int>
    {
        ["scout"] = 3, ["shieldbearer"] = 3, ["soldier"] = 3, ["wolf"] = 3, ["knight"] = 3,
        ["ogre"] = 2, ["giant"] = 2, ["dragon"] = 1,
        ["spark"] = 3, ["mend"] = 2, ["insight"] = 3, ["fireball"] = 2,
    });

    private static GameCard Creature(string id, string name, int cost, int power, int toughness) =>
        new(id, name, CardKind.Creature, cost) { Power = power, Toughness = toughness };

    private static GameCard Spell(string id, string name, int cost, SpellEffect effect, string text) =>
        new(id, name, CardKind.Spell, cost) { Spell = effect, Text = text };
}
