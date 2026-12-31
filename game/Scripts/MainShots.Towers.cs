using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>Residential towers side by side and in a grown city (<c>--towers=folder</c>).</summary>
    private async Task TowerShots(string dir)
    {
        Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        _hud.Visible = false;
        async Task Look(string name, Vector3 at, float dist, float pitch, float yaw)
        {
            (Rig.Target, Rig.Distance, Rig.Pitch, Rig.Yaw) = (at, dist, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            await Wait(0.7);
            Snap(dir, name);
        }
        Host.Replace(SimWorld.CreateEmpty(1));
        SetSpeed(GameSpeed.Paused);
        _scenery.Visible = false;
        var row = Add(new Node3D());
        const int across = 10, rows = 3;
        int far = 0, near = 0;
        for (var i = 0; i < across * rows; i++)
        {
            var model = _buildings.Portrait(ZoneType.Residential, false, IndustryKind.None, 3, 100 + i, out var t, null, i / across * 5);
            (far, near) = (far + t.Far, near + t.Near);
            row.AddChild(model);
            model.Position = new Vector3((38 + i % across * 1.5f) * 24, 0, (70 + i / across * 2.6f) * 24);
        }
        GD.Print($"TOWERS triangles each: far {far / (across * rows)} near {near / (across * rows)}");
        JumpToHour(10);
        await Look("1-row", new Vector3(44.8f * 24, 20, 72.6f * 24), 430, 32, 14);
        await Look("2-near", new Vector3(41.8f * 24, 34, 75.2f * 24), 170, 16, 16);
        foreach (var child in row.GetChildren()) child.QueueFree();
        // every body at a corner: cars in at the front, and in from the right or the back
        Face mouth = new(FaceKind.Full, 7.4f, 0), blind = new(FaceKind.Blind, 0, 0);
        for (var i = 0; i < ZonedLot.TowerBodies * 2; i++)
        {
            var seed = 100 + i / ZonedLot.TowerBodies * 60;
            while ((int)(BuildingRenderer.Rand(seed, 17) * ZonedLot.TowerBodies) != i % ZonedLot.TowerBodies) seed++;
            var model = _buildings.Portrait(ZoneType.Residential, false, IndustryKind.None, 3, seed, out _, i < ZonedLot.TowerBodies ? [mouth, mouth, blind, blind] : [mouth, blind, mouth, blind]);
            row.AddChild(model);
            model.Position = new Vector3((38 + i % ZonedLot.TowerBodies * 1.5f) * 24, 0, (75 - i / ZonedLot.TowerBodies * 5) * 24);
        }
        await Look("5-front", new Vector3(42.4f * 24, 26, 75 * 24), 270, 22, 18);
        await Look("6-back", new Vector3(42.4f * 24, 26, 70 * 24), 270, 22, 198);
        foreach (var child in row.GetChildren()) child.QueueFree();
        // a street of every age: two blocks of homes from houses to towers, with a shop and a mall
        for (var age = 0; age < Sim.Looks.Ages; age++)
            for (var i = 0; i < 12; i++)
            {
                var (zone, low, level) = (i % 6) switch { 0 => (ZoneType.Residential, false, 1), 1 => (ZoneType.Commercial, true, 2), 4 => (ZoneType.Commercial, false, 2), 2 => (ZoneType.Residential, false, 2), _ => (ZoneType.Residential, false, 3) };
                var model = _buildings.Portrait(zone, low, IndustryKind.None, (byte)level, 300 + age * 40 + i, out _, null, Sim.Looks.Of(age, i / 6 + age % 3));
                row.AddChild(model);
                model.Position = new Vector3((38 + i * 1.12f + i / 6) * 24, 0, (70 + age * 9) * 24);
            }
        for (var age = 0; age < Sim.Looks.Ages; age++) await Look($"7-age-{age + 1}", new Vector3(44.6f * 24, 26, (70 + age * 9) * 24), 235, 22, 14);
        row.QueueFree();
        _scenery.Visible = true;
        PlayDemo(DemoSize.Transit);
        SetSpeed(GameSpeed.Paused);
        await Wait(1.5);
        // the place with the most towers around it
        Vector3 middle = default;
        Host.ReadLocked(w =>
        {
            var tall = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Level: 3 }).Select(b => b!.Cell).ToList();
            var best = tall.MaxBy(c => tall.Count(o => o.ManhattanTo(c) < 9));
            middle = BuildingRenderer.Center(best);
            GD.Print($"TOWERS {tall.Count} in the city, most around {best}");
        });
        foreach (var (tag, hour) in new[] { ("day", 10.0), ("night", 20.0) })
        {
            JumpToHour(hour);
            await Look($"3-block-{tag}", middle, 260, 32, 30);
            await Look($"4-skyline-{tag}", middle, 560, 18, 40);
        }
        GetTree().Quit();
    }
}
