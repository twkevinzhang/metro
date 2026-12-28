using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>In each demo city, how the staff of a workplace come in, during the morning rush (<c>--commutes=folder</c>).</summary>
    private async Task CommuteShots(string dir)
    {
        Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        await Wait(0.5);
        foreach (var size in Enum.GetValues<DemoSize>().AsEnumerable().Reverse())
        {
            PlayDemo(size);
            await Wait(1.5);
            SetSpeed(GameSpeed.Paused);
            Building? firm = null;
            Host.ReadLocked(w =>
            {
                w.BeginLeap();
                while (w.Clock.Weekday > 4 || w.Clock.HourOfDay is < 6 or > 6.5) w.Step();
                w.EndLeap();
                while (w.Clock.HourOfDay < 7.75) w.Step();
                // the one whose people come in most ways, and most of them
                var (watch, longest) = (new CommuteWatch(), 0.0);
                firm = w.Buildings.Where(b => CommuteWatch.HasCommuters(b) && b!.Zone != ZoneType.Residential).OrderByDescending(b => b!.Occupants).Take(60).MaxBy(b =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    watch.Follow(w, b!.Id);
                    longest = Math.Max(longest, sw.Elapsed.TotalMilliseconds);
                    return watch.ByMode.Count(n => n > 0) * 1000 + Math.Min(watch.UnderWay, 30) * 10 + watch.ByMode[(int)ShopMode.Walk];
                });
                watch.Follow(w, firm!.Id);
                GD.Print($"COMMUTES {size} staff={firm.Occupants} ways={string.Join('/', watch.ByMode)} lost={watch.Unreachable} underway={watch.UnderWay} bands={watch.Stretches.Count} longest={longest:0.0} ms");
            });
            var at = firm!.Cell;
            foreach (var language in size == DemoSize.Transit ? new[] { 1, 0 } : [0])
            {
                Settings.SetLanguage(language);
                Domains.Set(Domain.None);
                _selected = at;
                (Rig.Target, Rig.Distance, Rig.Pitch, Rig.Yaw) = (new Vector3((at.X + 0.5f) * Grid.CellMeters, 0, (at.Y + 0.5f) * Grid.CellMeters), 1100, Mathf.DegToRad(55), 0);
                await Wait(0.6);
                await Button(_hud.BuildingMapPoint, MouseButton.Left);
                await Shot($"{size}-far-{language}");
                GD.Print($"COMMUTES clicked view={Domains.Active?.Key} firm={_commute.Watch.Centre == firm.Id} marks={_commute.Watch.Marks.Sum(m => m.People)}/{_commute.Watch.UnderWay} walkers={_walkers.Shown}");
            }
            Rig.Distance = 260;
            await Shot($"{size}-near");
            if (size != DemoSize.Transit) continue;
            // another one while the map is up, then none at all, which brings the colours of the map back
            Host.ReadLocked(w => _selected = w.Buildings.First(b => CommuteWatch.HasCommuters(b) && b!.Zone != ZoneType.Residential && b!.Id != firm.Id && (b.Cell.X - at.X) * (b.Cell.X - at.X) + (b.Cell.Y - at.Y) * (b.Cell.Y - at.Y) < 100)!.Cell);
            Rig.Distance = 700;
            await Shot("other");
            GD.Print($"COMMUTES other={_commute.Watch.Centre != firm.Id && _commute.Watch.Centre >= 0}");
            ClearSelection();
            await Shot("none");
            GD.Print($"COMMUTES none={_commute.Watch.Centre} shown={_commute.Visible} walkers={_walkers.Visible}");
        }
        GetTree().Quit();

        async Task Shot(string name)
        {
            await Wait(0.8);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
    }
}
