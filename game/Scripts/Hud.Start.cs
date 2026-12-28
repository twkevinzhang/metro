using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The start screen: which city to play, each by its picture. Nothing of the game itself is on the screen or can be reached until one is chosen.</summary>
public partial class Hud
{
    private const int Between = 16;
    /// <summary>Over the land, while a city is chosen.</summary>
    private static readonly Color Dark = new(0.03f, 0.05f, 0.07f, 0.78f);

    /// <summary>All that belongs to a city being played.</summary>
    private Control _city = null!;
    /// <summary>Lies over the land and takes every click that misses a card.</summary>
    private ColorRect _start = null!;
    private Control _startCards = null!, _startMiddle = null!;
    private Button _startLoad = null!, _startNew = null!;
    private TextureRect _startSaved = null!;

    /// <summary>No city is being played yet.</summary>
    public bool Choosing => _start.Visible;

    /// <summary>A city is being chosen, the first one or another: the one behind cannot be touched.</summary>
    public bool Covered => _start.Visible || _saves.Visible;

    private void BuildStart(Control root)
    {
        _start = new ColorRect { Color = Dark, MouseFilter = Control.MouseFilterEnum.Stop };
        _start.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_start);
        var middle = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        middle.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _start.AddChild(middle);
        _startMiddle = middle;
        var col = new VBoxContainer { CustomMinimumSize = new Vector2(1120, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", Between);
        middle.AddChild(col);
        _startCards = col;

        HBoxContainer Row()
        {
            var r = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            r.AddThemeConstantOverride("separation", Between);
            col.AddChild(r);
            return r;
        }
        var own = Row();
        (_startLoad, _startSaved) = StartCard(own, "load", Colors.White, "start.load", 330);
        _startLoad.Pressed += () => OpenSaves();
        (_startNew, var land) = StartCard(own, "plus", Colors.White, "new", 330);
        land.Texture = GD.Load<Texture2D>("res://assets/start/new.jpg");
        _startNew.Pressed += () => _main.NewCity(false);

        var demos = Row();
        foreach (var (size, icon, key, picture) in new[] { (DemoSize.Small, "starSmall", "demo.small", "small"), (DemoSize.Roads, "starCar", "demo.roads", "roads"), (DemoSize.Transit, "starMetro", "demo.transit", "transit") })
        {
            var (card, view) = StartCard(demos, icon, new Color(1f, 0.85f, 0.4f), key, 250);
            view.Texture = GD.Load<Texture2D>($"res://assets/start/{picture}.jpg");
            card.Pressed += () => _main.PlayDemo(size);
        }
    }

    /// <summary>A picture and its name.</summary>
    private (Button, TextureRect) StartCard(Control parent, string icon, Color tint, string key, float height)
    {
        var (b, picture, col) = PictureCard(parent, height);
        var name = new HBoxContainer { CustomMinimumSize = new Vector2(0, 34), MouseFilter = Control.MouseFilterEnum.Ignore };
        name.AddThemeConstantOverride("separation", 10);
        col.AddChild(name);
        name.AddChild(new Control { MouseFilter = Control.MouseFilterEnum.Ignore });
        NewIcon(name, icon, 24, tint);
        var label = NewLabel(name, 20);
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        Localized(() => label.Text = L10n.T(key));
        return (b, picture);
    }

    /// <summary>A picture with room for words under it, all of it one button.</summary>
    private static (Button, TextureRect, VBoxContainer) PictureCard(Control parent, float height)
    {
        var b = new Button { CustomMinimumSize = new Vector2(0, height), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        var normal = Panel(0.94f);
        var hover = Panel(0.94f);
        hover.BorderColor = new Color(0.45f, 0.75f, 1f);
        hover.BorderWidthLeft = hover.BorderWidthRight = hover.BorderWidthTop = hover.BorderWidthBottom = 3;
        var pressed = (StyleBoxFlat)hover.Duplicate();
        pressed.BgColor = new Color(0.16f, 0.3f, 0.5f);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", pressed);
        parent.AddChild(b);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, margin: 9);
        col.AddThemeConstantOverride("separation", 6);
        b.AddChild(col);
        // the frame cuts the corners of the picture round
        var frame = new Panel { SizeFlagsVertical = Control.SizeFlags.ExpandFill, ClipChildren = CanvasItem.ClipChildrenMode.AndDraw, MouseFilter = Control.MouseFilterEnum.Ignore };
        frame.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.14f, 0.17f, 0.21f), CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7 });
        col.AddChild(frame);
        var picture = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = Control.MouseFilterEnum.Ignore };
        picture.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        frame.AddChild(picture);
        return (b, picture, col);
    }

    /// <summary>The cards as the saves stand now: without any there is nothing to load.</summary>
    private void FillStart()
    {
        _startCards.Visible = true;
        var saves = _main.Saves.List();
        _startLoad.Visible = saves.Count > 0;
        _startSaved.Texture = saves.Count > 0 && saves[0].Thumbnail is { } path && Image.LoadFromFile(path) is { } img && !img.IsEmpty() ? ImageTexture.CreateFromImage(img) : null;
    }

    internal void ShowStart()
    {
        AtStart(true);
        FillStart();
    }

    public void HideStart()
    {
        _saves.Visible = false;
        AtStart(false);
    }

    private void AtStart(bool on)
    {
        _start.Visible = on;
        _toolsOpen = false;
        _undo.Visible = _saveButton.Visible = _loadButton.Visible = !on;
        _fps.Visible = Settings.ShowFps && !on;
        Cover();
    }

    /// <summary>Leaves on the screen only what goes with what is being done: playing, or choosing a city.</summary>
    private void Cover()
    {
        _main.Rig.Locked = Covered;
        _city.Visible = !Covered;
        _topRight.Visible = !_saves.Visible;
    }

    /// <summary>Where the cards are, for the automated tour.</summary>
    internal Vector2 StartLoadPoint => _startLoad.GetGlobalRect().GetCenter();
    internal bool CardsShown => _startCards.Visible;
    internal bool SavesShown => _saves.Visible;
    internal Vector2 UndoPoint => _undo.GetGlobalRect().GetCenter();
    internal bool UndoWorks => !_undo.Disabled;
    internal Vector2 GearPoint => _gear.GetGlobalRect().GetCenter();
    internal Vector2 CloseSavesPoint => _closeSaves.GetGlobalRect().GetCenter();
    internal Vector2 StartNewPoint => _startNew.GetGlobalRect().GetCenter();
}
