# Card Game

A digital collectible card game in Godot and C#, built on [card-game-engine](https://github.com/cherubdown/card-game-engine).

This is a first, very basic version: one match against the computer, where both sides play the same 30-card deck of
creatures and simple spells. The cards and art are placeholders.

## Run it

You need [Godot 4.8, the .NET version](https://godotengine.org/download) and the
[.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). Clone both repos side by side:

```
git clone -b main https://github.com/cherubdown/card-game
git clone -b main https://github.com/cherubdown/card-game-engine
```

In Godot, import `card-game/src/CardGame.Godot/project.godot` and press F5. Run the rules tests with `dotnet test`.

## Rules

- You start with 20 life and 5 cards. Whoever goes first skips their first draw. A coin flip decides who that is.
- There are no mana cards. You get 1 mana on your first turn, 2 on your second, and so on. It refills every turn.
- Play as many cards as you can pay for. A creature cannot attack on the turn it arrives.
- You can attack once per turn with any of your creatures. They tap, so they cannot block until your next turn.
- The defender may block each attacker with one untapped creature. Unblocked attackers hurt the player.
- Creatures that fight hurt each other. Damage wears off when the next turn starts.
- You lose at 0 life, or when you must draw from an empty deck.

Space presses the main button and Escape cancels.

## Where things are

| Change | Edit |
|---|---|
| Cards, and the deck both sides use | `src/CardGame.Rules/Cards.cs` |
| Rules, mana per turn, starting life | `src/CardGame.Rules/Duel.cs` |
| How the computer plays | `src/CardGame.Rules/Opponent.cs` |
| Card art | `src/CardGame.Godot/art/{card id}.svg`, `.png`, `.webp` or `.jpg` |
| Screens | the `.tscn` files in `src/CardGame.Godot` |

Anything another card game could reuse belongs in the engine repo instead.

## Not built yet

Deck building, collecting, online trading, playing against other people, and the real cards and art.
