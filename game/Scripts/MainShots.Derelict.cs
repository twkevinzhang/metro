using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>A derelict home on its way back, the question before trains are sold, and the settings (<c>--derelict=folder</c>).</summary>
    private async Task DerelictShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(true);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        async Task Shot(string name)
        {
            await Wait(1);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"DERELICT {name}");
        }
        Int2 home = default;
        Host.ReadLocked(w =>
        {
            var b = w.Buildings.First(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Occupants: > 0 })!;
            (b.Abandoned, b.Exit, b.LandState.EmptyDays, b.LandState.MendedDays) = (true, ExitReason.Commute, 3, 2);
            home = b.Cell;
        });
        (Rig.Target, Rig.Distance, Rig.Pitch) = (new Vector3((home.X + 0.5f) * 24, 0, (home.Y + 0.5f) * 24), 260, Mathf.DegToRad(40));
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            _selected = home;
            await Shot("card-" + tag);
            ClearSelection();
            _hud.ShowSettings();
            await Shot("settings-" + tag);
            _hud.HideSettings();
            _hud.AskPay(new MetroQuote("pay.sellTrains", -3L * MetroNetwork.TrainResale, -3L * MetroNetwork.TrainUpkeep, Detail: string.Format(L10n.T("pay.trainsTo"), 8, 5)), _ => { });
            await Shot("sell-" + tag);
            _hud.AnswerPay(false);
            _hud.AskPay(new MetroQuote("pay.trains", 3L * MetroNetwork.TrainCost, 3L * MetroNetwork.TrainUpkeep), _ => { });
            await Shot("buy-" + tag);
            _hud.AnswerPay(false);
        }
        GetTree().Quit();
    }
}
