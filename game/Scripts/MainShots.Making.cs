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
}
