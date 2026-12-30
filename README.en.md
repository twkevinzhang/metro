# opencity

[繁體中文](README.md) | English

![The metro demo city at dusk](game/assets/start/transit.jpg)

opencity is a city-building game for macOS and Windows 10. You lay roads and mark out zones. People move in, find jobs, go to school and shop, and every morning they all leave home at once and fill up your roads.

Residents and cars are simulated one by one. Click an apartment block and you can see where the people in it work, how they get there and how long it takes. When a junction jams, every car in the queue is on its way somewhere.

## Traffic

Most of the game is about dealing with traffic. Staff stuck on the road don't make it to work, and you lose that day's tax. If lorries can't get through, shops and factories get into trouble too.

What you have to work with:

- Wider roads, one-way streets, roundabouts and four kinds of interchange
- Elevated roads built above the streets
- Arterial roads, which get longer greens while the side streets wait
- Bus and metro lines, bus lanes, and extra buses at rush hour
- Car parks next to outlying stations, so people can leave the car and ride in

Fixing one junction often moves the jam to the next one. Elevated roads are a good example: traffic flies along the top, then queues where it comes back down.

![A highway interchange](game/assets/start/roads.jpg)

## Money

Day to day you live on taxes, fares, parking fees and freight leaving the city. There are no ordinary loans. You can issue bonds for metro building only, paid back over 30 days. Before you build, the game tells you how many riders a day you need to break even. If you get that wrong, tearing up the line doesn't clear the debt.

If you need cash quickly, hold a concert. The biggest one costs $250,000 up front and invites 15,000 people, four in five of them from out of town. You are paid for each person who gets in. At ten at night they all leave together, so take a look at your highway exit before you book one.

Five days in a row below zero and the city is bankrupt.

## Protests

Happiness depends on commutes, health, leisure and jobs. If it drops below 60%, people are out on the street at six the next morning. They block the stretch of road that pays the most tax, and the buildings along it pay nothing until the protest ends, which takes 70% happiness. Cutting off water or power to a third of the city will also start one.

Each field has an adviser who tells you what is wrong, based on the city's current figures. If you are running the place badly, they can be rude about it.

## Night

After dark the street lamps, headlights and windows come on. Offices start going dark floor by floor at half past six, and by midnight only the street lamps and the emergency services are still lit. Zoom in and you can hear ambulance and fire engine sirens. Fires come out of the windows, and spread next door if nobody turns up.

## Demo cities

If you would rather not start from an empty field, take over one of these:

![The small demo city](game/assets/start/small.jpg)

- **Small demo city**: there is one road in, and it jams soon after you take over.
- **Large demo city: roads**: elevated roads, arterial greens, coaches and feeder buses, and no metro.
- **Large demo city: metro**: the metro carries people, with buses and coaches feeding it.

They play quite differently. A road city is good for factories and can easily bring in staff from outside, but elevated roads and car parks take a lot of money and land. A metro city uses little road space, and the people it brings let taller buildings grow around its stations, once you have got through paying for it.

## Getting started

In the browser: <https://city.twkevinzhang.com>

Downloads for macOS (Apple silicon), Windows 10 and Android are under [Releases](https://github.com/twkevinzhang/opencity/releases). macOS blocks the app the first time; go to System Settings → Privacy & Security and click Open Anyway.

To build it yourself, install the .NET SDK and Godot 4.8 .NET with its export templates. The scripts look for the SDK in asdf (`asdf install dotnet 10.0.405`), then in `~/.dotnet`, and for Godot in `~/Applications/Godot_mono.app`; you can change that in `scripts/env.sh`. Then, on macOS:

```bash
scripts/export.sh
```

- macOS: open `build/opencity.app`
- Windows 10: unzip `build/opencity-windows.zip` and run `opencity.exe`

The game is in Traditional Chinese and English. If it runs slowly, lower the graphics quality in the settings.

| Input | Action |
|---|---|
| Left click / drag | Use the tool in hand. With no tool, click a building to inspect it |
| Right drag, Q, E | Rotate the view |
| Middle drag, WASD, arrow keys | Pan |
| Scroll wheel, pinch | Zoom |
| R | Turn a ramp, an interchange or copied zoning |
| Right click, Esc | Cancel, put the tool down |
| Cmd / Ctrl + Z | Undo |
| Space, 1, 2, 3 | Pause and game speed |
| F5, F9 | Save, load the newest save |

## Development

The simulation is plain C# with no dependency on Godot, and can be tested on its own.

```bash
. scripts/env.sh
$GODOT --path game                                # run the game
dotnet test modules.tests/OpenCity.Traffic.Tests  # test one module
dotnet test                                       # all tests, whole-city ones included
dotnet run -c Release --project tools/bench -- 5 40  # balance and performance check without graphics
scripts/export-web.sh                             # browser version into build/web; fetches its tools the first time (about 2 GB, needs Homebrew)
python3 scripts/serve-web.py                      # play it at http://localhost:8792
scripts/export-android.sh                         # Android version, build/opencity-dev.apk
```

Push a tag like `v1.2.3` and GitHub builds all four versions, publishes a release, and updates the browser version and itch.io (`.github/workflows/release.yml`).

- `modules/`: the rules, one project per field, each depending only on `OpenCity.Core`
- `sim/`: puts the modules together into a city; also player commands and saves
- `game/`: Godot graphics, controls and interface
- `modules.tests/`, `sim.tests/`: tests of the modules and of the whole city

The reasoning behind the rules is in the [design document](docs/superpowers/specs/2026-12-15-opencity-design.md) (in Chinese).
