using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Development checks of the touch controls, and pictures of every panel.</summary>
public partial class Main
{
    /// <summary>Every panel over a city that stands still (--touchpanels=DIR), to look at and to compare before and after a change.</summary>
    private async Task TouchPanelShots(string dir)
    {
        Directory.CreateDirectory(dir);
        await Wait(1.5);
        async Task Shot(string name)
        {
            await Wait(0.5);
            // a window behind others is not drawn by itself
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
        await Shot("00-start");
        _hud.HideStart();
        PlayDemo(DemoSize.Small);
        SetSpeed(GameSpeed.Paused);
        await Wait(1.5);
        await Shot("01-plain");
        foreach (var (tool, variant, name) in new[]
                 {
                     (Tool.Road2, false, "roads"), (Tool.Road2, true, "decks"), (Tool.Diamond, false, "interchanges"), (Tool.ZoneR, false, "homes"), (Tool.IndM, false, "industry"),
                     (Tool.School1, false, "education"), (Tool.ParkS, false, "parks"), (Tool.Power, false, "power"), (Tool.Station, false, "metro"), (Tool.BusStop, false, "bus"),
                 })
        {
            LeaveCity();
            await Wait(0.2);
            if (!_hud.ToolsShown) await FingerTap(_hud.BuildPoint);
            await Wait(0.2);
            await FingerTap(_hud.ToolPoint(tool, variant));
            await Shot("10-tray-" + name);
        }
        LeaveCity();
        await Wait(0.2);
        if (!_hud.ToolsShown) await FingerTap(_hud.BuildPoint);
        await Shot("02-tools");
        LeaveCity();
        await FingerTap(_hud.DoorPoint("open.money"));
        await Shot("05-money");
        LeaveCity();
        Tools.SetTool(Tool.Road4);
        await Shot("03-in-hand");
        Tools.SetTool(Tool.Station);
        await Shot("04-station-in-hand");
        LeaveCity();
        Tools.Browse(Domain.Events);
        _hud.PressTool(Tool.Event);
        await Shot("11-events");
        foreach (var (domain, views) in OpenCity.Game.Domains.Views)
        {
            LeaveCity();
            Domains.Set(domain, views.Length - 1);
            await Wait(0.5);
            await Shot($"20-map-{domain}");
        }
        LeaveCity();
        Int2 home = default, plant = default;
        Host.ReadLocked(w =>
        {
            foreach (var b in w.Buildings)
            {
                if (b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Occupants: > 0 } && home == default) home = b.Cell;
                if (b is { Kind: BuildingKind.PowerPlant }) plant = b.Cell;
            }
        });
        foreach (var (cell, name) in new[] { (home, "home"), (plant, "plant") })
        {
            (Rig.Target, Rig.Distance) = (new Vector3(cell.X * 24, 0, cell.Y * 24), 260);
            Select(cell);
            await Wait(1);
            await Shot("30-card-" + name);
        }
        ClearSelection();
        PlayDemo(DemoSize.Transit);
        SetSpeed(GameSpeed.Paused);
        await Wait(1.5);
        Host.ReadLocked(w => _selectedMetro = w.Metro.Lines[0].Id);
        await Shot("31-line");
        ClearSelection();
        _hud.ShowSettings();
        await Shot("40-settings");
        _hud.HideSettings();
        _hud.ShowJump();
        await Shot("40-jump");
        LeaveCity();
        Ask("ask.metroLine", string.Format(L10n.T("ask.metroLine.d"), "12,000"), () => { });
        await Shot("41-ask");
        _hud.Answer(false);
        AskPay(new MetroQuote("pay.station", MetroNetwork.StationCost, MetroNetwork.StationUpkeep, 900), _ => { });
        await Shot("42-pay");
        _hud.AnswerPay(false);
        // the player's own saves stay out of this
        var folder = Directory.CreateTempSubdirectory("opencity-panels");
        Saves = new SaveSlots(folder.FullName);
        for (var i = 0; i < 4; i++) Host.ReadLocked(w => Saves.Add(w, new DateTime(2026, 1, 1 + i)));
        _hud.OpenSaves();
        await Shot("43-saves");
        if (TouchMode.On)
        {
            LeaveCity();
            _hud.HideStart();
            _hud.ShowJump(false);
            await Wait(0.3);
            foreach (var (tool, a, b) in new[] { (Tool.Road4, new Int2(30, 90), new Int2(38, 84)), (Tool.School1, new Int2(36, 84), new Int2(36, 84)), (Tool.Cloverleaf, new Int2(36, 84), new Int2(36, 84)) })
            {
                Tools.SetTool(tool);
                Tools.Draft.DragStart(a);
                Tools.Draft.DragMove(b);
                Tools.Draft.DragEnd();
                await Shot("50-draft-" + tool);
            }
        }
        folder.Delete(true);
        GD.Print("PANELS done");
        GetTree().Quit();
    }

    // ---------- playing with fingers ----------
    private void Finger(int finger, Vector2 at, bool down) =>
        Input.ParseInputEvent(new InputEventScreenTouch { Index = finger, Position = ToWindow(at), Pressed = down });

    private async Task Pull(int finger, Vector2 from, Vector2 to)
    {
        const int steps = 5;
        for (var i = 1; i <= steps; i++)
        {
            Input.ParseInputEvent(new InputEventScreenDrag { Index = finger, Position = ToWindow(from.Lerp(to, i / (float)steps)), Relative = ToWindow((to - from) / steps) - ToWindow(Vector2.Zero) });
            await Frames(1);
        }
    }

