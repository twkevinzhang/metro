using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>Every adviser with every face, then each beside their own tray (<c>--advisers=folder</c>).</summary>
    private async Task AdviserShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        void Save(string name)
        {
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }

        var sheet = new CanvasLayer { Layer = 50 };
        AddChild(sheet);
        sheet.AddChild(new ColorRect { Color = new Color(0.2f, 0.24f, 0.3f), Size = new Vector2(1600, 900) });
        var all = Enum.GetValues<Adviser>();
        for (var i = 0; i < all.Length; i++)
            for (var g = 0; g < 3; g++)
                sheet.AddChild(new TextureRect { Texture = AdviserBust.Picture(this, all[i], (AdviceGrade)g), Position = new Vector2(i % 4 * 400 + g * 130 + 5, i / 4 * 225 + 40), Size = new Vector2(130, 180), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
        await Wait(0.8);
        Save("0-faces");
        sheet.QueueFree();

        NewCity(true);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        // past midnight, so that there is a yesterday to go by
        Host.ReadLocked(w =>
        {
            w.BeginLeap();
            for (var i = 0; i < SimClock.TicksPerDay; i++) w.Step();
            w.EndLeap();
        });
        var trays = new[] { Tool.Road2, Tool.Diamond, Tool.ZoneR, Tool.ZoneC, Tool.IndM, Tool.Power, Tool.Water, Tool.Sewage, Tool.Dump, Tool.School1, Tool.ParkS, Tool.Police, Tool.Fire, Tool.Clinic, Tool.Station, Tool.BusStop, Tool.Event, Tool.CarPark };
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            GD.Print($"ADVISER tallest {tag} {_hud.TallestAdvice()}");
            // whatever anybody may go by has words, and a figure to go with them
            foreach (var (who, fact, grade) in new[]
                     {
                         (Adviser.Homes, AdviceFact.Protest, AdviceGrade.Awful), (Adviser.Homes, AdviceFact.CutProtest, AdviceGrade.Awful), (Adviser.Fire, AdviceFact.Burning, AdviceGrade.Awful), (Adviser.Metro, AdviceFact.NoLine, AdviceGrade.Trouble), (Adviser.Metro, AdviceFact.Load, AdviceGrade.Awful),
                         (Adviser.Bus, AdviceFact.NoLine, AdviceGrade.Trouble), (Adviser.Bus, AdviceFact.Broken, AdviceGrade.Trouble), (Adviser.Bus, AdviceFact.NoDepot, AdviceGrade.Trouble), (Adviser.Bus, AdviceFact.NoMalls, AdviceGrade.Trouble), (Adviser.Police, AdviceFact.Outsiders, AdviceGrade.Trouble), (Adviser.Police, AdviceFact.Unschooled, AdviceGrade.Trouble), (Adviser.Police, AdviceFact.Stretched, AdviceGrade.Trouble), (Adviser.Fire, AdviceFact.Stretched, AdviceGrade.Trouble), (Adviser.Health, AdviceFact.Stretched, AdviceGrade.Awful), (Adviser.Parking, AdviceFact.NoSpaces, AdviceGrade.Trouble), (Adviser.Parking, AdviceFact.NoSpacesNoRoom, AdviceGrade.Trouble), (Adviser.Parking, AdviceFact.Parked, AdviceGrade.Fine), (Adviser.Parking, AdviceFact.NoPoint, AdviceGrade.Trouble), (Adviser.Parking, AdviceFact.FullPoint, AdviceGrade.Trouble), (Adviser.Garbage, AdviceFact.NoPoint, AdviceGrade.Trouble), (Adviser.Bus, AdviceFact.Load, AdviceGrade.Awful),
                         (Adviser.Roads, AdviceFact.Jam, AdviceGrade.Trouble), (Adviser.Roads, AdviceFact.Jam, AdviceGrade.Awful), (Adviser.Roads, AdviceFact.Late, AdviceGrade.Trouble), (Adviser.Roads, AdviceFact.Late, AdviceGrade.Awful),
                     }.Concat(new[] { (Adviser.Homes, AdviceFact.Happiness), (Adviser.Shops, AdviceFact.Leaving), (Adviser.Industry, AdviceFact.Leaving), (Adviser.Roads, AdviceFact.Commute), (Adviser.Power, AdviceFact.Cut), (Adviser.Water, AdviceFact.Cut), (Adviser.Sewage, AdviceFact.Cut), (Adviser.Garbage, AdviceFact.Piles), (Adviser.Education, AdviceFact.OutOfReach), (Adviser.Parks, AdviceFact.StayedIn), (Adviser.Police, AdviceFact.OutOfReach), (Adviser.Fire, AdviceFact.OutOfReach), (Adviser.Health, AdviceFact.OutOfReach), (Adviser.Events, AdviceFact.Missed) }
                         .SelectMany(p => new[] { AdviceGrade.Fine, AdviceGrade.Trouble, AdviceGrade.Awful }.Select(g => (p.Item1, p.Item2, g)))))
            {
                var said = new Advice(grade, fact, 0.42f);
                GD.Print($"ADVISER words {AdviserLines.Say(AdviserLines.SetOf(who, said, SimWorld.WantsOf(who) is [var about, ..] ? new WantAdvice(WantTip.Enough, about) : default), 0)} | {AdviserLines.Figure(who, said)}");
            }
            // so has every reason for a demand and everything to do about one
            foreach (var n in _hud.EveryWant()) GD.Print($"ADVISER want {n}");
            for (var i = 0; i < trays.Length; i++)
            {
                Tools.PutAway();
                await Wait(0.05);
                if (_hud.AdviserSays != "") GD.PushError("ADVISER still there with the tray closed");
                _hud.PressTool(trays[i]);
                await Wait(0.75);
                var (adviser, tray) = _hud.AdviserPlace;
                GD.Print($"ADVISER {trays[i]} {_hud.AdviserSays}{(adviser.Intersects(tray) || adviser.Position.X < 0 || adviser.Position.Y < 0 ? "  OVERLAPS" : "")}");
                Save($"{i + 1:00}-{trays[i]}-{tag}");
            }
        }
        GetTree().Quit();
    }
}
