using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The saves as a wall of pictures over the darkened land: newest first, a click plays one, the bin asks twice before it deletes. The game stands still behind it.</summary>
public partial class Hud
{
    private const int SavesAcross = 3;
    private static int SaveHeight => TouchMode.On ? 220 : 276;
    /// <summary>How wide a card is; a phone has room for less.</summary>
    private float _saveWide = 362;

    /// <summary>Lies over everything while a save is chosen.</summary>
    private ColorRect _saves = null!;
    private Control _saveWall = null!, _otherCities = null!;
    private GridContainer _saveCards = null!;
    private ScrollContainer _saveScroll = null!;
    private Button _saveButton = null!, _loadButton = null!, _newCity = null!, _newConfirm = null!, _closeSaves = null!;
    private PanelContainer _newWarn = null!, _saveCorner = null!;
    private Control _saveMiddle = null!;
    /// <summary>How fast the city went when the saves were opened.</summary>
    private GameSpeed _speedBefore;

    private void BuildSaves(Control root)
    {
        _saves = new ColorRect { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _saves.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_saves);
        var middle = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        middle.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _saves.AddChild(middle);
        _saveMiddle = middle;

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 28);
        middle.AddChild(col);
        _saveWall = col;
        _saveScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        // else a finger that trembles on the bin has begun to scroll
        if (TouchMode.On) _saveScroll.ScrollDeadzone = (int)TouchMode.Slop;
        col.AddChild(_saveScroll);
        _saveCards = new GridContainer { MouseFilter = Control.MouseFilterEnum.Pass };
        _saveCards.AddThemeConstantOverride("h_separation", Between);
        _saveCards.AddThemeConstantOverride("v_separation", Between);
        // one or two saves stand in the middle
        var centre = new CenterContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
        _saveScroll.AddChild(centre);
        centre.AddChild(_saveCards);

        // other ways on, small and out of the way of the saves
        var others = NewPanel(col, 0.94f);
        others.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _otherCities = others;
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        others.AddChild(row);
        Button Other(string icon, Color tint, string key)
        {
            var b = NewButton(row, icon, tint, px: 20);
            b.ExpandIcon = false;
            b.IconAlignment = HorizontalAlignment.Left;
            b.Icon = Icons.Texture(icon, 20, tint);
            b.AddThemeFontSizeOverride("font_size", 16);
            Localized(() => b.Text = " " + L10n.T(key));
            return b;
        }
        _newCity = Other("plus", Colors.White, "new");
        _newCity.Pressed += AskNewCity;
        foreach (var (size, icon, key) in new[] { (DemoSize.Small, "starSmall", "demo.small"), (DemoSize.Roads, "starCar", "demo.roads"), (DemoSize.Transit, "starMetro", "demo.transit") })
            Other(icon, new Color(1f, 0.85f, 0.4f), key).Pressed += () => _main.PlayDemo(size);

