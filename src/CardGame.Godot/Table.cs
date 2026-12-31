using CardGame.Rules;
using CardGameEngine;
using Godot;

namespace CardGame.Godot;

/// <summary>
/// The game screen: you against the computer. It shows a <see cref="MatchView"/> and turns clicks into
/// actions. All rules are in CardGame.Rules, and the layout is in Table.tscn.
/// </summary>
public partial class Table : Control
{
    private const double OpponentDelay = 0.9;

    private Match _match = null!;
    private int _me;
    private int _game; // goes up with each match, so a waiting opponent move from an old match is dropped

    // What the player has clicked but not confirmed yet.
    private int? _spell;
    private readonly HashSet<int> _attackers = [];

    private readonly Dictionary<int, CardFace> _faces = [];
    private Action? _mainAction;

    private PlayerPanel _myPanel = null!, _enemyPanel = null!;
    private HBoxContainer _myHand = null!, _myBoard = null!, _enemyHand = null!, _enemyBoard = null!;
    private Label _message = null!;
    private RichTextLabel _log = null!;
    private Button _mainButton = null!;
    private Control _effects = null!;
    private ColorRect _gameOver = null!;

    private int Enemy => 1 - _me;

    public override void _Ready()
    {
        _myPanel = GetNode<PlayerPanel>("MyPanel");
        _enemyPanel = GetNode<PlayerPanel>("EnemyPanel");
        _myHand = GetNode<HBoxContainer>("MyHand");
        _myBoard = GetNode<HBoxContainer>("MyBoard");
        _enemyHand = GetNode<HBoxContainer>("EnemyHand");
        _enemyBoard = GetNode<HBoxContainer>("EnemyBoard");
        _message = GetNode<Label>("Message");
        _log = GetNode<RichTextLabel>("Log");
        _mainButton = GetNode<Button>("MainButton");
        _effects = GetNode<Control>("Effects");
        _gameOver = GetNode<ColorRect>("GameOver");

        _mainButton.Pressed += () => _mainAction?.Invoke();
        _myPanel.Clicked += () => ClickTarget(Target.Player(_me));
        _enemyPanel.Clicked += () => ClickTarget(Target.Player(Enemy));
        GetNode<Button>("GameOver/PlayAgain").Pressed += NewGame;
        NewGame();
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode == Key.Space && !_gameOver.Visible) _mainAction?.Invoke();
        if (key.Keycode == Key.Escape) ClearPicks();
    }

    private void NewGame()
    {
        _game++;
        _me = Random.Shared.Next(2); // a coin flip for who goes first
        _match = _me == 0
            ? Duel.MirrorMatch("You", "Computer", GameRandom.NewSeed())
            : Duel.MirrorMatch("Computer", "You", GameRandom.NewSeed());
        _gameOver.Visible = false;
        _log.Clear();
        Log(_me == 0 ? "You go first, so you skip your first draw." : "The computer goes first, so it skips its first draw.");
        foreach (var turn in _match.OpeningEvents.OfType<TurnStarted>()) Report(turn);
        ClearPicks();
        LetOpponentPlay();
    }

    // ---- Moves ----

    private void Submit(GameAction action)
    {
        var result = _match.Submit(action);
        _spell = null;
        _attackers.Clear();
        if (!result.Accepted)
        {
            Refresh();
            _message.Text = result.Refusal;
            return;
        }
        foreach (var happened in _match.EventsFor(_me, result.Events)) Report(happened);
        Refresh();
    }

    /// <summary>Your move, after which the computer answers if the match is waiting for it.</summary>
    private void SubmitMine(GameAction action)
    {
        Submit(action);
        LetOpponentPlay();
    }

    private async void LetOpponentPlay()
    {
        var game = _game;
        while (_match.ViewFor(Enemy).WaitingFor == Enemy)
        {
            await ToSignal(GetTree().CreateTimer(OpponentDelay), SceneTreeTimer.SignalName.Timeout);
            if (game != _game) return;
            Submit(Opponent.Decide(_match, Enemy));
        }
    }

    // ---- Clicks ----

    private void ClearPicks()
    {
        _spell = null;
        _attackers.Clear();
        Refresh();
    }

    private void ClickHand(int card)
    {
        var plays = _match.LegalActions(_me).Where(a => a.Type == "play" && a.Card == card).ToList();
        if (_spell == card || plays.Count == 0) { ClearPicks(); return; }
        if (plays[0].Target is null) { SubmitMine(plays[0]); return; }
        _attackers.Clear();
        _spell = card;
        Refresh();
    }

    private void ClickBoard(int card)
    {
        if (_spell is not null) { ClickTarget(Target.Card(card)); return; }
        if (_match.ViewFor(_me).Choice is { } choice)
        {
            if (choice.Options.Contains(Target.Card(card))) SubmitMine(GameAction.Choose(_me, Target.Card(card)));
            return;
        }
        if (!CanAttack(_match.ViewFor(_me), card)) return;
        if (!_attackers.Remove(card)) _attackers.Add(card);
        Refresh();
    }

    private void ClickTarget(Target target)
    {
        if (_spell is { } spell) SubmitMine(new GameAction(_me, "play", spell, target));
    }

    private static bool CanAttack(MatchView view, int card) =>
        view.LegalActions.Any(a => a.Type == "attack" && a.Chosen.Contains(Target.Card(card)));

    // ---- Drawing ----

    private void Refresh()
    {
        var view = _match.ViewFor(_me);
        _faces.Clear();
        _myPanel.Show(view, _me, targetable: _spell is not null);
        _enemyPanel.Show(view, Enemy, targetable: _spell is not null);
        ShowHand(view);
        ShowCardBacks(view.Zone("hand", Enemy).Count);
        ShowBoard(view, _myBoard, _me);
        ShowBoard(view, _enemyBoard, Enemy);
        ShowPrompt(view);

        _gameOver.Visible = view.Result is not null;
        if (view.Result is not { } result) return;
        GetNode<Label>("GameOver/Title").Text = result.Winners switch { [] => "Draw", [var w] when w == _me => "You win", _ => "You lose" };
        GetNode<Label>("GameOver/Reason").Text = (result.Winners is [var winner] && winner != _me)
            ? result.Reason.Replace("The other player", "You") : result.Reason.Replace("The other player", "The computer");
    }

    private void ShowPrompt(MatchView view)
    {
        (_message.Text, _mainButton.Text, _mainAction) = view switch
        {
            { Result: not null } => ("", "", null),
            { Choice: { } choice } => ($"{_faces[choice.Then.Source!.Value].Card.Name} is attacking you. Click one of your creatures to block it.",
                "No block", () => SubmitMine(GameAction.Choose(_me))),
            _ when view.WaitingFor != _me => ("The computer is thinking.", "Computer's turn", null),
            _ when _spell is { } spell => ($"Click a creature or player for {_faces[spell].Card.Name}.", "Cancel", ClearPicks),
            _ when _attackers.Count > 0 => ("Click more creatures to add them, or attack.", $"Attack with {_attackers.Count}",
                () => SubmitMine(Duel.AttackWith(_me, _attackers.ToList()))),
            _ => (view.LegalActions.Any(a => a.Type == "attack")
                    ? "Play cards from your hand, or click your creatures to attack."
                    : view.LegalActions.Any(a => a.Type == "play") ? "Play cards from your hand." : "Nothing left to do. End your turn.",
                "End turn", (Action?)(() => SubmitMine(new GameAction(_me, "end")))),
        };
        _mainButton.Disabled = _mainAction is null;
    }

    private void ShowHand(MatchView view)
    {
        Empty(_myHand);
        var cards = view.Zone("hand", _me).Cards!;
        var cardWidth = 140;
        // Overlap the cards when they would not fit side by side.
        var gap = cards.Count < 2 ? 8 : Math.Min(8, ((int)_myHand.Size.X - cards.Count * cardWidth) / (cards.Count - 1));
        _myHand.AddThemeConstantOverride("separation", gap);
        foreach (var card in cards)
        {
            var face = Add(_myHand, card, state: null);
            face.LiftOnHover = true;
            face.Clicked += () => ClickHand(card.Id);
            if (_spell == card.Id) face.Border = CardFace.Picked;
            else if (view.LegalActions.Any(a => a.Type == "play" && a.Card == card.Id)) face.Border = CardFace.Usable;
        }
    }

    private void ShowBoard(MatchView view, HBoxContainer board, int player)
    {
        Empty(board);
        foreach (var card in view.Zone("board", player).Cards!)
        {
            var face = Add(board, card, card.Counters);
            face.Clicked += () => ClickBoard(card.Id);
            var target = Target.Card(card.Id);
            if (_attackers.Contains(card.Id) || card.Counters.GetValueOrDefault(Duel.Attacking) > 0)
            {
                // While you choose blocks, the attacker in question stands out from the rest.
                face.Border = view.Choice is { } open && open.Then.Source != card.Id ? CardFace.Danger.Darkened(0.4f) : CardFace.Danger;
                face.Note = "Attacking";
            }
            else if (card.Counters.GetValueOrDefault(Duel.Blocking) > 0) face.Note = "Blocking";
            else if (_spell is not null || view.Choice?.Options.Contains(target) == true || CanAttack(view, card.Id)) face.Border = CardFace.Usable;
        }
    }

    private void ShowCardBacks(int count)
    {
        Empty(_enemyHand);
        for (var i = 0; i < count; i++)
        {
            var box = new StyleBoxFlat { BgColor = new Color("6b3f4a"), BorderColor = new Color("d9c39a") };
            box.SetBorderWidthAll(2);
            box.SetCornerRadiusAll(5);
            var back = new Panel { CustomMinimumSize = new Vector2(42, 60) };
            back.AddThemeStyleboxOverride("panel", box);
            _enemyHand.AddChild(back);
        }
    }

    private CardFace Add(HBoxContainer row, CardView card, IReadOnlyDictionary<string, int>? state)
    {
        var face = CardFace.Create((GameCard)Cards.All[card.DefinitionId], state);
        _faces[card.Id] = face;
        row.AddChild(face);
        return face;
    }

    private static void Empty(Container row)
    {
        foreach (var child in row.GetChildren())
        {
            row.RemoveChild(child);
            child.QueueFree();
        }
    }

    // ---- What happened ----

    private void Log(string line) => _log.AppendText(line + "\n");

    /// <summary>Adds an event to the log and shows numbers popping off whatever changed.</summary>
    private void Report(GameEvent happened)
    {
        string Who(int player) => player == _me ? "You" : "Computer";
        string NameOf(int card) => _faces.TryGetValue(card, out var face) ? face.Card.Name : "A creature";

        switch (happened)
        {
            case TurnStarted turn:
                Log($"\n[color=#f2b632]Turn {turn.Turn}: {(turn.Player == _me ? "your turn" : "computer's turn")}[/color]");
                break;
            case CardMoved { From: { Name: "hand", Owner: { } player }, DefinitionId: { } id } played:
                var card = (GameCard)Cards.All[id];
                Log($"{Who(player)}: {(played.To.Name == "board" ? "play" : "cast")} {card.Name}");
                if (player == Enemy && card.Kind == CardKind.Spell) ShowEnemySpell(card);
                break;
            case CardMoved { From.Name: "deck", To: { Name: "discard", Owner: { } player }, DefinitionId: { } id }:
                Log($"{Who(player)}: hand is full, {Cards.All[id].Name} is discarded");
                break;
            case CardMoved { From.Name: "board", DefinitionId: { } id }:
                Log($"{Cards.All[id].Name} dies");
                break;
            case GameNote { Name: "attack", Card: { } id }:
                Log($"{NameOf(id)} attacks");
                break;
            case GameNote { Name: "block", Card: { } id, Target: { } attacker }:
                Log($"{NameOf(id)} blocks {NameOf(attacker.Id)}");
                break;
            case PlayerCounterChanged { Counter: Duel.Life } life:
                var change = life.After - life.Before;
                Log($"{Who(life.Player)}: {change:+0;-0} life ({life.After} left)");
                PopNumber(life.Player == _me ? _myPanel : _enemyPanel, change);
                break;
            case CardCounterChanged { Counter: Duel.Damage } damage when damage.After > damage.Before && _faces.TryGetValue(damage.Card, out var face):
                PopNumber(face, damage.Before - damage.After);
                break;
        }
    }

    private void PopNumber(Control over, int amount)
    {
        var label = new Label { Text = $"{amount:+0;-0}", Position = over.GlobalPosition + over.Size / 2 - new Vector2(30, 40) };
        label.AddThemeFontSizeOverride("font_size", 48);
        label.AddThemeColorOverride("font_color", amount < 0 ? new Color("ff6a5c") : new Color("7fe0a0"));
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeConstantOverride("outline_size", 10);
        _effects.AddChild(label);
        var tween = label.CreateTween();
        tween.TweenProperty(label, "position:y", label.Position.Y - 50, 1.1);
        tween.Parallel().TweenProperty(label, "modulate:a", 0, 0.5).SetDelay(0.6);
        tween.TweenCallback(Callable.From(label.QueueFree));
    }

    private void ShowEnemySpell(GameCard card)
    {
        var face = CardFace.Create(card);
        face.Position = new Vector2(56, 352) /* between the two player panels */;
        face.Border = CardFace.Danger;
        face.MouseFilter = MouseFilterEnum.Ignore;
        _effects.AddChild(face);
        var tween = face.CreateTween();
        tween.TweenProperty(face, "modulate:a", 0, 0.4).SetDelay(1.4);
        tween.TweenCallback(Callable.From(face.QueueFree));
    }
}
