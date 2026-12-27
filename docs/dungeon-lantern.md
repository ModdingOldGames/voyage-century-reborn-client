# The lantern in dark dungeons

**Ours, not 0.70's** (owner's decision, 26 December 2026, after a report by Lorântes about the Crete maze). 0.70 painted some
dungeons almost black and has no light round the player: in its files is none, and its technique draws the walls as texture
x painted light. The client adds a faint warm light round the player's own character where it is really dark.

Code: `World/Sky/Lantern.cs` (when and how strong), `World/Sky/DarkGround.cs` (measuring), `Shaders/SceneUnlit.shader`
(`_VcoLantern`).

## What it does

- A point light of 10 m, 2.6 m above the feet, colour 255 / 209 / 153 at strength 1.2, falling off with the square of the
  distance. It falls only on scenery with painted light: floors, walls, pillars.
- Monsters, players and loot do not get it. They look the same as without it, near and far.
- Only the player's own character carries one. Other players and bots have none.
- No shadows. It is one term in the scenery shader and no Unity light, so it works the same with "Dynamic light effects" on
  or off and at every quality level, and takes no lamp's place.
- It comes and goes over 1.5 seconds and follows the light of the ground within 6 m, so there is no edge.

## Where

A map counts only if all three hold:

1. It is indoors or underground (`WeatherProfile.IsIndoors`): no town, no open land, no sea, no Jejudo.
2. It is 120 m wide or more (`SceneBuilder.WiderThanARoom`): no tavern, church, bank or other room. Rooms of our own are out too.
3. At least 10 % of its walkable ground is darker than 0.10 (painted light, 0 = black, 1 = white).

On such a map the lantern burns fully where the ground round the player is at 0.12 or less, is out from 0.26 on, and is soft
in between. The client measures this from the player's own 0.70 files whenever a map is loaded. One map
number is in the code: Goree (1038020) gets the lantern three times as strong (`Lantern.Gain`), as its walls and floors are
painted several times darker than those of the maze, and a little light on all its walls and floors by day and night
(`Lantern.Everywhere`, 0.3), so that the way ahead can be seen.

Measured on 26 December 2026 on all indoor maps of 0.70 that are wide enough:

| Map | Name | Dark ground | Mean light | Lantern |
|---|---|---|---|---|
| 1505006 | Second Floor of Crete Maze | 88 % | 0.054 | yes, nearly everywhere |
| 1505005 | First Floor of Crete Maze | 63 % | 0.103 | yes, not beside the torches |
| 1038020 | Goree Island Dungeon | 36 % | 0.111 | yes, in the dark parts |
| 1602303 | The Cave of Flames | 15 % | 0.150 | yes, in the dark corners |
| 1508018 | Mallorca Caves | 2 % | 0.263 | no |
| 1058020 | Imperial Mausoleum Level 1 | 1 % | 0.265 | no |
| 1058021 | Imperial Mausoleum Level 2 | 1 % | 0.279 | no |
| 1048020 | Inside Taj Mahal | 0 % | 0.190 | no |
| 1508008 | Sicily Caves | 0 % | 0.305 | no |
| 1032021 | Pyramid Passage | no painted light | - | no, it is bright |

The third floor of the Crete maze (1505007) is open to the sky by its weather file and therefore not indoors. Dark but too
small, so without a lantern: Athens Church (39 %) and Edo Tavern (20 %).

## Checking it

Agent bridge: `lantern` prints the map's values, the light where the player stands and the strength; `lantern off` and
`lantern on` switch it for comparison pictures. The log names the values of each measured map.
