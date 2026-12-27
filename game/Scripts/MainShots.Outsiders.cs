using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>People from outside. The shoppers: a mall by a coach terminal, its card and its map, the malls a terminal in hand would reach, the books and the bus driver; then the trouble people without schooling bring to a city: the cards of a firm and a home, the books, crime, a call for an ambulance and the policeman (<c>--outsiders=folder</c>).</summary>
    private async Task OutsiderShots(string dir)
    {
        Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        await Wait(0.5);
        NewCity(false);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        var y = Grid.Size / 2;
        Int2 mall = new(80, y - 1), terminal = new(82, y + 1);
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 5_000_000;
            Array.Clear(w.Water);
            w.RequireParking(true);
            w.PlaceRoad(new(SimWorld.StreetEndX, y), new(120, y), 4);
            foreach (var (x, kind) in new[] { (100, BuildingKind.PowerPlant), (102, BuildingKind.WaterPump), (104, BuildingKind.SewagePlant), (106, BuildingKind.CarPark) }) w.PlaceUtility(new(x, y + 1), kind);
            w.PlaceUtility(new(84, y + 1), BuildingKind.CarPark);
            w.PlaceUtility(terminal, BuildingKind.CoachTerminal);
            w.PaintZone(mall, mall, ZoneType.Commercial);
            w.PaintZone(new(78, y - 1), new(78, y - 1), ZoneType.Commercial);
            w.PaintZone(new(60, y - 2), new(70, y - 1), ZoneType.Residential);
            w.BeginLeap();
            for (var i = 0; i < 6 * SimClock.TicksPerDay; i++)
            {
                w.Step();
                if (w.BuildingOn(mall) is { IsMall: true } b) (b.Level, b.Stock) = (3, 200);
            }
            w.EndLeap();
            GD.Print($"OUTSIDERS mall={w.BuildingOn(mall)?.Kind} by={string.Join('/', w.BuildingOn(mall)?.MallState.OutsideByYesterday ?? [])} paid={w.Budget.LastOutsideTrade} coaches={w.CoachesOf(w.BuildingOn(terminal)!.Id)} advice={w.AdviceFrom(Adviser.Bus)}");
        });
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            Domains.Set(Domain.None);
            Look(mall, 500);
            Select(mall);
            await Shot($"1-card-{tag}");
            ShowBuildingMap();
            await Wait(0.3);
            Domains.SetView((int)TripView.Customers);
            Look(new(55, y), 1500);
            await Shot($"2-map-{tag}");
            ClearSelection();
            Domains.Set(Domain.Money);
            await Shot($"3-money-{tag}");
            Domains.Set(Domain.None);
            _hud.PressTool(Tool.CoachTerminal);
            Look(mall, 500);
            await Wait(0.8);
            await Hold(new(76, y + 1), false);
            await Shot($"4-in-hand-{tag}");
            Tools.PutAway();
        }
        await Trouble();
        GetTree().Quit();

        async Task Trouble()
        {
            PlayDemo(DemoSize.Small);
            await Wait(1);
            SetSpeed(GameSpeed.Paused);
            Int2 firm = default, home = default;
            Host.ReadLocked(w =>
            {
                // to the first working day, when the staff from outside have been hired
                w.BeginLeap();
                for (var from = w.Clock.Day; w.Clock.Day == from || w.Clock.HourOfDay < 12;) w.Step();
                w.EndLeap();
                firm = w.Buildings.Where(b => b is { Zone: ZoneType.Industrial, Abandoned: false }).MaxBy(b => w.UnschooledAt(b!))!.Cell;
                w.RecomputeCivic();
                home = w.Buildings.Where(b => b is { Zone: ZoneType.Residential, Abandoned: false }).MaxBy(b => w.UnschooledAt(b!))!.Cell;
                w.StartCall(firm);
                GD.Print($"OUTSIDERS at={w.UnschooledAt(w.BuildingOn(firm)!)} crime={w.CrimeRate} unschooled={w.Unschooled}/{w.UnschooledFromOutside} cover={w.PoliceCover:F2}/{w.FireCover:F2}/{w.ClinicCover:F2} cost={w.CrimeLossYesterday}/{w.UnsavedLossYesterday} advice={w.AdviceFrom(Adviser.Police)} calls={w.Calls.Count}");
            });
            foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
            {
                Settings.SetLanguage(language);
                Look(firm, 500);
                Select(firm);
                await Shot($"5-firm-{tag}");
                GD.Print($"OUTSIDERS tip {_hud.PoliceTip.Replace("\n", " | ")}");
                Select(home);
                await Shot($"5-home-{tag}");
                ClearSelection();
                foreach (var (d, name) in new[] { (Domain.Money, "8-money"), (Domain.Police, "8-crime") })
                {
                    Domains.Set(d);
                    await Shot($"{name}-{tag}");
                }
                Domains.Set(Domain.Health);
                Domains.SetView(1);
                await Shot($"6-call-{tag}");
                Domains.Set(Domain.None);
                _hud.PressTool(Tool.Police);
                await Wait(1.5);
                await Shot($"7-police-{tag}");
                Tools.PutAway();
            }
        }

        void Look(Int2 at, float distance) =>
            (Rig.Target, Rig.Distance, Rig.Pitch, Rig.Yaw) = (new Vector3((at.X + 0.5f) * Grid.CellMeters, 0, (at.Y + 0.5f) * Grid.CellMeters), distance, Mathf.DegToRad(60), 0);

        async Task Shot(string name)
        {
            await Wait(0.8);
            Snap(dir, name);
        }
    }
}
