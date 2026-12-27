using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>Car parks by day and by night, the cards that tell of spaces, what a car park reaches and the setting (<c>--parking=folder</c>).</summary>
    private async Task ParkingShots(string dir)
    {
        Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        await Wait(0.5);
        PlayDemo(Enum.GetValues<DemoSize>()[0]);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        Building? lot = null, garage = null, firm = null, bare = null;
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 2_000_000;
            w.RequireParking(true);
            w.BeginLeap();
            void Midnight()
            {
                for (var day = w.Clock.Day; w.Clock.Day == day;) w.Step();
            }
            Building? Put(BuildingKind kind, Building near)
            {
                foreach (var at in from y in Enumerable.Range(-9, 19) from x in Enumerable.Range(-9, 19) orderby Math.Abs(x) + Math.Abs(y) select near.Cell + new Int2(x, y))
                {
                    if (w.WhyNoLot(at, kind) != Obstacle.None || (near.Cell.X - at.X is 0 or 1 && near.Cell.Y - at.Y is 0 or 1) || !w.PlaceUtility(at, kind)) continue;
                    var b = w.BuildingOn(at)!;
                    if (w.FreeNear(near.Id) is not null) return b;
                    w.Bulldoze(at, at);
                }
                return null;
            }
            Midnight();
            var firms = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false, IsMall: false } && b.Zone == ZoneType.Industrial).Select(b => b!).OrderByDescending(b => b.Occupants).ToList();
            firm = firms[0];
            lot = Put(BuildingKind.CarPark, firm);
            // far enough off that both are used
            garage = firms.Skip(1).FirstOrDefault(b => lot is not null && b.Cell.ManhattanTo(lot.Cell) > 14) is { } other ? Put(BuildingKind.ParkingGarage, other) : null;
            Midnight();
            while (w.Clock.HourOfDay < 11) w.Step();
            w.EndLeap();
            bare = w.Buildings.Where(b => b is { Abandoned: false } && !Specs.IsCarPark(b.Kind)).OrderByDescending(b => w.SpacesShort(b!.Id)).First();
            foreach (var (name, b) in new[] { ("lot", lot), ("garage", garage), ("firm", firm), ("bare", bare) })
                GD.Print(b is null ? $"PARKING {name} none" : $"PARKING {name} {b.Kind} {b.Cell} {w.ParkingOf(b.Id)} short={w.SpacesShort(b.Id)} near={w.FreeNear(b.Id)}");
            GD.Print($"PARKING needs={w.NeedsParking} advice={w.AdviceFrom(Adviser.Parking)}");
        });
        void Aim(Int2 at, float distance, float pitch = 55, float yaw = 0)
        {
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (distance, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            Rig.Target = new Vector3((at.X + 1) * Grid.CellMeters, 0, (at.Y + 1) * Grid.CellMeters);
        }
        var sites = new[] { ("lot", lot), ("garage", garage), ("firm", firm), ("bare", bare) };
        async Task Models(string when)
        {
            ClearSelection();
            foreach (var (name, b) in sites.Take(2))
            {
                if (b is null) continue;
                Aim(b.Cell, 95, 36, 25);
                await Wait(1);
                Snap(dir, $"{name}-{when}");
            }
        }
        await Models("day");
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            foreach (var (name, b) in sites)
            {
                if (b is null) continue;
                Aim(b.Cell, 420);
                Select(b.Cell);
                await Wait(0.8);
                Snap(dir, $"card-{name}-{tag}");
            }
            ClearSelection();
            _hud.PressTool(Tool.CarPark);
            await Wait(0.8);
            Snap(dir, $"tray-{tag}");
            Tools.SetTool(Tool.CarPark);
            Aim(firm!.Cell, 700);
            await Wait(0.5);
            Int2? free = null;
            Host.ReadLocked(w =>
            {
                foreach (var at in from y in Enumerable.Range(-12, 25) from x in Enumerable.Range(-12, 25) orderby Math.Abs(x) + Math.Abs(y) select firm.Cell + new Int2(x, y))
                    if (free is null && w.WhyNoLot(at, BuildingKind.CarPark) == Obstacle.None) free = at;
            });
            if (free is { } spot) await Hold(spot, false);
            await Wait(0.4);
            Snap(dir, $"hand-{tag}");
            Domains.SetView(1);
            await Wait(0.6);
            Snap(dir, $"map-{tag}");
            Tools.PutAway();
            Domains.Set(Domain.None);
            _hud.ShowSettings();
            await Wait(0.5);
            Snap(dir, $"settings-{tag}");
            _hud.HideSettings();
        }
        Settings.SetLanguage(0);
        Host.ReadLocked(w =>
        {
            w.BeginLeap();
            while (w.Clock.HourOfDay < 19.5) w.Step();
            w.EndLeap();
        });
        await Models("night");
        GetTree().Quit();
    }

    /// <summary>Cars on their way into and out of car parks where a street ends and where it bends (<c>--gates=folder</c>).</summary>
    private async Task GateShots(string dir)
    {
        Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        NewCity(false);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        var y = Grid.Size / 2;
        var sites = new[] { (Name: "end", Lot: new Int2(70, y - 20), Door: new Int2(69, y - 20)), (Name: "bend", Lot: new Int2(95, y - 20), Door: new Int2(94, y - 20)) };
        Host.ReadLocked(w =>
        {
            Array.Clear(w.Water);
            w.Budget.Money += 1_000_000;
            w.PlaceRoad(new(SimWorld.StreetEndX, y), new(120, y), 4);
            w.PlaceRoad(new(60, y - 20), new(60, y), 2);
            w.PlaceRoad(new(60, y - 20), new(69, y - 20), 2);
            w.PlaceRoad(new(85, y - 20), new(94, y - 20), 2);
            w.PlaceRoad(new(94, y - 20), new(94, y), 2);
            foreach (var (name, lot, door) in sites)
                GD.Print($"GATES {name} why={w.WhyNoLot(lot, BuildingKind.CarPark)} placed={w.PlaceUtility(lot, BuildingKind.CarPark)} door={Grid.FromIndex(w.BuildingOn(lot)?.AccessCell ?? 0)}");
        });
        SetSpeed(GameSpeed.Normal);
        foreach (var (name, _, door) in sites)
        {
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (110, Mathf.DegToRad(58), 0);
            Rig.Target = new Vector3((door.X + 1) * 24, 0, (door.Y + 0.7f) * 24);
            var gate = Grid.Index(door);
            var from = Grid.Index(new Int2(door.X - 5, door.Y));
            var south = Grid.Index(new Int2(94, y - 14));
            Host.ReadLocked(w =>
            {
                for (var i = 0; i < 3; i++)
                {
                    w.Traffic.Send(new TripRequest(new(TripPurpose.Visitor, 900_000 + i), SimWorld.KindCar, from, gate, ToSide: (int)Dir4.E), w.Clock.PhysicsSeconds);
                    w.Traffic.Send(new TripRequest(new(TripPurpose.Visitor, 900_010 + i), SimWorld.KindCar, name == "bend" && i == 1 ? south : gate, name == "bend" && i == 1 ? gate : from, FromSide: name == "bend" && i == 1 ? -1 : (int)Dir4.E, ToSide: name == "bend" && i == 1 ? (int)Dir4.E : -1), w.Clock.PhysicsSeconds);
                }
            });
            for (var i = 0; i < 14; i++)
            {
                await Wait(0.35);
                Snap(dir, $"{name}-{i:00}");
            }
        }
        GetTree().Quit();
    }
}
