using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>One of the two landmarks of the third stage, from the choice to its card (<c>--ports=folder</c>, with <c>--rail</c> for the freight station and <c>--part=</c> menu, views, flights or cards for a part of it).</summary>
    private async Task PortShots(string dir)
    {
        Directory.CreateDirectory(dir);
        var rail = OS.GetCmdlineUserArgs().Contains("--rail");
        var part = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--part="))?["--part=".Length..] ?? "menu";
        var (tool, kind) = rail ? (Tool.FreightStation, BuildingKind.FreightStation) : (Tool.Airport, BuildingKind.Airport);
        if (!TouchMode.On) DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        await Wait(0.5);
        PlayDemo(DemoSize.Roads);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        var size = Specs.Size(kind);
        Int2 lot = default;
        void Aim(Int2 at, float distance, float pitch = 50, float yaw = 0, float half = 0)
        {
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (distance, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            Rig.Target = new Vector3((at.X + half) * Grid.CellMeters, 0, (at.Y + half) * Grid.CellMeters);
        }
        async Task Shot(string name)
        {
            await Wait(0.6);
            Snap(dir, name);
Host.ReadLocked(w => GD.Print($"PORT {name} why={Tools.PreviewWhy} parks={Tools.PreviewParks} flights={Tools.PreviewFlights} day={w.Clock.Day + 1} hour={w.Clock.HourOfDay:0.0} stands={w.LandmarkOf(2)?.Kind} planes={_ports.Flying} rail={w.Rail.Out}+{w.Rail.In} exports={w.ExportsToday} waiting={w.Buildings.Sum(b => b is { Industry: IndustryKind.Logistics } ? b.FirmState.Waiting : 0)} quicker={Quicker(w)} landed={w.Flights.Landed}/{w.Flights.LandedYesterday} income={w.Budget.LastRail}+{w.Budget.LastAirport}"));
        }
        async Task Press(Vector2 at)
        {
            if (TouchMode.On) await FingerTap(at);
            else await Button(at, MouseButton.Left);
            await Wait(0.3);
        }
        async Task Hold(Int2 at)
        {
            var on = Rig.Camera.UnprojectPosition(new Vector3((at.X + 0.5f) * Grid.CellMeters, 0, (at.Y + 0.5f) * Grid.CellMeters));
            if (TouchMode.On) await FingerTap(on);
            else Tools.Held = on;
            await Wait(0.4);
        }
        void Until(int day, double hour) => Host.ReadLocked(w =>
        {
            w.BeginLeap();
            while (w.Clock.Day < day || w.Clock.HourOfDay < hour) w.Step();
            w.EndLeap();
        });
        // parks for which the station is a shorter way out of town than the highway, of all there are
        static string Quicker(SimWorld w)
        {
            if (w.OpenStation is not { } station) return "-";
            var parks = w.Buildings.Where(b => b is { Industry: IndustryKind.Logistics, Abandoned: false }).ToList();
            var ways = parks.ConvertAll(b => (Rail: w.Traffic.Paths.Seconds(Doors.ForCars(b!.Doors), Doors.ForCars(station.Doors)), Road: w.Gates.Min(g => w.Traffic.Paths.Seconds(Doors.ForCars(b.Doors), Doors.Street(g)))));
            return $"{ways.Count(p => p.Rail < p.Road)}/{ways.Count} ({ways.Average(p => p.Rail):0} s by rail, {ways.Average(p => p.Road):0} s by road)";
        }
        async Task Later(int minutes)
        {
            Host.ReadLocked(w =>
            {
                w.BeginLeap();
                for (var i = 0; i < minutes * SimClock.TicksPerGameMinute; i++) w.Step();
                w.EndLeap();
            });
            await Wait(0.05);
        }
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 2_000_000;
            w.Milestones.Restore([], [1, 2, w.Clock.Day]);
            // no street of the city leads to the north edge yet: the shortest way there from a street
            if (rail)
                foreach (var from in Enumerable.Range(20, Grid.Size - 40).Select(x => Enumerable.Range(7, Grid.Size - 7).Select(y => new Int2(x, y)).FirstOrDefault(c => w.Roads.IsRoad(Grid.Index(c)))).Where(c => c.Y > 7).OrderBy(c => c.Y).Take(12))
                {
                    w.PlaceRoad(from, new(from.X, size), 2);
                    if (Enumerable.Range(0, size).Any(k => w.CanPlace(new(from.X - k, 0), kind))) break;
                }
            var free = Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex).Where(c => (rail || (c.X + c.Y) % 3 == 0) && w.CanPlace(c, kind)).ToList();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            lot = rail ? free.Where(c => w.StationReach(c).Parks > 0).OrderByDescending(c => w.StationReach(c).Sooner).ThenBy(c => w.StationReach(c).Minutes).First() : free.Where((_, i) => i % 23 == 0).Take(80).MaxBy(c => w.FlightGuestsAt(c));
            GD.Print($"PORT lot={lot} of {free.Count} in {watch.ElapsedMilliseconds} ms, one more takes {Timed(() => { if (rail) w.StationReach(lot); else w.FlightGuestsAt(lot); })} ms");
        });
        static double Timed(Action act)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            act();
            return watch.Elapsed.TotalMilliseconds;
        }
        if (part != "menu")
        {
            Settings.SetLanguage(0);
            Host.Enqueue(new PlaceUtility(lot, kind));
        }
        else foreach (var (language, tag) in new[] { (1, "en"), (0, "zh") })
        {
            Settings.SetLanguage(language);
            await Wait(0.3);
            if (TouchMode.On) await Press(_hud.BuildPoint);
            await Press(_hud.ToolPoint(tool));
            await Press(_hud.StagePoint(2));
            await Shot($"02-tray-{tag}");
            Aim(lot, 760, 58, 0, size / 2f);
            await Press(_hud.CardPoint(tool));
            await Hold(lot);
            await Shot($"04-hand-{tag}");
            await Press(TouchMode.On ? _hud.OkPoint : Tools.Held!.Value);
            await Shot($"05-ask-{tag}");
            if (language == 0) break;
            _hud.Answer(false);
            Tools.SetTool(Tool.Inspect);
            if (TouchMode.On) while (_hud.Back()) await Wait(0.2);
        }
        if (part == "menu") await Press(_hud.AskYesPoint());
        Tools.Held = null;
        await Wait(0.8);
        await Shot("06-built");
        var (today, front) = (0, 0f);
        Host.ReadLocked(w => (today, front) = (w.Clock.Day, w.LandmarkOf(2) is { } b ? Mathf.RadToDeg(CivicRenderer.Facing(b.Cell, b.Size, b.AccessCell)) : 0));
        if (part == "views")
        {
            Domains.Set(Domain.None);
            _hud.Visible = false;
            // from the second day on people land; the last one is a plane on its way in or out
            foreach (var (day, hour, tag) in new[] { (today + (rail ? 0 : 1), 13.0, "day"), (today + (rail ? 0 : 1), 19.2, "evening") })
            {
                Until(day, hour);
                Aim(lot, size * 46, 32, front + 25, size / 2f);
                await Shot($"07-{tag}-near");
                Aim(lot, size * 20, 20, front + 8, size / 2f);
                await Shot($"08-{tag}-close");
                Aim(lot, size * 90, 35, front + 215, size / 2f);
                await Shot($"09-{tag}-far");
            }
        }
        if (part == "flights")
        {
            Domains.Set(Domain.None);
            _hud.Visible = false;
            // until a plane is in sight, and then along its way
            Until(today + 1, 9.5);
            await Wait(0.3);
            for (var k = 0; k < 300 && _ports.Flying == 0; k++) await Later(2);
            foreach (var (minutes, distance, tag) in new[] { (6, 900, "comes"), (6, 420, "lands"), (10, 420, "taxis"), (12, 420, "stands") })
            {
                await Later(minutes);
                Aim(lot, distance, 30, front + 160, size / 2f);
                await Shot($"10-flight-{tag}");
            }
            }
        if (part == "cards")
        {
            Until(today + 2, 17);
            Aim(lot, 330, 45, 0, size / 2f);
            foreach (var (language, tag) in new[] { (1, "en"), (0, "zh") })
            {
                Settings.SetLanguage(language);
                Select(lot);
                await Shot($"12-card-{tag}");
                ClearSelection();
            }
            Until(today + 3, 0.5);
            Domains.Set(Domain.Money, "money.tax");
            await Shot("13-money-zh");
            Domains.Set(Domain.None);
        }
        GetTree().Quit();
    }
}
