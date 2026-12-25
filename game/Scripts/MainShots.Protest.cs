using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>Pictures of an unhappy city with people on the street (<c>--protest=folder</c>).</summary>
    private async Task ProtestShots(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(true);
        await Wait(1);
        // a city as unhappy as this takes weeks to bring about: it is written into a saved one
        var file = new MemoryStream();
        var held = System.Array.Empty<int>();
        Host.ReadLocked(w =>
        {
            held = Stretches.Of(w.Roads).Where(s => !s.Any(c => w.Water[c] || w.Roads.IsBeside(c)))
                .OrderByDescending(s => w.Buildings.Any(b => b is { Zone: ZoneType.Commercial, Abandoned: false } && s.Contains(b.AccessCell)) ? 1 : 0).ThenByDescending(s => s.Length).First();
            SaveGame.Save(w, file);
        });
        var city = JsonNode.Parse(file.ToArray())!;
        city["Mood"] = JsonSerializer.SerializeToNode(new SaveGame.MoodData { Now = 0.38f, Before = 0.44f, Parts = [0.15f, 0.55f, 0.5f, 1], Cells = held, Loss = 1840 });
        var k = 0;
        foreach (var b in city["Buildings"]!.AsArray()) b!["Happiness"] = 0.15f + 0.07f * (k++ % 11);
        Host.Replace(SaveGame.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(city.ToJsonString()))));
        await Wait(1);
        SetSpeed(GameSpeed.Paused);
        Int2 mid = Grid.FromIndex(held[held.Length / 2]), home = default, shop = default;
        Host.ReadLocked(w =>
        {
            home = w.Buildings.First(b => b is { Zone: ZoneType.Residential, Abandoned: false, Occupants: > 0 })!.Cell;
            shop = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false } && w.InProtest(b)).OrderBy(b => b!.Zone == ZoneType.Commercial ? 0 : 1).First()!.Cell;
            GD.Print($"PROTEST cells={held.Length} city={w.CityHappiness} closed={w.ProtestNow?.Cells.Length}");
        });
        async Task Shot(string name, Int2 at, float distance, float pitch = 50)
        {
            Rig.Target = new Vector3((at.X + 0.5f) * 24, 0, (at.Y + 0.5f) * 24);
            (Rig.Distance, Rig.Pitch) = (distance, Mathf.DegToRad(pitch));
            await Wait(0.9);
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
        foreach (var (language, tag) in new[] { (0, "zh"), (1, "en") })
        {
            Settings.SetLanguage(language);
            await Button(_hud.DoorPoint("open.happiness"), MouseButton.Left);
            await Shot("1-street-" + tag, mid, 150, 35);
            await Shot("1-end-" + tag, Grid.FromIndex(held[0]), 90, 30);
            await Shot("2-far-" + tag, mid + new Int2(12, 5), 1500);
            // the bubble leads to the crowd
            var at = Rig.Camera.UnprojectPosition(_protest.Middle!.Value + new Vector3(0, 7, 0)) - new Vector2(0, 28);
            await Button(at, MouseButton.Left);
            GD.Print($"PROTEST clicked distance={Rig.Distance} off={(Rig.Target - _protest.Middle.Value).Length():0}");
            await Button(_hud.DoorPoint("open.happiness"), MouseButton.Left);
            Domains.Set(Domain.Money, "money.normal");
            await Wait(0.3);
            _selected = shop;
            await Shot("3-shop-money-" + tag, shop, 260);
            Domains.Set(Domain.Homes, "homes.happiness");
            await Wait(0.3);
            _selected = home;
            await Shot("4-homes-" + tag, home, 700);
            Domains.Set(Domain.None);
            _selected = null;
        }
        GetTree().Quit();
    }
}
