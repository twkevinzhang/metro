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
        async Task Point(Vector2 at)
        {
            Input.ParseInputEvent(new InputEventMouseMotion { Position = ToWindow(at), GlobalPosition = ToWindow(at) });
            await Wait(0.15);
        }
        async Task Tap(Vector2 at)
        {
            await Point(at);
            foreach (var pressed in new[] { true, false })
            {
                Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = ToWindow(at), GlobalPosition = ToWindow(at) });
                await Wait(0.15);
            }
        }
        async Task Press(Key key)
        {
            foreach (var pressed in new[] { true, false })
            {
                Input.ParseInputEvent(new InputEventKey { Pressed = pressed, Keycode = key, PhysicalKeycode = key });
                await Wait(0.15);
            }
        }
        string State()
        {
            var (tick, money) = (0L, 0L);
            Host.ReadLocked(w => (tick, money) = (w.Clock.Tick, w.Budget.Money));
            return $"choosing={Choosing} speed={Host.Speed} tick={tick} money={money} tool={Tools.Tool} saves={Saves.List().Count} view={Rig.Target.Round()}/{Rig.Distance:0}/{Rig.Yaw:0.00}";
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
        GD.Print($"START closed    choosing={Choosing} cards={_hud.CardsShown}");
        await Tap(_hud.StartLoadPoint);
        // a save that cannot be read
        var city = Path.Combine(dir, "slots", Saves.List()[0].Id + ".json");
        var good = File.ReadAllBytes(city);
        File.WriteAllText(city, "broken");
        await Tap(_hud.SaveRowPoint(0));
        await Wait(0.5);
        GD.Print($"START unread    choosing={Choosing} list={_hud.SavesShown}");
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
