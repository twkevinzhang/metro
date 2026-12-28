using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>Builds, tears down and draws a line, and takes it all back with the button and the keys, without the real pointer (<c>--undo=folder</c>).</summary>
    private async Task UndoShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        const int y = 40;
        Vector2 On(Int2 at) => Rig.Camera.UnprojectPosition(new Vector3((at.X + 0.5f) * 24, 0, (at.Y + 0.5f) * 24));
        async Task Press(Vector2 screen, bool down)
        {
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = ToWindow(screen), GlobalPosition = ToWindow(screen) });
            await Wait(0.15);
        }
        async Task Drag(Int2 a, Int2 b)
        {
            Tools.Held = On(a);
            await Wait(0.15);
            await Press(On(a), true);
            Tools.Held = On(b);
            await Wait(0.15);
            await Press(On(b), false);
        }
        async Task Over(Vector2 at)
        {
            Input.ParseInputEvent(new InputEventMouseMotion { Position = ToWindow(at), GlobalPosition = ToWindow(at) });
            await Wait(0.3);
        }
        async Task Click()
        {
            await Over(_hud.UndoPoint);
            await Press(_hud.UndoPoint, true);
            await Press(_hud.UndoPoint, false);
        }
        async Task Keys()
        {
            var mac = OS.GetName() == "macOS";
            foreach (var down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { Keycode = Key.Z, PhysicalKeycode = Key.Z, MetaPressed = mac, CtrlPressed = !mac, Pressed = down });
            await Wait(0.3);
        }
        async Task Shot(string name)
        {
            await Wait(0.4);
            Snap(dir, name);
            Host.ReadLocked(w => GD.Print($"UNDO {name} works={_hud.UndoWorks} cells={w.UndoCells?.Count ?? 0} roads={w.Roads.RoadCellCount} buildings={w.Buildings.Count(b => b is not null)} homes={w.Zones.Count(z => z == ZoneType.Residential)} lines={w.Metro.Lines.Count} pending={Tools.Drawn} money={w.Budget.Money}"));
        }

        NewCity(false);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 500_000;
            w.PlaceRoad(new(38, y), new(66, y), 4);
            w.PlaceRoad(new(50, y - 7), new(50, y + 7), 2);
            w.PaintZone(new(40, y + 1), new(48, y + 1), ZoneType.Residential);
            w.PlaceUtility(new(44, y - 1), BuildingKind.SmallPark);
            w.PlaceUtility(new(46, y - 1), BuildingKind.SmallPark);
            w.PlaceUtility(new(56, y + 1), BuildingKind.PowerPlant);
            w.PlaceUtility(new(59, y + 1), BuildingKind.WaterPump);
            w.Prebuild(60);
            foreach (var x in new[] { 48, 52, 62 }) w.PlaceStation(new(x, y - 1));
        });
        Rig.Target = new Vector3(52 * 24, 0, y * 24);
        (Rig.Distance, Rig.Pitch, Rig.Yaw) = (480, Mathf.DegToRad(55), 0);
        await Wait(0.7);
        await Shot("1-nothing-yet");
        Tools.SetTool(Tool.Road4);
        await Drag(new(54, y - 6), new(62, y - 3));
        await Shot("2-road");
        Tools.SetTool(Tool.Inspect);
        Tools.SetTool(Tool.Bulldoze);
        await Drag(new(42, y - 1), new(47, y + 1));
        await Shot("3-torn-down");
        await Over(_hud.UndoPoint);
        await Shot("4-over-the-button");
        await Click();
        await Shot("5-stands-again");
        await Over(On(new(50, y - 10)));
        await Keys();
        await Shot("6-no-road");
        Tools.SetTool(Tool.MetroLine);
        foreach (var x in new[] { 48, 52, 62 }) await Drag(new(x, y - 1), new(x, y - 1));
        await Shot("7-line-half-drawn");
        await Keys();
        await Shot("8-one-stop-less");
        GetTree().Quit();
    }
}
