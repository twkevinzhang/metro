using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>The maps of a home, a mall and a factory in use, and of derelict buildings, one for each cause (<c>--building-map=folder</c>).</summary>
    private async Task BuildingMapShots(string dir)
    {
        Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        await Wait(0.5);
        PlayDemo(Enum.GetValues<DemoSize>()[0]);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        Building home = null!, mall = null!, firm = null!;
        (string Name, Building Of, ExitReason Why)[] closed = [];
        Host.ReadLocked(w =>
        {
            w.BeginLeap();
            // from one midnight to the next, so that there is a full day to go by
            var day = w.Clock.Day;
            while (w.Clock.Day == day) w.Step();
            var open = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false, Occupants: > 0 }).Select(b => b!).OrderByDescending(b => b.Occupants).ToList();
            var homes = open.Where(b => b.Zone == ZoneType.Residential).ToList();
            var malls = open.Where(b => b.IsMall).ToList();
            var firms = open.Where(b => IndustrySpecs.RunsLorries(b.Industry)).ToList();
            (home, mall, firm) = (homes[^1], malls[^1], firms[^1]);
            closed = [("home-commute", homes[0], ExitReason.Commute), ("firm-staff", firms[0], ExitReason.Attendance), ("firm-freight", firms[1], ExitReason.Freight), ("firm-dark", firms[2], ExitReason.Utilities), ("mall-customers", malls[0], ExitReason.Customers)];
            for (var night = 0; night < MoveOut.Days; night++)
            {
                day = w.Clock.Day;
                while (w.Clock.HourOfDay < 23.99) w.Step();
                while (w.Clock.Day == day)
                {
                    foreach (var (_, b, why) in closed)
                        if (why == ExitReason.Commute) (b.CommuteSumToday, b.CommuteCountToday) = ((31 + night * 5) * 1000, 1000);
                        else if (why == ExitReason.Freight) b.FreightActualToday = b.FreightMean * 40;
                        else b.DueToday = b.ArrivalsToday * (night + 2) + 10;
                    w.Step();
                }
            }
            // a mall is given up for want of customers by chance, on some later day, and without a power cut nobody is in the dark
            foreach (var d in closed.First(c => c.Why == ExitReason.Utilities).Of.Past.Skip(1)) d.Powered = false;
            foreach (var (name, b, why) in closed)
            {
                GD.Print($"BUILDING-MAP {name} abandoned={b.Abandoned} exit={b.Exit} days={b.Past.Count} trips={string.Join('/', b.Past.Select(d => $"{d.Trips.Arrived}+{d.Trips.Late}+{d.NeverLeft}"))} hauls={string.Join('/', b.Past.Select(d => $"{d.Trips.Delivered}+{d.Trips.Undelivered}"))} visits={string.Join('/', b.Past.Select(d => d.Trips.Served))}");
                if (why is ExitReason.Customers or ExitReason.Utilities) b.Exit = why;
            }
            while (w.Clock.HourOfDay < 8) w.Step();
            w.EndLeap();
        });
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            foreach (var (name, b, _) in closed.Prepend(("firm", firm, ExitReason.None)).Prepend(("mall", mall, ExitReason.None)).Prepend(("home", home, ExitReason.None)))
            {
                await Open(b);
                await Shot($"{name}-card-{tag}");
                ShowBuildingMap();
                await Shot($"{name}-map-{tag}");
                GD.Print($"BUILDING-MAP {name} view={Domains.Active?.Key} views={Domains.BuildingViews.Length} days={_commute.Building.Days.Length} stretches={_commute.Building.Stretches.Count}/{_commute.Watch.Stretches.Count}");
                if (language == 1) continue;
                foreach (var view in Domains.BuildingViews)
                {
                    if ((int)view == Domains.ViewIndex) continue;
                    Domains.SetView((int)view);
                    await Shot($"{name}-map-{view}");
                }
                if (_commute.Building.Days.Length < 2) continue;
                _commute.Building.Index = _commute.Building.Days.Length - 1;
                await Shot($"{name}-map-last");
            }
        }
        // on to another building on the map, one that lacks the view, then to land and to nothing, which close it
        await Open(mall);
        ShowBuildingMap();
        await Wait(0.3);
        Domains.SetView((int)TripView.Customers);
        await Wait(0.3);
        Select(home.Cell);
        await Wait(0.3);
        GD.Print($"BUILDING-MAP other={Domains.Active?.Key} centre={_commute.Watch.Centre == home.Id}");
        ClearSelection();
        await Wait(0.3);
        GD.Print($"BUILDING-MAP closed={Domains.Current == Domain.None} shown={_commute.Visible}");
        // one that closed before there were records
        Host.ReadLocked(_ => closed[0].Of.Past.Clear());
        Settings.SetLanguage(0);
        await Open(closed[0].Of);
        await Shot("no-record-zh");
        GetTree().Quit();

        async Task Open(Building b)
        {
            Domains.Set(Domain.None);
            Select(b.Cell);
            (Rig.Target, Rig.Distance, Rig.Pitch, Rig.Yaw) = (new Vector3((b.Cell.X + 0.5f) * Grid.CellMeters, 0, (b.Cell.Y + 0.5f) * Grid.CellMeters), 900, Mathf.DegToRad(55), 0);
            await Wait(0.4);
        }

        async Task Shot(string name)
        {
            await Wait(0.7);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
    }
}
