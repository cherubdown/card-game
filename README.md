# Card Game

A digital collectible card game in .NET 11, built on [card-game-engine](https://github.com/cherubdown/card-game-engine).

The cards and rules here are placeholders that prove the setup works. You can duel the computer, open packs
and build a deck in the browser.

## Run it

Needs the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). Clone both repos side by side:

```
git clone https://github.com/cherubdown/card-game
git clone https://github.com/cherubdown/card-game-engine
cd card-game
dotnet run --project src/CardGame.Web
```

Then open http://localhost:5080. Run the tests with `dotnet test`.

## Where things are

| Change | Edit |
|---|---|
| Cards, deck limits, pack odds | `src/CardGame.Rules/Cards.cs` |
| How a duel plays | `src/CardGame.Rules/Duel.cs` |
| Card art | Add `src/CardGame.Web/wwwroot/art/{card id}.webp`, `.png` or `.jpg` |
| Screens | `src/CardGame.Web/Components` |

Anything another card game could reuse belongs in the engine repo instead.

## Not built yet

- Accounts and saved collections. Cards are kept in memory and lost when the page closes.
- Online trading. The engine has the trade rules (`TradeOffer`), but trading needs accounts and a database first.
- Duels against other people.
- Real cards and art.
