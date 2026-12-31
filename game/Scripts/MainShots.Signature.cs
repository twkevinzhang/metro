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
    /// <summary>One of the two landmarks, from the choice to its card (<c>--signature=folder</c>, with <c>--hall</c> for the convention center and <c>--part=</c> menu, views or cards for a third of it).</summary>
    private async Task SignatureShots(string dir)
    {
        Directory.CreateDirectory(dir);
        var hall = OS.GetCmdlineUserArgs().Contains("--hall");
        var part = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--part="))?["--part=".Length..];
        bool Has(string of) => part is null || part == of;
        var (tool, kind) = hall ? (Tool.ConventionCenter, BuildingKind.ConventionCenter) : (Tool.CentralPark, BuildingKind.CentralPark);
        if (!TouchMode.On) DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        await Wait(0.5);
        PlayDemo(hall ? DemoSize.Transit : DemoSize.Roads);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        var size = Specs.Size(kind);
        Int2 lot = default, onRoad = default;
        void Aim(Int2 at, float distance, float pitch = 50, float yaw = 0, float half = 0)
        {
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (distance, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            Rig.Target = new Vector3((at.X + half) * Grid.CellMeters, 0, (at.Y + half) * Grid.CellMeters);
        }
        async Task Shot(string name)
        {
            await Wait(0.6);
            Snap(dir, name);
            Host.ReadLocked(w => GD.Print($"SIGNATURE {name} why={Tools.PreviewWhy} lifted={Tools.PreviewLifted} minutes={Tools.PreviewMinutes:0.0} day={w.Clock.Day + 1} hour={w.Clock.HourOfDay:0.0} open={w.MayChooseSignature} shown={_hud.SignatureShown} stands={w.Signature?.Kind} fair={w.Fair.Admitted}/{w.Fair.Planned} flags={_fair.FlagsOut} people={_fair.People}"));
        }
        async Task Press(Vector2 at)
        {
            if (TouchMode.On) await FingerTap(at);
            else await Button(at, MouseButton.Left);
            await Wait(0.3);
        }
        async Task Hold(Int2 at)
        {
            if (TouchMode.On) await FingerTap(Rig.Camera.UnprojectPosition(new Vector3((at.X + 0.5f) * Grid.CellMeters, 0, (at.Y + 0.5f) * Grid.CellMeters)));
            else Tools.Held = Rig.Camera.UnprojectPosition(new Vector3((at.X + 0.5f) * Grid.CellMeters, 0, (at.Y + 0.5f) * Grid.CellMeters));
            await Wait(0.4);
        }
        void Until(int day, double hour) => Host.ReadLocked(w =>
        {
            w.BeginLeap();
            while (w.Clock.Day < day || w.Clock.HourOfDay < hour) w.Step();
            w.EndLeap();
        });

        await Shot("00-before");
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 2_000_000;
            w.Milestones.Restore([], [Math.Max(1, w.Clock.Day - 5), w.Clock.Day]);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var (homes, park) = (w.MostLiftedByPark(), watch.ElapsedMilliseconds);
            var guests = w.MostFairVisitors();
            GD.Print($"SIGNATURE best homes={homes} in {park} ms, guests={guests} in {watch.ElapsedMilliseconds - park} ms");
            var second = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false, Level: 2 }).Select(b => (Glad: b!.Happiness.Value, Near: w.BustleAt(b.Cell))).ToList();
            GD.Print($"SIGNATURE second={second.Count} quiet={second.Count(b => b.Near < w.Tuning.BustleNeeded)} quiet and 75-90%={second.Count(b => b.Near < w.Tuning.BustleNeeded && b.Glad is >= 0.75f and < 0.9f)} quiet and glad={second.Count(b => b.Near < w.Tuning.BustleNeeded && b.Glad >= 0.9f)} glad={string.Join(' ', second.Take(12).Select(b => $"{b.Glad:0.00}"))}");
            var free = Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex).Where(c => w.CanPlace(c, kind)).ToList();
            lot = hall ? free.OrderBy(c => w.Gates.Min(g => c.ManhattanTo(Grid.FromIndex(g)))).Take(60).Where((_, i) => i % 6 == 0).MinBy(c => w.FairMinutesAt(c)) : free.Where(c => (c.X + c.Y) % 3 == 0).MaxBy(c => w.LiftedByPark(c).Count);
            onRoad = Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex).Where(c => w.WhyNoLot(c, kind) == Obstacle.Road).MinBy(c => c.ManhattanTo(lot));
        });
        GD.Print($"SIGNATURE lot={lot} over a road at {onRoad}");
        if (!Has("menu"))
        {
            Settings.SetLanguage(0);
            Host.Enqueue(new PlaceUtility(lot, kind));
        }
        else foreach (var (language, tag) in new[] { (1, "en"), (0, "zh") })
        {
            Settings.SetLanguage(language);
            await Wait(0.3);
            if (TouchMode.On)
            {
                await Press(_hud.BuildPoint);
                await Shot($"01-tools-{tag}");
            }
            await Press(_hud.ToolPoint(tool));
            await Shot($"02-tray-{tag}");
            Aim(lot, 520, 58, 0, size / 2f);
            await Press(_hud.CardPoint(tool));
            await Hold(onRoad);
            await Shot($"03-road-{tag}");
            await Hold(lot);
            await Shot($"04-hand-{tag}");
            await Press(TouchMode.On ? _hud.OkPoint : Tools.Held!.Value);
            await Shot($"05-ask-{tag}");
            if (language == 1)
            {
                _hud.Answer(false);
                Tools.SetTool(Tool.Inspect);
                if (TouchMode.On) while (_hud.Back()) await Wait(0.2);
            }
        }
        if (Has("menu")) await Press(_hud.AskYesPoint());
        Tools.Held = null;
        await Wait(0.8);
        await Shot("06-built");
        if (part == "menu")
        {
            GetTree().Quit();
            return;
        }
        var (today, front) = (0, 0f);
        Host.ReadLocked(w => today = w.Clock.Day);
        if (Has("views"))
        {
            Domains.Set(Domain.None);
            _hud.Visible = false;
            Host.ReadLocked(w => front = w.Signature is { } b ? Mathf.RadToDeg(CivicRenderer.Facing(b.Cell, b.Size, b.AccessCell)) : 0);
            foreach (var (hour, tag) in new[] { (12.5, "day"), (19.6, "night") })
            {
                Until(today, hour);
                Aim(lot, 190, 30, front + 28, size / 2f);
                await Shot($"07-{tag}-near");
                Aim(lot, 330, 30, front + 205, size / 2f);
                await Shot($"08-{tag}-behind");
                Aim(lot, 900, 40, 40, size / 2f);
                await Shot($"09-{tag}-far");
            }
            _hud.Visible = true;
        }
        if (hall)
        {
            var next = 0;
            Host.ReadLocked(w => next = w.NextFairDay());
            Until(next, 9.8);
            if (Has("views"))
            {
                _hud.Visible = false;
                Aim(lot, 150, 24, front + 14, size / 2f);
                await Shot("10-fair");
                _hud.Visible = true;
            }
            if (part == "views")
            {
                GetTree().Quit();
                return;
            }
            Aim(lot, 330, 45, 0, size / 2f);
            Select(lot);
            await Shot("11-card-during");
            Until(next + 1, 0.5);
        }
        else if (part == "views")
        {
            GetTree().Quit();
            return;
        }
        else Until(today + 1, 9);
        Aim(lot, 330, 45, 0, size / 2f);
        foreach (var (language, tag) in new[] { (1, "en"), (0, "zh") })
        {
            Settings.SetLanguage(language);
            Select(lot);
            await Shot($"12-card-{tag}");
            ClearSelection();
            if (hall)
            {
                Domains.Set(Domain.Money, "money.tax");
                await Shot($"13-money-{tag}");
                Domains.Set(Domain.None);
                continue;
            }
            Int2? home = null;
            Host.ReadLocked(w => home = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false, Level: 2 }).OrderBy(b => b!.Cell.ManhattanTo(lot)).FirstOrDefault(b => w.UpgradeNeeds(b!) != UpgradeNeed.None)?.Cell);
            if (home is { } near)
            {
                Select(near);
                await Shot($"13-home-{tag}");
                ClearSelection();
            }
            Aim(lot, 700, 55, 0, size / 2f);
            Domains.Set(Domain.Mood, "mood.all");
            await Shot($"14-mood-{tag}");
            Domains.Set(Domain.None);
            Tools.Browse(Domain.Homes);
            await Shot($"15-adviser-{tag}");
            Tools.PutAway();
            Domains.Set(Domain.None);
        }
        GetTree().Quit();
    }
}
