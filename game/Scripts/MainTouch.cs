using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Development checks of the touch controls, and pictures of every panel.</summary>
public partial class Main
{
    /// <summary>Every panel over a city that stands still (--panels=DIR), to look at and to compare before and after a change.</summary>
    private async Task PanelShots(string dir)
    {
        Directory.CreateDirectory(dir);
        await Wait(1.5);
        async Task Shot(string name)
        {
            await Wait(0.5);
            // a window behind others is not drawn by itself
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
        await Shot("00-start");
        _hud.HideStart();
        PlayDemo(DemoSize.Small);
        SetSpeed(GameSpeed.Paused);
        await Wait(1.5);
        await Shot("01-plain");
        foreach (var (tool, variant, name) in new[]
                 {
                     (Tool.Road2, false, "roads"), (Tool.Road2, true, "decks"), (Tool.Diamond, false, "interchanges"), (Tool.ZoneR, false, "homes"), (Tool.IndM, false, "industry"),
                     (Tool.School1, false, "education"), (Tool.ParkS, false, "parks"), (Tool.Power, false, "power"), (Tool.Station, false, "metro"), (Tool.BusStop, false, "bus"),
                 })
        {
            LeaveCity();
            _hud.PressTool(tool, variant);
            await Shot("10-tray-" + name);
        }
        LeaveCity();
        Tools.Browse(Domain.Events);
        _hud.PressTool(Tool.Event);
        await Shot("11-events");
        foreach (var (domain, views) in OpenCity.Game.Domains.Views)
        {
            LeaveCity();
            Domains.Set(domain, views.Length - 1);
            await Wait(0.5);
            await Shot($"20-map-{domain}");
        }
        LeaveCity();
        Int2 home = default, plant = default;
        Host.ReadLocked(w =>
        {
            foreach (var b in w.Buildings)
            {
                if (b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Occupants: > 0 } && home == default) home = b.Cell;
                if (b is { Kind: BuildingKind.PowerPlant }) plant = b.Cell;
            }
        });
        foreach (var (cell, name) in new[] { (home, "home"), (plant, "plant") })
        {
            (Rig.Target, Rig.Distance) = (new Vector3(cell.X * 24, 0, cell.Y * 24), 260);
            Select(cell);
            await Wait(1);
            await Shot("30-card-" + name);
        }
        ClearSelection();
        PlayDemo(DemoSize.Transit);
        SetSpeed(GameSpeed.Paused);
        await Wait(1.5);
        Host.ReadLocked(w => _selectedMetro = w.Metro.Lines[0].Id);
        await Shot("31-line");
        ClearSelection();
        _hud.ShowSettings();
        await Shot("40-settings");
        _hud.HideSettings();
        _hud.ShowJump();
        await Shot("40-jump");
        LeaveCity();
        Ask("ask.metroLine", string.Format(L10n.T("ask.metroLine.d"), "12,000"), () => { });
        await Shot("41-ask");
        _hud.Answer(false);
        AskPay(new MetroQuote("pay.station", MetroNetwork.StationCost, MetroNetwork.StationUpkeep, 900), _ => { });
        await Shot("42-pay");
        _hud.AnswerPay(false);
        for (var i = 0; i < 4; i++) Host.ReadLocked(w => Saves.Add(w, new DateTime(2026, 1, 1 + i)));
        _hud.OpenSaves();
        await Shot("43-saves");
        GD.Print("PANELS done");
        GetTree().Quit();
    }
}
