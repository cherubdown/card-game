using CardGame.Rules;
using CardGameEngine;
using Godot;

namespace CardGame.Godot;

/// <summary>Draws one card. The layout is in CardFace.tscn and the picture is art/{card id}.svg, .png, .webp or .jpg.</summary>
public partial class CardFace : Control
{
    public static readonly Color Usable = new("f2b632"), Picked = new("ffffff"), Danger = new("e5483d");

    private static readonly PackedScene Scene = GD.Load<PackedScene>("res://CardFace.tscn");
    private static readonly string[] ArtTypes = ["svg", "png", "webp", "jpg"];

    private Control _body = null!;
    private Color? _border;

    public GameCard Card { get; private set; } = null!;
    public bool LiftOnHover { get; set; }

    /// <summary>The border colour that tells the player what the card is up to, or null for none.</summary>
    public Color? Border
    {
        get => _border;
        set
        {
            _border = value;
            var box = new StyleBoxFlat { BgColor = new Color(Card.Kind == CardKind.Creature ? "efe3c8" : "cfe0ee"), BorderColor = value ?? new Color("55483a") };
            box.SetBorderWidthAll(value is null ? 2 : 5);
            box.SetCornerRadiusAll(10);
            _body.AddThemeStyleboxOverride("panel", box);
        }
    }

    public event Action? Clicked;

    /// <param name="state">The card's counters when it is on the board, or null to show it as printed.</param>
    public static CardFace Create(GameCard card, IReadOnlyDictionary<string, int>? state = null)
    {
        var face = Scene.Instantiate<CardFace>();
        face.Card = card;
        face._body = face.GetNode<Control>("Body");
        face.Border = null;

        var damage = state?.GetValueOrDefault(Duel.Damage) ?? 0;
        face.GetNode<Label>("Body/Name").Text = card.Name;
        face.GetNode<Label>("Body/Cost").Text = $"{card.Cost}";
        face.GetNode<Label>("Body/Text").Text = card.Kind == CardKind.Creature ? "Creature" : card.Text;
        face.GetNode<TextureRect>("Body/Art").Texture = FindArt(card.Art ?? card.Id);
        var stats = face.GetNode<Label>("Body/Stats");
        stats.Visible = card.Kind == CardKind.Creature;
        stats.Text = $"{card.Power}/{card.Toughness - damage}";
        if (damage > 0) stats.AddThemeColorOverride("font_color", new Color("ff9c8f"));

        if (state?.GetValueOrDefault(Duel.Attacked) > 0)
        {
            face._body.RotationDegrees = 8;
            face._body.Modulate = new Color("b0b0b0");
            face.Note = "Attacked";
        }
        else if (state?.GetValueOrDefault(Duel.Sick) > 0) face.Note = "Just arrived";
        return face;
    }

    /// <summary>A few words at the bottom of the card.</summary>
    public string Note { set => GetNode<Label>("Body/Note").Text = value; }

    private static Texture2D? FindArt(string name) =>
        ArtTypes.Select(type => $"res://art/{name}.{type}").FirstOrDefault(path => ResourceLoader.Exists(path)) is { } found
            ? GD.Load<Texture2D>(found) : null;

    public override void _Ready()
    {
        MouseEntered += () => Lift(true);
        MouseExited += () => Lift(false);
    }

    private void Lift(bool up)
    {
        if (!LiftOnHover) return;
        _body.Position = new Vector2(0, up ? -24 : 0);
        ZIndex = up ? 1 : 0;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Clicked?.Invoke();
    }
}
