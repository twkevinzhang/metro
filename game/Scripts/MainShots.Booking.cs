using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>Books events with nothing but the mouse, and takes pictures on the way (<c>--booking=folder</c>).</summary>
    private async Task BookingShots(string dir)
    {
        Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        _hud.HideStart();
        await Wait(0.5);
        PlayDemo(DemoSize.Transit);
        await Wait(2);
        SetSpeed(GameSpeed.Paused);
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 5_000_000;
            // three to pick from
            for (var i = 0; i < Grid.CellCount && w.EventVenues(EventKind.Concert).Count() < 3; i += 7) w.PlaceUtility(Grid.FromIndex(i), BuildingKind.AmusementPark);
            for (var i = 0; i < Grid.CellCount && !w.EventVenues(EventKind.Sports).Any(); i += 7) w.PlaceUtility(Grid.FromIndex(i), BuildingKind.SportsPark);
            GD.Print($"BOOKING concert={w.EventVenues(EventKind.Concert).Count()} sports={w.EventVenues(EventKind.Sports).Count()} schools={w.EventVenues(EventKind.Election).Count()}");
        });
        await Wait(1);
        var panel = _hud.EventTray;
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            var kind = language == 0 ? EventKind.Concert : EventKind.Sports;
            Tools.SetTool(Tool.Inspect);
            (Rig.Target, Rig.Distance, Rig.Pitch) = (new Vector3(1900, 0, 1900), 2600, Mathf.DegToRad(60));
            await Wait(0.8);
            await Button(_hud.ToolPoint(Tool.Event), MouseButton.Left);
            await Shot("1-open-" + tag);
            await Button(panel.KindPoint(kind), MouseButton.Left);
            await Shot("2-kind-" + tag);
            var places = _data.EventPlaces.Where(p => p.Kind == kind).ToList();
            foreach (var p in places)
                if (panel.Venue < 0 && _hud.EventPins.PointOf(p.Id) is { } pin && (pin.X is > 400 and < 740 && pin.Y is > 90 and < 500 || pin.X > 740 && pin.X < 1200 && pin.Y is > 90 and < 330))
                {
                    await Button(pin, MouseButton.Left);
                    GD.Print($"BOOKING pin picked={panel.Venue == p.Id}");
                }
            if (panel.Venue < 0 && places.Count > 0) panel.PickVenue(places[0].Id);
            await Shot("3-place-" + tag);
            GD.Print($"BOOKING before day: can={panel.CanHold}");
            if (panel.FreeDayPoint is { } day) await Button(day, MouseButton.Left);
            await Wait(0.3);
            var (money, booked) = Now();
            await Shot("4-ready-" + tag);
            GD.Print($"BOOKING ready: can={panel.CanHold} booked={booked} hand={panel.InHand}");
            await Button(panel.HoldPoint, MouseButton.Left);
            await Shot("5-held-" + tag, 0.45);
            GD.Print($"BOOKING held: paid={money - Now().Money} booked={Now().Booked} hand={panel.InHand}");
            await Wait(3);
            Tools.SetTool(Tool.Inspect);
            Rig.Distance = 500;
            await Shot("6-after-" + tag);
        }
        await Button(_hud.ToolPoint(Tool.Event), MouseButton.Left);
        await Button(panel.KindPoint(EventKind.Election), MouseButton.Left);
        await Wait(0.3);
        if (panel.FreeDayPoint is { } free) await Button(free, MouseButton.Left);
        await Shot("7-election");
        Host.ReadLocked(w => w.Budget.Money = 100);
        await Shot("8-poor");
        GD.Print($"BOOKING poor: can={panel.CanHold}");
        GetTree().Quit();

        (long Money, int Booked) Now()
        {
            var r = (0L, 0);
            Host.ReadLocked(w => r = (w.Budget.Money, w.Bookings.Booked.Count));
            return r;
        }

        async Task Shot(string name, double after = 0.9)
        {
            await Wait(after);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
    }
}
