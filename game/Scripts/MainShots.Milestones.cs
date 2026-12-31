using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>Milestones (<c>--milestones=folder</c>): the panel of money with weeks of every sort, in both languages, the banner, and one reached for real behind the curtain of a time jump.</summary>
    private async Task MilestoneShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        PlayDemo(DemoSize.Small);
        SetSpeed(GameSpeed.Paused);
        await Wait(1.5);
        void Week(int days, long net, int came, params int[] reached) =>
            Host.ReadLocked(w => w.Milestones.Restore(Enumerable.Repeat(new MilestoneDay(net, 1000, came), days), reached));
        async Task Shot(string name)
        {
            await Wait(0.7);
            Snap(dir, name);
        }
        if (TouchMode.On) await FingerTap(_hud.DoorPoint("open.money"));
        else await Tap(_hud.DoorPoint("open.money"));
        await Shot("new");
        foreach (var (name, days, net, came, reached) in new[]
                 {
                     ("some-days", 3, 41_200L, 880, new int[4]), ("usual", 7, 62_300L, 846, [13, 25, 0, 0]), ("few-at-work", 7, 83_400L, 713, [13, 25, 0, 0]),
                     ("loss", 7, -4_100L, 902, [13, 0, 0, 0]), ("all", 7, 128_000L, 861, [13, 25, 37, 48]),
                 })
        {
            Week(days, net, came, reached);
            await Shot(name);
        }
        Settings.SetLanguage(1);
        Week(7, 62_300, 846, 13, 25);
        LeaveCity();
        await Wait(0.3);
        if (TouchMode.On) await FingerTap(_hud.DoorPoint("open.money"));
        else await Tap(_hud.DoorPoint("open.money"));
        Host.ReadLocked(w => w.Events.Add(SimEvent.Milestone));
        await Shot("en-banner");
        Settings.SetLanguage(0);
        // a press sends it away
        if (TouchMode.On) await FingerTap(_hud.BannerPoint);
        else await Tap(_hud.BannerPoint);
        await Wait(0.3);
        GD.Print($"MILESTONES pressed: shown={_hud.BannerShown}");
        // six days that left plenty, and the seventh ends during a jump
        Host.ReadLocked(w =>
        {
            w.Milestones.Restore(Enumerable.Repeat(new MilestoneDay(200_000, 100_000, 95_000), 6), []);
            _hud.JumpTo(w.Clock.Tick, w.Clock.Tick + SimClock.TicksPerDay);
        });
        var early = false;
        for (var i = 0; i < 900 && !_hud.BannerShown; i++, await Wait(0.1)) early |= _hud.BannerShown && _hud.Jumping;
        GD.Print($"MILESTONES jumped: shown={_hud.BannerShown} behind={early || _hud.Jumping} reached={string.Join('/', _data.Reached)} day={_data.Day}");
        await Shot("banner");
        await Wait(5.5);
        GD.Print($"MILESTONES later: shown={_hud.BannerShown}");
        GetTree().Quit();
    }
}
