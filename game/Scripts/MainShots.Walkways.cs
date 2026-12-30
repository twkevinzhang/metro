using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>A walking street, its service point and footbridges in a city that stands: in hand, by day and by night, and their cards (<c>--walkways=folder</c>).</summary>
    private async Task WalkwayShots(string dir)
    {
        Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        await Wait(0.5);
        PlayDemo(Enum.GetValues<DemoSize>()[0]);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        Int2 a = default, b = default, bridge = default;
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 1_000_000;
            var best = 0;
            foreach (var along in new[] { new Int2(1, 0), new Int2(0, 1) })
                for (var i = 0; i < Grid.CellCount; i++)
                {
                    var from = Grid.FromIndex(i);
                    var to = from + new Int2(along.X * 7, along.Y * 7);
                    if (!Grid.InBounds(to) || !Enumerable.Range(0, 8).All(k => w.Roads.Lanes[Grid.Index(from + new Int2(along.X * k, along.Y * k))] == 2)) continue;
                    var plan = w.PlanWalkway(from, to);
                    var malls = plan.OnFoot.Count(id => w.Buildings[id]!.IsMall);
                    if (plan.Why != Obstacle.None || plan.CutOff.Count > 0 || malls * 4 + plan.OnFoot.Count <= best) continue;
                    (best, a, b) = (malls * 4 + plan.OnFoot.Count, from, to);
                }
            GD.Print($"WALKWAY {a}-{b} score={best}");
        });
        void Aim(Int2 at, float distance, float pitch = 55, float yaw = 0)
        {
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (distance, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            Rig.Target = new Vector3((at.X + 0.5f) * Grid.CellMeters, 0, (at.Y + 0.5f) * Grid.CellMeters);
        }
        async Task At(Int2 at)
        {
            Tools.Held = Rig.Camera.UnprojectPosition(new Vector3((at.X + 0.5f) * Grid.CellMeters, 0, (at.Y + 0.5f) * Grid.CellMeters));
            await Wait(0.3);
        }
        async Task Press(bool down)
        {
            var at = ToWindow(Tools.Held!.Value);
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at });
            await Wait(0.3);
        }
        async Task Shot(string name)
        {
            await Wait(0.5);
            Snap(dir, name);
            Host.ReadLocked(w => GD.Print($"WALKWAY {name} why={Tools.PreviewWhy} cost={Tools.PreviewCost} onfoot={Tools.PreviewOnFoot} unserved={Tools.PreviewUnserved} cells={w.Roads.WalkwayCells} bridges={w.Crossings.Bridges.Count} hour={w.Clock.HourOfDay:0.0} says={w.AdviceFrom(Adviser.Parking)}"));
        }
        void Away()
        {
            Tools.PutAway();
            Domains.Set(Domain.None);
        }
        var middle = new Int2((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        Settings.SetLanguage(0);
        foreach (var (language, tag) in new[] { (1, "en"), (0, "zh") })
        {
            Settings.SetLanguage(language);
            Aim(middle, 420);
            _hud.PressTool(Tool.Walkway);
            await At(a);
            await Press(true);
            await At(b);
            await Shot($"01-hand-{tag}");
            if (language == 0) await Press(false);
            else Away();
        }
        await Wait(1);
        await Shot("02-laid-zh");
        Building? home = null, point = null;
        Host.ReadLocked(w => home = w.Buildings.Where(x => x is not null && SimWorld.ByHandcart(x)).OrderByDescending(x => x!.IsMall).ThenBy(x => x!.Cell.ManhattanTo(middle)).FirstOrDefault());
        GD.Print($"WALKWAY by handcart: {home?.Cell} mall={home?.IsMall}");
        Away();
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            if (home is null) break;
            Select(home.Cell);
            await Wait(0.8);
            await Shot($"03-card-without-{tag}");
            ClearSelection();
            _hud.PressTool(Tool.ServicePoint);
            await Wait(0.8);
            await Shot($"04-tray-{tag}");
            Away();
        }
        Settings.SetLanguage(0);
        Int2? lot = null;
        Host.ReadLocked(w => lot = (from y in Enumerable.Range(-12, 25) from x in Enumerable.Range(-12, 25) let c = middle + new Int2(x, y) orderby c.ManhattanTo(middle) where w.WhyNoLot(c, BuildingKind.ServicePoint) == Obstacle.None select (Int2?)c).FirstOrDefault());
        GD.Print($"WALKWAY point at {lot}");
        if (lot is { } site)
        {
            _hud.PressTool(Tool.ServicePoint);
            Aim(middle, 420);
            await At(site);
            await Shot("05-point-in-hand");
            await Press(true);
            await Press(false);
            Away();
            Host.ReadLocked(w => point = w.BuildingOn(site));
            Aim(site, 90, 34, 25);
            await Wait(1);
            await Shot("06-point-near");
            Aim(site, 90, 34, 205);
            await Shot("07-point-behind");
        }
        // some days on, and in the morning when the garbage is brought out
        Host.ReadLocked(w =>
        {
            w.BeginLeap();
            for (var day = w.Clock.Day; w.Clock.Day < day + 2 || w.Clock.HourOfDay < 5.9;) w.Step();
            w.EndLeap();
        });
        SetSpeed(GameSpeed.Normal);
        Aim(middle, 75, 28, a.X == b.X ? 8 : 98);
        await Wait(14);
        SetSpeed(GameSpeed.Paused);
        await Shot("08-carts");
        var carts = new List<Handcart>();
        Host.ReadLocked(w => w.Handcarts(carts));
        GD.Print($"WALKWAY carts={carts.Count} shown={_walkers.Life.Walkers.Count(p => p.Cart)}");
        Host.ReadLocked(w =>
        {
            w.BeginLeap();
            while (w.Clock.HourOfDay < 14) w.Step();
            w.EndLeap();
        });
        foreach (var (distance, pitch, yaw, name) in new[] { (60, 22, a.X == b.X ? 4 : 94, "09-street-near"), (160, 42, 30, "10-street"), (300, 60, 0, "11-street-far") })
        {
            Aim(middle, distance, pitch, yaw);
            await Wait(0.8);
            await Shot(name);
        }
        Aim(a, 110, 40, 30);
        await Shot("12-mouth-a");
        Aim(b, 110, 40, 30);
        await Shot("13-mouth-b");
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            foreach (var (name, x) in new[] { ("14-card-point", point), ("15-card-with", home) })
            {
                if (x is null) continue;
                Aim(x.Cell, 300);
                Select(x.Cell);
                await Wait(0.8);
                await Shot($"{name}-{tag}");
            }
            ClearSelection();
        }
        // those who live there keep their cars at a car park near by
        Building? flats = null, lot2 = null;
        Host.ReadLocked(w =>
        {
            flats = w.Buildings.FirstOrDefault(x => x is { Zone: ZoneType.Residential, Kind: BuildingKind.Zoned, Occupants: > 0 } && SimWorld.UsesCarParks(x));
            if (flats is null) return;
            var near = new HashSet<int>();
            var at = (from y in Enumerable.Range(-12, 25) from x in Enumerable.Range(-12, 25) let c = flats.Cell + new Int2(x, y) orderby c.ManhattanTo(flats.Cell) where w.WhyNoLot(c, BuildingKind.CarPark) == Obstacle.None select c)
                .FirstOrDefault(c => { w.ServedFrom(c, near); return near.Contains(flats.Id); });
            if (at == default || !w.PlaceUtility(at, BuildingKind.CarPark)) return;
            lot2 = w.BuildingOn(at);
            w.BeginLeap();
            for (var day = w.Clock.Day; w.Clock.Day < day + 2;) w.Step();
            w.EndLeap();
        });
        GD.Print($"WALKWAY flats={flats?.Cell} car park={lot2?.Cell}");
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            foreach (var (name, x) in new[] { ("22-card-flats", flats), ("23-card-car-park", lot2) })
            {
                if (x is null) continue;
                Aim(x.Cell, 300);
                Select(x.Cell);
                await Wait(0.8);
                await Shot($"{name}-{tag}");
            }
            ClearSelection();
        }
        Settings.SetLanguage(0);
        // a footbridge over the widest street there is
        Host.ReadLocked(w => bridge = Grid.FromIndex(Enumerable.Range(0, Grid.CellCount).Where(i => w.Roads.Lanes[i] >= 4 && !w.Roads.Highway[i] && w.WhyNoFootbridge(Grid.FromIndex(i)) == Obstacle.None).OrderByDescending(i => w.Roads.Lanes[i]).ThenBy(i => Grid.FromIndex(i).ManhattanTo(middle)).FirstOrDefault()));
        Aim(bridge, 200);
        await Wait(1);
        _hud.PressTool(Tool.Footbridge);
        await At(bridge);
        await Shot("16-bridge-in-hand");
        await Press(true);
        await Press(false);
        Away();
        Aim(bridge, 75, 26, 35);
        await Wait(1);
        await Shot("17-bridge-near");
        // two walkways with the highway between them, joined
        Int2 over = default;
        Host.ReadLocked(w =>
        {
            for (var y = 20; y < Grid.Size - 20 && over == default; y++)
            {
                var row = Enumerable.Range(0, Grid.Size).Where(x => w.Roads.Highway[Grid.Index(x, y)]).ToList();
                if (row.Count is 0 or > 3) continue;
                Int2 west = new(row[0] - 1, y), east = new(row[^1] + 1, y), farWest = new(row[0] - 5, y), farEast = new(row[^1] + 5, y);
                if (!w.PlaceWalkway(farWest, west) || !w.PlaceWalkway(east, farEast)) continue;
                if (w.WhyNoFootbridge(new(row[0], y)) == Obstacle.None && w.ToggleFootbridge(new(row[0], y))) over = new(row[0], y);
            }
        });
        GD.Print($"WALKWAY over the highway at {over}");
        Aim(over, 120, 30, 30);
        await Wait(1);
        await Shot("18-highway-bridge");
        Host.ReadLocked(w =>
        {
            w.BeginLeap();
            while (w.Clock.HourOfDay < 20) w.Step();
            w.EndLeap();
        });
        Aim(middle, 90, 26, a.X == b.X ? 8 : 98);
        await Wait(1.5);
        await Shot("19-night");
        Domains.Set(Domain.Roads);
        Aim(middle, 300);
        await Wait(1);
        await Shot("20-roads-map");
        Domains.Set(Domain.Parking);
        await Wait(1);
        await Shot("21-parking-map");
        GetTree().Quit();
    }
}