    private async Task Frames(int n)
    {
        for (var i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task FingerTap(Vector2 at)
    {
        Finger(0, at, true);
        await Frames(2);
        Finger(0, at, false);
        await Wait(0.15);
    }

    private Vector2 OnScreen(Int2 c) => Rig.Camera.UnprojectPosition(new Vector3((c.X + 0.5f) * Grid.CellMeters, 0, (c.Y + 0.5f) * Grid.CellMeters));

    /// <summary>Looks straight down with the cells between two corners where no panel is.</summary>
    private async Task Aim(Int2 a, Int2 b)
    {
        (Rig.Yaw, Rig.Pitch, Rig.Distance) = (0, Mathf.DegToRad(86), Math.Max(520, 60 * Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y) * 2)));
        var metres = Rig.Distance * 2 * Mathf.Tan(Mathf.DegToRad(20)) / GetViewport().GetVisibleRect().Size.Y;
        Rig.Target = new Vector3((a.X + b.X + 1) * Grid.CellMeters / 2f - 120 * metres, 0, (a.Y + b.Y + 1) * Grid.CellMeters / 2f - 25 * metres);
        Rig.Snap();
        await Frames(3);
    }

    /// <summary>Everything a player does with fingers, on a bare map (--touch --touchtest); needs no screen.
    /// The parts "city" and "panels" can be run apart (--touchtest=city).</summary>
    private async Task TouchTest(string? part)
    {
        GetWindow().Size = new Vector2I(1212, 540);
        // the player's own saves stay out of this
        var folder = Directory.CreateTempSubdirectory("opencity-touch");
        Saves = new SaveSlots(folder.FullName);
        _autosaves = true;
        _hud.HideStart();
        Enter(SimWorld.CreateNew(3), built: false);
        SetSpeed(GameSpeed.Paused);
        await Wait(1);
        GD.Print($"TOUCHTEST view={GetViewport().GetVisibleRect().Size}");
        T Ask<T>(Func<SimWorld, T> f) { T r = default!; Host.ReadLocked(w => r = f(w)); return r; }
        void Check(string name, bool ok, object? seen = null) => GD.Print($"TOUCHTEST {name} {(ok ? "ok" : "FAIL " + seen)}");
        int Roads() => Ask(w => w.Roads.RoadCellCount);
        long Money() => Ask(w => w.Budget.Money);
        async Task Settle() => await Wait(0.25);
        async Task Drag(Int2 a, Int2 b)
        {
            await Aim(a, b);
            // a tap lays the first piece, which is then pulled out
            await FingerTap(OnScreen(a));
            Finger(0, OnScreen(a), true);
            await Frames(1);
            await Pull(0, OnScreen(a), OnScreen(b));
            Finger(0, OnScreen(b), false);
            await Wait(0.15);
        }
        async Task Ok()
        {
            await FingerTap(_hud.OkPoint);
            await Settle();
        }
        async Task TapCell(Int2 c)
        {
            await Aim(c, c);
            await FingerTap(OnScreen(c));
        }
        Host.ReadLocked(w =>
        {
            w.PlaceRoad(new(SimWorld.StreetEndX, 80), new(28, 80), 4);
            w.Budget.Money = 5_000_000;
        });
        if (part is "panels")
        {
            Host.ReadLocked(w =>
            {
                w.PlaceRoad(new(28, 80), new(60, 80), 4);
                w.PlaceUtility(new(40, 81), BuildingKind.PoliceStation);
                w.PaintZone(new(30, 78), new(36, 79), ZoneType.Residential);
            });
            await Panels(TapCell, Check);
            folder.Delete(true);
            GD.Print("TOUCHTEST done");
            GetTree().Quit();
            return;
        }

        // a range waits for its yes
        Tools.SetTool(Tool.Road4);
        var (roads, money) = (Roads(), Money());
        await Drag(new(28, 80), new(45, 80));
        Check("road-waits", Roads() == roads && Tools.Draft.End == new Int2(45, 80) && _hud.OkShown, $"{Roads() - roads} {Tools.Draft.Start} {Tools.Draft.End} ok={_hud.OkShown}");
        await Ok();
        Check("road-built", Roads() > roads && Tools.Draft.End is null && Tools.Tool == Tool.Road4, $"{Roads() - roads} {Tools.Draft.End}");

        (roads, money) = (Roads(), Money());
        await Drag(new(30, 84), new(40, 84));
        await FingerTap(_hud.BackPoint);
        var once = Tools.Draft.End is null && Tools.Tool == Tool.Road4;
        await FingerTap(_hud.BackPoint);
        await Settle();
        Check("cancel", once && Tools.Tool == Tool.Inspect && Roads() == roads && Money() == money, $"{once} {Tools.Tool}");

        Tools.SetTool(Tool.Road2);
        await Aim(new(30, 84), new(40, 84));
        Vector2 from = OnScreen(new(32, 84)), bar = _hud.ChipPoint;
        await FingerTap(from);
        Finger(0, from, true);
        await Pull(0, from, bar);
        Finger(0, bar, false);
        await Settle();
        var left = Tools.Draft.End is not null && Tools.Tool == Tool.Road2;
        await TapCell(new(36, 84));
        Check("release-on-toolbar", left && Tools.Draft.Start == new Int2(36, 84) && Tools.Draft.End == new Int2(36, 84), $"{left} {Tools.Draft.Start} {Tools.Draft.End}");
        await FingerTap(_hud.BackPoint);

        // a second finger takes the drag back, and side by side the two do nothing
        roads = Roads();
        await Aim(new(30, 84), new(40, 84));
        Vector2 one = OnScreen(new(33, 84)), two = one + new Vector2(150, 0);
        await FingerTap(one);
        Finger(0, one, true);
        await Pull(0, one, one + new Vector2(60, 0));
        Finger(1, two, true);
        var at = Rig.Target;
        await Pull(0, one + new Vector2(60, 0), one + new Vector2(110, 0));
        await Pull(1, two, two + new Vector2(50, 0));
        Finger(0, one, false);
        Finger(1, two, false);
        await Settle();
        Check("two-fingers", Tools.Draft.Start == new Int2(33, 84) && Tools.Draft.End == new Int2(33, 84) && Roads() == roads && Rig.Target.DistanceTo(at) < 0.5f, $"{Tools.Draft.End} {at} {Rig.Target}");
        LeaveCity();

        // with a tool in hand one finger moves the map, but for what is laid out and roads that stand
        Tools.SetTool(Tool.School1);
        await TapCell(new(34, 84));
        async Task<Vector3> Slip(Vector2 a, Vector2 b)
        {
            var was = Rig.Target;
            Finger(0, a, true);
            await Frames(1);
            await Pull(0, a, b);
            await Wait(0.3);
            Finger(0, b, false);
            await Settle();
            return Rig.Target - was;
        }
        var land = OnScreen(new(34, 84)) + new Vector2(-220, 90);
        var moved = await Slip(land, land + new Vector2(100, 0));
        Check("tool-pan", moved.Length() > 20 && Tools.Draft.End == new Int2(34, 84), $"{moved} {Tools.Draft.End}");
        moved = await Slip(OnScreen(new(34, 84)), OnScreen(new(37, 84)));
        Check("tool-hold", moved.Length() < 0.5f && Tools.Draft.End == new Int2(37, 84), $"{moved} {Tools.Draft.End}");
        Tools.SetTool(Tool.Road2);
        await Aim(new(25, 80), new(25, 86));
        moved = await Slip(OnScreen(new(27, 80)), OnScreen(new(27, 85)));
        Check("road-from-road", moved.Length() < 0.5f && Tools.Draft.Start == new Int2(27, 80) && Tools.Draft.End == new Int2(27, 85), $"{moved} {Tools.Draft.Start} {Tools.Draft.End}");
        LeaveCity();
        await Aim(new(30, 84), new(40, 84));

        // let go of in motion the map goes on a little; at rest it does not
        var still = await Slip(land, land + new Vector2(200, 0));
        var before2 = Rig.Target;
        Finger(0, land, true);
        await Pull(0, land, land + new Vector2(200, 0));
        Finger(0, land + new Vector2(200, 0), false);
        await Wait(0.6);
        var flung = Rig.Target - before2;
        Check("glide", flung.Length() > still.Length() + 5, $"{still} {flung}");

        // a building pressed for long is picked up and goes along
        var park = new Int2(38, 86);
        Host.ReadLocked(w => { w.PlaceRoad(new(36, 85), new(42, 85), 2); w.PlaceUtility(park, BuildingKind.SmallPark); });
        await Aim(park, park);
        var stands = Ask(w => w.BuildingOn(park) is not null);
        Finger(0, OnScreen(park), true);
        await Wait(0.4);
        // as Android does
        Finger(0, OnScreen(park), true);
        await Wait(0.25);
        var picked = Tools.Tool == Tool.Move && Tools.Draft.End == park;
        await Pull(0, OnScreen(park), OnScreen(park + new Int2(2, 0)));
        Finger(0, OnScreen(park + new Int2(2, 0)), false);
        await Settle();
        Check("press-moves", stands && picked && Tools.Draft.End == park + new Int2(2, 0) && _hud.OkShown, $"{stands} {picked} {Tools.Tool} {Tools.Draft.End}");
        LeaveCity();
        Host.ReadLocked(w => w.Bulldoze(new(36, 85), new(42, 87)));

        // the camera
        async Task<(float, float, float, Vector3)> Fingers(Vector2 a, Vector2 b, Vector2 a2, Vector2 b2)
        {
            await Aim(new(30, 80), new(40, 80));
            Finger(0, a, true);
            Finger(1, b, true);
            await Frames(1);
            var before = Rig.Target;
            var start = (Rig.Yaw, Rig.Distance);
            await Pull(0, a, a2);
            await Pull(1, b, b2);
            await Frames(2);
            var drift = Rig.Target - before;
            Finger(0, a2, false);
            Finger(1, b2, false);
            await Settle();
            return (Rig.Yaw - start.Yaw, Rig.Distance / start.Distance, Rig.Pitch, drift);
        }
        var mid = new Vector2(600, 280);
        Vector2 x = new(60, 0), y = new(0, 60);
        var (yaw, zoom, _, slip) = await Fingers(mid - x, mid + x, mid - 2 * x, mid + 2 * x);
        Check("pinch", Math.Abs(zoom - 0.5f) < 0.02f && Math.Abs(yaw) < 0.01f && slip.Length() < 12, $"{zoom} {yaw} {slip}");
        (yaw, zoom, _, slip) = await Fingers(mid - x, mid + x, mid - y, mid + y);
        Check("twist", Math.Abs(yaw - Mathf.Pi / 2 * 1.6f) < 0.04f && slip.Length() < 12, $"{yaw} {zoom} {slip}");
        (Rig.Yaw, Rig.Pitch) = (2, Mathf.DegToRad(30));
        var pitch = Rig.Pitch;
        Finger(0, _hud.LevelPoint, true);
        await Frames(1);
        await Pull(0, _hud.LevelPoint, _hud.LevelPoint + new Vector2(0, 100));
        Finger(0, _hud.LevelPoint + new Vector2(0, 100), false);
        await Settle();
        Check("tilt", Rig.Pitch > pitch + 0.2f && Math.Abs(Rig.Yaw - 2) < 0.001f, $"{pitch} {Rig.Pitch} {Rig.Yaw}");
        // two fingers side by side do the same, wherever the map stays
        async Task Tilt(string name)
        {
            (Rig.Yaw, Rig.Pitch) = (2, Mathf.DegToRad(30));
            await Settle();
            var target = Rig.Target;
            Finger(0, mid - x, true);
            Finger(1, mid + x, true);
            for (var n = 1; n <= 10; n++)
            {
                await Pull(0, mid - x + new Vector2(0, 10 * (n - 1)), mid - x + new Vector2(0, 10 * n));
                await Pull(1, mid + x + new Vector2(0, 10 * (n - 1)), mid + x + new Vector2(0, 10 * n));
            }
            Finger(0, mid - x + new Vector2(0, 100), false);
            Finger(1, mid + x + new Vector2(0, 100), false);
            await Settle();
            Check(name, Rig.Pitch > Mathf.DegToRad(30) + 0.2f && Math.Abs(Rig.Yaw - 2) < 0.001f && Rig.Target.DistanceTo(target) < 0.5f && Tools.Draft.End is null, $"{Rig.Pitch} {Rig.Yaw} {target} {Rig.Target}");
        }
        await Tilt("tilt-fingers");
        Tools.SetTool(Tool.Road2);
        await Tilt("tilt-fingers-tool");
        LeaveCity();
        await Frames(3);
        await FingerTap(_hud.LevelPoint);
        Check("level", Math.Abs(Mathf.RadToDeg(Rig.Yaw) + 35) < 0.1f && Math.Abs(Mathf.RadToDeg(Rig.Pitch) - 48) < 0.1f, $"{Rig.Yaw} {Rig.Pitch}");
        // with nothing in hand one finger moves the map
        await Aim(new(30, 80), new(40, 80));
        var ground = Rig.GroundHit(mid)!.Value;
        Finger(0, mid, true);
        await Pull(0, mid, mid + new Vector2(80, 40));
        await Frames(2);
        slip = Rig.GroundHit(mid + new Vector2(80, 40))!.Value - ground;
        Finger(0, mid + new Vector2(80, 40), false);
        await Settle();
        Check("pan", slip.Length() < 5 && _selected is null, slip);

        // at the border of the screen the map goes along
        Tools.SetTool(Tool.Road2);
        await Aim(new(30, 88), new(40, 88));
        var edge = new Vector2(GetViewport().GetVisibleRect().Size.X - 15, OnScreen(new(33, 88)).Y);
        await FingerTap(OnScreen(new(33, 88)));
        Finger(0, OnScreen(new(33, 88)), true);
        await Pull(0, OnScreen(new(33, 88)), edge);
        var (cam, end) = (Rig.Target.X, Tools.Draft.End);
        await Wait(1);
        Check("edge", Rig.Target.X > cam + 50 && Tools.Draft.End!.Value.X > end!.Value.X + 2, $"{cam} {Rig.Target.X} {end} {Tools.Draft.End}");
        Finger(0, edge, false);
        await Settle();
        LeaveCity();

        // the city changes under what is laid out
        Tools.SetTool(Tool.ParkS);
        var plot = new Int2(38, 78);
        await TapCell(plot);
        var fitted = Tools.Fitting;
        Host.Enqueue(new PlaceUtility(plot, BuildingKind.SmallPark));
        await Settle();
        money = Money();
        await Ok();
        Check("stale", fitted && !Tools.Fitting && Money() == money && Tools.Draft.End == plot, $"{fitted} {Tools.Fitting} {Money() - money} {Tools.Draft.End}");
        plot = new(42, 78);
        await TapCell(plot);
        Host.ReadLocked(w => w.Budget.Money = 0);
        await Ok();
        Check("poor", Ask(w => w.BuildingOn(plot)) is null && Money() == 0 && Tools.Draft.End == plot, $"{Money()} {Tools.Draft.End}");
        Host.ReadLocked(w => w.Budget.Money = 5_000_000);
        LeaveCity();

        await EachTool(Drag, TapCell, Ok, Check);
        LeaveCity();
        if (part is null) await Panels(TapCell, Check);
        folder.Delete(true);
        GD.Print("TOUCHTEST done");
        GetTree().Quit();
    }

