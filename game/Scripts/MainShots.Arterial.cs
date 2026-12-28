using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>Gives streets priority at their lights and takes it away, without the real pointer, in both languages (<c>--arterial=folder</c>).</summary>
    private async Task ArterialShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        var (language, signals) = (Settings.Language, Settings.Signals);
        if (!signals) Settings.SetSignals(true);
        const int y = 40;
        async Task Mouse(Int2 at, bool? press = null)
        {
            var screen = Rig.Camera.UnprojectPosition(new Vector3((at.X + 0.5f) * 24, 0, (at.Y + 0.5f) * 24));
            Tools.Held = screen;
            await Wait(0.2);
            if (press is not { } p) return;
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = p, Position = ToWindow(screen), GlobalPosition = ToWindow(screen) });
            await Wait(0.2);
        }
        async Task Drag(Int2 a, Int2 b, string? name)
        {
            await Mouse(a);
            await Mouse(a, true);
            await Mouse(b);
            if (name is not null) await Shot(name);
            await Mouse(b, false);
        }
        async Task Shot(string name)
        {
            await Wait(0.4);
            Snap(dir, name);
            Host.ReadLocked(w => GD.Print($"ARTERIAL {name} why={Tools.PreviewWhy} cost={Tools.PreviewCost} junctions={Tools.PreviewJunctions} money={w.Budget.Money} set={string.Join(' ', Enumerable.Range(0, Grid.CellCount).Where(i => w.Roads.Arterial[i] != 0).Select(i => $"{Grid.FromIndex(i)}:{w.Roads.Arterial[i]}"))}"));
        }
        foreach (var (l, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(l);
            NewCity(false);
            await Wait(1);
            SetSpeed(GameSpeed.Paused);
            Host.ReadLocked(w =>
            {
                w.Budget.Money = 100_000;
                w.PlaceRoad(new(38, y), new(66, y), 4);
                foreach (var (x, lanes) in new[] { (43, 2), (49, 4), (54, 2), (61, 2) })
                {
                    w.PlaceRoad(new(x, y - 7), new(x, y - 1), (byte)lanes);
                    w.PlaceRoad(new(x, y + 1), new(x, y + 7), (byte)lanes);
                }
                w.PlaceRoad(new(44, y + 5), new(60, y + 5), 2);
            });
            Rig.Target = new Vector3(52 * 24, 0, y * 24);
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (560, Mathf.DegToRad(58), 0);
            await Wait(0.7);
            _hud.PressTool(Tool.Arterial);
            await Drag(new(41, y), new(56, y), $"1-add-{tag}");
            await Mouse(new(70, y - 6));
            await Shot($"2-set-{tag}");
            await Drag(new(49, y - 5), new(49, y + 6), $"3-second-{tag}");
            await Mouse(new(70, y - 6));
            await Shot($"4-two-{tag}");
            await Drag(new(54, y), new(63, y), $"5-take-away-{tag}");
            await Mouse(new(46, y));
            await Shot($"6-nothing-{tag}");
            Settings.SetSignals(false);
            await Mouse(new(43, y));
            await Shot($"7-lights-off-{tag}");
            Settings.SetSignals(true);
            await Mouse(new(70, y - 6));
            (Rig.Target, Rig.Distance, Rig.Pitch) = (new Vector3(49.5f * 24, 0, (y + 0.5f) * 24), 110, Mathf.DegToRad(50));
            await Wait(0.7);
            await Shot($"8-near-{tag}");
            Tools.SetTool(Tool.Inspect);
            await Shot($"9-plain-{tag}");
            _hud.ShowSettings();
            await Shot($"10-settings-{tag}");
            _hud.HideSettings();
        }
        Settings.SetLanguage(language);
        if (!signals) Settings.SetSignals(false);
        GetTree().Quit();
    }
}