        var corner = NewPanel(_saves, 0.94f);
        corner.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, margin: 16);
        corner.GrowHorizontal = Control.GrowDirection.Begin;
        _saveCorner = corner;
        _closeSaves = NewButton(corner, "cross");
        Tip(_closeSaves, "close");
        _closeSaves.Pressed += CloseSaves;

        // starting over leaves this city behind: say what becomes of it and wait for a yes
        _newWarn = NewPanel(middle, 0.94f);
        _newWarn.Visible = false;
        var ask = new VBoxContainer { CustomMinimumSize = new Vector2(470, 0) };
        ask.AddThemeConstantOverride("separation", 18);
        _newWarn.AddChild(ask);
        var warn = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        warn.AddThemeConstantOverride("separation", 10);
        ask.AddChild(warn);
        var broken = NewIcon(warn, "broken", 26, Palette.Bad);
        var text = NewLabel(warn, 18);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.CustomMinimumSize = new Vector2(380, 0);
        void Say()
        {
            var kept = _main.KeepsCity;
            broken.Visible = !kept;
            text.Text = L10n.T(kept ? "newCity.keep" : "newCity.warn");
            text.AddThemeColorOverride("font_color", kept ? Colors.White : Palette.Bad.Lightened(0.35f));
        }
        Localized(Say);
        _newWarn.VisibilityChanged += Say;
        var answers = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        answers.AddThemeConstantOverride("separation", 16);
        ask.AddChild(answers);
        var cancel = NewButton(answers, "cross", px: 22);
        cancel.ExpandIcon = false;
        cancel.IconAlignment = HorizontalAlignment.Left;
        cancel.Icon = Icons.Texture("cross", 22);
        Localized(() => cancel.Text = " " + L10n.T("ask.no"));
        cancel.Pressed += ShowSaveList;
        _newConfirm = NewButton(answers, "plus", Palette.Good, px: 22);
        _newConfirm.ExpandIcon = false;
        _newConfirm.IconAlignment = HorizontalAlignment.Left;
        _newConfirm.Icon = Icons.Texture("plus", 22, Palette.Good);
        Localized(() => _newConfirm.Text = " " + L10n.T("newCity.go"));
        _newConfirm.Pressed += () => _main.NewCity(false);
    }

    public void OpenSaves()
    {
        // the start screen is dark already
        _saves.Color = Choosing ? Colors.Transparent : Dark;
        _startCards.Visible = false;
        if (!Choosing)
        {
            _speedBefore = _main.Host.Speed;
            _main.SetSpeed(GameSpeed.Paused);
        }
        ShutPanels();
        ShowSaveList();
        _saveScroll.ScrollVertical = 0;
        _saves.Visible = true;
        Cover();
    }

    private void ShowSaveList()
    {
        _newWarn.Visible = false;
        _saveWall.Visible = true;
        // the start screen has them all behind this one
        _otherCities.Visible = !Choosing;
        FillSaves();
    }

    internal void AskNewCity()
    {
        _saveWall.Visible = false;
        _newWarn.Visible = true;
    }

    private void CloseSaves()
    {
        _saves.Visible = false;
        if (Choosing) FillStart();
        else _main.SetSpeed(_speedBefore);
        Cover();
    }

    /// <summary>One step back: from the question to the saves, from the saves to where they were opened.</summary>
    public void LeaveSaves()
    {
        if (!_saves.Visible) return;
        if (_newWarn.Visible) ShowSaveList();
        else CloseSaves();
    }

    private void FillSaves()
    {
        foreach (var c in _saveCards.GetChildren())
        {
            _saveCards.RemoveChild(c);
            c.QueueFree();
        }
        var list = _main.Saves.List();
        if (TouchMode.On) FitSaves(0);
        foreach (var s in list) SaveCard(s);
        _saveCards.Columns = Math.Clamp(list.Count, 1, SavesAcross);
        var rows = (list.Count + SavesAcross - 1) / SavesAcross;
        // two rows, and the top of a third to show that there is more
        var high = rows * (SaveHeight + Between) - Between;
        _saveScroll.CustomMinimumSize = TouchMode.On ? FitSaves(high) : new Vector2(1144, Math.Clamp(high, 0, 2 * (SaveHeight + Between) + 60));
        _saveScroll.Visible = list.Count > 0;
    }

    private void SaveCard(SaveSlots.Slot s)
    {
        var soft = new Color(0.62f, 0.68f, 0.75f);
        // the bin lies on the card but is no part of it: a miss does not load the city
        var place = new Control { CustomMinimumSize = new Vector2(_saveWide, SaveHeight), MouseFilter = Control.MouseFilterEnum.Pass };
        _saveCards.AddChild(place);
        var (card, picture, info) = PictureCard(place, SaveHeight);
        card.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        // the wheel goes on to the wall
        card.MouseFilter = Control.MouseFilterEnum.Pass;
        if (s.Thumbnail is { } path && Image.LoadFromFile(path) is { } img && !img.IsEmpty()) picture.Texture = ImageTexture.CreateFromImage(img);
        // the list stays until the city is there: a save that cannot be read leaves the others to choose from
        card.Pressed += () => _main.LoadCity(s.Id);

        HBoxContainer Line(int apart)
        {
            var r = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            r.AddThemeConstantOverride("separation", apart);
            info.AddChild(r);
            return r;
        }
        void Say(Control parent, string text, int size, Color color)
        {
            var l = NewLabel(parent, size, color);
            l.Text = text;
            l.MouseFilter = Control.MouseFilterEnum.Ignore;
        }
        var first = Line(10);
        Say(first, L10n.Date(s.Day), 21, Colors.White);
        first.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        if (s.Auto) Tag(first, L10n.T("autosave"));
        var second = Line(5);
        Say(second, s.SavedAt.ToString("MM/dd HH:mm"), 16, new Color(0.85f, 0.89f, 0.94f));
        second.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        NewIcon(second, "people", 14, soft);
        Say(second, Fmt(s.Population), 14, soft);
        second.AddChild(new Control { CustomMinimumSize = new Vector2(4, 0), MouseFilter = Control.MouseFilterEnum.Ignore });
        NewIcon(second, "coin", 14, soft);
        Say(second, Fmt(s.Money), 14, soft);

        var bin = NewButton(place, "garbage", px: 22);
        bin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, margin: 17);
        bin.GrowHorizontal = Control.GrowDirection.Begin;
        var armed = false;
        void Dress(bool arm)
        {
            armed = arm;
            bin.Icon = Icons.Texture("garbage", 44, arm ? Colors.White : null);
            foreach (var (state, alpha) in new[] { ("normal", 0.8f), ("hover", 1f) })
            {
                var box = Panel();
                box.BgColor = arm ? new Color(Palette.Bad, alpha) : new Color(0.07f, 0.09f, 0.12f, alpha);
                (box.ShadowSize, box.CornerRadiusTopLeft, box.CornerRadiusTopRight, box.CornerRadiusBottomLeft, box.CornerRadiusBottomRight) = (0, 9, 9, 9, 9);
                bin.AddThemeStyleboxOverride(state, box);
            }
        }
        Dress(false);
        bin.Pressed += () =>
        {
            if (!armed)
            {
                Dress(true);
                return;
            }
            _main.Saves.Delete(s.Id);
            Web.KeepFiles();
            FillSaves();
        };
        Tip(bin, "deleteSave");

        // only on the card that is pointed at; a finger cannot point, so there it always shows
        var always = TouchMode.On || DisplayServer.IsTouchscreenAvailable();
        bin.Visible = always;
        var (onCard, onBin) = (false, false);
        void Look() => Callable.From(() =>
        {
            if (!IsInstanceValid(bin)) return;
            bin.Visible = always || onCard || onBin;
            // a finger is gone after every press, also after the first of the two
            if (!TouchMode.On && !onCard && !onBin && armed) Dress(false);
        }).CallDeferred();
        card.MouseEntered += () => { onCard = true; Look(); };
        card.MouseExited += () => { onCard = false; Look(); };
        bin.MouseEntered += () => { onBin = true; Look(); };
        bin.MouseExited += () => { onBin = false; Look(); };
    }

    private static void Tag(Control parent, string text)
    {
        var tag = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        tag.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.45f, 0.75f, 1f, 0.22f), CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7, ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 1, ContentMarginBottom = 1 });
        parent.AddChild(tag);
        var l = NewLabel(tag, 14, new Color(0.72f, 0.88f, 1f));
        l.Text = text;
        l.MouseFilter = Control.MouseFilterEnum.Ignore;
    }

    /// <summary>Where a card and its bin are, for the automated tour; the bin is there once the card is pointed at.</summary>
    internal Vector2 SaveRowPoint(int i) => ((Control)_saveCards.GetChild(i)).GetGlobalRect().GetCenter();
    internal Vector2 SaveBinPoint(int i) => _saveCards.GetChild(i).GetChild<Control>(1).GetGlobalRect().GetCenter();
    internal Vector2 SaveButtonPoint => _saveButton.GetGlobalRect().GetCenter();
    internal Vector2 LoadButtonPoint => _loadButton.GetGlobalRect().GetCenter();
    internal Vector2 NewCityPoint => _newCity.GetGlobalRect().GetCenter();
    internal Vector2 NewConfirmPoint => _newConfirm.GetGlobalRect().GetCenter();

    /// <summary>The save button glows for a moment once the save is written.</summary>
    public void Saved()
    {
        _saveButton.Modulate = Palette.Good.Lightened(0.3f);
        CreateTween().TweenProperty(_saveButton, "modulate", Colors.White, 0.8f);
    }
}
