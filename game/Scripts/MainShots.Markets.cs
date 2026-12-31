using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>One of the two markets of the first stage, from the choice to its card (<c>--markets=folder</c>, with <c>--hall</c> for the wholesale market and <c>--part=</c> menu, views or cards for a third of it).</summary>
    private async Task MarketShots(string dir)
    {
        Directory.CreateDirectory(dir);
        var hall = OS.GetCmdlineUserArgs().Contains("--hall");
        var part = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--part="))?["--part=".Length..] ?? "menu";
        var (tool, kind) = hall ? (Tool.WholesaleMarket, BuildingKind.WholesaleMarket) : (Tool.NightMarket, BuildingKind.NightMarket);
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
            Host.ReadLocked(w => GD.Print($"MARKET {name} why={Tools.PreviewWhy} lifted={Tools.PreviewLifted} guests={Tools.PreviewGuests} malls={Tools.PreviewMalls} day={w.Clock.Day + 1} hour={w.Clock.HourOfDay:0.0} stands={w.LandmarkOf(0)?.Kind} open={_market.IsOpen} people={_market.People} now={w.NightGuestsNow} loads={w.WholesaleGoods.InTime}+{w.WholesaleGoods.Late} out={w.WholesaleGoods.LorriesOut}"));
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
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 2_000_000;
            w.Milestones.Restore([], [w.Clock.Day]);
            var free = Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex).Where(c => (c.X + c.Y) % 3 == 0 && w.CanPlace(c, kind)).ToList();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            lot = hall ? free.Where((_, i) => i % 9 == 0).Take(60).Where(c => w.WholesaleReach(c).Malls > 0).MinBy(c => w.WholesaleReach(c).Minutes) : free.MaxBy(c => w.LiftedByNightMarket(c).Count);
            GD.Print($"MARKET lot={lot} of {free.Count} in {watch.ElapsedMilliseconds} ms, one more takes {Timed(() => { if (hall) w.WholesaleReach(lot); else w.LiftedByNightMarket(lot); })} ms");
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
            await Shot($"02-tray-{tag}");
            Aim(lot, 520, 58, 0, size / 2f);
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
        Host.ReadLocked(w => (today, front) = (w.Clock.Day, w.LandmarkOf(0) is { } b ? Mathf.RadToDeg(CivicRenderer.Facing(b.Cell, b.Size, b.AccessCell)) : 0));
        if (part == "views")
        {
            Domains.Set(Domain.None);
            _hud.Visible = false;
            foreach (var (day, hour, tag) in new[] { (today, 13.0, "day"), hall ? (today + 1, 4.2, "open") : (today, 20.2, "open") })
            {
                Until(day, hour);
                Aim(lot, 170, 32, front + 25, size / 2f);
                await Shot($"07-{tag}-near");
                Aim(lot, 75, 20, front + 8, size / 2f);
                await Shot($"08-{tag}-close");
                Aim(lot, 520, 40, front + 215, size / 2f);
                await Shot($"09-{tag}-far");
            }
        }
        if (part == "cards")
        {
            Until(today + 1, hall ? 9 : 20.5);
            Aim(lot, 330, 45, 0, size / 2f);
            foreach (var (language, tag) in new[] { (1, "en"), (0, "zh") })
            {
                Settings.SetLanguage(language);
                Select(lot);
                await Shot($"12-card-{tag}");
                ClearSelection();
            }
            Until(today + 2, 0.5);
            Domains.Set(Domain.Money, "money.tax");
            await Shot("13-money-zh");
            Domains.Set(Domain.None);
            Int2? mall = null;
            Host.ReadLocked(w => mall = w.Buildings.Where(b => b is { IsMall: true, Abandoned: false }).MaxBy(b => b!.Level)?.Cell);
            if (mall is { } at)
            {
                Select(at);
                await Shot("14-mall-zh");
            }
        }
        GetTree().Quit();
    }
}
