using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The list of saves: newest on top, a click plays one, the bin asks twice before it deletes.</summary>
public partial class Hud
{
    private PanelContainer _saves = null!;
    private VBoxContainer _saveRows = null!;
    private Button _saveButton = null!, _startLoad = null!, _newCity = null!, _newConfirm = null!;
    /// <summary>The two cities of the start screen, to be played from here as well.</summary>
    private readonly List<Button> _demos = [];
    private ScrollContainer _saveScroll = null!;
    private VBoxContainer _newWarn = null!;
    /// <summary>The list was opened from the start screen, which comes back if it is closed.</summary>
    private bool _savesFromStart;

    private void BuildSaves(Control root)
    {
        _saves = NewPanel(root, 0.94f);
        _saves.Visible = false;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        _saves.AddChild(col);
        var head = new HBoxContainer();
        col.AddChild(head);
        _newCity = NewButton(head, "plus", px: 22);
        _newCity.Pressed += AskNewCity;
        Tip(_newCity, "new");
        foreach (var (size, icon, key) in new[] { (DemoSize.Small, "starSmall", "demo.small"), (DemoSize.Roads, "starCar", "demo.roads"), (DemoSize.Transit, "starMetro", "demo.transit") })
        {
            var demo = NewButton(head, icon, new Color(1f, 0.85f, 0.4f), px: 22);
            demo.Pressed += () =>
            {
                _saves.Visible = false;
                _main.PlayDemo(size);
            };
            Tip(demo, key);
            _demos.Add(demo);
        }
        head.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var close = NewButton(head, "cross", px: 22);
        Tip(close, "close");
        close.Pressed += CloseSaves;

        // starting over leaves this city behind: say what becomes of it and wait for a yes
        _newWarn = new VBoxContainer { Visible = false, CustomMinimumSize = new Vector2(470, 0) };
        _newWarn.AddThemeConstantOverride("separation", 18);
        col.AddChild(_newWarn);
        var warn = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        warn.AddThemeConstantOverride("separation", 10);
        _newWarn.AddChild(warn);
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
        _newWarn.AddChild(answers);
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
        _newConfirm.Pressed += () =>
        {
            _saves.Visible = false;
            _main.NewCity(false);
        };

        var scroll = _saveScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(470, 0) };
        col.AddChild(scroll);
        _saveRows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _saveRows.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_saveRows);
    }

    public void OpenSaves(bool fromStart = false)
    {
        _savesFromStart = fromStart;
        _start.Visible = false;
        ShowSaveList();
        _saves.Visible = true;
    }

    private void ShowSaveList()
    {
        _newWarn.Visible = false;
        _saveScroll.Visible = true;
        _newCity.Visible = true;
        foreach (var demo in _demos) demo.Visible = true;
        FillSaves();
    }

    /// <summary>From the start screen there is no city to lose, so a new one starts at once.</summary>
    internal void AskNewCity()
    {
        if (_savesFromStart)
        {
            _saves.Visible = false;
            _main.NewCity(false);
            return;
        }
        _saveScroll.Visible = false;
        _newCity.Visible = false;
        foreach (var demo in _demos) demo.Visible = false;
        _newWarn.Visible = true;
    }

    private void CloseSaves()
    {
        _saves.Visible = false;
        if (_savesFromStart) _start.Visible = true;
    }

    private void FillSaves()
    {
        foreach (var c in _saveRows.GetChildren()) c.QueueFree();
        var list = _main.Saves.List();
        foreach (var s in list) SaveRow(s);
        // room for three rows before it scrolls
        var scroll = (ScrollContainer)_saveRows.GetParent();
        scroll.CustomMinimumSize = new Vector2(470, Math.Min(list.Count, 3) * 128);
        _startLoad.Disabled = list.Count == 0;
    }

    private void SaveRow(SaveSlots.Slot s)
    {
        var row = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        var normal = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.04f), CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9, CornerRadiusBottomLeft = 9, CornerRadiusBottomRight = 9, ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 8, ContentMarginBottom = 8 };
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(1, 1, 1, 0.14f);
        row.AddThemeStyleboxOverride("panel", normal);
        row.MouseEntered += () => row.AddThemeStyleboxOverride("panel", hover);
        row.MouseExited += () => row.AddThemeStyleboxOverride("panel", normal);
        row.GuiInput += e =>
        {
            if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
            _saves.Visible = false;
            _main.LoadCity(s.Id);
        };
        _saveRows.AddChild(row);

        var line = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 14);
        row.AddChild(line);
        var pic = new TextureRect
        {
            CustomMinimumSize = new Vector2(160, 100),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        if (s.Thumbnail is { } path && Image.LoadFromFile(path) is { } img && !img.IsEmpty()) pic.Texture = ImageTexture.CreateFromImage(img);
        else pic.Texture = Icons.Texture("star", 96, new Color(1, 1, 1, 0.25f));
        line.AddChild(pic);

        var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        info.AddThemeConstantOverride("separation", 4);
        line.AddChild(info);
        var when = Fact(info, "clock", s.SavedAt.ToString("MM/dd HH:mm"), new Color(0.8f, 0.85f, 0.92f), 17);
        if (s.Auto) Tag(when, L10n.T("autosave"));
        Fact(info, "sun", L10n.Date(s.Day), new Color(1f, 0.85f, 0.4f));
        Fact(info, "people", Fmt(s.Population), new Color(0.8f, 0.85f, 0.92f));
        Fact(info, "coin", Fmt(s.Money), new Color(1f, 0.82f, 0.3f));

        var bin = NewButton(line, "garbage", px: 22);
        bin.SizeFlagsVertical = Control.SizeFlags.ShrinkEnd;
        var armed = false;
        bin.Pressed += () =>
        {
            if (!armed)
            {
                armed = true;
                bin.Icon = Icons.Texture("garbage", 44, Palette.Bad);
                bin.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(Palette.Bad, 0.25f), CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9, CornerRadiusBottomLeft = 9, CornerRadiusBottomRight = 9, ContentMarginLeft = 9, ContentMarginRight = 9, ContentMarginTop = 8, ContentMarginBottom = 8 });
                return;
            }
            _main.Saves.Delete(s.Id);
            FillSaves();
        };
        Tip(bin, "deleteSave");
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

    private static HBoxContainer Fact(Control parent, string icon, string text, Color tint, int size = 15)
    {
        var r = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        r.AddThemeConstantOverride("separation", 6);
        parent.AddChild(r);
        NewIcon(r, icon, 16, tint);
        var l = NewLabel(r, size);
        l.Text = text;
        l.MouseFilter = Control.MouseFilterEnum.Ignore;
        return r;
    }

    /// <summary>Where a row and its bin are, for the automated tour.</summary>
    internal Vector2 SaveRowPoint(int i) => ((Control)_saveRows.GetChild(i)).GetGlobalRect().Position + new Vector2(90, 60);
    internal Vector2 SaveBinPoint(int i) => ((Control)_saveRows.GetChild(i)).FindChildren("*", "Button", true, false)[0] is Control b ? b.GetGlobalRect().GetCenter() : default;
    internal Vector2 SaveButtonPoint => _saveButton.GetGlobalRect().GetCenter();
    internal Vector2 StartLoadPoint => _startLoad.GetGlobalRect().GetCenter();
    internal void ShowStart() => _start.Visible = true;
    internal Vector2 NewCityPoint => _newCity.GetGlobalRect().GetCenter();
    internal Vector2 NewConfirmPoint => _newConfirm.GetGlobalRect().GetCenter();

    /// <summary>The save button glows for a moment once the save is written.</summary>
    public void Saved()
    {
        _saveButton.Modulate = Palette.Good.Lightened(0.3f);
        CreateTween().TweenProperty(_saveButton, "modulate", Colors.White, 0.8f);
    }
}
