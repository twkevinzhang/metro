using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>The start screen (<c>--start=folder</c>): with and without saves, that nothing behind it can be reached, and every way out of it. Leaves the real pointer alone.</summary>
    private async Task StartShots(string dir)
    {
        Directory.CreateDirectory(dir);
        Saves = new SaveSlots(Path.Combine(dir, "slots"));
        string State()
        {
            var (tick, money) = (0L, 0L);
            Host.ReadLocked(w => (tick, money) = (w.Clock.Tick, w.Budget.Money));
            return $"choosing={_hud.Choosing} speed={Host.Speed} tick={tick} money={money} tool={Tools.Tool} saves={Saves.List().Count} view={Rig.Target.Round()}/{Rig.Distance:0}/{Rig.Yaw:0.00}";
        }

        _hud.ShowStart();
        await Wait(1.5);
        Snap(dir, "1-no-saves");
        var before = State();
        var size = GetViewport().GetVisibleRect().Size;
        // where the tools, the speeds, and the save and load buttons are in the game, and a road drawn across the land beside the cards
        for (var x = 180f; x < size.X - 180; x += 54) await Tap(new Vector2(x, size.Y - 50));
        foreach (var x in new[] { 272f, 314, 356, 398 }) await Tap(new Vector2(x, 100));
        foreach (var x in new[] { 106f, 52 }) await Tap(new Vector2(size.X - x, 700));
        foreach (var key in new[] { Key.Space, Key.Key1, Key.Key3, Key.F5, Key.F9, Key.W, Key.Q }) await Press(key);
        foreach (var pressed in new[] { true, false })
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = pressed, Position = ToWindow(new(60, 500)), GlobalPosition = ToWindow(new(60, 500)) });
        await Wait(0.3);
        GD.Print($"START before    {before}\nSTART after     {State()}  untouched={before == State()}");

        await Tap(_hud.GearPoint);
        await Wait(0.3);
        Snap(dir, "2-settings");
        await Tap(_hud.GearPoint);

        PlayDemo(DemoSize.Transit);
        await Wait(3);
        GD.Print($"START demo      {State()}");
        Snap(dir, "3-demo");
        SaveCity();
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        _hud.ShowStart();
        await Wait(0.3);
        await Point(_hud.StartNewPoint);
        await Wait(0.3);
        Snap(dir, "4-with-save");
        await Tap(_hud.StartLoadPoint);
        await Wait(0.3);
        Snap(dir, "5-list");
        await Tap(_hud.CloseSavesPoint);
        GD.Print($"START closed    choosing={_hud.Choosing} cards={_hud.CardsShown}");
        await Tap(_hud.StartLoadPoint);
        // a save that cannot be read
        var city = Path.Combine(dir, "slots", Saves.List()[0].Id + ".json");
        var good = File.ReadAllBytes(city);
        File.WriteAllText(city, "broken");
        await Tap(_hud.SaveRowPoint(0));
        await Wait(0.5);
        GD.Print($"START unread    choosing={_hud.Choosing} list={_hud.SavesShown}");
        File.WriteAllBytes(city, good);
        await Tap(_hud.SaveRowPoint(0));
        await Wait(2);
        GD.Print($"START loaded    {State()}");
        SetSpeed(GameSpeed.Paused);
        _hud.ShowStart();
        await Wait(0.3);
        await Tap(_hud.StartNewPoint);
        await Wait(1.5);
        GD.Print($"START new       {State()}");
        Snap(dir, "6-new");
        GetTree().Quit();
    }

    /// <summary>Points, clicks and types without moving the real pointer.</summary>
    private async Task Point(Vector2 at)
    {
        Input.ParseInputEvent(new InputEventMouseMotion { Position = ToWindow(at), GlobalPosition = ToWindow(at) });
        await Wait(0.15);
    }

    private async Task Tap(Vector2 at)
    {
        await Point(at);
        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = ToWindow(at), GlobalPosition = ToWindow(at) });
            await Wait(0.15);
        }
    }

    private async Task Press(Key key)
    {
        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { Pressed = pressed, Keycode = key, PhysicalKeycode = key });
            await Wait(0.15);
        }
    }

    /// <summary>The saves in the middle of a game (<c>--save-wall=folder</c>): the wall, its bins, the question before a new city, and that the game stands still behind it.</summary>
    private async Task SaveWallShots(string dir)
    {
        Directory.CreateDirectory(dir);
        Saves = new SaveSlots(Path.Combine(dir, "slots"));
        var at = DateTime.Now.AddDays(-1);
        DemoSize? shown = null;
        foreach (var (size, x, y, auto) in new[] { (DemoSize.Roads, 14, 80, false), (DemoSize.Roads, 60, 79, true), (DemoSize.Transit, 37, 74, false), (DemoSize.Transit, 47, 79, true), (DemoSize.Small, 40, 81, false), (DemoSize.Small, 34, 70, true), (DemoSize.Small, 50, 80, false) })
        {
            if (size != shown) PlayDemo(size);
            shown = size;
            Rig.Target = new Vector3(x * Grid.CellMeters, 0, y * Grid.CellMeters);
            Rig.Distance = 520;
            await Wait(0.9);
            var picture = await Picture();
            at = at.AddMinutes(47);
            Host.ReadLocked(w => { if (auto) Saves.AddAuto(new(w), at, picture); else Saves.Add(w, at, picture); });
        }
        // three hours on, for the light: the city is not looked at for anything else
        Host.ReadLocked(w => w.Clock.Tick += 9000);
        SetSpeed(GameSpeed.Fast);
        await Wait(0.5);
        string State()
        {
            var tick = 0L;
            Host.ReadLocked(w => tick = w.Clock.Tick);
            return $"speed={Host.Speed} tick={tick} tool={Tools.Tool} saves={Saves.List().Count} view={Rig.Target.Round()}/{Rig.Distance:0}";
        }
        Tools.SetTool(Tool.Road2);
        await Tap(_hud.LoadButtonPoint);
        await Wait(0.4);
        Snap(dir, "1-wall");
        var before = State();
        var size0 = GetViewport().GetVisibleRect().Size;
        for (var x = 180f; x < 480; x += 54) await Tap(new Vector2(x, size0.Y - 50));
        foreach (var y in new[] { 45f, 100, 500 }) await Tap(new Vector2(150, y));
        foreach (var key in new[] { Key.Space, Key.Key3, Key.F5, Key.F9, Key.W }) await Press(key);
        GD.Print($"WALL before  {before}\nWALL after   {State()}  untouched={before == State()}");

        await Point(_hud.SaveRowPoint(1));
        await Wait(0.2);
        Snap(dir, "2-pointed");
        await Tap(_hud.SaveBinPoint(1));
        await Wait(0.2);
        Snap(dir, "3-armed");
        var kept = Saves.List().Count;
        await Point(_hud.SaveRowPoint(0));
        await Point(_hud.SaveRowPoint(1));
        await Tap(_hud.SaveBinPoint(1));
        GD.Print($"WALL bin     before={kept} left and pressed once={Saves.List().Count} covered={Covered}");
        await Tap(_hud.SaveBinPoint(1));
        GD.Print($"WALL bin     pressed twice={Saves.List().Count} covered={Covered}");

        await Tap(_hud.NewCityPoint);
        await Wait(0.3);
        Snap(dir, "4-question");
        await Press(Key.Escape);
        GD.Print($"WALL escape  covered={Covered}");
        await Press(Key.Escape);
        await Wait(0.3);
        GD.Print($"WALL escape  covered={Covered} {State()}");
        SetSpeed(GameSpeed.Paused);
        await Tap(_hud.LoadButtonPoint);
        await Tap(_hud.CloseSavesPoint);
        GD.Print($"WALL paused  covered={Covered} speed={Host.Speed}");
        await Tap(_hud.LoadButtonPoint);
        await Wait(0.3);
        await Tap(_hud.SaveRowPoint(3));
        await Wait(1);
        GD.Print($"WALL loaded  covered={Covered} {State()}");
        Snap(dir, "5-loaded");
        GetTree().Quit();
    }

    /// <summary>Takes the pictures on the cards of the start screen anew (<c>--start-pictures=game/assets/start</c>), for when a demo city is played again.</summary>
    private async Task StartPictures(string dir)
    {
        Directory.CreateDirectory(dir);
        // what is wrong with a city is not what it looks like
        _hud.Visible = _bubbles.Visible = false;
        async Task Take(string name, Vector2 cell, float distance, float pitch, float yaw)
        {
            await Wait(0.5);
            Rig.Target = new Vector3(cell.X * Grid.CellMeters, 0, cell.Y * Grid.CellMeters);
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (distance, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            await Wait(1.8);
            RenderingServer.ForceDraw();
            var img = GetViewport().GetTexture().GetImage();
            var high = img.GetWidth() * 9 / 16;
            img = img.GetRegion(new Rect2I(0, Math.Max(0, (img.GetHeight() - high) / 2), img.GetWidth(), Math.Min(high, img.GetHeight())));
            img.Resize(1120, 630, Image.Interpolation.Lanczos);
            img.SaveJpg(Path.Combine(dir, name + ".jpg"), 0.88f);
            Host.ReadLocked(w => GD.Print($"PICTURE {name} hour={w.Clock.HourOfDay:0.0} people={w.Population}"));
        }
        NewCity(false);
        await Take("new", new(16, 80), 420, 34, -35);
        PlayDemo(DemoSize.Small);
        await Take("small", new(40, 81), 1000, 42, -35);
        PlayDemo(DemoSize.Roads);
        await Take("roads", new(14, 80), 420, 32, -60);
        PlayDemo(DemoSize.Transit);
        await Take("transit", new(37, 74), 280, 27, -35);
        GetTree().Quit();
    }
}
