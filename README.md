# opencity

An original city-building game for macOS and Windows 10. Every resident and every car is simulated as an individual. You win by unjamming the commute, growing the city's money, and watching it light up after dark.

## Play

```bash
scripts/export.sh
```

- macOS: `build/macos/opencity.app`
- Windows 10: unzip `build/opencity-windows.zip` and run `opencity.exe`

The start screen offers three choices: ➕ a new empty map, ⭐ a sample city that is already built, or 📂 your last save.

| Input | Action |
|---|---|
| Left-drag | Use the current tool (road, zone, bulldoze) |
| Right-drag / Q E | Rotate the view |
| Middle-drag / WASD / arrow keys | Pan |
| Scroll wheel / pinch | Zoom |
| Right-click / Esc | Cancel / return to the inspect tool |
| Space, 1, 2, 3 | Pause and game speed |
| F5 / F9 | Save / load |

With the inspect tool, clicking a road shows where the cars on it are coming from (green) and going to (orange). Clicking a building shows its details.

Buses use the three orange tools at the right of the toolbar. Bus stop: click a road cell to place a stop, click it again to remove it. Bus line: click stops in order; click the first stop again to close a loop, or right-click (or Enter) to finish as a back-and-forth line; Esc discards it. Bus lane: drag along a road to reserve the kerb lane for buses (needs at least two lanes each way); drag starting on a bus lane to remove it. With the inspect tool, click a stop or a route to open its line panel: number of buses, riders per day, peak load, minutes between buses, daily cost. Click again to step to the next line sharing that road.

In the top-right bar, the layered icon switches to the underground view (water pipes, sewer pipes, breaks). The ⚙ icon adjusts two-finger trackpad pan sensitivity and graphics quality; lower the quality if the frame rate drops.

## Development

Needs the .NET SDK and Godot 4.8 .NET (`scripts/env.sh` points at `~/.dotnet` and `~/Applications/Godot_mono.app`).

```bash
. scripts/env.sh
dotnet test                                         # simulation tests
dotnet run -c Release --project tools/bench -- 5 40 # headless balance and performance check
$GODOT --path game                                  # run the game
$GODOT --path game -- --shot=/tmp/shots             # automatic screenshots
$GODOT --path game -- --playtest=/tmp/play          # build a small town with real mouse input
$GODOT --path game -- --fps                         # demo-city frame rate and per-frame cost
```

- `sim/`: the simulation core (pure C#, no Godot dependency)
- `game/`: the Godot visuals, controls and HUD

Design: `docs/superpowers/specs/`.
