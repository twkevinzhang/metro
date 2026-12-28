using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>Lets a small town save by itself into a folder of its own: at midnights, on leaving and on closing the window. The mouse is left alone.</summary>
    private async Task AutosaveShots(string dir)
    {
        Directory.CreateDirectory(dir);
        Saves = new SaveSlots(Path.Combine(dir, "slots"));
        void Shoot(string name)
        {
            if (DisplayServer.GetName() == "headless") return;
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
        // journeys are estimated, which makes a day short
        void Go(int minutes) => Host.ReadLocked(w =>
        {
            w.BeginLeap();
            for (var i = 0; i < minutes * SimClock.TicksPerGameMinute; i++) w.Step();
            w.EndLeap();
        });
        string Kept() => string.Join(", ", Saves.List().Select(s => $"{(s.Auto ? "auto" : "own")} day {s.Day}{(s.Thumbnail is null ? " without a picture" : "")}"));

        _hud.HideStart();
        (_autosaves, _autosave) = (true, new AutosavePlan(gap: 0));
        Enter(DemoCity.Create(5, size: 20), built: true);
        Host.ReadLocked(w => Saves.Add(w, DateTime.Now));
        await Wait(0.5);
        for (var i = 0; i < 4; i++)
        {
            Go(24 * 60);
            await Wait(0.8);
        }
        GD.Print($"after four midnights: {Kept()}");
        Go(12 * 60);
        _hud.OpenSaves();
        await Wait(0.5);
        Shoot("1-list");
        _hud.AskNewCity();
        await Wait(0.3);
        Shoot("2-new-city");
        _hud.HideStart();
        _hud.ShowSettings();
        await Wait(0.3);
        Shoot("3-settings");
        _hud.HideSettings();
        NewCity(false);
        await Wait(1);
        GD.Print($"after leaving for a new city: {Kept()}");
        Go(120);
        LoadCity(Saves.List()[^2].Id);
        await Wait(1);
        GD.Print($"after leaving the empty map: {Kept()}");
        Go(120);
        LoadCity();
        await Wait(1);
        var day = 0;
        Host.ReadLocked(w => day = w.Clock.Day + 1);
        GD.Print($"quick load gives day {day}: {Kept()}");
        Go(120);
        GD.Print($"closing the window at {DateTime.Now:HH:mm:ss.fff}");
        Notification((int)NotificationWMCloseRequest);
    }
}
