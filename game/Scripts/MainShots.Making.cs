using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>Pictures of what the pointer says while something is about to be built (<c>--making=folder</c>).</summary>
    private async Task MakingShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(true);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        async Task Hold(string name, Tool tool, Int2 a, Int2 b)
        {
            Tools.SetTool(tool);
            Rig.Target = new Vector3((b.X + 0.5f) * 24, 0, (b.Y + 0.5f) * 24);
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (330, Mathf.DegToRad(60), 0);
            await Wait(0.7);
            await Mouse(a, a == b ? null : true);
            await Mouse(b, null);
            await Wait(0.3);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"MAKING {name} why={Tools.PreviewWhy} inway={Tools.PreviewInWay} cost={Tools.PreviewCost} gone={string.Join(',', Tools.PreviewGone)}");
            Tools.PutAway();
        }
        Int2 home = default, plant = default;
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 5_000_000;
            home = w.Buildings.First(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential } && w.DisplacedByLot(b.Cell, BuildingKind.PowerPlant).Count > 2 && w.CanPlace(b.Cell, BuildingKind.PowerPlant))!.Cell;
            plant = w.Buildings.First(b => b is { Kind: not (BuildingKind.Zoned or BuildingKind.MetroPortal) })!.Cell;
        });
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            await Hold("1-plant-" + tag, Tool.Power, home, home);
            await Hold("2-homes-over-many-" + tag, Tool.ZoneC, home, home + new Int2(9, 9));
            await Hold("3-in-the-way-" + tag, Tool.Power, plant, plant);
        }
        GetTree().Quit();
    }

    /// <summary>Builds lines with nothing but the mouse and takes pictures on the way (<c>--linking=folder</c>).</summary>
    private async Task LinkingShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(false);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        const int y = 90;
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 5_000_000;
            w.PlaceRoad(new(30, y), new(70, y), 4);
            w.PlaceRoad(new(30, y + 12), new(70, y + 12), 4);
            w.PlaceRoad(new(30, y + 1), new(30, y + 11), 4);
            w.PlaceRoad(new(70, y + 1), new(70, y + 11), 4);
            w.PlaceUtility(new(34, y - 2), BuildingKind.BusDepot);
        });
        Rig.Target = new Vector3(50 * 24, 0, (y + 10) * 24);
        Settings.SetLanguage(0);
        (Rig.Distance, Rig.Pitch, Rig.Yaw) = (900, Mathf.DegToRad(65), 0);
        await Wait(0.7);
        async Task Shot(string name)
        {
            await Wait(0.4);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            Host.ReadLocked(w => GD.Print($"LINKING {name} why={Tools.PreviewWhy} cost={Tools.PreviewCost} to={Tools.LinkTo} money={w.Budget.Money} metro={string.Join(';', w.Metro.Lines.Select(l => l.Stations.Count + (l.Loop ? "o" : "-")))} bus={string.Join(';', w.Buses.Lines.Select(l => l.Stops.Count + (l.Loop ? "o" : "-")))} stops={w.Buses.Stops.Count}"));
        }
        async Task Click(Int2 at, string? name = null)
        {
            await Mouse(at, null);
            if (name is not null) await Shot(name);
            await Mouse(at, true);
            await Mouse(at, false);
            _hud.AnswerPay(true);
            await Wait(0.3);
        }
        _hud.PressTool(Tool.Station);
        await Click(new(40, y - 1), "01-first");
        await Click(new(50, y - 1), "02-second");
        await Click(new(60, y - 1), "03-third");
        await Click(new(45, y - 1), "04-between");
        await Click(new(50, y - 1), "05-refused");
        _hud.PressTool(Tool.BusStop);
        await Click(new(43, y), "06-bus-first");
        await Click(new(48, y), "07-bus-second");
        await Click(new(48, y + 12), "08-bus-round");
        await Click(new(43, y), "09-bus-loop");
        await Button(_hud.LinkButtons(true).StripPoint(-1), MouseButton.Left);
        await Click(new(60, y + 12), "10-bus-new");
        await Click(new(48, y + 12), "11-bus-interchange");
        _hud.PressTool(Tool.MetroLine);
        await Click(new(60, y - 1));
        await Shot("12-extend-start");
        await Button(_hud.LinkButtons(false).LoopPoint, MouseButton.Left);
        await Wait(0.3);
        _hud.AnswerPay(true);
        await Shot("13-extend-loop");
        _hud.PressTool(Tool.BusLine);
        foreach (var at in new Int2[] { new(43, y), new(48, y), new(60, y + 12) }) await Click(at);
        await Shot("14-drawn");
        await Button(_hud.LinkButtons(true).OpenPoint, MouseButton.Left);
        await Shot("15-opened");
        foreach (var at in new Int2[] { new(43, y), new(48, y), new(60, y + 12) }) await Click(at);
        await Button(_hud.LinkButtons(true).LoopPoint, MouseButton.Left);
        await Shot("16-looped");
        // the lines to choose from: a circle, one with more stops than there is room for, as many lines as there can be, and one pointed at
        _hud.PressTool(Tool.Station);
        await Shot("20-strips-metro");
        _hud.PressTool(Tool.BusStop);
        await Shot("21-strips-few");
        Host.ReadLocked(w =>
        {
            for (var x = 32; x < 70; x += 3) if (!w.Buses.Stops.ContainsKey(Grid.Index(x, y))) w.ToggleBusStop(new(x, y));
            w.CreateBusLine([.. Enumerable.Range(0, 12).Select(i => new Int2(32 + i * 3, y))], false);
            for (var x = 32; w.Buses.Lines.Count < BusNetwork.MaxLines; x += 3) w.CreateBusLine([new(x, y), new(x + 3, y), new(x + 6, y)], false);
        });
        await Wait(0.3);
        await Shot("22-strips-full");
        var strip = _hud.LinkButtons(true).StripPoint(Tools.LinkLines[1].Id);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = ToWindow(strip), GlobalPosition = ToWindow(strip) });
        await Shot("23-strips-pointed");
        GD.Print($"LINKING pointed lit={Tools.Lit}=={Tools.LinkLines[1].Id}");
        // the bin of a bus line goes at the second press, that of a metro line asks first
        async Task Point(Vector2 at)
        {
            Input.ParseInputEvent(new InputEventMouseMotion { Position = ToWindow(at), GlobalPosition = ToWindow(at) });
            await Wait(0.3);
        }
        var doomed = Tools.LinkLines[3].Id;
        await Point(_hud.LinkButtons(true).StripPoint(doomed));
        await Shot("24-bin");
        await Button(_hud.LinkButtons(true).BinPoint(doomed), MouseButton.Left);
        await Wait(0.3);
        GD.Print($"LINKING bin once lines={Tools.LinkLines.Count}==12");
        await Shot("25-bin-armed");
        await Button(_hud.LinkButtons(true).BinPoint(doomed), MouseButton.Left);
        await Wait(0.5);
        GD.Print($"LINKING bin twice lines={Tools.LinkLines.Count}==11 gone={Tools.LinkLines.All(l => l.Id != doomed)}");
        await Shot("26-bin-gone");
        _hud.PressTool(Tool.Station);
        await Wait(0.3);
        var tube = Tools.LinkLines[0].Id;
        await Point(_hud.LinkButtons(false).StripPoint(tube));
        await Shot("27-metro-bin");
        await Button(_hud.LinkButtons(false).BinPoint(tube), MouseButton.Left);
        await Wait(0.3);
        await Shot("28-metro-asks");
        _hud.Answer(true);
        await Wait(0.5);
        GD.Print($"LINKING metro lines={Tools.LinkLines.Count}==0");
        await Shot("29-metro-gone");
        Settings.SetAutoLink(false);
        _hud.PressTool(Tool.BusStop);
        await Click(new(55, y));
        await Shot("17-plain");
        await Click(new(55, y));
        await Shot("18-removed");
        Settings.SetAutoLink(true);
        Tools.PutAway();
        _hud.ShowSettings();
        await Shot("19-settings");
        GetTree().Quit();
    }

    /// <summary>Builds a station near two lines and pulls a line over to another, without the real pointer (<c>--pulling=folder</c>).</summary>
    private async Task PullingShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(false);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        const int y = 90;
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 5_000_000;
            foreach (var row in new[] { y, y + 3, y + 10, y + 20 }) w.PlaceRoad(new(30, row), new(70, row), 4);
            foreach (var at in new Int2[] { new(36, y - 1), new(50, y - 1), new(64, y - 1), new(36, y + 2), new(64, y + 2), new(43, y + 9), new(36, y + 19), new(64, y + 19) }) w.PlaceStation(at);
            w.CreateMetroLine([new(36, y - 1), new(50, y - 1), new(64, y - 1)], false);
            w.CreateMetroLine([new(36, y + 2), new(64, y + 2)], false);
            w.CreateMetroLine([new(36, y + 19), new(64, y + 19)], false);
        });
        Rig.Target = new Vector3(50 * 24, 0, (y + 6) * 24);
        (Rig.Distance, Rig.Pitch, Rig.Yaw) = (700, Mathf.DegToRad(65), 0);
        await Wait(0.7);
        async Task Point(Int2 at, bool? press = null)
        {
            var screen = Rig.Camera.UnprojectPosition(new Vector3((at.X + 0.5f) * 24, 0, (at.Y + 0.5f) * 24));
            Tools.Held = screen;
            await Wait(0.15);
            if (press is not { } p) return;
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = p, Position = ToWindow(screen), GlobalPosition = ToWindow(screen) });
            await Wait(0.15);
        }
        async Task Shot(string name)
        {
            await Wait(0.4);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            Host.ReadLocked(w => GD.Print($"PULLING {name} why={Tools.PreviewWhy} cost={Tools.PreviewCost} held={Tools.Pulling} asking={Asking} money={w.Budget.Money} lines={string.Join(';', w.Metro.Lines.Select(l => string.Join(',', l.Stations.Select(id => w.Buildings[id]!.Cell))))}"));
        }
        Tools.Browse(Domain.Metro);
        Domains.Set(Domain.Metro, 1);
        await Point(new(43, y - 1), true);
        await Shot("1-held");
        await Point(new(45, y + 5));
        await Shot("2-pulled");
        await Point(new(43, y + 9));
        await Shot("3-over-station");
        await Point(new(43, y + 9), false);
        await Shot("4-bill");
        _hud.AnswerPay(true);
        await Shot("5-joined");
        // let go beside every station, and over one it calls at already
        await Point(new(57, y - 1), true);
        await Point(new(57, y + 6), false);
        await Shot("6-sprung-back");
        await Point(new(57, y - 1), true);
        await Point(new(43, y + 9));
        await Shot("7-refused");
        await Point(new(43, y + 9), false);
        _hud.PressTool(Tool.Station);
        await Point(new(57, y + 1));
        await Shot("8-near-two");
        await Point(new(57, y + 1), true);
        await Point(new(57, y + 1), false);
        _hud.AnswerPay(true);
        await Shot("9-on-both");
        GetTree().Quit();
    }
}
