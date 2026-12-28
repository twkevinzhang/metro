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
| Left-drag | Use the current tool (road, zone, bulldoze). Drag a road diagonally to lay two runs joined by a bend |
| Right-drag / Q E | Rotate the view |
| Middle-drag / WASD / arrow keys | Pan |
| Scroll wheel / pinch | Zoom |
| R | Turn copied zoning a quarter turn while laying it down |
| Right-click / Esc | Cancel / return to the inspect tool |
| Space, 1, 2, 3 | Pause and game speed |
| F5 / F9 | New save / load the newest save |

On an Android phone (`scripts/export-android.sh`), releasing a finger lays the plan out and ✓ builds it:

| Touch | Action |
|---|---|
| Drag / tap with a tool | Lay out a road, zone or building; ✓ builds, ✕ takes it back, ⟳ turns it |
| Drag with the inspect tool, or two fingers | Move the map; two fingers also zoom and rotate |
| ◎ | Tap for the usual view, drag up or down to tilt |
| Hold | What a button is for |
| Back gesture | One step back |

Leaving the app pauses the game and keeps one autosave.

Buildings need a street beside them, except parks and the amusement park. With the inspect tool, clicking a building shows its name and details; clicking empty land shows what the plot is for, its land value, whether water, power and services reach it and why nobody has moved in. A service building's card has a button that opens the map of its field and one that moves the building for a fifth of its price (a metro station costs its full price plus new tunnels).

Industry: the factory button opens a tray with four kinds of land to develop (manufacturing, logistics, electronics, headquarters). You pay for every cell up front and every day after, whether or not a firm has come; firms bring jobs, jobs bring people, and people bring commuters and lorries. Logistics must be near the highway, electronics and headquarters need educated residents, and headquarters also need valuable land. A bubble over empty land shows what keeps everybody off it. Firms close when staff or lorries cannot get through, or power or water fails.

The Industry map shows the kinds, which land is taken (point at empty land to see why nobody comes), how long staff travel and how badly freight is held up. Its panel lists each kind's market over the last 30 days, jobs and share of jobs left open.

Shops: dense commercial land grows malls, light commercial land grows corner shops. People drive, ride or walk to a mall they like for its size and how quickly they get there, so a site near homes and a metro station fills up and one at the edge of town does not. A mall lives on its customers: its card shows how many came against how many it needs, how they travelled, and the days left before it shrinks a level; at the lowest level it closes. Corner shops need no customers from afar, but homes without one within 5 cells never reach `$$$`; while placing light commercial land the homes still without a shop are marked. The Commerce map has a footfall view that shows, before you zone, what size of mall each place would support.

Domain maps: pressing a toolbar button opens its tray and the map of its field with nothing chosen yet; the mouse button puts the tray away and keeps the map, and the red cross, Esc or right-click leaves it. The maps cover every field (roads, homes, commerce, industry, power, water, sewage, waste, education, parks, crime, fire, health, parking, metro, buses). The city turns pale and only what matters to that field keeps colour; the panel on the left lists the field's figures and the views to switch between (for crime: crime rate, station coverage, patrol footprint, crimes in progress with the patrol cars). Homes and commerce have a map each: both show their own land, dark for dense and light for low density, and building level; the Homes map adds land value and occupancy, the Commerce map footfall and how long shop staff travel. Every map starts its list with a plain view: the city in its own colours, with a slider for the light from noon to night, to judge how a building in hand suits its surroundings. Green always means a good influence and red a bad one. The layers button at the top right opens any map. Congestion is the Roads map's second view; water mains and sewers are drawn on the streets of their own maps. Fire and health show fires and emergency calls with the engines and ambulances on their way, and how long the nearest station needs to reach each building in current traffic.

Parking: whoever drives to work, to a mall or to a park needs a space there. Every building has 20 of its own (malls 30), enough for some 80 people who share cars; larger firms need a car park (80 spaces) or a garage (240) within an 8-cell walk, or a metro or bus stop. Cars really turn in there and people walk the rest. Those who find no space and no other way stay at home: the card of the building says how many did yesterday, and the Parking map shows where. The settings turn this off for the city at hand; it is off in the sample cities and in saves from before.

