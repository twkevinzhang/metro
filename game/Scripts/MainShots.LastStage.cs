using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>The choice at the last stage: the highway drawn and built, then the metro and its credit in another copy of the city (<c>--last-stage=folder</c>).</summary>
    private async Task LastStageShots(string dir)
    {
        Directory.CreateDirectory(dir);
        if (!TouchMode.On) DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        await Wait(0.5);
        async Task Shot(string name)
        {
            await Wait(0.5);
            Snap(dir, name);
            Host.ReadLocked(w => GD.Print($"LAST {name} tool={Tools.Tool} why={Tools.PreviewWhy} cost={Tools.PreviewCost} loose={Tools.PreviewLoose} asking={Asking} money={w.Budget.Money} credit={w.MetroCredit} metro={w.MetroOpen} gates={w.Gates.Count} stands={w.Chosen(3)}"));
        }
        async Task Press(Vector2 at)
        {
            if (TouchMode.On) await FingerTap(at);
            else await Button(at, MouseButton.Left);
            await Wait(0.3);
        }
        Vector2 On(Int2 c) => Rig.Camera.UnprojectPosition(new Vector3((c.X + 0.5f) * Grid.CellMeters, 0, (c.Y + 0.5f) * Grid.CellMeters));
        async Task Mouse(Int2 c, bool? down)
        {
            Tools.Held = On(c);
            await Wait(0.15);
            if (down is { } d) GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = d, Position = Tools.Held.Value, GlobalPosition = Tools.Held.Value }, true);
            await Wait(0.15);
        }
        async Task City(bool earned)
        {
            PlayDemo(DemoSize.Roads);
            await Wait(1);
            SetSpeed(GameSpeed.Paused);
            Host.ReadLocked(w =>
            {
                w.Budget.Money = 3_000_000;
                if (earned) w.Milestones.Restore([], [1, 2, 3, w.Clock.Day]);
            });
            await Wait(0.3);
        }
        void Aim(Int2 at, float distance, float pitch = 55, float yaw = 0)
        {
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (distance, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            Rig.Target = new Vector3(at.X * Grid.CellMeters, 0, at.Y * Grid.CellMeters);
        }

        Settings.SetLanguage(0);
        await City(earned: false);
        if (!TouchMode.On) await Press(_hud.ToolPoint(Tool.CentralPark));
        await Shot("01-locked");
        foreach (var (language, tag) in new[] { (1, "en"), (0, "zh") })
        {
            Settings.SetLanguage(language);
            await City(earned: true);
            if (TouchMode.On) await Press(_hud.BuildPoint);
            await Shot($"02-lit-{tag}");
            await Press(_hud.ToolPoint(Tool.CentralPark));
            await Shot($"03-tray-{tag}");
            await Press(_hud.StagePoint(1));
            await Shot($"04-last-{tag}");
        }
        // the best line there is: over a street or two, ending where one goes on
        Int2 edge = default, end = default;
        Host.ReadLocked(w =>
        {
            const int far = Grid.Size - 1;
            (edge, end) = Enumerable.Range(1, far - 1).SelectMany(i => new Int2[] { new(far, i), new(i, 0), new(i, far) })
                .SelectMany(e => Enumerable.Range(20, 90).Select(n => (Edge: e, End: new Int2(e.X + Dirs.Offsets[(int)SimWorld.WayIn(e)!.Value].X * n, e.Y + Dirs.Offsets[(int)SimWorld.WayIn(e)!.Value].Y * n))))
                .Where(l => Grid.InBounds(l.End) && w.WhyNoHighway(l.Edge, l.End) == Obstacle.None && w.HighwayLeadsOn(l.Edge, l.End))
                .OrderByDescending(l => w.CrossedByHighway(l.Edge, l.End).Count).ThenBy(l => l.Edge.ManhattanTo(l.End)).FirstOrDefault();
            GD.Print($"LAST line {edge} to {end}, crosses {w.CrossedByHighway(edge, end).Count}, tears down {w.DisplacedByHighway(edge, end).Count}");
        });
        if (TouchMode.On)
        {
            GetTree().Quit();
            return;
        }
        var middle = new Int2((edge.X + end.X) / 2, (edge.Y + end.Y) / 2);
        await Press(_hud.CardPoint(Tool.OwnHighway));
        Aim(middle, 60 * edge.ManhattanTo(end), 62);
        await Mouse(middle, null);
        await Shot("05-hover");
        await Mouse(edge, true);
        await Mouse(new((edge.X * 9 + end.X) / 10, (edge.Y * 9 + end.Y) / 10), null);
        await Shot("06-short");
        await Mouse(end, null);
        await Shot("07-drawn");
        await Mouse(end, false);
        await Shot("08-ask");
        await Press(_hud.AskYesPoint());
        Tools.Held = null;
        await Shot("09-built");
        Host.ReadLocked(w =>
        {
            foreach (var c in new[] { edge, end }) GD.Print($"LAST {c} lanes={w.Roads.Lanes[Grid.Index(c)]} highway={w.Roads.Highway[Grid.Index(c)]} lights={w.Roads.HasLights(Grid.Index(c))}");
        });
        Aim(edge, 420, 35, 30);
        await Shot("10-edge");
        Aim(end, 420, 45, 30);
        await Shot("11-end");

        await City(earned: true);
        await Press(_hud.ToolPoint(Tool.CentralPark));
        await Press(_hud.StagePoint(1));
        await Press(_hud.CardPoint(Tool.TakeMetro));
        await Shot("12-ask-metro");
        await Press(_hud.AskYesPoint());
        await Press(_hud.ToolPoint(Tool.Station));
        await Shot("13-metro-tray");
        AskPay(new MetroQuote("pay.line", 400_000, 2_000, 900), _ => { });
        await Shot("14-pay-credit");
        _hud.AnswerPay(false);
        AskPay(new MetroQuote("pay.line", 1_400_000, 7_000, 3_000), _ => { });
        await Shot("15-pay-both");
        GetTree().Quit();
    }
}
