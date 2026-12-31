using CardGame.Rules;
using CardGameEngine;
using CardGameEngine.Collecting;

namespace CardGame.Web;

/// <summary>
/// One visitor's cards and deck. It lives in memory and is lost when the page is closed.
/// Accounts and a database will replace it, and online trading needs both.
/// </summary>
public sealed class PlayerProfile
{
    public CardCounts Collection { get; private set; } = Cards.StarterDeck;
    public CardCounts Deck { get; private set; } = Cards.StarterDeck;
    public IReadOnlyList<string> LastPack { get; private set; } = [];

    public IReadOnlyList<string> DeckProblems => Cards.DeckRules.Check(Deck, Cards.All, Collection);

    public void OpenPack()
    {
        LastPack = Cards.StandardPack.Open(new GameRandom(GameRandom.NewSeed()));
        Collection = Collection.Add(CardCounts.Of(LastPack));
    }

    public bool CanAdd(GameCard card) =>
        Deck.Total < Cards.DeckRules.MaxCards && Deck[card.Id] < Math.Min(Collection[card.Id], Cards.DeckRules.CopyLimit(card));

    public void AddToDeck(string id) => Deck = Deck.Add(CardCounts.Of(id));
    public void RemoveFromDeck(string id) => Deck = Deck.Remove(CardCounts.Of(id));
}