    /// <summary>What a finger does on the panels: holding, scrolling, tapping, and one of them at a time.</summary>
    private async Task Panels(Func<Int2, Task> tapCell, Action<string, bool, object?> check)
    {
        // held, a button says what it is and does nothing
        SetSpeed(GameSpeed.Normal);
        await Frames(2);
        var pause = _hud.SpeedPoint(GameSpeed.Paused);
        Finger(0, pause, true);
        await Wait(0.7);
        var said = _hud.Explained;
        Finger(0, pause, false);
        await Wait(0.15);
        check("hold", said == L10n.Tip("pause") && _hud.Explained is null && Host.Speed == GameSpeed.Normal, $"{said} {_hud.Explained} {Host.Speed}");
        await FingerTap(pause);
        var plain = Host.Speed == GameSpeed.Paused;
        var allowed = Settings.TimeJump;
        Settings.SetTimeJump(true);
        // the clock opens the time jump when tapped, and only says so when held
        var clock = _hud.DoorPoint("open.jump");
        Finger(0, clock, true);
        await Wait(0.7);
        said = _hud.Explained;
        Finger(0, clock, false);
        await Wait(0.15);
        var stayed = !_hud.JumpOpen;
        await FingerTap(clock);
        check("hold-door", plain && said is not null && stayed && _hud.JumpOpen, $"{plain} {said} {stayed} {_hud.JumpOpen}");
        _hud.ShowJump(false);
        Settings.SetTimeJump(allowed);

        // the settings take the place of the card
        var home = new Int2(-1, -1);
        Host.ReadLocked(w => home = w.Buildings.Find(b => b is { Kind: BuildingKind.PoliceStation })!.Cell);
        await tapCell(home);
        await Wait(0.2);
        var before = _hud.CardShown;
        await FingerTap(_hud.GearPoint);
        var hidden = _hud.SettingsShown && !_hud.CardShown;
        await FingerTap(_hud.GearPoint);
        check("one-panel", before && hidden && !_hud.SettingsOpen, $"{before} {hidden} {_hud.CardShown}");
        LeaveCity();

        // the way out is where the way in was
        var corner = _hud.BuildPoint;
        await FingerTap(corner);
        await Frames(2);
        var tools = _hud.ToolsShown;
        await FingerTap(corner);
        await Frames(2);
        check("tools-close", tools && !_hud.ToolsShown, $"{tools} {_hud.ToolsShown}");
        foreach (var door in new[] { "open.money", "open.people", "open.happiness", "open.demand" })
        {
            await FingerTap(_hud.DoorPoint(door));
            await Frames(2);
            var lit = _hud.DoorLit(door);
            await FingerTap(_hud.DoorPoint(door));
            await Frames(2);
            check("lit-" + door, lit && !_hud.DoorLit(door), $"{lit} {_hud.DoorLit(door)}");
        }
        await FingerTap(_hud.BuildPoint);
        await Frames(2);
        await FingerTap(_hud.ToolPoint(Tool.Road2));
        await Wait(0.1);
        var open = _hud.TrayOpen;
        await FingerTap(_hud.CardPoint(Tool.Road4));
        var folded = !_hud.TrayOpen && !_hud.ToolsShown && Tools.Tool == Tool.Road4;
        await Frames(2);
        await FingerTap(_hud.ChipPoint);
        check("tray-folds", open && folded && _hud.TrayOpen, $"{open} {folded} {_hud.TrayOpen} {Tools.Tool}");
        // the figures of the map take the place of its tools, and make way for them again
        await Frames(2);
        await FingerTap(_hud.LookPoint);
        await Frames(2);
        var read = _hud.MapShown && !_hud.ToolsShown;
        await FingerTap(_hud.BuildPoint);
        await Frames(2);
        check("figures", read && !_hud.MapShown && _hud.ToolsShown && _hud.TrayOpen, $"{read} {_hud.MapShown} {_hud.ToolsShown} {_hud.TrayOpen}");
        LeaveCity();
        // the same button goes faster and round again
        SetSpeed(GameSpeed.Normal);
        var speeds = "";
        for (var i = 0; i < 3; i++)
        {
            await Frames(2);
            await FingerTap(_hud.SpeedPoint(Host.Speed));
            speeds += (int)Host.Speed;
        }
        check("speeds", speeds == "231", speeds);

        // a chart is the switch for its map when tapped, not when it is scrolled by
        Domains.Set(Domain.Homes);
        await Wait(0.3);
        if (_hud.OtherChart() is { } chart)
        {
            await Frames(3);
            var (view, on) = (Domains.ViewIndex, chart.GetGlobalRect().Position + new Vector2(30, 16));
            Finger(0, on, true);
            await Pull(0, on, on - new Vector2(0, 60));
            Finger(0, on - new Vector2(0, 60), false);
            await Wait(0.2);
            var same = Domains.ViewIndex == view;
            await FingerTap(_hud.OtherChart()!.GetGlobalRect().Position + new Vector2(30, 16));
            await Wait(0.2);
            check("chart", same && Domains.ViewIndex != view, $"{view} {same} {Domains.ViewIndex}");
        }
        else check("chart", false, "no chart");
        LeaveCity();

        for (var i = 0; i < 6; i++) Host.ReadLocked(w => Saves.Add(w, DateTime.Now));
        var was = -1;
        Host.ReadLocked(w => was = w.Roads.RoadCellCount);
        _hud.OpenSaves();
        await Wait(0.2);
        var row = _hud.SaveRowPoint(0);
        var top = _hud.SaveListed.Y;
        Finger(0, row, true);
        await Frames(2);
        await Pull(0, row, row - new Vector2(0, 100));
        Finger(0, row - new Vector2(0, 100), false);
        await Wait(0.3);
        check("scroll-saves", _hud.SavesOpen && _hud.SaveListed.Y < top - 30, $"{_hud.SavesOpen} {top} {_hud.SaveListed.Y}");
        _hud.OpenSaves();
        await Wait(0.2);
        await FingerTap(_hud.SaveBinPoint(0));
        check("bin-asks", _hud.SavesOpen && Saves.List().Count == 6, $"{_hud.SavesOpen} {Saves.List().Count}");
        Host.ReadLocked(w => w.PlaceRoad(new(28, 100), new(40, 100), 2));
        await FingerTap(_hud.SaveRowPoint(1));
        await Wait(0.3);
        var now = -1;
        Host.ReadLocked(w => now = w.Roads.RoadCellCount);
        check("tap-save", !_hud.SavesOpen && now == was, $"{_hud.SavesOpen} {was} {now}");

        // the phone's own back gesture, one step at a time
        void Back() => Notification((int)NotificationWMGoBackRequest);
        await FingerTap(_hud.BuildPoint);
        await Frames(2);
        await FingerTap(_hud.ToolPoint(Tool.Road2));
        await Frames(2);
        await FingerTap(_hud.CardPoint(Tool.Road4));
        await tapCell(new(30, 90));
        var steps = new System.Collections.Generic.List<string>();
        for (var i = 0; i < 5; i++)
        {
            steps.Add($"{_hud.SettingsOpen},{Tools.Draft.End is not null},{Tools.Tool},{Domains.Current}");
            Back();
            await Frames(3);
        }
        check("back", steps[0] == "False,True,Road4,Roads" && steps[1] == "False,False,Road4,Roads"
            && steps[2] == "False,False,Inspect,Roads" && steps[3] == "False,False,Inspect,None" && steps[4] == steps[3], string.Join(" | ", steps));
        await FingerTap(_hud.GearPoint);
        var settings = _hud.SettingsOpen;
        Back();
        check("back-settings", settings && !_hud.SettingsOpen, $"{settings} {_hud.SettingsOpen}");
        Ask("ask.metroLine", "", () => { });
        Back();
        check("back-question", !Asking, null);

        // put aside with a finger still down, then taken up again
        SetSpeed(GameSpeed.Normal);
        await tapCell(new(30, 90));
        Finger(0, new Vector2(600, 300), true);
        Host.Enqueue(new PlaceRoad(new(28, 104), new(40, 104), 2));
        await Wait(0.3);
        Notification((int)NotificationApplicationPaused);
        var kept = Saves.List().Count(s => s.Auto);
        var stopped = Host.Speed == GameSpeed.Paused;
        Host.ReadLocked(w => home = w.Buildings.Find(b => b is { Kind: BuildingKind.PoliceStation })!.Cell);
        ClearSelection();
        await tapCell(home);
        await Wait(0.2);
        check("background", stopped && kept == 1 && _hud.CardShown, $"{stopped} {kept} {_hud.CardShown}");
        // a call takes the finger away: that is no tap
        _hud.OpenSaves();
        await Wait(0.2);
        Finger(0, _hud.SaveRowPoint(0), true);
        await Frames(2);
        Input.ParseInputEvent(new InputEventScreenTouch { Index = 0, Position = ToWindow(_hud.SaveRowPoint(0)), Pressed = false, Canceled = true });
        await Wait(0.2);
        check("canceled-tap", _hud.SavesOpen, null);
        // a finger never lies quite still
        var saves = Saves.List().Count;
        _hud.OpenSaves();
        await Wait(0.2);
        for (var i = 0; i < 2; i++)
        {
            var bin = _hud.SaveBinPoint(0);
            Finger(0, bin, true);
            await Frames(2);
            await Pull(0, bin, bin + new Vector2(0, 5));
            Finger(0, bin + new Vector2(0, 5), false);
            await Wait(0.2);
        }
        check("shaky-bin", Saves.List().Count == saves - 1, $"{saves} {Saves.List().Count}");
        Back();

        // a jump ahead stops where it is
        long Now() { long t = 0; Host.ReadLocked(w => t = w.Clock.Tick); return t; }
        var began = Now();
        Host.SkipTo(began + 7 * SimClock.TicksPerDay);
        await Frames(2);
        Notification((int)NotificationApplicationPaused);
        await Wait(0.5);
        check("background-jump", Host.SkipProgress is null && Now() < began + 7 * SimClock.TicksPerDay, $"{Host.SkipProgress} {Now() - began}");
        await Wait(1.5);

        // neither a bare new map nor a lost city is worth a save
        void NoAutos()
        {
            foreach (var s in Saves.List().Where(s => s.Auto)) Saves.Delete(s.Id);
        }
        NoAutos();
        Host.ReadLocked(w => w.Budget.Bankrupt = true);
        Notification((int)NotificationApplicationPaused);
        var lost = Saves.List().Any(s => s.Auto);
        Enter(SimWorld.CreateNew(3), built: false);
        await Frames(2);
        Notification((int)NotificationApplicationPaused);
        var bare = Saves.List().Any(s => s.Auto);
        Host.Enqueue(new PlaceRoad(new(SimWorld.StreetEndX, 80), new(28, 80), 4));
        await Wait(0.3);
        Notification((int)NotificationApplicationPaused);
        check("autosave-worth", !lost && !bare && Saves.List().Any(s => s.Auto), $"{lost} {bare} {Saves.List().Count(s => s.Auto)}");

        // on the start screen: the second finger went up, then the game was put aside with the first still down
        _playing = false;
        Vector2 one = new(500, 280), two = new(700, 280);
        Finger(0, one, true);
        Finger(1, two, true);
        await Frames(2);
        Finger(1, two, false);
        await Frames(2);
        Notification((int)NotificationApplicationPaused);
        var stood = Rig.Target;
        Finger(3, one, true);
        await Frames(1);
        await Pull(3, one, one + new Vector2(80, 0));
        Finger(3, one + new Vector2(80, 0), false);
        await Wait(0.2);
        check("background-fingers", Rig.Target.DistanceTo(stood) > 5, $"{stood} {Rig.Target}");
        NoAutos();
        Notification((int)NotificationApplicationPaused);
        check("background-start", Saves.List().All(s => !s.Auto), null);
    }