Metro: place stations, then with the metro line tool click stations in order (click the first again for a loop, right-click or Enter to finish). Starting at the end station of a line extends that line: it keeps its colour and trains, and only the new tunnel is paid for; click the station again for the next line ending there, or for a new one. A station built on the track of a line joins it at no extra cost, while a new line drawn past an old station does not stop there. A station, a line and every extra train is confirmed first: the dialog shows the price, the daily upkeep and the riders needed to break even, and lets you pay in cash or with a bond (30 daily instalments, 15% interest, with up to 15 times yesterday's income borrowed at once). A bond is owed even if the line is torn down, and five days in a row below zero bankrupt the city, so build where the commuters are. Trains really run and have a capacity; riders walk up to 8 cells to a station, and a bus stop within 2 cells of one is an interchange, so bus routes feed the line. People wait on platforms and change between lines at shared stations. Clicking the edge of the map as the first or last stop runs the line outside: people from elsewhere board there and come in to fill jobs you have no homes for. With the inspect tool, click a line or a station to open its line panel: a bar per station for the people waiting there, the number of trains, and yesterday's fares, cost and break-even riders. Lines and trains are drawn on the Metro map only. The Metro map has views for the land value stations add, and for people waiting and boardings per station, drawn as columns.

Buses use the orange bus menu of the toolbar. Bus stop: click a road cell to place a stop, click it again to remove it; a stop on the way of existing lines joins them. Bus line: click stops in order; click the first stop again to close a loop, or right-click (or Enter) to finish as a back-and-forth line; Esc discards it. Bus lane: drag along a road to reserve the kerb lane for buses (needs at least two lanes each way); drag starting on a bus lane to remove it. With the inspect tool, click a stop or a route to open its line panel: people waiting at each stop as bars, number of buses, riders per day, peak load, minutes between buses, daily cost. Click again to step to the next line sharing that road.

A new map has a river in the east and a highway along the west edge. Roads may cross the river (bridges cost five times as much); nothing else can be built on water. The highway is fixed: connect streets to it, but it cannot be removed or built alongside. Where a street meets it there are traffic lights until you put an interchange there (road tray): one click lifts the highway over the street and adds ramps. A diamond ($15,000, 5 by 17 cells) keeps two sets of lights on the street; a trumpet ($25,000, 8 by 19), for a street that ends at the highway, and a cloverleaf ($45,000, 11 by 19) have none. The bulldozer turns any of them back into a junction. A trumpet ($40,000) or a cloverleaf ($70,000) also joins an elevated road to the highway, or to any road it passes over: end the elevated road above it for a trumpet, or carry it on beyond for a cloverleaf. Any road you take to the edge of the map becomes another way in and out, with room for as many cars a minute as its lanes allow. The dim button after the zone tools switches zoning to low density (small buildings in three levels, more tax per head); press it again for high density. The level of a building decides how many people it holds and the land value how much tax each of them pays: 70% at $, 100% at $$ and 130% at $$$.

Copy zoning: the last toolbar button. Drag over a block to pick up its zoning (homes, shops and the four kinds of industry, malls and corner shops told apart), then click anywhere to lay copies down, as many as you like; R turns it. Only zoning is copied: cells with a road, water or a hand-placed building are skipped on both ends, buildings of another zone are cleared as with the zone tools, and new industrial land is paid for as usual.

Toolbar buttons for things you place (power, water, sewage, waste, schools, parks, police/fire/clinic, metro station, bus stop) open a tray of cards, each with a picture of the model, its name, price and upkeep. Hover any button for a tip. Settings has a language switch (繁體中文 / English).

Schools and parks: residents go to school where a school reaches their home and has a seat free, a stage at a time (3, 4 and 6 days for elementary school, high school and university, which serves the whole city), so a city gets its first graduates about two weeks after its schools open; newcomers and commuters from outside have no schooling. Electronics firms only take on staff who finished high school and headquarters only graduates, and neither moves in before enough such people live in the city; the education of a home is that of the people in it (the top bar shows the city average) and raises its taxes, and electronics firms and headquarters within 10 cells of a university pay a fifth more. Schools, parks, police and fire stations and clinics lift land value around them, and power plants, sewage plants and dumps lower it; all of it adds up, up to a limit, except that of the parks around a place only the best two count; and the land value view shows the ones that lift it in green and the ones that spoil it in red. A third button holds the police station, fire station and clinic: once the city passes 2,000 people, buildings out of their reach lose land value. Everybody has to get out each day, to a mall or to a park: a park within reach of home counts every day, and at the weekend each resident travels to one of the parks in reach, which hold only so many people at once and turn the rest away. A home whose people rarely get out slowly loses health. While placing any of these or a plant, the cursor carries the building's own shape, red where it cannot go, and everything it would reach turns green if it raises land value there, red if it lowers it.

Events: the ticket button holds a concert (at an amusement park), a match (at a sports park, weekends only) or a local election (at every elementary school). Pick the kind and, for the first two, a size; click the venue on the map, then a day from the day after tomorrow to two weeks ahead. The fee is paid at once and never comes back; the city earns for every guest who gets through the door before it closes. Most guests of a concert come from out of town, by the highway or the metro, and all of them leave together at the end: with roads or lines that cannot carry them the fee is lost, and commuters caught in the same jam pay no tax that day. There are no loans, so this is how a city short of money raises it.

White speech bubbles over buildings name what is wrong there (no power, no water, no sewage, rubbish, long commutes, nobody turning up, no police, fire cover or clinic, no school nearby, abandoned, prepared land standing idle); a red one over a firm says why it is about to leave. Click a building for its card: three bars for its size, `$` to `$$$` for land value, how full it is, a badge per need that turns red when unmet, and one line that says what to do about it.

The figures at the top left are doors. The funds open the Money map: the tax every building paid yesterday and the cost of public buildings as columns, with the balance and bonds below. Everybody pays the same tax rate, which cannot be changed, and there are no loans. The population opens the People map: where everybody is right now, residents, commute times, and who is out of work or short of staff. Click the same figure again to leave.

Time jumps: tick "Allow time jumps" in the settings and click the clock to pick a moment ahead, from one hour to seven days. The screen loads and the city of that moment appears: people have moved in, buildings have grown, taxes and fares have been booked. Journeys on the way are estimated rather than driven, so the result is close to waiting but not identical.

In the top-right bar, the ⚙ icon adjusts two-finger trackpad pan sensitivity, sound volume and graphics quality; lower the quality if the frame rate drops.

## Development

Needs the .NET SDK and Godot 4.8 .NET (`scripts/env.sh` points at `~/.dotnet` and `~/Applications/Godot_mono.app`).

```bash
. scripts/env.sh
dotnet test modules.tests/OpenCity.Traffic.Tests    # one module on its own, in seconds; the same goes for the other modules
dotnet test                                         # everything, whole-city tests included: about ten minutes
scripts/export-android.sh                           # build/opencity-dev.apk for a phone, signed with your debug key
"$GODOT" --headless --path game -- --touch --touchtest   # plays with fingers and prints ok or FAIL; --touch alone shows the phone layout
dotnet run -c Release --project tools/bench -- 5 40 # headless balance and performance check
dotnet run -c Release --project tools/bench -- sweep --load=latest --seats=3,6 --lorries=1/1/2,1/3/8 --loading=30,60 --signal=auto,40 # compare traffic figures on the newest save
dotnet run -c Release --project tools/bench -- check --make=build/check    # grow the city that the next two lines start from
dotnet run -c Release --project tools/bench -- check --write=build/check   # before a change that must not alter behaviour: record the city hour by hour
dotnet run -c Release --project tools/bench -- check --against=build/check # after it: name the first hour that differs
$GODOT --path game                                  # run the game
$GODOT --path game -- --shot=/tmp/shots             # automatic screenshots
$GODOT --path game -- --playtest=/tmp/play          # build a small town with real mouse input
$GODOT --path game -- --fps                         # demo-city frame rate and per-frame cost
```

- `modules/`: the rules of the simulation, one project per field (traffic, transit, residents, travel, land, homes, shops, industry, finance, civic services, utilities, garbage, walking). A module refers to `OpenCity.Core` and to no other module, so it can be built and tested alone
- `modules.tests/`: the tests of each module, on made-up input instead of a city
- `sim/`: `SimWorld`, which runs the modules in order and hands the results of one to the next; also the player's actions and the saves (pure C#, no Godot dependency)
- `sim.tests/`: tests of the whole city
- `game/`: the Godot visuals, controls and HUD

Design: `docs/superpowers/specs/`.
