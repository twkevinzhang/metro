using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Development only: pictures of the zoning maps in both languages, far and near, at every quality.</summary>
public partial class Main
{
    private async Task MapShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(true);
        var (tongue, quality) = (Settings.Language, Settings.Quality);
        await Wait(1);
        var y = Grid.Size / 2;
        Int2 home = default;
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 5_000_000;
            for (var i = 0; i < 72000 * 2; i++) w.Step();
            // one of everything, next to each other, whatever the town has grown
            foreach (var z in new[] { ZoneType.Residential, ZoneType.Commercial })
            foreach (var low in new[] { false, true })
            {
                var some = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned } && b.Zone == z && b.Low == low).Take(60).ToList();
                for (var k = 0; k < some.Count; k++) some[k]!.Level = (byte)(1 + k % 3);
                if (low && z == ZoneType.Residential && some.Count > 0) home = some[0]!.Cell;
            }
        });
        _buildings.Invalidate();
        SetSpeed(GameSpeed.Paused);
        async Task Look(string name, Int2 at, float dist, float pitch)
        {
            Rig.Target = new Vector3(at.X * 24, 0, at.Y * 24);
            Rig.Distance = dist;
            Rig.Pitch = Mathf.DegToRad(pitch);
            Rig.Yaw = 0;
            await Wait(1.5);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"maps {name} focus={Domains.Focus}");
        }
        foreach (var (tag, language) in new[] { ("zh", 0), ("en", 1) })
        {
            Settings.SetLanguage(language);
            Tools.Browse(Domain.Zones);
            await Look($"use-{tag}", new(30, y - 4), 900, 52);
            Domains.SetView(OpenCity.Game.Domains.Views[Domain.Zones].ToList().FindIndex(v => v.Key == "zones.level"));
            await Look($"level-{tag}", new(30, y - 4), 900, 52);
            Domains.Focus = 1;
            await Look($"level-focus-{tag}", new(30, y - 4), 900, 52);
            Domains.Focus = -1;
            Tools.Browse(Domain.Industry);
            await Look($"industry-{tag}", new(30, y - 4), 900, 52);
        }
        Settings.SetLanguage(0);
        // what each sort of building lacks for its next level
        Tools.SetTool(Tool.Inspect);
        Host.ReadLocked(w => _selected = w.Buildings.First(b => b is { Kind: BuildingKind.Zoned, Abandoned: false } && w.UpgradeNeeds(b) != UpgradeNeed.None)!.Cell);
        await Look("card-grow", home, 420, 45);
        GD.Print($"maps needs={_data.Selected?.Needs}");
        for (var q = 0; q < 4; q++)
        {
            Settings.SetQuality(q);
            Tools.Browse(Domain.Zones);
            await Look($"q{q}-use-near", home, 260, 40);
        }
        Settings.SetQuality(quality);
        Tools.SetTool(Tool.Inspect);
        // a small road and an avenue out to the east: cars on their way in and out, some of them waiting
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 50_000_000;
            w.PlaceRoad(new(54, 70), new(Grid.Size - 1, 70), 2);
            w.PlaceRoad(new(54, 80), new(Grid.Size - 1, 80), 4);
            while (w.Clock.MinuteOfDay != 8 * 60) w.Step();
            GD.Print($"maps gates={w.Gates.Count} queued={w.QueuedOutside} outsiders={w.ExternalWorkers}");
        });
        await Look("gate-far", new(Grid.Size + 4, 75), 900, 35);
        await Look("gate-near", new(Grid.Size - 1, 70), 200, 35);
        await Look("gate-highway", new(SimWorld.HighwayX, 0), 400, 35);
        // land nobody can move onto, the name on every card, and a building held where no street is
        Int2 park = new(60, 62), police = default, school = default;
        Host.ReadLocked(w =>
        {
            w.PlaceRoad(new(54, 65), new(72, 65), 2);
            w.PaintIndustry(park, park + new Int2(2, 2), IndustryKind.Headquarters);
            w.PaintIndustry(park + new Int2(4, 2), park + new Int2(6, 2), IndustryKind.Logistics);
            police = w.Buildings.First(b => b is { Kind: BuildingKind.PoliceStation })!.Cell;
            school = w.Buildings.First(b => b is { Kind: BuildingKind.ElementarySchool })!.Cell;
            foreach (var b in w.Buildings.Where(b => b is { Industry: IndustryKind.Manufacturing, Abandoned: false }).Take(12)) (b!.Industry, b.Level) = (IndustryKind.Headquarters, 3);
        });
        _buildings.Invalidate();
        _bubbles.Invalidate();
        await Look("land-plain", park + new Int2(3, 2), 330, 45);
        Domains.Set(Domain.Industry, 0);
        await Look("land-map", park + new Int2(3, 2), 330, 45);
        Domains.Set(Domain.None);
        foreach (var (name, at) in new[] { ("police", police), ("school", school), ("home", home) })
        {
            _selected = at;
            await Look($"name-{name}", at, 330, 45);
        }
        _selected = null;
        Tools.SetTool(Tool.Police);
        Rig.Target = new Vector3(64 * 24, 0, 60 * 24);
        Rig.Distance = 420;
        await Wait(0.5);
        await Mouse(new Int2(63, 57), null);
        await Wait(0.5);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "roadless.png"));
        Tools.SetTool(Tool.Inspect);
        Domains.Set(Domain.None);
        // a metro line to the outside, seen in the town, on its map and while the next one is being drawn
        Int2 station = default, edge = new(0, 66);
        Host.ReadLocked(w =>
        {
            station = w.Buildings.First(b => b is { Kind: BuildingKind.MetroStation })!.Cell;
            GD.Print($"maps portal={w.CreateMetroLine([station, edge], false)} at {station}");
            while (w.Clock.MinuteOfDay != 7 * 60 + 40) w.Step();
            GD.Print($"maps outside={w.OutsideLines} boarded={w.BuildingOn(edge)?.BoardedToday}");
        });
        await Look("portal-near", edge, 160, 35);
        await Look("portal-back", edge + new Int2(2, 0), 110, 25);
        Domains.Set(Domain.Metro, 0);
        await Look("portal-map", new(4, 66), 700, 45);
        Tools.SetTool(Tool.MetroLine);
        await Look("portal-draw", new(8, 66), 900, 45);
        Settings.SetLanguage(1);
        Tools.SetTool(Tool.Inspect);
        _selected = edge;
        await Look("portal-card-en", edge, 300, 45);
        Settings.SetLanguage(0);
        await Look("plain-near", home, 200, 35);
        Settings.SetLanguage(tongue);
        GetTree().Quit();
    }
}
