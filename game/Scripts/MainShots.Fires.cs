using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>
    /// Burning buildings from the first window to the last ember, and which sirens are heard when (<c>--fires=folder</c>).
    /// <c>--only=burn</c> leaves the sirens out, <c>--only=sirens</c> the fires no engine reaches.
    /// </summary>
    private async Task FireShots(string dir)
    {
        Directory.CreateDirectory(dir);
        PlayDemo(DemoSize.Transit);
        await Wait(1.5);
        if (_only != "burn") await SirenTour(dir);
        if (_only != "sirens") await BurnTour(dir);
        GetTree().Quit();
    }

    private async Task FireLook(string dir, string name, Vector3 at, float distance, float pitch, double? light = null)
    {
        Rig.Target = at with { Y = 0 };
        (Rig.Distance, Rig.Pitch) = (distance, Mathf.DegToRad(pitch));
        Domains.Light = light;
        await Wait(1.2);
        Snap(dir, name);
        Domains.Light = null;
    }

    private async Task SirenTour(string dir)
    {
        _audio.SaveSirens(dir);
        SetSpeed(GameSpeed.Normal);
        Rig.Pitch = Mathf.DegToRad(40);
        Int2 fire = default;
        void Trouble(byte kind) => Host.ReadLocked(w =>
        {
            var some = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false, Occupants: > 0 }).Select(b => b!).ToList();
            if (kind == SimWorld.KindFireEngine) w.StartFire(fire = some.Where(b => w.FireMinutesAt(b.Cell) is > 5 and < 30).OrderByDescending(b => b.Level).First().Cell);
            else if (kind == SimWorld.KindPolice) foreach (var b in some.Where((_, i) => i % 9 == 0)) w.StartCrime(b.Cell, CrimeEvent.Burglary);
            else foreach (var b in some.Where(b => w.AmbulanceMinutesAt(b.Cell) is > 4 and < 30).Take(12)) w.StartCall(b.Cell);
        });
        foreach (var (kind, name) in new[] { (SimWorld.KindPolice, "police"), (SimWorld.KindAmbulance, "ambulance"), (SimWorld.KindFireEngine, "fire") })
        {
            Trouble(kind);
            var loud = await Follow(kind, true, 1.5);
            Snap(dir, "siren-" + name);
            GD.Print($"FIRES {name} hurrying: own siren {loud:0.00}, all heard: {_audio.SirensHeard()}{(loud > 0.4f ? "" : " WRONG")}");
        }
        SetSpeed(GameSpeed.Paused);
        await Wait(1);
        GD.Print($"FIRES paused: {_audio.SirensHeard()}{(_audio.SirensHeard() == "-" ? "" : " WRONG")}");
        SetSpeed(GameSpeed.Normal);
        var again = await Follow(SimWorld.KindFireEngine, true, 0.8);
        GD.Print($"FIRES going on: own siren {again:0.00}{(again > 0.4f ? "" : " WRONG")}");
        Rig.Distance = 900;
        await Wait(2);
        GD.Print($"FIRES from far away: {_audio.SirensHeard()}{(_audio.SirensHeard() == "-" ? "" : " WRONG")}");
        // the engine gets there and the fire goes down
        for (var t = 0.0; t < 25; t += 0.25)
        {
            var there = true;
            Host.ReadLocked(w => there = w.Fires.All(f => f.Cell != fire || f.Attended));
            if (there) break;
            await Wait(0.25);
        }
        for (var i = 0; i < 2; i++)
        {
            await Wait(i * 6);
            await FireLook(dir, "fought-" + i, BuildingRenderer.Center(fire), 150, 32);
            GD.Print($"FIRES fought {i}: {string.Join(", ", _fires.Strengths.Select(s => s.ToString("0.00")))}");
        }
        // on the way back, and on patrol, nobody hurries
        foreach (var (kind, name) in new[] { (SimWorld.KindPolice, "police"), (SimWorld.KindAmbulance, "ambulance"), (SimWorld.KindFireEngine, "fire") })
        {
            var loud = await Follow(kind, false, 1.5);
            GD.Print($"FIRES {name} in no hurry: own siren {loud:0.00}{(loud == 0 ? "" : " WRONG")}");
        }
    }

    /// <summary>Keeps the camera on vehicles of a kind for a while in all; how loud their own sirens got, or -1 when there was none to follow.</summary>
    private async Task<float> Follow(byte kind, bool hurries, double seconds)
    {
        Rig.Distance = 130;
        var (tag, on, loud) = (0, 0, -1f);
        var (seen, waited) = (0.0, 0.0);
        while (seen < seconds && waited < 14)
        {
            VehicleView? found = null;
            Host.ReadLocked(w =>
            {
                foreach (var v in _views)
                    if (v.Kind == kind && v.Tag < -1 && w.Hurries(v) == hurries && (found is null || v.Tag == tag)) found = v;
            });
            if (found is { } it)
            {
                on = it.Tag == tag ? on + 1 : 0;
                tag = it.Tag;
                Rig.Target = new Vector3(it.X, 0, it.Z);
                seen += 0.1;
                // one that has just turned back is still dying away
                if (hurries || on > 9) loud = Mathf.Max(loud, _audio.Hears(kind, tag));
            }
            waited += 0.1;
            await Wait(0.1);
        }
        return loud;
    }

    private async Task BurnTour(string dir)
    {
        SetSpeed(GameSpeed.Paused);
        // nobody to put them out
        Host.ReadLocked(w =>
        {
            foreach (var b in w.Buildings.Where(b => b is { Kind: BuildingKind.FireStation }).ToList()) w.Bulldoze(b!.Cell, b.Cell);
        });
        Building[] burning = [];
        Host.ReadLocked(w =>
        {
            var all = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false, Occupants: > 0 }).Select(b => b!).ToList();
            Building? One(Func<Building, bool> of) => all.Where(of).OrderByDescending(b => b.Level).FirstOrDefault();
            burning = [.. new[] { One(b => b.Zone == ZoneType.Residential), One(b => b.IsMall), One(b => b.Industry == IndustryKind.Manufacturing), One(b => b.IsCornerShop) }.OfType<Building>()];
            foreach (var b in burning) GD.Print($"FIRES {b.Zone} {b.Industry} level={b.Level} lit={w.StartFire(b.Cell)} at={b.Cell}");
        });
        await Wait(0.5);
        for (var stage = 0; stage < 3; stage++)
        {
            for (var i = 0; i < burning.Length; i++)
            {
                var at = BuildingRenderer.Center(burning[i].Cell);
                await FireLook(dir, $"burn-{i}-{stage}", at, 170, 30);
                if (stage == 2) await FireLook(dir, $"burn-{i}-night", at, 170, 30, 22.5);
            }
            GD.Print($"FIRES stage {stage}: {string.Join(", ", _fires.Strengths.Select(s => s.ToString("0.00")))}");
            if (stage < 2) Host.ReadLocked(w => { for (var t = 0; t < (stage == 0 ? 25 : 33) * SimClock.TicksPerGameMinute; t++) w.Step(); });
            await Wait(0.3);
        }
        await FireLook(dir, "burn-far", BuildingRenderer.Center(burning[0].Cell), 900, 45);
        Domains.Set(Domain.Fire, "fire.live");
        await FireLook(dir, "burn-map", BuildingRenderer.Center(burning[0].Cell), 300, 45);
        Domains.Set(Domain.Fire, "fire.risk");
        await FireLook(dir, "burn-risk", BuildingRenderer.Center(burning[0].Cell), 300, 45);
    }
}
