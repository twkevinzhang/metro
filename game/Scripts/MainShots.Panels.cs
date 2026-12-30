using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>The panels at the top (<c>--panels=folder</c>): the charts of money, people and happiness as switches for their maps, and that only one panel is open at a time.</summary>
    private async Task PanelShots(string dir)
    {
        Directory.CreateDirectory(dir);
        Settings.SetTimeJump(true);
        PlayDemo(DemoSize.Transit);
        SetSpeed(GameSpeed.Paused);
        Rig.Target = new Vector3(44 * Grid.CellMeters, 0, 80 * Grid.CellMeters);
        Rig.Distance = 1100;
        await Wait(1.5);
        Host.ReadLocked(w =>
        {
            var b = CityBooks.Read(w);
            var f = CityFolk.Read(w);
            GD.Print($"PANELS fares metro={w.Metro.Lines.Sum(l => l.IncomeYesterday)} bus={w.Buses.Lines.Sum(l => (long)l.RidersYesterday * BusNetwork.Fare)}");
            GD.Print($"PANELS in  {b.Income} = {string.Join(" + ", b.In.Select(s => $"{s.Key} {s.Amount}"))}");
            GD.Print($"PANELS out {b.Expense} = {string.Join(" + ", b.Out.Select(s => $"{s.Key} {s.Amount}"))}");
            if (CityMood.Read(w) is var m) GD.Print($"PANELS mood {m.Now} parts={string.Join('/', m.Parts)} stand={string.Join(" | ", m.Stand.Select(p => string.Join('/', p.Select(s => $"{s.Icon} {s.Amount}"))))}");
            GD.Print($"PANELS folk {f.Population} now={string.Join('/', f.Now.Select(s => s.Amount))} lives={string.Join('/', f.Lives.Select(s => s.Amount))} ways={string.Join('/', f.Ways.Select(s => $"{s.Icon} {s.Amount}"))} average={f.Average:0.0} minutes={string.Join('/', f.Minutes)} open={f.Open}");
        });
        foreach (var (door, views) in new[] { ("open.money", new[] { "money.tax", "money.cost" }), ("open.people", ["people.now", "people.homes", "people.commute", "people.work"]), ("open.happiness", ["mood.all", "mood.commute", "mood.health", "mood.leisure", "mood.work"]) })
        {
            await Tap(_hud.DoorPoint(door));
            await Wait(0.4);
            foreach (var view in views)
            {
                if (Domains.Active?.Key != view) await Tap(_hud.ChartPoint(view));
                await Wait(1);
                GD.Print($"PANELS chart {view} map={Domains.Active?.Key} open={_hud.PanelsOpen()}");
                Snap(dir, view.Replace('.', '-'));
            }
            await Tap(_hud.ChartPoint(views[^1]));
            await Wait(0.6);
            GD.Print($"PANELS again map={Domains.Active?.Key} open={_hud.PanelsOpen()}");
            Snap(dir, views[0].Split('.')[0] + "-plain");
        }

        Settings.SetLanguage(1);
        await Tap(_hud.DoorPoint("open.money"));
        await Wait(1);
        Snap(dir, "en-money");
        await Tap(_hud.DoorPoint("open.people"));
        await Wait(1);
        Snap(dir, "en-people");
        await Tap(_hud.DoorPoint("open.happiness"));
        await Wait(1);
        Snap(dir, "en-mood");
        Settings.SetLanguage(0);
        // the middle of a morning, a day that cost more than it brought in, and what is said about a slice
        PlayDemo(DemoSize.Small);
        SetSpeed(GameSpeed.Fastest);
        await Tap(_hud.DoorPoint("open.people"));
        for (var hour = 0.0; hour < 10.5; await Wait(0.2)) Host.ReadLocked(w => hour = w.Clock.HourOfDay);
        SetSpeed(GameSpeed.Paused);
        await Wait(1);
        Snap(dir, "day-people");
        await Point(_hud.ChartPoint("people.now") with { X = 60 });
        await Wait(1.2);
        Snap(dir, "tip-people");
        Host.ReadLocked(w => w.Budget.LastExpense = w.Budget.LastIncome * 3 / 2);
        await Tap(_hud.DoorPoint("open.money"));
        await Wait(1.2);
        Snap(dir, "loss-money");
        await Point(_hud.ChartPoint("money.cost") with { X = 70 });
        await Wait(1.2);
        GD.Print($"PANELS points at {GetViewport().GuiGetHoveredControl()?.GetType().Name} {GetViewport().GuiGetHoveredControl()?._GetTooltip(new(20, 10)).Replace('\n', '|')}");
        Snap(dir, "tip-money");
        NewCity(false);
        await Wait(0.6);
        await Tap(_hud.DoorPoint("open.money"));
        await Wait(0.6);
        Snap(dir, "new-money");
        await Tap(_hud.DoorPoint("open.people"));
        await Wait(0.6);
        Snap(dir, "new-people");
        await Tap(_hud.DoorPoint("open.happiness"));
        await Wait(0.6);
        Snap(dir, "new-mood");
        GetTree().Quit();
    }

    /// <summary>One panel at a time (<c>--one-panel=folder</c>): opens each of them over another, by click.</summary>
    private async Task PanelSteps(string dir)
    {
        Directory.CreateDirectory(dir);
        Settings.SetTimeJump(true);
        PlayDemo(DemoSize.Transit);
        SetSpeed(GameSpeed.Paused);
        await Wait(1.5);
        // whatever is open, the next one takes its place; buildings are named rather than pointed at, for a real mouse on the move would point elsewhere
        async Task Step(string name, Task act)
        {
            await act;
            await Wait(0.3);
            GD.Print($"PANELS {name,-22} open={_hud.PanelsOpen()} map={Domains.Current} tool={Tools.Tool} card={_selected is not null}");
        }
        Int2 home = default, stop = default;
        Host.ReadLocked(w =>
        {
            home = w.Buildings.First(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false } && b.Cell.X > 40)!.Cell;
            if (w.Metro.Lines.Count > 0) stop = w.Buildings.First(b => b is { Kind: BuildingKind.MetroStation } && w.Metro.Lines.Any(l => l.Stations.Contains(b.Id)))!.Cell;
        });
        Rig.Target = new Vector3(home.X * Grid.CellMeters, 0, home.Y * Grid.CellMeters);
        Rig.Distance = 300;
        await Wait(0.6);
        foreach (var door in new[] { "open.money", "open.demand", "open.people", "open.jump", "open.money", "open.happiness", "open.demand" }) await Step(door, Tap(_hud.DoorPoint(door)));
        await Step("gear", Tap(_hud.GearPoint));
        Snap(dir, "settings");
        await Step("money over settings", Tap(_hud.DoorPoint("open.money")));
        await Step("gear over money", Tap(_hud.GearPoint));
        await Step("escape", Press(Key.Escape));
        await Step("gear", Tap(_hud.GearPoint));
        await Step("gear again", Tap(_hud.GearPoint));
        await Step("demand", Tap(_hud.DoorPoint("open.demand")));
        OnInspect(home);
        await Step("a building", Task.CompletedTask);
        await Step("money, building", Tap(_hud.DoorPoint("open.money")));
        OnInspect(home);
        await Step("a building on a map", Task.CompletedTask);
        await Step("settings", Tap(_hud.GearPoint));
        await Step("a tray", Tap(_hud.ToolPoint(Tool.School1)));
        await Step("demand over the tray", Tap(_hud.DoorPoint("open.demand")));
        await Step("bulldozer", Tap(_hud.ToolPoint(Tool.Bulldoze)));
        await Step("happiness over tool", Tap(_hud.DoorPoint("open.happiness")));
        await Step("escape", Press(Key.Escape));

        foreach (var tool in new[] { Tool.Road2, Tool.ZoneR, Tool.ZoneC, Tool.IndM, Tool.School1, Tool.ParkS, Tool.Station, Tool.BusStop, Tool.CarPark, Tool.Police, Tool.Fire, Tool.Clinic })
        {
            await Step("tray " + tool, Tap(_hud.ToolPoint(tool)));
            GD.Print($"PANELS   covered={_hud.TrayOverPanel():0}{(_hud.TrayOverPanel() > 0 ? " WRONG" : "")}");
            Snap(dir, "tray-" + tool);
            Tools.SetTool(Tool.Inspect);
        }
        Rig.Target = new Vector3(stop.X * Grid.CellMeters, 0, stop.Y * Grid.CellMeters);
        Domains.Set(Domain.Metro);
        await Wait(2);
        await Step("metro map", Task.CompletedTask);
        OnInspect(stop);
        await Step("a line", Task.CompletedTask);
        Snap(dir, "line");
        await Step("demand over the line", Tap(_hud.DoorPoint("open.demand")));
        await Step("escape", Press(Key.Escape));
        GetTree().Quit();
    }

    /// <summary>The panels of police, fire brigade and clinics (<c>--care=folder</c>): every chart as the switch for its map, a day with calls, a village and the other language.</summary>
    private async Task CareShots(string dir)
    {
        Directory.CreateDirectory(dir);
        PlayDemo(DemoSize.Transit);
        SetSpeed(GameSpeed.Paused);
        Rig.Target = new Vector3(44 * Grid.CellMeters, 0, 80 * Grid.CellMeters);
        Rig.Distance = 1100;
        await Wait(1.5);
        var services = new[] { Domain.Health, Domain.Fire, Domain.Police };
        void Say(string when) => Host.ReadLocked(w =>
        {
            foreach (var d in services)
            {
                var c = CityCare.Read(w, d);
                string All(System.Collections.Generic.List<Slice> of) => string.Join('/', of.Select(s => $"{s.Key} {s.Amount}"));
                GD.Print($"CARE {when} {d} score={c.Score:0.00} stand={All(c.Stand)} reach={All(c.Reach)} patrol={All(c.Patrol)} cases={All(c.Cases)} today={c.Today} minutes={string.Join('/', c.Minutes)} avg={c.Average:0.0} response={c.Response:0.0} out={c.Out}");
            }
        });
        Say("morning");
        foreach (var d in services)
        {
            Domains.Set(d, 0);
            await Wait(0.4);
            foreach (var view in _hud.ChartNames())
            {
                await Tap(_hud.ChartPoint(view));
                await Wait(0.7);
                GD.Print($"CARE chart {view} map={Domains.Active?.Key} open={_hud.PanelsOpen()}");
                Snap(dir, view.Replace('.', '-'));
            }
            await Tap(_hud.ChartPoint(Domains.Active!.Key));
            await Wait(0.4);
            GD.Print($"CARE again map={Domains.Active?.Key}");
        }
        // a day with something to do, some of it too far off
        Host.ReadLocked(w =>
        {
            var some = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false, Occupants: > 0 }).Where((_, i) => i % 40 == 0).ToList();
            foreach (var b in some) if (b!.Zone == ZoneType.Residential) w.StartCall(b.Cell);
            foreach (var b in some.Where((_, i) => i % 3 == 0)) w.StartFire(b!.Cell);
        });
        SetSpeed(GameSpeed.Fastest);
        for (var hour = 0.0; hour < 9; await Wait(0.2)) Host.ReadLocked(w => hour = w.Clock.HourOfDay);
        SetSpeed(GameSpeed.Paused);
        Say("day");
        Settings.SetLanguage(1);
        foreach (var d in services)
        {
            Domains.Set(d);
            await Wait(1.2);
            Snap(dir, "day-" + d);
        }
        Settings.SetLanguage(0);
        NewCity(false);
        await Wait(0.6);
        Say("new");
        Domains.Set(Domain.Health);
        await Wait(1);
        Snap(dir, "new-Health");
        GetTree().Quit();
    }

    /// <summary>The panels of every other field (<c>--fields=folder</c>): each chart as the switch for its map in the big city by day; or (<c>--field-words=folder</c>) the panels in the other language and of a village.</summary>
    /// <summary>Where many people come: the map, what the adviser makes of it, and the card of a home that waits for them, in both languages.</summary>
    private async Task BustleShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        PlayDemo(DemoSize.Roads);
        SetSpeed(GameSpeed.Paused);
        await Wait(1.5);
        Int2 home = default;
        Host.ReadLocked(w =>
        {
            var homes = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false, Zone: ZoneType.Residential }).ToList();
            GD.Print($"BUSTLE homes={homes.Count} second={homes.Count(b => b!.Level == 2)} waiting={homes.Count(b => w.UpgradeNeeds(b!) == UpgradeNeed.Bustle)} demand={w.DemandR:0.00} tip={w.TipFrom(Adviser.Homes)}");
            var pick = homes.Where(b => b!.Level == 2 && w.UpgradeNeeds(b).HasFlag(UpgradeNeed.Bustle)).OrderByDescending(b => w.BustleAt(b!.Cell)).First()!;
            home = pick.Cell;
            GD.Print($"BUSTLE card {home} people={w.BustleAt(home)} needs={w.UpgradeNeeds(pick)}");
        });
        var tongue = Settings.Language;
        foreach (var (tag, language) in new[] { ("zh", 0), ("en", 1) })
        {
            Settings.SetLanguage(language);
            (Rig.Target, Rig.Distance) = (new Vector3(home.X * Grid.CellMeters, 0, home.Y * Grid.CellMeters), 1300);
            Tools.Browse(Domain.Homes);
            Domains.Set(Domain.Homes, "homes.bustle");
            await Wait(1.5);
            Snap(dir, $"map-{tag}");
            Domains.Set(Domain.None);
            Tools.SetTool(Tool.Inspect);
            Rig.Distance = 350;
            _selected = home;
            await Wait(1.5);
            Snap(dir, $"card-{tag}");
            ClearSelection();
        }
        Settings.SetLanguage(tongue);
        GetTree().Quit();
    }

    private async Task FieldShots(string dir, bool words)
    {
        Directory.CreateDirectory(dir);
        var fields = new[] { Domain.Roads, Domain.Homes, Domain.Shops, Domain.Industry, Domain.Power, Domain.Water, Domain.Sewage, Domain.Garbage, Domain.Education, Domain.Parks, Domain.Metro, Domain.Bus, Domain.Parking, Domain.Events };
        // a few of them, of the city as it was saved: --only=Homes,Industry
        var only = Array.Find(OS.GetCmdlineUserArgs(), a => a.StartsWith("--only="));
        if (only is not null)
            fields = [.. only["--only=".Length..].Split(',').Select(Enum.Parse<Domain>)];
        PlayDemo(DemoSize.Transit);
        Rig.Target = new Vector3(44 * Grid.CellMeters, 0, 80 * Grid.CellMeters);
        Rig.Distance = 1100;
        SetSpeed(GameSpeed.Fastest);
        for (var hour = only is null ? 0.0 : 9; hour < 8.5; await Wait(0.2)) Host.ReadLocked(w => hour = w.Clock.HourOfDay);
        SetSpeed(GameSpeed.Paused);
        await Wait(0.5);
        foreach (var d in words ? [] : fields)
        {
            Domains.Set(d, 0);
            await Wait(0.3);
            var took = System.Diagnostics.Stopwatch.StartNew();
            Host.ReadLocked(w =>
            {
                took.Restart();
                var f = FieldFigures.Read(w, d)!;
                took.Stop();
                foreach (var v in f.Views)
                    GD.Print($"FIELDS {v.View} value={v.Value} load={v.Load} bars={string.Join(" || ", v.Bars.Select(b => string.Join('/', b.Slices.Select(s => $"{s.Key} {s.Amount}"))))} minutes={(v.Minutes is null ? "" : string.Join('/', v.Minutes))} pillars={v.Pillars?.Count} limit={v.Limit} chips={string.Join('/', v.Chips.Select(c => $"{c.Key} {c.Text}"))}");
            });
            GD.Print($"FIELDS {d} read in {took.Elapsed.TotalMilliseconds:0.0} ms");
            foreach (var view in _hud.ChartNames())
            {
                await Tap(_hud.ChartPoint(view));
                await Wait(0.3);
                GD.Print($"FIELDS chart {view} map={Domains.Active?.Key}{(Domains.Active?.Key == view ? "" : " WRONG")}");
                Snap(dir, view.Replace('.', '-'));
            }
            await Tap(_hud.ChartPoint(Domains.Active!.Key));
            await Wait(0.2);
            if (Domains.ClayOn) GD.Print($"FIELDS {d} still on its map WRONG");
        }
        if (words) await FieldWords(dir, fields);
        else await FieldPointing(dir);
        GetTree().Quit();
    }

    private async Task FieldPointing(string dir)
    {
        // a building picked on the map of the ways to work, and a kind of land pointed at
        Int2 home = default;
        Host.ReadLocked(w => home = w.Buildings.First(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false, Occupants: > 20 } && b.Cell.X > 40)!.Cell);
        Domains.Set(Domain.Homes, "homes.commute");
        OnInspect(home);
        await Wait(1.2);
        Snap(dir, "watched-home");
        Domains.Set(Domain.Shops, "shops.use");
        await Wait(0.8);
        await Point(_hud.ChartPoint("shops.use") with { X = 40 });
        await Wait(1.2);
        GD.Print($"FIELDS focus={Domains.Focus}");
        Snap(dir, "pointed-land");
        Domains.Set(Domain.Industry, "industry.level");
        await Wait(0.8);
        await Point(_hud.ChartPoint("industry.level"));
        await Wait(1.2);
        GD.Print($"FIELDS focus={Domains.Focus}");
        Snap(dir, "pointed-level");
    }

    private async Task FieldWords(string dir, Domain[] fields)
    {
        Settings.SetLanguage(1);
        foreach (var d in fields)
        {
            Domains.Set(d, 0);
            await Wait(0.35);
            Snap(dir, "en-" + d);
        }
        Settings.SetLanguage(0);
        NewCity(false);
        await Wait(0.6);
        foreach (var d in fields)
        {
            Domains.Set(d, 0);
            await Wait(0.35);
            Snap(dir, "new-" + d);
        }
    }
}
