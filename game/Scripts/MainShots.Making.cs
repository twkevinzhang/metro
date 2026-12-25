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
        await Button(_hud.LinkButtons(true).ChipPoint(-1), MouseButton.Left);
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
}
