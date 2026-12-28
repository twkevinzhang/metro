using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>The people on the streets of a demo city at noon: from near by, at a crossing, by every picture quality; and those who wait for a bus.</summary>
    private async Task WalkerShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        await Wait(0.5);
        PlayDemo(DemoSize.Transit);
        await Wait(2);
        SetSpeed(GameSpeed.Paused);
        var asked = Settings.Quality;
        var all = new List<WalkerView>();
        int busy = 0, midway = 0;
        Host.ReadLocked(w =>
        {
            w.BeginLeap();
            while (w.Clock.MinuteOfDay != 12 * 60 + 10) w.Step();
            w.EndLeap();
            for (var i = 0; i < 700; i++) w.Step();
            var cars = new List<VehicleView>();
            w.SnapshotVehicles(cars);
            new StreetLife().Update(w, cars, all, 0, 0, 1e6f, int.MaxValue, unhurried: true);
            int CellOf(WalkerView p) => Grid.Index((int)(p.X / Grid.CellMeters), (int)(p.Z / Grid.CellMeters));
            var crowds = all.GroupBy(CellOf).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
            busy = crowds.FirstOrDefault();
            midway = crowds.FirstOrDefault(w.Crossings.Midway, busy);
            // what a frame costs in the thick of it: the first look, then one step at a time
            var (life, near) = (new StreetLife(), new List<WalkerView>());
            var at = Grid.FromIndex(busy);
            var (first, worst, sum) = (0.0, 0.0, 0.0);
            for (var i = 0; i <= 200; i++)
            {
                w.Step();
                w.SnapshotVehicles(cars);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                life.Update(w, cars, near, at.X * Grid.CellMeters, at.Y * Grid.CellMeters, 500, 2000);
                var ms = clock.Elapsed.TotalMilliseconds;
                if (i == 0) first = ms;
                else (worst, sum) = (System.Math.Max(worst, ms), sum + ms);
            }
            GD.Print($"WALKERS first={first:0.0}ms mean={sum / 200:0.00}ms worst={worst:0.0}ms near={near.Count}");
            GD.Print($"WALKERS all={all.Count} pop={w.Population} busy={Grid.FromIndex(busy)} midway={Grid.FromIndex(midway)}");
        });
        async Task Look(string name, int cell, float distance, float pitch, float yaw)
        {
            var at = Grid.FromIndex(cell);
            Rig.Target = new Vector3((at.X + 0.5f) * Grid.CellMeters, 0, (at.Y + 0.5f) * Grid.CellMeters);
            Rig.Distance = distance;
            Rig.Pitch = Mathf.DegToRad(pitch);
            Rig.Yaw = Mathf.DegToRad(yaw);
            await Wait(0.5);
            SetSpeed(GameSpeed.Normal);
            await Wait(0.25);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"WALKERS {name} shown={_walkers.Shown}");
            SetSpeed(GameSpeed.Paused);
        }
        await Look("near", busy, 26, 25, 20);
        await Look("midway", midway, 45, 45, 35);
        for (var q = 0; q < 3; q++)
        {
            Settings.SetQuality(q);
            await Look($"quality-{q}", busy, 70, 35, 35);
        }
        await Look("wide", busy, 260, 45, 35);
        // a town that goes by bus
        NewCity(true);
        await Wait(1);
        var stop = 0;
        Host.ReadLocked(w =>
        {
            for (var i = 0; i < 60000 && w.Buses.Stops.Values.All(s => s.Waiting < 3); i++) w.Step();
            stop = w.Buses.Stops.MaxBy(s => s.Value.Waiting).Key;
            GD.Print($"WALKERS waiting={w.Buses.Stops[stop].Waiting} at {w.Clock.HourOfDay:0.0}");
        });
        await Look("stop", stop, 26, 30, 200);
        // the workplace whose staff walked in most, on the day after
        Building? firm = null;
        Host.ReadLocked(w =>
        {
            w.BeginLeap();
            for (var i = 0; i < SimClock.TicksPerDay * 3 / 2; i++) w.Step();
            w.EndLeap();
            firm = w.Buildings.Where(b => b is { Abandoned: false } && b.Zone is ZoneType.Commercial or ZoneType.Industrial).MaxBy(b => b!.CameByYesterday[(int)ShopMode.Walk]);
            GD.Print($"WALKERS came by car, bus, metro, on foot, park and ride: {string.Join(' ', Enumerable.Range(0, ShopModes.ToWork).Select(m => w.Buildings.Sum(b => b?.CameByYesterday[m] ?? 0)))}");
        });
        _selected = firm!.Cell;
        await Look("card", Grid.Index(firm.Cell), 120, 40, 20);
        ClearSelection();
        Settings.SetQuality(asked);
        GetTree().Quit();
    }
}
