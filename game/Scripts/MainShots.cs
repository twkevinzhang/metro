using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Development only: pictures of the zoning maps in both languages, far and near, at every quality.</summary>
public partial class Main
{
    private async Task MapShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(true);
        var (tongue, quality) = (Settings.Language, Settings.Quality);
        await Wait(1);
        var y = Grid.Size / 2;
        // the very first moment of a city: no metro lines across it and no road bubbles
        await Look("start", new(44, y), 500, 45);
        await LandAndMetro(Look);
        NewCity(true);
        await Wait(1);
        Int2 home = default;
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 5_000_000;
            for (var i = 0; i < 72000 * 2; i++) w.Step();
            // one of everything, next to each other, whatever the town has grown
            foreach (var z in new[] { ZoneType.Residential, ZoneType.Commercial })
            foreach (var low in new[] { false, true })
            {
                var some = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned } && b.Zone == z && b.Low == low).Take(60).ToList();
                for (var k = 0; k < some.Count; k++) some[k]!.Level = (byte)(1 + k % 3);
                if (z == ZoneType.Residential && some.Count > 0) home = some[0]!.Cell;
            }
        });
        _buildings.Invalidate();
        SetSpeed(GameSpeed.Paused);
        async Task Look(string name, Int2 at, float dist, float pitch)
        {
            Rig.Target = new Vector3(at.X * 24, 0, at.Y * 24);
            Rig.Distance = dist;
            Rig.Pitch = Mathf.DegToRad(pitch);
            Rig.Yaw = 0;
            await Wait(1.5);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"maps {name} focus={Domains.Focus}");
        }
        foreach (var (tag, language) in new[] { ("zh", 0), ("en", 1) })
        {
            Settings.SetLanguage(language);
            Tools.Browse(Domain.Homes);
            await Look($"use-{tag}", new(40, y - 4), 900, 52);
            Domains.Set(Domain.Homes, "homes.level");
            await Look($"level-{tag}", new(40, y - 4), 900, 52);
            Domains.Focus = 1;
            await Look($"level-focus-{tag}", new(40, y - 4), 900, 52);
            Domains.Focus = -1;
            foreach (var v in new[] { "shops.use", "shops.footfall", "shops.commute" })
            {
                Domains.Set(Domain.Shops, v);
                await Look($"{v.Replace('.', '-')}-{tag}", new(40, y - 4), 900, 52);
            }
            Tools.Browse(Domain.Industry);
            await Look($"industry-{tag}", new(40, y - 4), 900, 52);
        }
        Settings.SetLanguage(0);
        // what each sort of building lacks for its next level
        Tools.SetTool(Tool.Inspect);
        Host.ReadLocked(w => _selected = w.Buildings.First(b => b is { Kind: BuildingKind.Zoned, Abandoned: false } && w.UpgradeNeeds(b) != UpgradeNeed.None)!.Cell);
        await Look("card-grow", home, 420, 45);
        GD.Print($"maps needs={_data.Selected?.Needs}");
        for (var q = 0; q < 4; q++)
        {
            if (_only.Length > 0 && !$"bright-{q}".StartsWith(_only)) continue;
            Settings.SetQuality(q);
            await Wait(2);
            Tools.Browse(Domain.Homes);
            await Look($"q{q}-use-near", home, 260, 40);
        }
        Settings.SetQuality(quality);
        Tools.SetTool(Tool.Inspect);
        // a small road and an avenue out to the east: cars on their way in and out, some of them waiting
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 50_000_000;
            w.PlaceRoad(new(64, 70), new(Grid.Size - 1, 70), 2);
            w.PlaceRoad(new(64, 80), new(Grid.Size - 1, 80), 4);
            while (w.Clock.MinuteOfDay != 8 * 60) w.Step();
            GD.Print($"maps gates={w.Gates.Count} queued={w.QueuedOutside} outsiders={w.ExternalWorkers}");
        });
        await Look("gate-far", new(Grid.Size + 4, 75), 900, 35);
        await Look("gate-near", new(Grid.Size - 1, 70), 200, 35);
        await Look("gate-highway", new(SimWorld.HighwayX, 0), 400, 35);
        // land nobody can move onto, the name on every card, and a building held where no street is
        Int2 park = new(66, 62), police = default, school = default;
        Host.ReadLocked(w =>
        {
            w.PlaceRoad(new(64, 65), new(74, 65), 2);
            w.PaintIndustry(park, park + new Int2(2, 2), IndustryKind.Headquarters);
            w.PaintIndustry(park + new Int2(4, 2), park + new Int2(6, 2), IndustryKind.Logistics);
            police = w.Buildings.First(b => b is { Kind: BuildingKind.PoliceStation })!.Cell;
            school = w.Buildings.First(b => b is { Kind: BuildingKind.ElementarySchool })!.Cell;
            foreach (var b in w.Buildings.Where(b => b is { Industry: IndustryKind.Manufacturing, Abandoned: false }).Take(12)) (b!.Industry, b.Level) = (IndustryKind.Headquarters, 3);
        });
        _buildings.Invalidate();
        _bubbles.Invalidate();
        await Look("land-plain", park + new Int2(3, 2), 330, 45);
        Domains.Set(Domain.Industry);
        await Look("land-map", park + new Int2(3, 2), 330, 45);
        Domains.Set(Domain.None);
        foreach (var (name, at) in new[] { ("police", police), ("school", school), ("home", home) })
        {
            _selected = at;
            await Look($"name-{name}", at, 330, 45);
        }
        _selected = null;
        Tools.SetTool(Tool.Police);
        Rig.Target = new Vector3(70 * 24, 0, 60 * 24);
        Rig.Distance = 420;
        await Wait(0.5);
        await Mouse(new Int2(69, 57), null);
        await Wait(0.5);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "roadless.png"));
        Tools.SetTool(Tool.Inspect);
        Domains.Set(Domain.None);
        // a metro line to the outside, seen in the town, on its map and while the next one is being drawn
        Int2 station = default, edge = new(0, 66);
        Host.ReadLocked(w =>
        {
            station = w.Buildings.First(b => b is { Kind: BuildingKind.MetroStation })!.Cell;
            GD.Print($"maps portal={w.CreateMetroLine([station, edge], false)} at {station}");
            while (w.Clock.MinuteOfDay != 7 * 60 + 40) w.Step();
            GD.Print($"maps outside={w.OutsideLines} boarded={w.BuildingOn(edge)?.BoardedToday}");
        });
        await Look("portal-near", edge, 160, 35);
        await Look("portal-back", edge + new Int2(2, 0), 110, 25);
        Domains.Set(Domain.Metro);
        await Look("portal-map", new(4, 66), 700, 45);
        Tools.SetTool(Tool.MetroLine);
        await Look("portal-draw", new(8, 66), 900, 45);
        Settings.SetLanguage(1);
        Tools.SetTool(Tool.Inspect);
        _selected = edge;
        await Look("portal-card-en", edge, 300, 45);
        Settings.SetLanguage(0);
        await Look("plain-near", home, 200, 35);
        Settings.SetLanguage(tongue);
        GetTree().Quit();
    }

    /// <summary>Three days ahead by the player's own hand: what is on screen before, behind the curtain, and on arrival.</summary>
    private async Task JumpShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        await Wait(1);
        NewCity(true);
        var could = Settings.TimeJump;
        Settings.SetTimeJump(true);
        await Wait(3);
        void Shoot(string name) => GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        (long tick, int pop, long money, int cars) Now()
        {
            (long, int, long, int) at = default;
            Host.ReadLocked(w => at = (w.Clock.Tick, w.Population, w.Budget.Money, w.Traffic.Count));
            return at;
        }
        Shoot("jump-before");
        await Button(_hud.DoorPoint("open.jump"), MouseButton.Left);
        await Wait(0.3);
        // 1h 3h 6h 12h 24h 2d 3d 5d 7d and tomorrow morning: the third from the right
        await Button(_hud.JumpSliderPoint(7 / 9f), MouseButton.Left);
        await Wait(0.3);
        Shoot("jump-panel");
        var before = Now();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Button(_hud.JumpGoPoint, MouseButton.Left);
        for (var i = 0; _hud.Jumping && clock.Elapsed.TotalSeconds < 120; i++)
        {
            if (i is 2 or 12) Shoot(i == 2 ? "jump-load" : "jump-load-later");
            await Wait(0.1);
        }
        var took = clock.Elapsed.TotalSeconds;
        var after = Now();
        Shoot("jump-after");
        GD.Print($"PLAYTEST-JUMP days={(after.tick - before.tick) / (double)SimClock.TicksPerDay:0.00} in={took:0.0}s pop={before.pop}->{after.pop} money={before.money}->{after.money} cars={before.cars}->{after.cars} running={!Host.SkipProgress.HasValue} speed={Host.Speed}");
        Settings.SetTimeJump(could);
        GetTree().Quit();
    }

    private async Task ShopShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        await Wait(1);
        await ShopCheck(dir);
        GetTree().Quit();
    }

    /// <summary>The cards of a mall and of a home without a corner shop: their figures against the city's, and pictures in both languages.</summary>
    private async Task ShopCheck(string dir)
    {
        var tongue = Settings.Language;
        NewCity(true);
        SetSpeed(GameSpeed.Paused);
        Int2 mall = default, home = default;
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 50_000_000;
            for (var i = 0; i < 72000 * 2 + 36000; i++) w.Step();
            mall = w.Buildings.Where(b => b is { IsMall: true, Abandoned: false }).MaxBy(b => b!.RecentCustomers.FirstOrDefault())!.Cell;
            // a neighbourhood loses its shop
            var shop = w.Buildings.First(b => b is { IsCornerShop: true, Abandoned: false } && w.ResidentsServed(b) > 0)!;
            for (var y = shop.Cell.Y - 9; y <= shop.Cell.Y + 9; y++)
            for (var x = shop.Cell.X - 9; x <= shop.Cell.X + 9; x++)
                if (w.BuildingOn(new Int2(x, y)) is { IsCornerShop: true } near) w.Bulldoze(near.Cell, near.Cell);
            for (var i = 0; i < 600; i++) w.Step();
            home = w.Buildings.Where(b => b is { Zone: ZoneType.Residential, Abandoned: false } && !w.ShopNear(b.Cell)).MinBy(b => Math.Abs(b!.Cell.X - shop.Cell.X) + Math.Abs(b.Cell.Y - shop.Cell.Y))!.Cell;
        });
        _buildings.Invalidate();
        foreach (var (tag, language) in new[] { ("zh", 0), ("en", 1) })
        {
            Settings.SetLanguage(language);
            foreach (var (name, at) in new[] { ("mall", mall), ("home", home) })
            {
                Tools.SetTool(Tool.Inspect);
                Select(at);
                (Rig.Target, Rig.Distance, Rig.Pitch, Rig.Yaw) = (new Vector3(at.X * 24, 0, at.Y * 24), 330, Mathf.DegToRad(45), 0);
                await Wait(1.5);
                GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"shop-{name}-{tag}.png"));
                if (language != 0) continue;
                var s = _data.Selected!;
                if (name == "home")
                {
                    GD.Print($"PLAYTEST-SHOP home noShop={!s.ShopNear} red={_hud.ShopBadgeIsRed}");
                    continue;
                }
                var sum = SplitRow.Shares(s.ArrivedBy).Sum();
                Host.ReadLocked(w => GD.Print($"PLAYTEST-SHOP mall customers={s.Customers > 0 && s.Customers == w.BuildingOn(at)!.LastDay.CustomersServed} shares={sum is >= 99 and <= 101} ({s.Customers}/{s.CustomersNeeded} {string.Join('/', s.ArrivedBy)} needs={s.Needs})"));
            }
        }
        ClearSelection();
        // the footfall map comes with the mall in hand, the reach and the homes without a shop with the corner shop
        (Rig.Target, Rig.Distance, Rig.Pitch) = (new Vector3(home.X * 24, 0, home.Y * 24), 420, Mathf.DegToRad(60));
        async Task Pick(bool low)
        {
            if (!_hud.TrayOpen) await Button(_hud.ToolPoint(Tool.ZoneC), MouseButton.Left);
            await Wait(0.3);
            await Button(_hud.CardPoint(Tool.ZoneC, low), MouseButton.Left);
            await Mouse(home + new Int2(1, 0), false);
            await Wait(1);
        }
        foreach (var (tag, language) in new[] { ("zh", 0), ("en", 1) })
        {
            Settings.SetLanguage(language);
            Tools.SetTool(Tool.Inspect);
            await Pick(false);
            var (view, noReach) = (Domains.Active?.Key == "shops.footfall", !Tools.ReachShown);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"footfall-near-{tag}.png"));
            Rig.Distance = 1300;
            await Wait(1);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"footfall-far-{tag}.png"));
            Rig.Distance = 420;
            await Wait(0.5);
            await Pick(true);
            var (use, reach, unserved) = (Domains.Active?.Key == "shops.use", Tools.ReachShown, Tools.UnservedShown > 0);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"footfall-corner-{tag}.png"));
            Tools.SetTool(Tool.ZoneR);
            await Wait(0.3);
            GD.Print($"PLAYTEST-FOOTFALL map={view} noReach={noReach} use={use} reach={reach} unserved={unserved} gone={!Tools.ReachShown && Tools.UnservedShown == 0}");
        }
        Tools.SetTool(Tool.Inspect);
        Settings.SetLanguage(tongue);
    }

    /// <summary>
    /// Flats beside malls (--malls=DIR) or beside shops (--storefronts=DIR): a row per level with every design,
    /// then the same in the middle of a grown city.
    /// </summary>
    private async Task CommerceShots(string dir, bool low)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        _hud.Visible = false;
        async Task Look(string name, Vector3 at, float dist, float pitch, float yaw)
        {
            (Rig.Target, Rig.Distance, Rig.Pitch, Rig.Yaw) = (at, dist, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            await Wait(0.7);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"commerce {name}");
        }
        var field = SimWorld.CreateEmpty(1);
        for (var y = 76; y <= 86; y += 5) field.PlaceRoad(new(34, y), new(54, y), 2);
        Host.Replace(field);
        var row = Add(new Node3D());
        _scenery.Visible = false;   // wild trees would grow through the models
        var lowest = low ? 1 : 2;
        for (var level = lowest; level <= 3; level++)
        {
            var column = 0;
            foreach (var zone in new[] { ZoneType.Residential, ZoneType.Commercial })
            {
                for (var n = 0; n < 3; n++)
                {
                    // a seed that draws this very design
                    var pool = zone == ZoneType.Commercial ? low ? ZonedLot.ShopDesigns : ZonedLot.MallDesigns : level == 2 ? 5 : 4;
                    var pick = zone == ZoneType.Residential && level == 2 ? n + 1 : n;
                    var seed = 40 + n * 60;
                    while ((int)(BuildingRenderer.Rand(seed, 17) * pool) != pick) seed++;
                    var model = _buildings.Portrait(zone, low && zone == ZoneType.Commercial, IndustryKind.None, (byte)level, seed, out var t);
                    row.AddChild(model);
                    model.Position = new Vector3((38 + column++ * 1.35f) * 24, 0, (70 + level * 5) * 24);
                    GD.Print($"commerce triangles {zone} level {level} design {n}: far {t.Far} near {t.Near}");
                }
                column++;
            }
        }
        foreach (var (tag, hour) in new[] { ("day", 10.0), ("night", 20.0) })
        {
            JumpToHour(hour);
            for (var level = lowest; level <= 3; level++)
            {
                await Look($"row-{level}-{tag}", new Vector3(43.2f * 24, level == 3 ? 24 : 6, (70 + level * 5) * 24), level == 3 ? 215 : 165, 24, 8);
                if (low) await Look($"near-{level}-{tag}", new Vector3(44.75f * 24, 5, (70 + level * 5) * 24), 85, 24, 18);
            }
        }
        row.QueueFree();
        _scenery.Visible = true;
        PlayDemo(DemoSize.Transit);
        SetSpeed(GameSpeed.Paused);
        await Wait(2);
        var middle = low ? new Vector3(56 * 24, 0, 81 * 24) : new Vector3(42 * 24, 0, 81 * 24);
        foreach (var (tag, hour) in new[] { ("day", 10.0), ("night", 20.0) })
        {
            JumpToHour(hour);
            if (low) await Look($"corner-{tag}", new Vector3(57.5f * 24, 4, 81.8f * 24), 150, 24, 65);
            await Look($"street-{tag}", middle, 190, 30, low ? 70 : 20);
            await Look($"city-{tag}", middle, 520, 38, low ? 60 : 20);
        }
        GetTree().Quit();
    }

    /// <summary>The demand panel opened and closed from its bars, and the maps of industry, shops, events and money beside it (--wants=DIR).</summary>
    private async Task WantsShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        PlayDemo(DemoSize.Transit);
        await Wait(2);
        SetSpeed(GameSpeed.Paused);
        async Task Shoot(string name)
        {
            await Wait(0.8);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"wants {name} open={_hud.WantsOpen} map={Domains.Current}");
        }
        await Button(_hud.DoorPoint("open.demand"), MouseButton.Left);
        await Shoot("1-open");
        Domains.Set(Domain.Industry);
        await Shoot("2-industry");
        await Button(_hud.DoorPoint("open.demand"), MouseButton.Left);
        await Shoot("3-closed");
        Tools.Browse(Domain.Shops);
        await Shoot("4-shops");
        await Button(_hud.ToolPoint(Tool.Event), MouseButton.Left);
        await Shoot("5-events");
        Tools.Browse(Domain.Money);
        await Shoot("6-money");
        await Button(_hud.ToolPoint(Tool.Power), MouseButton.Left);
        await Shoot("7-cards");
        GetTree().Quit();
    }

    /// <summary>One view of the big sample city through the evening (--evening=DIR): the lights go out by midnight.</summary>
    /// <summary>Noon and the small hours, as they are and with nights as bright as they go, at every quality.</summary>
    private async Task BrightShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        PlayDemo(DemoSize.Transit);
        await Wait(3);
        SetSpeed(GameSpeed.Paused);
        await Wait(1);
        var (quality, light) = (Settings.Quality, Settings.NightLight);
        for (var q = 0; q < 4; q++)
        {
            if (_only.Length > 0 && !$"bright-{q}".StartsWith(_only)) continue;
            Settings.SetQuality(q);
            await Wait(2);
            foreach (var hour in new[] { 12, 2 })
            foreach (var bright in new[] { 0, 1 })
            {
                Settings.SetNightLight(bright);
                Rig.Target = new Vector3(44 * Grid.CellMeters, 0, 80 * Grid.CellMeters);
                Rig.Distance = 420;
                Rig.Pitch = Mathf.DegToRad(35);
                Rig.Yaw = Mathf.DegToRad(10);
                Domains.Light = hour;
                // global illumination would take minutes to follow the hour: it starts afresh
                if (q == 3) Settings.SetQuality(2);
                await Wait(0.5);
                Settings.SetQuality(q);
                await Wait(q == 3 ? 6 : 1.5);
                RenderingServer.ForceDraw();
                GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"bright-{q}-{hour:00}-{bright}.png"));
                GD.Print($"bright {q} {hour} {bright}");
            }
        }
        // the plain view's slider and the one in the settings are one setting: moving either moves the other
        if (_only.Length == 0 || "panel".StartsWith(_only))
        {
            Domains.Set(Domain.Roads);
            Domains.Light = 2;
            foreach (var (inView, to) in new[] { (true, 1f), (false, 0.3f) })
            {
                if (!inView) _hud.ShowSettings(); // which shuts the view's panel
                _hud.SlideBrightness(inView, to);
                await Wait(1.5);
                RenderingServer.ForceDraw();
                GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"bright-panel-{(inView ? "view" : "settings")}.png"));
                GD.Print($"bright panel {inView} {to} -> {Settings.NightLight}");
            }
        }
        Settings.SetQuality(quality);
        Settings.SetNightLight(light);
        GetTree().Quit();
    }

    private async Task EveningShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        PlayDemo(DemoSize.Transit);
        await Wait(3);
        SetSpeed(GameSpeed.Paused);
        await Wait(1);
        Rig.Target = new Vector3(44 * Grid.CellMeters, 0, 80 * Grid.CellMeters);
        Rig.Distance = 700;
        Rig.Pitch = Mathf.DegToRad(25);
        Rig.Yaw = Mathf.DegToRad(10);
        foreach (var hour in new[] { 19.0, 20, 22, 23, 24, 26, 29.5 })
        {
            Domains.Light = hour % 24;
            await Wait(1.5);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"evening-{hour:00.0}.png"));
            GD.Print($"evening {hour}");
        }
        GetTree().Quit();
    }

    /// <summary>Plain views by day and night, what buildings in hand reach, cards and bubbles up close, columns, and the river.</summary>
    private static readonly string _only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only="))?["--only=".Length..] ?? "";

    private async Task Looks(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        await Wait(0.5);
        NewCity(true);
        await Wait(3);
        SetSpeed(GameSpeed.Paused);
        var tongue = Settings.Language;
        Settings.SetLanguage(0);
        var y = Grid.Size / 2;
        async Task Look(string name, Int2 at, float distance, float pitch, float yaw = 0)
        {
            if (_only.Length > 0 && !name.StartsWith(_only)) return;
            Rig.Target = new Vector3((at.X + 0.5f) * Grid.CellMeters, 0, (at.Y + 0.5f) * Grid.CellMeters);
            Rig.Distance = distance;
            Rig.Pitch = Mathf.DegToRad(pitch);
            Rig.Yaw = Mathf.DegToRad(yaw);
            await Wait(_only.StartsWith("rigid") ? 0.35 : 0.9);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"looks {name}");
        }
        var river = default(Int2);
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 50_000_000;
            for (var x = Grid.Size - 1; x > 0; x--) if (w.IsWater(new(x, y - 30))) river = new(x - 1, y - 30);
            for (var i = 0; i < 72000 * 2 + 6000; i++) w.Step();
        });
        _buildings.Invalidate();
        // the fullest street for every kind of vehicle, from near by, and a jam by night
        var seen = new List<VehicleView>();
        Host.ReadLocked(w =>
        {
            // a few fires bring the engines out; ambulances are called often enough
            foreach (var b in w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false }).Take(200).Where((_, i) => i % 40 == 0).ToList()) w.StartFire(b!.Cell);
            for (var i = 0; i < 6000; i++)
            {
                w.Step();
                w.SnapshotVehicles(seen);
                if (seen.Any(v => v.Kind == SimWorld.KindFireEngine) && seen.Any(v => v.Kind == SimWorld.KindAmbulance)) break;
            }
        });
        Int2 Crowd(byte kind) => seen.Where(v => v.Kind == kind).Select(v => new Int2((int)(v.X / Grid.CellMeters), (int)(v.Z / Grid.CellMeters)))
            .GroupBy(c => c).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault(new Int2(40, y));
        foreach (var (kind, label) in new (byte, string)[] { (SimWorld.KindTruck, "truck"), (SimWorld.KindBus, "bus"), (SimWorld.KindCar, "car"), (SimWorld.KindPolice, "police"), (SimWorld.KindGarbage, "garbage"), (SimWorld.KindFireEngine, "fire"), (SimWorld.KindAmbulance, "ambulance") })
        {
            await Look("street-" + label, Crowd(kind), 42, 32, 35);
            await Look("street-" + label + "-back", Crowd(kind), 34, 24, 200);
        }
        // the same crossing as time goes by
        if (_only.StartsWith("rigid"))
        {
            SetSpeed(GameSpeed.Normal);
            var busy = Crowd(SimWorld.KindTruck);
            await Look("rigid-warm", busy, 170, 60, 35);
            await Wait(3);
            for (var i = 0; i < 12; i++) await Look($"rigid-{i:00}", busy, 130, 58, 35);
            await Look("rigid-near", busy, 45, 35, 35);
            await Look("rigid-near2", busy, 45, 35, 125);
            await Look("rigid-wide", busy, 420, 50, 35);
            var depot = default(Int2);
            Host.ReadLocked(w => depot = w.Buildings.First(b => b is { Kind: BuildingKind.BusDepot })!.Cell);
            await Look("rigid-depot", depot, 110, 72, 0);
            await Look("rigid-depot-front", depot, 75, 50, 180);
            // the morning rush in the middle of town
            SetSpeed(GameSpeed.Paused);
            Host.ReadLocked(w => { for (var i = 0; i < 66000; i++) w.Step(); });
            SetSpeed(GameSpeed.Normal);
            await Look("rigid-rush", new(44, y), 200, 55, 35);
            await Wait(4);
            for (var i = 0; i < 4; i++) await Look($"rigid-rush{i}", new(44, y), 170, 55, 35);
            for (var i = 0; i < 3; i++)
            {
                await Look($"rigid-lights{i}", new(44, y), 95, 74, 0);
                await Wait(4);
            }
            await Look("rigid-lights-near", new(44, y), 48, 48, 0);
            SetSpeed(GameSpeed.Fastest);
            await Wait(4);
            for (var i = 0; i < 2; i++) await Look($"rigid-fast{i}", new(44, y), 170, 55, 35);
            Host.ReadLocked(w => GD.Print($"looks rigid cars={w.Traffic.Count} waiting={w.Traffic.PendingCount} overlaps={w.Traffic.Overlaps(0.3f)}"));
            GetTree().Quit();
            return;
        }
        await Look("street-far", Crowd(SimWorld.KindTruck), 300, 45, 35);
        Domains.Set(Domain.Parks, 0);
        Domains.Light = 21;
        await Look("street-night", Crowd(SimWorld.KindTruck), 60, 30, 35);
        Domains.Light = null;
        Domains.Set(Domain.None);
        foreach (var d in new[] { Domain.Money, Domain.People })
        {
            for (var v = 0; v < Domains.Views[d].Length; v++)
            {
                Domains.Set(d, v);
                await Look("books-" + Domains.Active!.Key.Replace('.', '-'), new(44, y), 900, 50, 20);
            }
        }
        Domains.Set(Domain.Money, 1);
        await Look("books-near", new(44, y), 300, 35, 20);
        Host.ReadLocked(w => _selected = w.Buildings.First(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Commercial, Abandoned: false, Level: 3 })!.Cell);
        await Look("books-card", _selected!.Value, 260, 40, 20);
        ClearSelection();
        Settings.SetLanguage(1);
        await Look("books-en-people", new(44, y), 900, 50, 20);
        Domains.Set(Domain.Money, 1);
        await Look("books-en-money", new(44, y), 420, 40, 20);
        Settings.SetLanguage(0);
        Domains.Set(Domain.None);
        _hud.ShowSettings();
        await Look("books-settings", new(44, y), 900, 50, 20);
        _hud.HideSettings();
        await Look("river-high", river, 600, 50);
        await Look("river-mid", river, 260, 35);
        await Look("river-mid-later", river, 260, 35);
        await Look("river-low", river, 110, 22, 160);
        // what a building in hand would reach, good and bad, on its map and in the plain view
        async Task Hold(string name, Tool tool, Int2 at, bool plain)
        {
            Tools.SetTool(tool);
            if (plain) Domains.SetView(0);
            Rig.Target = new Vector3(at.X * 24, 0, at.Y * 24);
            Rig.Distance = 520;
            Rig.Pitch = Mathf.DegToRad(50);
            await Wait(0.5);
            await Mouse(at, null);
            await Look(name, at, 520, 50);
        }
        await Hold("hold-fire", Tool.Fire, new(40, y - 6), false);
        Int2 Free(BuildingKind kind, Int2 near)
        {
            var at = near;
            Host.ReadLocked(w => at = Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex).Where(c => w.CanPlace(c, kind)).OrderBy(c => c.ManhattanTo(near)).First());
            return at;
        }
        async Task Over(string name, Int2 at, float distance, float pitch)
        {
            await Look(name, at, distance, pitch);
            await Mouse(at, null);
            await Look(name, at, distance, pitch);
        }
        Tools.SetTool(Tool.Dump);
        await Over("hold-dump", Free(BuildingKind.GarbageDump, new(40, y - 6)), 480, 50);
        Domains.SetView(0);
        await Over("hold-dump-plain", Free(BuildingKind.GarbageDump, new(58, y - 12)), 260, 50);
        // a station on the track and a stop on the route: both lines take them in
        Int2 onTrack = default, onRoute = default;
        var (stations, stops) = (0, 0);
        Host.ReadLocked(w =>
        {
            var cells = Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex).ToList();
            onTrack = cells.FirstOrDefault(c => w.CanPlaceStation(c) && w.MetroLinesUnder(c).Count > 0);
            onRoute = cells.FirstOrDefault(c => w.Roads.IsRoad(c) && !w.Roads.IsIntersection(Grid.Index(c)) && !w.Buses.Stops.ContainsKey(Grid.Index(c)) && w.BusLinesThrough(c).Count > 0);
            (stations, stops) = (w.Metro.Lines.Sum(l => l.Stations.Count), w.Buses.Lines.Sum(l => l.Stops.Count));
        });
        Tools.SetTool(Tool.Station);
        await Over("join-station", onTrack, 420, 60);
        await Mouse(onTrack, true);
        await Mouse(onTrack, false);
        _hud.AnswerPay(true);
        Tools.SetTool(Tool.BusStop);
        await Over("join-stop", onRoute, 320, 60);
        await Mouse(onRoute, true);
        await Mouse(onRoute, false);
        await Wait(0.5);
        Host.ReadLocked(w => GD.Print($"looks joined track={onTrack} stations {stations}->{w.Metro.Lines.Sum(l => l.Stations.Count)} route={onRoute} stops {stops}->{w.Buses.Lines.Sum(l => l.Stops.Count)}"));
        await Hold("hold-park-plain", Tool.ParkL, new(40, y - 6), true);
        var plot = Free(BuildingKind.LargePark, new(40, y - 6));
        foreach (var (name, light) in new (string, double?)[] { ("day", null), ("dusk", 18), ("night", 22) })
        {
            Domains.Light = light;
            await Over("judge-" + name, plot, 260, 62);
        }
        Tools.SetTool(Tool.Inspect);
        Domains.Set(Domain.None);
        foreach (var (d, v) in new[] { (Domain.Industry, "industry.kind"), (Domain.Homes, "homes.level"), (Domain.Shops, "shops.level"), (Domain.Shops, "shops.commute"), (Domain.Metro, "metro.lines"), (Domain.Metro, "metro.value"), (Domain.Metro, "metro.waiting"), (Domain.Metro, "metro.boarded"), (Domain.Bus, "bus.routes"), (Domain.Bus, "bus.waiting"), (Domain.Parks, "parks.visitors"), (Domain.Fire, "fire.live"), (Domain.Police, "police.reach") })
        {
            Domains.Set(d, v);
            await Look("map-" + v.Replace('.', '-'), new(40, y - 4), 700, 45);
        }
        Domains.Set(Domain.None);
        // one building of every height, its card and the bubbles round it from near by
        foreach (var low in new[] { true, false })
            for (var level = 1; level <= 3; level++)
            {
                Int2? found = null;
                Host.ReadLocked(w => found = w.Buildings.FirstOrDefault(b => b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Low == low && b.Level == level)?.Cell);
                if (found is not { } cell) continue;
                _selected = cell;
                await Look($"card-{(low ? "low" : "high")}-{level}", cell, 150, 32);
            }
        foreach (var kind in new[] { BuildingKind.ElementarySchool, BuildingKind.PowerPlant, BuildingKind.GarbageDump })
        {
            Int2? found = null;
            Host.ReadLocked(w => found = w.Buildings.FirstOrDefault(b => b?.Kind == kind)?.Cell);
            if (found is not { } cell) continue;
            _selected = cell;
            if (kind == BuildingKind.PowerPlant) Settings.SetLanguage(1);
            await Look($"card-{kind}", cell, 190, 35);
            Settings.SetLanguage(0);
        }
        _selected = null;
        await Look("bubbles-near", new(40, y - 4), 170, 35);
        Settings.SetLanguage(tongue);
        GetTree().Quit();
    }

    /// <summary>The land value map with every kind of neighbour, cards of empty land, and metro lines bending, drawn on and closed.</summary>
    private async Task LandAndMetro(Func<string, Int2, float, float, Task> look)
    {
        Int2[] stops = [new(40, 96), new(52, 96), new(52, 108), new(64, 112), new(64, 100)];
        BuildingKind[] kinds = [BuildingKind.SmallPark, BuildingKind.LargePark, BuildingKind.ElementarySchool, BuildingKind.PoliceStation, BuildingKind.FireStation, BuildingKind.Clinic, BuildingKind.GarbageDump, BuildingKind.PowerPlant, BuildingKind.SewagePlant];
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 50_000_000;
            w.PlaceRoad(new(20, 40), new(110, 40), 2);
            for (var i = 0; i < kinds.Length; i++)
            {
                var x = 24 + i * 9 + (i > 5 ? 8 : 0);
                w.PaintZone(new(x - 3, 39), new(x + 4, 37), ZoneType.Residential);
                GD.Print($"maps {kinds[i]}={w.PlaceUtility(new(x, 41), kinds[i])}");
            }
            foreach (var s in stops)
            {
                w.PlaceRoad(s + new Int2(0, 1), s + new Int2(3, 1), 2);
                w.PlaceStation(s);
            }
            for (var i = 0; i < 72000; i++) w.Step();
            GD.Print($"maps bend={w.CreateMetroLine(stops[..3], false)}");
            for (var i = 0; i < 150; i++) w.Step();
        });
        SetSpeed(GameSpeed.Paused);
        Domains.Set(Domain.Homes, "homes.value");
        await look("value-west", new(38, 40), 560, 50);
        await look("value-east", new(84, 40), 560, 50);
        _selected = new(24, 38);
        await look("card-empty-middle", new(24, 40), 260, 45);
        _selected = new(30, 43);
        await look("card-empty-land", new(30, 40), 260, 45);
        Settings.SetLanguage(1);
        await look("card-empty-en", new(30, 40), 260, 45);
        Settings.SetLanguage(0);
        _selected = null;
        Domains.Set(Domain.None);
        await look("tunnels-plain", new(50, 102), 560, 50);
        Domains.Set(Domain.Metro);
        await look("tunnels-bend", new(50, 102), 560, 55);
        // carried on from its end towards the next station, then round to where it began
        Tools.SetTool(Tool.MetroLine);
        await Wait(0.3);
        await Mouse(stops[2], true);
        await Mouse(stops[2], false);
        await Mouse(stops[3], null);
        await look("extend-hover", new(50, 102), 560, 55);
        await Mouse(stops[3], true);
        await Mouse(stops[3], false);
        await Mouse(stops[4], true);
        await Mouse(stops[4], false);
        await Mouse(stops[0], true);
        await Mouse(stops[0], false);
        await look("extend-pay", new(50, 102), 560, 55);
        Settings.SetLanguage(1);
        await look("extend-pay-en", new(50, 102), 560, 55);
        Settings.SetLanguage(0);
        _hud.AnswerPay(true);
        await Wait(0.5);
        Host.ReadLocked(w => GD.Print($"maps extended lines={w.Metro.Lines.Count} stops={w.Metro.Lines[^1].Stations.Count} loop={w.Metro.Lines[^1].Loop} pending={Tools.PendingMetro.Count}"));
        Tools.SetTool(Tool.Inspect);
        Domains.Set(Domain.Metro);
        await look("extend-done", new(50, 102), 560, 55);
        await look("tunnels-near", stops[1], 230, 55);
        Domains.Set(Domain.Homes, "homes.value");
        await look("value-town", new(44, 80), 700, 52);
        await look("value-town-near", new(44, 80), 300, 45);
        Domains.Set(Domain.None);
        Tools.SetTool(Tool.Inspect);
    }

    /// <summary>Saves twice into a folder of its own, then opens the list, arms and fires a delete and plays the save that is left.</summary>
    private async Task SaveShots(string dir)
    {
        Directory.CreateDirectory(dir);
        Saves = new SaveSlots(Path.Combine(dir, "slots"));
        void Shoot(string name)
        {
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
        _hud.HideStart();
        NewCity(true);
        await Wait(1.5);
        await Button(_hud.SaveButtonPoint, MouseButton.Left);
        await Wait(1);
        Host.ReadLocked(w => { for (var i = 0; i < 72000; i++) w.Step(); });
        _buildings.Invalidate();
        await Wait(1.5);
        Input.ParseInputEvent(new InputEventKey { Pressed = true, Keycode = Key.F5 });
        await Wait(1);
        GD.Print($"saves after two: {Saves.List().Count}");
        _hud.ShowStart();
        await Wait(0.5);
        Shoot("1-start");
        await Button(_hud.StartLoadPoint, MouseButton.Left);
        await Wait(1);
        Shoot("2-list");
        await Button(_hud.SaveBinPoint(0), MouseButton.Left);
        await Wait(0.5);
        Shoot("3-armed");
        GD.Print($"saves after one bin press: {Saves.List().Count}");
        await Button(_hud.SaveBinPoint(0), MouseButton.Left);
        await Wait(0.5);
        Shoot("4-deleted");
        var left = Saves.List();
        GD.Print($"saves after second bin press: {left.Count}, day {left[0].Day}");
        await Button(_hud.SaveRowPoint(0), MouseButton.Left);
        await Wait(1.5);
        var day = 0;
        Host.ReadLocked(w => day = w.Clock.Day + 1);
        GD.Print($"loaded day {day}");
        Shoot("5-loaded");
        _hud.OpenSaves();
        await Wait(0.5);
        await Button(_hud.NewCityPoint, MouseButton.Left);
        await Wait(0.5);
        Shoot("6-new-warn");
        await Button(_hud.NewConfirmPoint, MouseButton.Left);
        await Wait(1.5);
        Host.ReadLocked(w => GD.Print($"new city population {w.Population}"));
        Shoot("7-new-city");
        GetTree().Quit();
    }

    /// <summary>Points at a cell, and clicks there, without moving the real pointer.</summary>
    private async Task Hold(Int2 cell, bool click)
    {
        var at = Rig.Camera.UnprojectPosition(new Vector3((cell.X + 0.5f) * Grid.CellMeters, 0, (cell.Y + 0.5f) * Grid.CellMeters));
        Tools.Held = at;
        await Wait(0.4);
        if (!click) return;
        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = ToWindow(at), GlobalPosition = ToWindow(at) });
            await Wait(0.12);
        }
        await Wait(0.3);
    }

    private void Snap(string dir, string name)
    {
        RenderingServer.ForceDraw();
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
    }

    /// <summary>Roundabouts of both sizes: on roads of every width by themselves, then built by hand in a city with traffic, by day, by night and on the traffic map.</summary>
    private async Task RoundaboutShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        async Task Look(string name, Int2 at, float dist, float pitch, float yaw = 20)
        {
            Rig.Target = new Vector3((at.X + 0.5f) * Grid.CellMeters, 0, (at.Y + 0.5f) * Grid.CellMeters);
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (dist, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            await Wait(0.6);
            if (name.Length > 0) Snap(dir, name);
        }
        NewCity(false);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        var language = Settings.Language;
        (Int2 At, byte Across, byte Down, bool North, RoundaboutSize Size)[] all =
        [
            (new(50, 40), 2, 2, true, RoundaboutSize.Small), (new(62, 40), 2, 2, false, RoundaboutSize.Small),
            (new(50, 54), 2, 2, true, RoundaboutSize.Large), (new(64, 54), 4, 6, true, RoundaboutSize.Large), (new(78, 54), 6, 4, false, RoundaboutSize.Large),
        ];
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 1_000_000;
            foreach (var (at, across, down, north, size) in all)
            {
                w.PlaceRoad(new(at.X - 5, at.Y), new(at.X + 5, at.Y), across);
                if (north) w.PlaceRoad(new(at.X, at.Y - 5), new(at.X, at.Y - 1), down);
                w.PlaceRoad(new(at.X, at.Y + 1), new(at.X, at.Y + 5), down);
                if (at.X != 78) GD.Print($"ROUNDABOUT {at} {size} {w.PlaceRoundabout(at, size)}");
            }
        });
        for (var k = 0; k < 4; k++) await Look($"0{k}-plain", all[k].At, all[k].Size == RoundaboutSize.Small ? 90 : 170, 60);
        await Look("", new(70, 50), 620, 65, 0);
        foreach (var (tool, tag) in new[] { (Tool.SmallRoundabout, "small"), (Tool.LargeRoundabout, "large") })
            for (var english = 0; english < 2; english++)
            {
                Settings.SetLanguage(english);
                _hud.PressTool(tool);
                await Hold(new(78, 54), false);
                Snap(dir, $"1-{tag}-{english}-site");
                GD.Print($"ROUNDABOUT {tag} why={Tools.PreviewWhy} cost={Tools.PreviewCost}");
                await Hold(new(70, 45), false);
                Snap(dir, $"1-{tag}-{english}-nowhere");
                GD.Print($"ROUNDABOUT {tag} why={Tools.PreviewWhy}");
            }
        _hud.PressTool(Tool.Roundabout);
        await Hold(new(70, 45), false);
        Snap(dir, "1-interchanges-1");
        _hud.PressTool(Tool.LargeRoundabout);
        Settings.SetLanguage(language);
        await Hold(new(77, 55), true);
        Host.ReadLocked(w => GD.Print($"ROUNDABOUT built {w.Roads.RoundaboutAt(new(78, 54))}"));
        Tools.SetTool(Tool.Bulldoze);
        await Hold(new(65, 55), false);
        Snap(dir, "2-bulldoze");
        Tools.SetTool(Tool.Inspect);

        PlayDemo(DemoSize.Small);
        await Wait(3);
        Int2 small = default, large = default;
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 100_000;
            float Busy(Int2 c) => Enumerable.Range(0, 4).Sum(d => w.Traffic.Congestion(RoadNetwork.LinkId(Grid.Index(c), d)));
            large = w.RoundaboutSites(RoundaboutSize.Large).OrderByDescending(Busy).FirstOrDefault();
            w.PlaceRoundabout(large, RoundaboutSize.Large);
            small = w.RoundaboutSites(RoundaboutSize.Small).OrderByDescending(Busy).FirstOrDefault();
            w.PlaceRoundabout(small, RoundaboutSize.Small);
            GD.Print($"ROUNDABOUT city small={small} large={large} all={w.Roads.Roundabouts.Count}");
        });
        JumpToHour(8.2);
        SetSpeed(GameSpeed.Normal);
        await Wait(12);
        foreach (var (name, at, dist) in new[] { ("small", small, 90f), ("large", large, 170f) })
        {
            await Look($"3-{name}-day", at, dist, 85, 0);
            await Wait(1.5);
            Snap(dir, $"3-{name}-day2");
            await Wait(1.5);
            Snap(dir, $"3-{name}-day3");
            SetOverlay(true);
            await Look($"3-{name}-traffic", at, dist, 85, 0);
            SetOverlay(false);
        }
        JumpToHour(22);
        foreach (var (name, at, dist) in new[] { ("small", small, 90f), ("large", large, 170f) }) await Look($"4-{name}-night", at, dist, 85, 0);
        GetTree().Quit();
    }

    /// <summary>Draws a bus line stop by stop: round a one-way block, back to the first stop, and to one no road leads to.</summary>
    private async Task BusLineShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(false);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        Int2 a = new(62, 40), b = new(70, 45), c = new(60, 46), cut = new(66, 56);
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 500_000;
            w.PlaceRoad(new(56, 40), new(74, 40), 4);
            w.PlaceRoad(new(70, 41), new(70, 50), 2);
            w.PlaceRoad(new(60, 50), new(69, 50), 2);
            w.PlaceRoad(new(60, 41), new(60, 49), 2);
            w.PlaceOneWay(new(60, 48), new(60, 42), false);
            w.PlaceRoad(new(60, 56), new(72, 56), 2);
            foreach (var s in new[] { a, b, c, cut }) w.ToggleBusStop(s);
        });
        Rig.Target = new Vector3(65.5f * 24, 0, 48 * 24);
        (Rig.Distance, Rig.Pitch, Rig.Yaw) = (560, Mathf.DegToRad(60), 0);
        _hud.PressTool(Tool.BusLine);
        async Task Shot(string name, Int2 at, bool click)
        {
            await Hold(at, false);
            Snap(dir, name);
            GD.Print($"BUSLINE {name} stops={Tools.PendingLine.Count} next={Tools.NextStop}");
            if (click) await Hold(at, true);
        }
        await Shot("1-first", a, true);
        await Shot("2-second-hovered", b, true);
        await Shot("3-third-hovered", c, true);
        await Shot("4-away", new(65, 45), false);
        await Shot("5-cut-off", cut, false);
        await Shot("6-round", a, true);
        await Wait(0.5);
        await Shot("7-built", new(65, 45), false);
        Tools.PutAway();
        var bus = -1;
        Host.ReadLocked(w =>
        {
            Array.Clear(w.Water);
            w.PlaceUtility(new(64, 41), BuildingKind.BusDepot);
            if (w.Buses.Lines.Count == 0) w.CreateBusLine([a, b, c], true);
            bus = w.Buses.Lines[0].Id;
            foreach (var at in new Int2[] { new(57, 39), new(72, 39) }) w.PlaceStation(at);
            GD.Print($"BUSLINE metro={w.CreateMetroLine([new(57, 39), new(72, 39)], false)}");
        });
        async Task Panels(string name)
        {
            var language = Settings.Language;
            foreach (var said in new[] { language, 1 - language })
            {
                Settings.SetLanguage(said);
                await Wait(0.6);
                Snap(dir, $"{name}-{said}");
            }
            Settings.SetLanguage(language);
        }
        _selectedLine = bus;
        await Panels("8-line");
        Host.Enqueue(new SetLineRushBuses(bus, 12));
        await Wait(0.4);
        await Panels("9-line-rush");
        Host.Enqueue(new SetLineRushBuses(bus, 1));
        await Wait(0.4);
        Host.ReadLocked(w => GD.Print($"BUSLINE never fewer {w.Buses.Lines[0].Buses}/{w.Buses.Lines[0].RushBuses}"));
        _selectedLine = -1;
        Host.ReadLocked(w => _selectedMetro = w.Metro.Lines[0].Id);
        await Panels("10-metro");
        GetTree().Quit();
    }

    /// <summary>Holds a coach terminal over good and bad ground, places it by hand, looks at its card, its coaches and its trouble.</summary>
    private async Task CoachShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(false);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        var y = Grid.Size / 2;
        Int2 spot = new(130, y + 1), door = default;
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 500_000;
            Array.Clear(w.Water);
            w.PlaceRoad(new(SimWorld.StreetEndX, y), new(Grid.Size - 1, y), 4);
        });
        void Aim(Int2 at, float distance, float pitch = 55, float yaw = 0)
        {
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (distance, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            Rig.Target = new Vector3((at.X + 0.5f) * 24, 0, (at.Y + 0.5f) * 24);
        }
        async Task Shot(string name, Int2 at, bool click, float distance = 420)
        {
            Aim(at, distance);
            await Wait(0.6);
            await Hold(at, false);
            Snap(dir, name);
            GD.Print($"COACH {name} why={Tools.PreviewWhy} cost={Tools.PreviewCost} doors={string.Join(' ', Tools.CoachDoors)}");
            if (click) await Hold(at, true);
        }
        _hud.PressTool(Tool.CoachTerminal);
        await Wait(0.4);
        await Shot("1-no-street", new(130, y + 12), false);
        await Shot("2-in-hand", spot, false, 700);
        await Shot("3-placed", spot, true);
        Tools.PutAway();
        Host.ReadLocked(w =>
        {
            var b = w.BuildingOn(spot);
            if (b is not null) door = Grid.FromIndex(b.AccessCell);
            GD.Print($"COACH terminal={b?.Kind} door={door} stops={string.Join(' ', w.Buses.Coaches.SelectMany(l => l.Stops).Select(c => Grid.FromIndex(c)))} money={w.Budget.Money}");
        });
        _hud.PressTool(Tool.Bulldoze);
        await Shot("4-stop-stays", door, false);
        Tools.PutAway();
        Domains.Set(Domain.None);
        Tools.Held = new Vector2(5, 300);
        _selected = spot;
        Aim(spot, 90, 34, 25);
        await Wait(1.2);
        Snap(dir, "5-model");
        Aim(spot, 420);
        await Wait(0.8);
        Snap(dir, "6-card");
        Host.ReadLocked(w => Host.Enqueue(new SetRushCoaches(w.BuildingOn(spot)!.Id, 9)));
        await Wait(0.4);
        Snap(dir, "6-card-rush");
        Settings.SetLanguage(1 - Settings.Language);
        await Wait(0.6);
        Snap(dir, "6-card-rush-other-language");
        Settings.SetLanguage(1 - Settings.Language);
        SetSpeed(GameSpeed.Normal);
        Aim(new(Grid.Size - 3, y), 150, 38);
        for (var i = 0; i < 240; i++)
        {
            await Wait(0.25);
            var seen = false;
            Host.ReadLocked(w =>
            {
                var views = new List<VehicleView>();
                w.SnapshotVehicles(views);
                seen = views.Exists(v => v.Kind == SimWorld.KindBus && v.X > (Grid.Size - 4) * 24 && v.X < Grid.Size * 24);
            });
            if (seen) break;
        }
        Snap(dir, "7-coach");
        SetSpeed(GameSpeed.Fastest);
        Aim(spot, 420);
        for (var i = 0; i < 240; i++)
        {
            await Wait(0.25);
            var day = false;
            Host.ReadLocked(w => day = w.CoachesOf(w.BuildingOn(spot)!.Id) is { Balance: not null });
            if (day) break;
        }
        await Wait(0.4);
        Snap(dir, "8-second-day");
        Host.ReadLocked(w =>
        {
            foreach (var x in new[] { door.X - 4, door.X + 4 }) w.Bulldoze(new(x, y), new(x, y), new Scope(Roads: true));
        });
        Aim(spot, 260, 45);
        await Wait(1.2);
        Snap(dir, "9-no-way-out");
        Host.ReadLocked(w => GD.Print($"COACH trouble={w.CoachesOf(w.BuildingOn(spot)!.Id)?.Trouble}"));
        var language = Settings.Language;
        Settings.SetLanguage(1 - language);
        await Wait(0.6);
        Snap(dir, "10-other-language");
        Settings.SetLanguage(language);
        GetTree().Quit();
    }

    /// <summary>Builds an interchange at the entrance of the sample city by hand, looks at it from all sides with traffic on it, and tears it down again.</summary>
    private async Task InterchangeShots(string dir)
    {
        // DIR/Trumpet: the last part names the kind
        var tool = Enum.Parse<Tool>(Path.GetFileName(dir));
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(true);
        await Wait(1);
        var at = new Int2(SimWorld.HighwayX, Grid.Size / 2);
        async Task Look(string name, float dist, float pitch, float yaw, float dz = 0)
        {
            Rig.Target = new Vector3((at.X + 0.5f) * 24, 0, (at.Y + 0.5f) * 24 + dz);
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (dist, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            await Wait(0.7);
            Shoot(name);
        }
        void Shoot(string name)
        {
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
        string State()
        {
            var state = "";
            Host.ReadLocked(w => state = $"interchanges={w.Roads.Interchanges.Count} lights={w.Roads.HasLights(Grid.Index(at))} money={w.Budget.Money}");
            return state;
        }
        var language = Settings.Language;
        SetSpeed(GameSpeed.Paused);
        GD.Print($"INTERCHANGE before {State()}");
        await Look("00-before", 520, 45, 20);
        await Look("01-map", 520, 60, 0);
        await Button(_hud.ToolPoint(tool), MouseButton.Left);
        await Wait(0.3);
        Shoot("02-tray");
        await Button(_hud.CardPoint(tool), MouseButton.Left);
        GD.Print($"INTERCHANGE tool={Tools.Tool}");
        await Mouse(new Int2(at.X + 12, at.Y + 4), null);
        await Wait(0.3);
        Shoot("03-sites");
        await Mouse(new Int2(at.X - 1, at.Y + 2), null);
        await Wait(0.3);
        GD.Print($"INTERCHANGE preview={Tools.PreviewCost}");
        Shoot("04-preview");
        await Mouse(new Int2(at.X - 1, at.Y + 2), true);
        await Mouse(new Int2(at.X - 1, at.Y + 2), false);
        await Wait(0.5);
        GD.Print($"INTERCHANGE built {State()}");
        Tools.SetTool(Tool.Inspect);
        Domains.Set(Domain.None);
        JumpToHour(8.2);
        foreach (var (name, dist, pitch, yaw, dz) in new[] { ("10-over", 520f, 60f, 0f, 0f), ("11-side", 330f, 25f, 70f, 0f), ("12-street", 170f, 12f, 90f, 0f), ("13-north", 260f, 22f, 180f, -120f), ("14-merge", 150f, 40f, 30f, -190f), ("15-junction", 150f, 40f, -60f, 0f), ("16-low", 120f, 8f, 60f, 0f), ("17-street", 260f, 50f, 0f, 0f), ("18-far", 230f, 35f, 250f, 0f) })
            await Look(name, dist, pitch, yaw, dz);
        SetOverlay(true);
        await Look("20-traffic", 520, 60, 0);
        SetOverlay(false);
        JumpToHour(21.5);
        await Look("21-night", 420, 40, 40);
        JumpToHour(32.5);
        Settings.SetLanguage(1);
        await Button(_hud.ToolPoint(tool), MouseButton.Left);
        await Look("22-tray-en", 520, 60, 0);
        Settings.SetLanguage(language);
        Tools.SetTool(Tool.Bulldoze);
        await Mouse(new Int2(at.X + 2, at.Y + 3), null);
        await Wait(0.3);
        Shoot("30-bulldoze");
        await Mouse(new Int2(at.X + 2, at.Y + 3), true);
        await Mouse(new Int2(at.X + 2, at.Y + 3), false);
        await Wait(0.4);
        Shoot("31-ask");
        GD.Print($"INTERCHANGE asked={Asking} {State()}");
        Host.ReadLocked(w => w.Bulldoze(at, at));
        Tools.SetTool(Tool.Inspect);
        await Wait(0.5);
        GD.Print($"INTERCHANGE gone {State()}");
        GetTree().Quit();
    }

    /// <summary>Builds an elevated road over the avenue of the sample city by hand, with ramps, looks at it with traffic on both levels, and tears a piece down.</summary>
    /// <summary>Both kinds of interchange between an elevated road and the highway, as they are pointed at and as they stand (<c>--elevated=folder</c>). The player's own pointer stays where it is.</summary>
    private async Task ElevatedShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(true);
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        const int x = SimWorld.HighwayX;
        var (trumpet, clover, turned) = (new Int2(x, 30), new Int2(x, 55), new Int2(x, 105));
        Host.ReadLocked(w =>
        {
            w.Budget.Money = 3_000_000;
            foreach (var (at, beyond) in new[] { (trumpet, 0), (clover, 1), (turned, x) })
            {
                w.PlaceDeck(new(x - beyond, at.Y), new(x + 30, at.Y), 4);
                w.PlaceRoad(new(x + 30, at.Y), new(x + 45, at.Y), 4);
                w.PlaceRamp(w.RampFor(new(x + 26, at.Y), Dir4.E, true));
                w.PlaceRamp(w.RampFor(new(x + 29, at.Y), Dir4.W, false));
            }
        });
        async Task Look(string name, Int2 at, float dist, float pitch, float yaw, float dx = 0, float dz = 0)
        {
            Rig.Target = new Vector3((at.X + 0.5f + dx) * 24, 0, (at.Y + 0.5f + dz) * 24);
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (dist, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            await Wait(0.7);
            if (name != "") Shoot(name);
        }
        void Shoot(string name)
        {
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
        async Task Point(Int2 cell, string name)
        {
            Tools.Held = Rig.Camera.UnprojectPosition(new Vector3((cell.X + 0.5f) * 24, 0, (cell.Y + 0.5f) * 24));
            await Wait(0.4);
            GD.Print($"ELEVATED {name} hover={Tools.Hover} why={Tools.PreviewWhy} cost={Tools.PreviewCost}");
            Shoot(name);
        }
        async Task Preview(Tool tool, Int2 at, string name)
        {
            Tools.SetTool(tool);
            await Look("", at, 620, 50, 20, 4);
            await Point(new(at.X + 1, at.Y + 1), name);
        }
        await Preview(Tool.Trumpet, trumpet, "01-trumpet");
        await Preview(Tool.Cloverleaf, clover, "02-cloverleaf");
        await Preview(Tool.Diamond, clover, "03-diamond");
        await Preview(Tool.Trumpet, clover, "04-trumpet-through");
        Tools.TurnInterchange();
        await Preview(Tool.Cloverleaf, turned, "05-cloverleaf-turned");
        Tools.SetTool(Tool.Inspect);
        Tools.Held = null;
        Host.ReadLocked(w =>
        {
            w.PlaceInterchange(trumpet, InterchangeKind.Trumpet);
            w.PlaceInterchange(clover, InterchangeKind.Cloverleaf);
            w.PlaceInterchange(turned, InterchangeKind.Cloverleaf, true);
            GD.Print($"ELEVATED built={w.Roads.Interchanges.Count}");
        });
        Domains.Set(Domain.None);
        JumpToHour(10);
        foreach (var (name, at) in new[] { ("trumpet", trumpet), ("clover", clover), ("turned", turned) })
        {
            await Look($"10-{name}-over", at, 620, 55, 0);
            await Look($"11-{name}-side", at, 330, 22, 65);
            await Look($"12-{name}-loop", at, 190, 30, -40, -2, -4);
            await Look($"13-{name}-low", at, 130, 10, 120, 2, 5);
        }
        SetOverlay(true);
        await Look("20-map", clover, 620, 60, 0);
        SetOverlay(false);
        JumpToHour(21.5);
        await Look("21-trumpet-night", trumpet, 420, 40, 40);
        await Look("22-clover-night", clover, 420, 40, 40);
        GetTree().Quit();
    }

    private async Task DeckShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(true);
        await Wait(1);
        const int y = Grid.Size / 2, west = 17, east = 65;
        // the same with decks of six lanes in place of four
        var wide = OS.GetCmdlineUserArgs().Contains("--wide");
        async Task Look(string name, float x, float z, float dist, float pitch, float yaw)
        {
            Rig.Target = new Vector3((x + 0.5f) * 24, 0, (z + 0.5f) * 24);
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (dist, Mathf.DegToRad(pitch), Mathf.DegToRad(yaw));
            await Wait(0.7);
            if (name != "") Shoot(name);
        }
        void Shoot(string name)
        {
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
        async Task Pull(Int2 a, Int2 b, string name = "")
        {
            await Mouse(a, null);
            await Mouse(a, true);
            await Mouse(b, null);
            await Wait(0.2);
            if (name != "") Shoot(name);
            await Mouse(b, false);
            await Wait(0.2);
        }
        string State()
        {
            var state = "";
            Host.ReadLocked(w => state = $"deck={Enumerable.Range(0, Grid.CellCount).Count(w.Roads.IsCovered)} ramps={w.Roads.Ramps.Count} money={w.Budget.Money}");
            return state;
        }
        SetSpeed(GameSpeed.Paused);
        GD.Print($"DECK before {State()}");
        await Look("", (west + east) / 2, y, 900, 75, 0);
        await Button(_hud.ToolPoint(Tool.Road4), MouseButton.Left);
        await Wait(0.3);
        Shoot("01-tray-streets");
        await Button(_hud.ToolPoint(Tool.Road4, true), MouseButton.Left);
        await Wait(0.3);
        Shoot("01-tray-decks");
        await Button(_hud.CardPoint(wide ? Tool.Road6 : Tool.Road4, true), MouseButton.Left);
        GD.Print($"DECK tool={Tools.Tool} raised={Tools.Raised}");
        await Pull(new(west, y), new(east, y), "02-drag");
        GD.Print($"DECK built {State()}");
        await Button(_hud.CardPoint(Tool.Ramp, true), MouseButton.Left);
        async Task Put(int x, bool turned, string name = "")
        {
            if (Tools.Turned != turned) Tools.TurnRamp();
            await Pull(new(x, y), new(x, y), name);
        }
        await Put(30, false, "03-ramp");
        await Put(33, true);
        // the end of the deck, up and down its middle
        await Put(west, true);
        // turned the wrong way: only one fits there
        await Put(east, true, "03-end");
        // a bus stop
        await Put(36, false, "04-blocked");
        await Button(_hud.CardPoint(Tool.Ramp), MouseButton.Left);
        await Put(40, false);
        await Put(43, true);
        await Put(west - 3, false);
        await Put(east + 3, true);
        GD.Print($"DECK ramps {State()}");
        // over a street of four lanes, one of two, and a deck of two that begins on its way; with a clear view of them
        Host.ReadLocked(w => w.Budget.Money += 500_000);
        foreach (var row in new[] { 81, 86, 91 })
            foreach (var x in new[] { 25, 30, 35, 40 }) Host.Enqueue(new Bulldoze(new(x, row), new(x + 3, row + 3)));
        foreach (var (row, first, lanes) in new (int, int, byte)[] { (90, 24, (byte)(wide ? 6 : 4)), (85, 24, (byte)(wide ? 6 : 4)), (75, 43, 2) })
        {
            Host.Enqueue(new PlaceDeck(new(first, row), new(64, row), lanes));
            foreach (var (x, way, down) in new[] { (30, Dir4.E, true), (33, Dir4.W, false), (40, Dir4.E, false), (43, Dir4.W, true), (55, Dir4.E, true), (58, Dir4.W, false) })
                if (x >= first - 3) Host.Enqueue(new PlaceRamp(new(x, row), way, down));
        }
        await Wait(0.5);
        GD.Print($"DECK all {State()}");
        Tools.SetTool(Tool.Inspect);
        Domains.Set(Domain.None);
        SetSpeed(GameSpeed.Normal);
        JumpToHour(8.2);
        await Wait(6);
        await Look("10-six", 31.5f, y, 130, 40, 20);
        await Look("11-four", 31.5f, 90, 130, 40, 20);
        await Look("12-four-low", 41.5f, 90, 90, 16, 20);
        await Look("13-two", 31.5f, 85, 130, 40, 20);
        await Look("14-two-top", 31.5f, 85, 130, 88, 0);
        await Look("15-two-low", 41.5f, 85, 90, 16, 20);
        await Look("16-middle", 15.5f, y, 120, 35, 30);
        await Look("17-middle-two", 41.5f, 75, 120, 60, 0);
        await Look("18-deck-two", 56.5f, 75, 120, 75, 0);
        var both = "";
        Host.ReadLocked(w =>
        {
            w.SnapshotVehicles(_views);
            both = $"above={_views.Count(v => v.Y > 5)} climbing={_views.Count(v => v.Y is > 0.5f and < 5)} all={_views.Count}";
        });
        GD.Print($"DECK traffic {both}");
        SetOverlay(true);
        await Look("20-traffic", 36, 86, 330, 65, 0);
        SetOverlay(false);
        JumpToHour(21.5);
        await Look("21-night", 31.5f, 90, 190, 30, 25);
        JumpToHour(32.5);
        SetSpeed(GameSpeed.Paused);
        await Look("", 41, y, 300, 60, 0);
        Tools.SetTool(Tool.Bulldoze);
        await Pull(new(41, y), new(42, y), "30-bulldoze");
        GD.Print($"DECK torn {State()} camera={Rig.Target} mouse={GetViewport().GetMousePosition()} hover={Tools.Hover}");
        Tools.SetTool(Tool.Inspect);
        await Look("31-gap", 42, y, 130, 30, 20);
        GetTree().Quit();
    }

    /// <summary>What the pointer says where nothing can be built, a ramp finding its place, and the bulldozer kept to one field.</summary>
    private async Task RuleShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(true);
        await Wait(1);
        const int y = Grid.Size / 2;
        SetSpeed(GameSpeed.Paused);
        Host.ReadLocked(w => { w.Budget.Money += 500_000; w.PlaceDeck(new(24, y), new(64, y), 4); });
        async Task Look(float x, float z, float dist)
        {
            Rig.Target = new Vector3((x + 0.5f) * 24, 0, (z + 0.5f) * 24);
            (Rig.Distance, Rig.Pitch, Rig.Yaw) = (dist, Mathf.DegToRad(65), 0);
            await Wait(0.7);
        }
        async Task Hold(Int2 a, Int2 b, string name, bool release = true)
        {
            await Mouse(a, null);
            await Mouse(a, true);
            await Mouse(b, null);
            await Wait(0.3);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"RULES {name} why={Tools.PreviewWhy} cost={Tools.PreviewCost} spot={Tools.Spot}");
            if (release) await Mouse(b, false);
            await Wait(0.3);
        }
        string City()
        {
            var s = "";
            Host.ReadLocked(w => s = $"roads={w.Roads.Lanes.Count(l => l > 0)} ramps={w.Roads.Ramps.Count} stops={w.Buses.Stops.Count} homes={w.Zones.Count(z => z == ZoneType.Residential)} shops={w.Zones.Count(z => z == ZoneType.Commercial)} buildings={w.Buildings.Count(b => b is not null)} money={w.Budget.Money}");
            return s;
        }
        await Look(32, y, 330);
        _hud.PressTool(Tool.Ramp, true);
        async Task Point(Int2 at, string name)
        {
            await Mouse(at, null);
            await Wait(0.4);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"RULES {name} why={Tools.PreviewWhy} cost={Tools.PreviewCost} turned={Tools.Turned} raised={Tools.Raised}");
        }
        async Task Click(Int2 at)
        {
            await Mouse(at, true);
            await Mouse(at, false);
            await Wait(0.4);
            GD.Print($"RULES   {City()} {string.Join(' ', Ways())}");
        }
        string[] Ways()
        {
            string[] ways = [];
            Host.ReadLocked(w => ways = [.. w.Roads.Ramps.Select(r => $"{r.Start.X},{r.Start.Y}{r.Way}{(r.Down ? "-down" : "-up")}")]);
            return ways;
        }
        await Point(new(26, y), "01-stop");
        await Point(new(32, y), "02-moved");
        await Click(new(32, y));
        await Button(_hud.TurnPoint, MouseButton.Left);
        await Point(new(31, y), "02-turned");
        await Click(new(31, y));
        Input.ParseInputEvent(new InputEventKey { Pressed = true, Keycode = Key.R, PhysicalKeycode = Key.R });
        Input.ParseInputEvent(new InputEventKey { Pressed = false, Keycode = Key.R, PhysicalKeycode = Key.R });
        await Button(_hud.CardPoint(Tool.Ramp), MouseButton.Left);
        await Look(41, y, 330);
        await Point(new(42, y), "02-up");
        await Click(new(42, y));
        // a deck that ends before a junction is carried on
        const int row = 90;
        Host.ReadLocked(w => w.PlaceDeck(new(24, row), new(38, row), 2));
        await Button(_hud.CardPoint(Tool.Ramp, true), MouseButton.Left);
        await Look(40, row, 330);
        await Point(new(42, row), "02-carried");
        await Click(new(42, row));
        await Mouse(new(42, row + 10), null);
        Tools.SetTool(Tool.Inspect);
        await Look(40, row, 230);
        await Point(new(40, row + 3), "02-carried-built");
        await Look(32, y, 330);
        Tools.SetTool(Tool.BusStop);
        await Hold(new(29, y - 5), new(29, y - 5), "03-junction");
        await Button(_hud.ToolPoint(Tool.Ramp), MouseButton.Left);
        await Wait(0.3);
        var card = ToWindow(_hud.CardPoint(Tool.Ramp));
        Input.WarpMouse(card);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = card, GlobalPosition = card });
        await Wait(1.5);
        RenderingServer.ForceDraw();
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "04-tip.png"));
        // one-way roads on either level: while dragged, when built, and the same drag again
        foreach (var raised in new[] { false, true })
        {
            var (from, to, name) = (new Int2(28, 112), new Int2(38, 117), raised ? "10-deck" : "10-street");
            await Button(_hud.ToolPoint(Tool.OneWay, raised), MouseButton.Left);
            await Button(_hud.CardPoint(Tool.OneWay, raised), MouseButton.Left);
            await Look(33, 114, 330);
            await Hold(from, to, name + "-drag");
            await Point(new(33, 122), name + "-built");
            await Hold(from, to, name + "-again");
            Host.ReadLocked(w => GD.Print($"RULES   {name} raised={Tools.Raised} oneway={w.Roads.OneWay.Count(d => d >= 0)}"));
        }
        await Look(35, y, 420);
        foreach (var (d, name) in new[] { (Domain.Bus, "05-bus"), (Domain.Homes, "06-homes"), (Domain.Shops, "07-shops"), (Domain.Roads, "08-roads"), (Domain.None, "09-all") })
        {
            Tools.SetTool(Tool.Inspect);
            Domains.Set(d);
            Tools.SetTool(Tool.Bulldoze);
            await Wait(0.6);
            var before = City();
            await Hold(new(30, y - 4), new(40, y + 4), name);
            if (Asking) _hud.Answer(true);
            await Wait(0.4);
            GD.Print($"RULES {name} open={Domains.Current}\n  {before}\n  {City()}");
        }
        GetTree().Quit();
    }
}
