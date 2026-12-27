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
    /// <summary>Car parks out by the stations of the metro city: the card, the stations around it, and the ways of a firm whose staff park and ride (<c>--park-ride=folder</c>).</summary>
    private async Task ParkRideShots(string dir)
    {
        Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        await Wait(0.5);
        PlayDemo(DemoSize.Transit);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        Building? lot = null, firm = null;
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 5_000_000;
            var lots = new List<Building>();
            foreach (var station in w.Buildings.Where(b => b is { Kind: BuildingKind.MetroStation }).Select(b => b!).ToList())
                foreach (var at in from y in Enumerable.Range(-6, 13) from x in Enumerable.Range(-6, 13) orderby Math.Abs(x) + Math.Abs(y) select station.Cell + new Int2(x, y))
                {
                    if (w.WhyNoLot(at, BuildingKind.CarPark) != Obstacle.None || !w.PlaceUtility(at, BuildingKind.CarPark)) continue;
                    lots.Add(w.BuildingOn(at)!);
                    break;
                }
            w.BeginLeap();
            var slowest = 0.0;
            for (var day = 0; day < 2; day++)
                for (var now = w.Clock.Day; w.Clock.Day == now;)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    w.Step();
                    if (w.Clock.HourOfDay is > 6 and < 10) slowest = Math.Max(slowest, sw.Elapsed.TotalMilliseconds);
                }
            while (w.Clock.HourOfDay < 7.75) w.Step();
            w.EndLeap();
            var people = w.People;
            var riders = Enumerable.Range(0, people.Capacity).Where(r => people.Alive[r] && people.Job[r] >= 0 && people.WorkRide[r] == ShopMode.ParkRide).ToList();
            var staff = Enumerable.Range(0, people.Capacity).Count(r => people.Alive[r] && people.Job[r] >= 0);
            lot = lots.MaxBy(b => w.ParkingOf(b.Id).RodeYesterday);
            firm = riders.Count == 0 ? null : w.Buildings[riders.GroupBy(r => people.Job[r]).MaxBy(g => g.Count())!.Key];
            GD.Print($"PARK-RIDE lots={lots.Count} rode={lots.Sum(b => w.ParkingOf(b.Id).RodeYesterday)} stopped={lots.Sum(b => w.ParkingOf(b.Id).StoppedYesterday)} riders={riders.Count}/{staff} slowest step={slowest:0.0} ms");
        });
        void Aim(Int2 at, float distance)
        {
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (distance, Mathf.DegToRad(55), 0);
            Rig.Target = new Vector3((at.X + 1) * Grid.CellMeters, 0, (at.Y + 1) * Grid.CellMeters);
        }
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            Domains.Set(Domain.None);
            Aim(lot!.Cell, 420);
            Select(lot.Cell);
            await Wait(0.8);
            Snap(dir, $"card-{tag}");
            if (firm is null) continue;
            Select(firm.Cell);
            Aim(firm.Cell, 1100);
            await Wait(0.6);
            Snap(dir, $"firm-{tag}");
            await Button(_hud.BuildingMapPoint, MouseButton.Left);
            await Wait(0.8);
            Snap(dir, $"ways-{tag}");
            ClearSelection();
            Domains.Set(Domain.None);
        }
        GetTree().Quit();
    }
}