    /// <summary>One thing built, painted or torn down with every tool.</summary>
    private async Task EachTool(Func<Int2, Int2, Task> drag, Func<Int2, Task> tapCell, Func<Task> ok, Action<string, bool, object?> check)
    {
        T Ask<T>(Func<SimWorld, T> f) { T r = default!; Host.ReadLocked(w => r = f(w)); return r; }
        var count = 0;
        async Task Span(Tool tool, Int2 a, Int2 b, Func<SimWorld, bool> done, bool raised = false)
        {
            Tools.SetRaised(raised);
            Tools.SetTool(tool);
            await drag(a, b);
            var early = Ask(done);
            await ok();
            count++;
            check($"tool-{tool}{(raised ? "-raised" : "")}", !early && Ask(done), $"early={early} why={Tools.PreviewWhy} draft={Tools.Draft.Start}-{Tools.Draft.End}");
        }
        static int At(int cx, int cy) => Grid.Index(cx, cy);
        await Span(Tool.Road2, new(35, 74), new(35, 86), w => w.Roads.IsRoad(new Int2(35, 85)));
        await Span(Tool.OneWay, new(35, 76), new(35, 77), w => w.Roads.OneWay[At(35, 76)] >= 0);
        await Span(Tool.Road6, new(45, 80), new(56, 80), w => w.Roads.IsRoad(new Int2(55, 80)));
        await Span(Tool.ZoneR, new(29, 78), new(33, 79), w => w.Zones[At(30, 78)] == ZoneType.Residential);
        await Span(Tool.ZoneC, new(46, 78), new(49, 79), w => w.Zones[At(47, 79)] == ZoneType.Commercial);
        foreach (var (tool, i) in new[] { (Tool.IndM, 0), (Tool.IndL, 1), (Tool.IndE, 2), (Tool.IndH, 3) })
            await Span(tool, new(37 + 4 * i, 82), new(39 + 4 * i, 83), w => w.Industry[At(38 + 4 * i, 83)] == ToolController.Kind(tool));
        await Span(Tool.BusLane, new(37, 80), new(44, 80), w => w.Roads.BusLane[At(40, 80)]);
        await Span(Tool.Road4, new(60, 60), new(75, 60), w => w.Roads.IsCovered(At(70, 60)), raised: true);
        await Span(Tool.Bulldoze, new(35, 85), new(35, 86), w => !w.Roads.IsRoad(new Int2(35, 86)));

        // everything that is placed: the first plot by the street where it fits
        async Task Spot(Tool tool, Int2 c, Func<SimWorld, bool> done, Func<Task>? then = null)
        {
            await tapCell(c);
            var early = Ask(done);
            await ok();
            if (then is not null) await then();
            count++;
            check($"tool-{tool}", !early && Ask(done), $"at={c} early={early} why={Tools.PreviewWhy} tool={Tools.Tool} draft={Tools.Draft.End}");
        }
        Host.ReadLocked(w =>
        {
            // a long street with nothing on it
            w.PlaceRoad(new(56, 80), new(100, 80), 4);
            w.PlaceRoad(new(70, 80), new(70, 110), 4);
        });
        async Task Yes()
        {
            check("asks", Asking, null);
            _hud.AnswerPay(true);
            await Wait(0.25);
        }
        foreach (var tool in Enum.GetValues<Tool>())
        {
            if (ToolController.Placed(tool) is not { } kind) continue;
            int Standing(SimWorld w) { var n = 0; foreach (var b in w.Buildings) if (b?.Kind == kind) n++; return n; }
            var before = Ask(Standing);
            var size = Specs.Size(kind);
            var c = Ask(w =>
            {
                for (var cy = 81; cy < 108; cy++)
                for (var cx = 57; cx < 98; cx++)
                    if (w.CanPlace(new(cx, cy), kind) && w.AccessFor(new(cx, cy), size) >= 0) return new Int2(cx, cy);
                return new Int2(-1, -1);
            });
            Tools.SetTool(tool);
            await Spot(tool, c, w => Standing(w) == before + 1, tool == Tool.Station ? Yes : null);
        }
        Tools.SetTool(Tool.BusStop);
        await Spot(Tool.BusStop, new(31, 80), w => w.Buses.Stops.ContainsKey(At(31, 80)));
        await tapCell(new(42, 80));
        await ok();

        // lines: a tap adds a stop, the cross takes the last one off, the tick sends it
        // the stops may have begun a line by themselves
        var ran = Ask(w => w.Buses.Lines.Count);
        Tools.SetTool(Tool.BusLine);
        await tapCell(new(31, 80));
        var single = !Tools.Confirmable;
        await tapCell(new(42, 80));
        await FingerTap(_hud.BackPoint);
        var fewer = Tools.PendingLine.Count;
        await tapCell(new(42, 80));
        await ok();
        check("tool-BusLine", single && fewer == 1 && Ask(w => w.Buses.Lines.Count) == ran + 1 && Tools.PendingLine.Count == 0, $"{single} {fewer} {ran} {Ask(w => w.Buses.Lines.Count)}");

        Int2[] stations = Ask(w =>
        {
            var got = new System.Collections.Generic.List<Int2>();
            foreach (var b in w.Buildings) if (b is { Kind: BuildingKind.MetroStation }) got.Add(b.Cell);
            return got.ToArray();
        });
        var second = new Int2(47, 81);
        Host.ReadLocked(w =>
        {
            for (var cx = 80; cx < 98; cx++)
                if (w.CanPlaceStation(new(cx, 78))) { second = new(cx, 78); break; }
        });
        Tools.SetTool(Tool.Station);
        await tapCell(second);
        await ok();
        _hud.AnswerPay(true);
        await Wait(0.25);
        Tools.SetTool(Tool.MetroLine);
        await tapCell(stations[0]);
        await tapCell(second);
        await FingerTap(_hud.BackPoint);
        fewer = Tools.PendingMetro.Count;
        await tapCell(second);
        var price = Tools.PreviewCost;
        await ok();
        var asked = Asking;
        _hud.AnswerPay(true);
        await Wait(0.25);
        check("metro", fewer == 1 && price > 0 && asked && Ask(w => w.Metro.Lines.Count) == 1, $"{fewer} {price} {asked} {Ask(w => w.Metro.Lines.Count)}");

        // zones are lifted when they have been pulled out, turned, and laid down
        Tools.SetTool(Tool.CopyZones);
        await drag(new(29, 78), new(33, 79));
        var lifted = Tools.HoldingZones && Tools.Draft.End is null && Tools.CanTurn;
        await FingerTap(_hud.TurnItPoint);
        await tapCell(new(32, 83));
        var empty = Ask(w => w.Zones[At(32, 83)]) == ZoneType.None;
        await ok();
        check("copy", lifted && empty && Ask(w => w.Zones[At(32, 83)]) == ZoneType.Residential && Ask(w => w.Zones[At(32, 85)]) == ZoneType.Residential, $"{lifted} {empty} {Ask(w => w.Zones[At(32, 83)])}");
        await FingerTap(_hud.BackPoint);
        check("copy-dropped", !Tools.HoldingZones && Tools.Tool == Tool.CopyZones, Tools.Tool);

        // ramps on the elevated road, interchanges on crossings of their own
        Tools.SetRaised(false);
        Tools.SetTool(Tool.Ramp);
        Host.ReadLocked(w => w.PlaceRoad(new(56, 60), new(95, 60), 4));
        var foot = Ask(w =>
        {
            for (var cx = 56; cx < 95; cx++)
                if (w.RampOver(new(cx, 60), false, false) is { } r && w.WhyNoRamp(r) == Obstacle.None) return new Int2(cx, 60);
            return new Int2(-1, -1);
        });
        await Spot(Tool.Ramp, foot, w => w.Roads.Ramps.Count > 0);
        foreach (var tool in new[] { Tool.Diamond, Tool.Roundabout, Tool.Trumpet, Tool.Cloverleaf })
        {
            var shape = ToolController.Shape(tool)!.Value;
            var cross = new Int2(125, 30);
            Host.ReadLocked(w =>
            {
                w.Bulldoze(cross + new Int2(-30, -28), cross + new Int2(30, 28));
                w.PlaceRoad(cross + new Int2(-24, 0), cross + new Int2(24, 0), 4);
                w.PlaceRoad(cross + new Int2(0, -21), cross + new Int2(0, tool == Tool.Trumpet ? 0 : 21), 4);
            });
            await Wait(0.2);
            Tools.SetTool(tool);
            await tapCell(cross);
            // a trumpet fits one way round only
            await FingerTap(_hud.TurnItPoint);
            if (!Tools.Fitting) await FingerTap(_hud.TurnItPoint);
            await Spot(tool, cross, w =>
            {
                foreach (var it in w.Roads.Interchanges) if (it.Kind == shape) return true;
                return false;
            });
        }

        // looking, moving and holding an event
        var school = Ask(w => w.Buildings.Find(b => b is { Kind: BuildingKind.ElementarySchool })!);
        LeaveCity();
        await tapCell(school.Cell);
        await Wait(0.2);
        check("look", _data.Selected?.Id == school.Id, _data.Selected?.Id);
        var to = Ask(w =>
        {
            for (var d = 3; d < 40; d++)
            for (var k = -d; k <= d; k++)
                if (w.CanMove(school.Id, school.Cell + new Int2(k, d))) return school.Cell + new Int2(k, d);
            return school.Cell;
        });
        Tools.StartMove(school.Id);
        await Spot(Tool.Move, to, w => w.Buildings[school.Id]!.Cell == to);
        LeaveCity();
        Host.ReadLocked(w =>
        {
            w.Milestones.Reached[1] = 1;
            var lot = Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex).First(c => w.CanPlace(c, BuildingKind.ConventionCenter));
            w.PlaceUtility(lot, BuildingKind.ConventionCenter);
        });
        await Wait(0.3);
        _hud.PressTool(Tool.Event);
        _hud.PickEvent(EventKind.Sports);
        await Frames(2);
        check("tool-Event", _hud.EventsShown && !_hud.OkShown && _data.EventVenue is not null, $"{_hud.EventsShown} {_data.EventVenue}");
        GD.Print($"TOUCHTEST tools={count}");
    }
}
