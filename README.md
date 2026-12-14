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
