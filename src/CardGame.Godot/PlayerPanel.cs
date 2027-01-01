using CardGame.Rules;
using CardGameEngine;
using Godot;

namespace CardGame.Godot;

/// <summary>One player's name, life, mana and pile sizes. Spells and attacks can target it.</summary>
public partial class PlayerPanel : Panel
{
    public event Action? Clicked;

    public void Show(MatchView view, int player, bool targetable)
    {
        var counters = view.Players[player].Counters;
        int Count(string name) => counters.GetValueOrDefault(name);
        GetNode<Label>("Name").Text = view.Players[player].Name;
        GetNode<Label>("Life").Text = $"{Count(Duel.Life)}";
        GetNode<Label>("Mana").Text = $"Mana {Count(Duel.Mana)} of {Count(Duel.ManaPool)}";
        GetNode<Label>("Piles").Text = $"Deck {view.Zone("deck", player).Count}   Hand {view.Zone("hand", player).Count}\nDiscard {view.Zone("discard", player).Count}";

        var box = new StyleBoxFlat { BgColor = new Color("2b3f45"), BorderColor = targetable ? CardFace.Usable : new Color("48626a") };
        box.SetBorderWidthAll(targetable ? 5 : view.ActivePlayer == player ? 3 : 1);
        if (!targetable && view.ActivePlayer == player) box.BorderColor = new Color("a9c4c9");
        box.SetCornerRadiusAll(10);
        AddThemeStyleboxOverride("panel", box);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Clicked?.Invoke();
    }
}
