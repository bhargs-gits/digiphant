# Circus course

The elephant crosses a tightrope high above a circus ring, fighting gusts of wind. On the far
platform it picks one of two doors: a pretty felt tunnel or a nasty one full of roots and junk.

The pretty tunnel leads to the End of the World, a white world drawn in pencil. Both ways end in
a night garden. Reach the spot between its two pond "eyes" and the camera rises overhead: the
garden is laid out as an elephant's face.

Everything is generated in code (geometry, textures, materials). It's inspired by *Coraline*
(2009), but no images, characters or sets from the film are used.

## Open it

Open `Assets/StudentWork/Scenes/ABA_Circus.unity` and press Play. With body tracking (Camera in
the DigiPhant panel): P1 tilts their head to steer, P2 raises a hand to walk, P3 raises a hand to go
faster (see the roles below). The temporary keyboard drive in the editor works too: W/S, A/D, Shift
to run, Space raises the trunk, hold F to go three times as fast, R to go back to the start. Moving
with the keys switches the input to Test sliders; choose Camera again to go back to tracking.
**ABA → Circus → Play from the Garden** presses Play with the elephant just inside the garden.
Number keys jump ahead (in the editor and development builds): 1 puts the elephant at the End of
the World, 2 in the garden, each at its tunnel's door as if it had just walked out
(`CircusShortcuts`, which attaches itself; top-row or keypad numbers).

## On-screen instructions for the three performers

`PerformerCues` (attaches itself at Play, no rebuild needed) draws the instructions over the stage
view. Across the top: where the elephant is and the goal there. Along the bottom: one card per
person, showing the movement that person should make right now (no subtitle line). The roles are
P1 steering, P2 walking, P3 speed. In the tunnels (pretty, nasty and the connector) they become a
steering person, a walking person and a trunk person: P2's hand covers the whole range on its own
(part way up walks, fully up runs), and P3's card reads "Trunk" and only asks for the trunk when a
web blocks the way (P3 holds still otherwise). A card flashes when the course is waiting on that person:
- P1 when the wind blows or the elephant slips on the tightrope, or strays off the End of the
  World's path.
- P3 when a spider web blocks the nasty tunnel or connector (P3 has the trunk).

The roles are real, not just text: `CircusRoles` (also attaches itself at Play) moves the controls
at runtime:

| Who | Movement | What it does |
| --- | --- | --- |
| P1 steering | Tilt your head left or right | Steers, and balances on the tightrope. Tilting to your right goes right, like a mirror (`mirrorSteering`). About 20 degrees steers fully. |
| P2 walking | A hand up (either hand; the higher one counts) | Walks forward. The higher the hand, the faster, up to walking pace. In the tunnels it covers the whole range: fully up runs. |
| P3 speed | A hand up (either hand) | Adds speed on top, up to a run, but only while P2 is walking. Not used in the tunnels. |
| P3 trunk | Right hand up | Curls the trunk, which tears down the spider webs. Raising the right hand for speed curls it too. |

With one person, that person's higher hand sets the whole range, from a slow walk to a run. The
legs follow the walk animation (not the hands), so a raised hand doesn't hold that side's legs up.
Head, ears and tail keep the scene's saved people (they now follow the head tilt too). If the camera
loses someone for less than a second (`holdLostSeconds`), their last movement is kept, so a
flicker doesn't stop the elephant. To pick different people, change `steering`, `speed`,
`walking` and `trunk` in `CircusRoles.cs` (and the card titles in `PerformerCues.Roles`).
`handUpWalking` off brings back the earlier mapping (P3's left hand drives forward, the walker's
two hands averaged in the tunnels, legs following P2's hand heights with `armsMoveLegs`), and
`walkerDrivesInTunnels` keeps P3 on speed in the tunnels too.

### Camera sections and head tilt (`ABATracking/bridge_head_tilt.py`)

Unity starts this tracking script instead of the starter's `bridge.py` whenever it's in the
project. It loads the instructor's bridge unchanged (same Python environment and pose model, no
extra setup) and changes only this:

- **Sections:** the camera picture is split into side-by-side sections, one per person (as many as
  the group size in the panel). Seen in the preview, P1 is the left section, P2 the middle and P3
  the right; whoever sits in a section is that person, so nobody is followed around or swapped.
  Someone a little over a line keeps their section; with two people in one, the one nearer its
  middle counts. The preview shows the lines and P1/P2/P3 labels.
- **Mirrored preview:** the picture is mirrored like a mirror, with readable labels.
- **Head tilt:** the Lean channel is the tilt of the line between the ears (or the outer eye
  corners if the ears can't be seen), in both Full body and Seated modes. If the head can't be
  seen, steering reads level; the person is still tracked from their body.
- **Detection:** MediaPipe's pose thresholds are .4 instead of .5, so people further from the
  camera are found more often.

The webcam gives a 640 x 480 picture (OpenCV on macOS can't ask it for more), so with three people,
sit about 2 m back with a gap between you, faces lit from the front, and keep raised hands in the
picture.

Across the middle of the screen, a big message names each new stage and its goal as the elephant
gets there (the big top, the tightrope, choosing a tunnel, each tunnel, the End of the World, the
garden, the overhead view). While a spider web holds the elephant, it says "LIFT THE TRUNK!" and
what P3 does. When the web comes down it says "WEB TORN!". In the editor, a line above the cards
lists the keyboard test keys.

The look follows a "spooky notes" chat-widget reference and lives in `SpookyGui`: dark plum
cards with a lilac shelf and a bookmark tab underneath, name and role in small letter-spaced
capitals above each card, a cobweb in the corner and a white sticker on the edge (skull, ghost,
bat). The middle message is a card with a tilted ghost photo. The font is Nunito (SIL Open Font
License, `Resources/CircusFonts`). Colours in `SpookyGui` are written as they look on screen; its
panel, line and dot helpers convert them for the project's linear colour space, text does not need it.

Press H to hide or show the instructions, for example for a clean recording. To show names
instead of P1/P2/P3, change `names` in `PerformerCues.cs`. P1 is the person in the left section of
the (mirrored) camera preview.

## The route

```
                 End of the World ── nasty connector ──▶ Garden (the end)
                        ▲                                   ▲
                  pretty tunnel                        nasty tunnel
                        └──── far platform: two doors ─────┘
                                        ▲
                                    tightrope
                                        ▲
                                  start platform
```

| Choice | Path |
| --- | --- |
| Left door (gold frame, glowing pink window) | Pretty tunnel → End of the World → nasty connector → Garden |
| Right door (splintered boards, cobweb) | Nasty tunnel → Garden |

## How the tightrope plays

| What happens | Details |
| --- | --- |
| Getting on | Walk to the front of the start platform. The elephant is lined up with the rope automatically. |
| Balancing | On the rope, tilting the head no longer turns the elephant: it shifts its weight sideways (a partial tilt already counts fully, `Lean Gain`). Off-centre, it slowly tips further, rolls, and the rope sways. The camera stays level (`Camera Tilt` 0). |
| Wind | Before each gust, the streamers on the side the wind comes from lift toward the rope, and a **WIND →** arrow flashes at the top of the screen (about 1.6 seconds). Then the gust pushes the elephant the other way for about 1.6 seconds, with streaks blowing across. Tilt your head into the wind. Gusts are gentle, come every 4 to 6 seconds, and the first waits 4 seconds after you step on. |
| Falling | More than 1.6 units off the rope and the elephant falls. The camera watches it drop, the screen fades, and it starts again on the start platform. |

The rope is 40 units long and 16 units above the ring floor.

## How the tunnels play

- Walk toward a door and the elephant is guided into it. On the far platform both doors guide it from anywhere on the platform while it's walking (the "Fork" funnels): tilt your head a little toward the door you want.
- Inside, it turns to follow the tunnel's curve by itself. Tilt your head to look around or turn back; it can't walk into the walls.
- The camera stays behind the elephant along the tunnel's centre line, round the bends.
- In the garden, the camera follows the elephant's heading. In the End of the World it doesn't turn when the elephant turns: it keeps looking north, into the world, and only follows where the elephant goes (`Fixed Heading` on the End of the World region). Just outside a doorway the tunnel's camera carries the elephant out first.

| Tunnel | Look |
| --- | --- |
| Pretty | The Dream course's felt tunnel, bending left out of the tent. Blue to violet to pink, with warm pink lights. |
| Nasty | The same torn felt in dark brown and ash grey with a cold blue glimmer far off, bending right. It is choked with spider silk (`TunnelWebs`): threads swirl round the walls in rings, a sagging canopy of web and gauze hangs overhead, and black root tendrils, dangling threads and silk-wrapped cocoons hang from it, all kept out of the space the elephant and camera move through. Loose veils of web hang right across the tunnel and rip open just before the elephant gets to them (earlier the faster it goes), so it never walks through silk. Three heavy barrier webs per tunnel (`CircusWebBarriers`) stop the elephant until it lifts and lowers its trunk (Space). It's held with its head (or its rump, if it backs up) about half a unit short of the tangle, whatever its speed. A cleared web tears back to the walls, and the elephant can only go on once the silk is out of the way. Also crates, bottles, rags, a broken chair and dim, cold, flickering lights. |
| Nasty connector | A nasty tunnel from the far end of the End of the World's path down to the Garden, about 104 long. It turns south out of the white, runs down between the two areas and turns east into the garden. |

## The End of the World

The pretty tunnel opens onto a white, half-made world. It falls apart the further you follow its path:

- **Size:** walkable about 120 x 122 units (X -135 to -15, Z 93 to 215). There are no walls to see. The paper walls are pure white, and the drawing fades out before reaching them, so the world seems to go on into white fog.
- **Tunnel mouths:** both are round holes in the white, ringed in pencil, with a short paper lining into the felt. They're 87 units apart, and the white fog ends at 70, so you never see both at once. The pretty tunnel's mouth is where the path starts. The nasty connector's mouth is where it ends, far up the east side.
- **White end of the pretty tunnel:** from inside the tunnel its mouth is plain white, so the world beyond stays hidden. A paper disc (MouthVeil, ABA/Circus/Mouth Veil shader) covers it and opens from the middle only as the elephant gets close: it starts about 8 units from the mouth and is gone at about 1.5 (plus half the elephant's length). It can't be seen from the End of the World side.
- **Hidden connector door:** the connector's round door is covered the same way from the End of the World side, so its dark tunnel doesn't show as a blue oval through the white from far off (the tunnel felt isn't fogged). This disc opens by straight-line distance (`MouthVeil.straightLine`), starting about 12 units from the door and gone at about 3 (plus half the elephant's length).
- **Wire trees:** thin brown trees, 15 to 28 units tall, that grow straight up and branch in right-angled steps, like circuit traces. They're outlined and hatched in pencil.
- **Paper scraps:** small squares of coloured paper hang on the branches and flutter.
- **Tiled floor:** a patchwork of grey, pink and brown tiles with white gaps.
- **Path:** a pencilled path runs from the pretty tunnel north-west, round the far west and back east to the nasty connector, about 250 units.
- **Coming apart along the path:** for its first stretch the world is complete and wide. Further along, the drawn part narrows round the path. The trees lose their branches, fade from the top down and break into scraps where they stop. Tiles go missing. A cloud of blue-grey scraps hangs where it's coming apart, kept thin over the path itself. By the end there's only white, the faint path and, close up, the connector's round mouth.
- **Flakes:** paper flakes peel off the places coming apart near the elephant (fading trees, missing tiles, the far half of the path, the scrap cloud). They tumble, drift off toward the void and shrink away. There are about 12 a second where the path starts and about 140 at its end. The white fog closes in too: it ends at 70 units at the start and at about 39 near the end.
- **Hand-drawn feel:** the pencil lines redraw slightly six times a second.
- **Trees block the way:** the trees the elephant can reach (about 80) are solid.
- **No shadows:** nothing casts a shadow on the paper, the elephant included.
- **Light and fog:** as the elephant nears the tunnel's exit, the fog, ambient light and background turn white. They fade back to the dark tent look in the nasty connector.

| Setting | Where |
| --- | --- |
| How it comes apart along the path (`Complete Until`, `Gone At`: fractions of the path), how far either side of the path it reaches (`Reach Start`, `Reach End`), fading near the walls (`Edge Fade`), tree list, path, scraps (`Scraps Per Tree`, `Edge Scraps`, `Edge Clumps`, colours), tiles (`Tile Size`, colours), tufts and pebbles | **Circus Course → End of the World → Pencil Drawing → Sketch World**; edit, then disable and re-enable it to redraw |
| Flakes: how many (`Rate At Start`, `Rate At End`), how far from the elephant, size, life, rise, drift, tumbling; how much the fog closes in (`Fog Close In`) | **Circus Course → End of the World → Dissolving Flakes → Sketch Dissolve** |
| Flake pencil edge | Material `Circus_Flake` |
| Tree and pencil colour, hatching, line wobble and gaps, redraws per second | Materials `Circus_SketchTree`, `Circus_SketchLines`, `Circus_SketchMarks` |
| How much the scraps flutter | Material `Circus_PaperScraps` → `Flutter` |
| White fog distance, ambient light, how early it turns white | **Circus Course → Circus Atmosphere** |
| Which trees block the elephant | **Circus Path → Obstacles** |

## The garden (the end)

A moonlit garden behind tall hedges, about 73 by 79 units, glowing with thousands of little
flowers, lanterns and strings of fairy lights. The nasty tunnel and the connector come in through
round holes in the hedge, the size of their round felt mouths, each with an iron hoop just inside,
so from inside a tunnel there's no wall or square doorway, only the garden. Seen from above, with
the course's forward at the top, it's an elephant's face:

| Part of the face | In the garden |
| --- | --- |
| Head | A round hedge with a band of warm little flowers and pumpkin lanterns along its inside, filled with a carpet of lavender flowers; two small rosy patches for cheeks. The layout follows a cartoon elephant-face drawing |
| Ears | Two big flaps of glowing blue flowers (pink in the middle) behind the head: dome-shaped tops that rise above the head, outer edges that run almost straight down and then bulge out into a lobe, and rounded bottoms that come back in to the head just above the tusks. Hedged round the outside; the flowers run right up to the head's hedge |
| Eyes | Two small lotus ponds, set low in the head, with little glowing fountain jets, each ringed by ten pumpkin lanterns |
| Tusks | Two solid white crescents of flowers that lie over the head's lower edge either side of the trunk and taper to points aimed outward, almost level |
| Trunk | A lavender-carpeted silhouette that hangs straight down from between the tusks and curls to the left, edged with an ankle-high hedge and warm little flowers, with three dark wrinkles across it. The gravel path from the nasty tunnel's door draws it: under a wisteria pergola, over an arched iron bridge across the stream, between lamp posts strung with fairy lights and carved pumpkins, then in through the curled tip, along the curl and straight up the middle into the head |
| Forehead | An eight-sided glasshouse of pink and blue panes under a glass dome |

- **The reveal:** walk up the trunk to between the eyes (within 4 units of X 51.4, Z 140.5). The camera rises and tips over for about 7 seconds until it looks straight down on the whole garden from about 82 units up. It stays there while the elephant is in the garden, and comes back down (2.5 seconds) if it leaves.
- **Round the face:** a fountain plaza (tiered fountain, four hedged flower beds, spiral topiaries, lamps), meadows of glowing ferns, bells, tulips, daisies and orbs, a white moon garden at the top with tiered topiaries, red-blossom trees, a lily stream, fireflies, a big moon with a halo, stars and fir treelines over the hedges. Scallops of fairy lights run along the inside of the boundary hedges.
- **Christmas firs:** every fir in the treelines is dressed for Christmas: tinsel swagged round each tier with a ribbon bow at every hook, a bauble hanging under every swag and more nestled all over, a spiral of twinkling fairy lights, and a gold star with a soft halo on top, turned toward the garden. Each tree gets a palette: classic red and gold, frosty silver and blue, jewel colours with coloured lights, or rose gold and pink. The baubles and tinsel use `Shaders/CircusOrnament.shader` (`Circus_Ornament` material), which reflects a painted night (a sky, a band of lantern light and a window glint), so they look glossy even in the dark. Tinsel and glittery baubles flash as the camera moves. Decorations that would sit inside a hedge are skipped. To switch it off, untick `Christmas Trees` on Garden Meshes.
- **Plants:** all the flowers, grass, ferns, lotus, wisteria and fairy lights are one generated mesh (about 1.3 million vertices) drawn with one material. They sway in a breeze and glow by their own colour. They don't block the elephant.
- **Look:** a post-processing volume covering only the garden adds bloom (so the glowing things halo), neutral tonemapping (bright colours stay coloured instead of going white), a little extra exposure and saturation, and a soft vignette. The camera has SMAA antialiasing to calm the thin stems and tiny flowers.
- **Solid:** hedges, pumpkins, ponds, fountains, trees, topiaries, lamp posts, the pergola's arches, the bridge railings and the glasshouse all block the elephant. In the open garden the camera keeps out of the glasshouse; it moves in and up instead.
- **Hiding the rest:** west of the garden, a deep hedge thicket covers the connector tunnel, so it isn't seen from above. Behind it, a night-coloured backdrop on the outside of the End of the World's east wall stops the garden seeing into the white world.

| Setting | Where |
| --- | --- |
| Hedges, paths, stream, ponds, pumpkins, trees, topiaries, lamp posts, arches, fountain, glasshouse, firs (and their Christmas decorations), stars, moon (lists and sizes) | **Circus Course → Garden → Garden Hedges, Paths and Things → Garden Meshes**; edit, then disable and re-enable it to rebuild |
| Flower patches, fairy lights and wisteria (where, how dense, which plants and colours) | **Circus Course → Garden → Garden Flowers → Garden Flora**; edit, then disable and re-enable it to rebuild |
| How much the flowers glow and sway | Material `Circus_GardenPlants` (shader `ABA/Circus/Plant`) |
| Bloom, tonemapping, colour and vignette | Volume profile `Materials/Circus_GardenPost.asset`, on **Circus Course → Garden → Garden Glow (post-processing)** |
| Reveal trigger, overhead position, rise and return times | **Circus Course → Garden Reveal** |
| Night fog, ambient light and sky colour | **Circus Course → Circus Atmosphere** (zone "Garden") |
| Moonlight | **Circus Course → Garden → Moonlight** |
| What blocks the elephant | **Circus Path → Obstacles** (round) and **Walls** (hedges, railings) |
| Where the camera may go | **Circus Path → Garden → Camera Bounds** and **Camera Keep Out** |
| Lantern glow, moon look | Materials `Circus_LanternGlow`, `Circus_Moon` (shader `ABA/Circus/Glow`) |

### The raincoat

Stepping into the garden, the elephant puts on a glossy yellow rain slicker: back, sides and
chest down to about the knees with a flared hem, a hood over the top and back of the head (the
ears poke out), darker piping on every edge and three dark toggles down the chest. It drops on loose
and settles in a few stop-motion frames, and comes off if the elephant leaves the garden.

It's cut from the elephant's own mesh and skinned to the same bones, so it moves exactly with the
elephant (`Runtime/ElephantRaincoat.cs`). It lives next to the elephant's mesh, not under
"Circus Course", so rebuilding the circus keeps it. To put it back or rebuild it (after changing
the elephant), use **ABA → Circus → Give Elephant a Raincoat in the Garden** and save the scene;
**Remove Elephant Raincoat** takes it off. The shape (thickness, hem height, flare) is set in
`Editor/ElephantRaincoatSetup.cs`. The elephant's own mesh, material and prefab are not changed.

## Layout (course units; X is sideways, Z is forward)

| Part | Where |
| --- | --- |
| Start platform | Z -6 to 5 |
| Tightrope | Z 5 to 45 |
| Far platform | Z 45 to 60; doors at X -6 (pretty) and X +6 (nasty) |
| Backdrop (velvet curtain wall, where the tent ends) | Z 60.4 to 61.2 |
| Pretty tunnel | 59 long, from the left door to X -30, Z 93 |
| Nasty tunnel | 59 long, from the right door to X +30, Z 93 |
| End of the World | Walkable X -135 to -15, Z 93 to 215; paper and fog out to X -230, Z 310 |
| Garden | X 15 to 88, Z 93 to 172; doors at X 30 on the south side (nasty tunnel) and Z 112 on the west side (connector) |
| Nasty connector | About 104 long. End of the World door at X -15, Z 180 (`ConnectorWorldZ` in `CircusBuilder.cs`); it runs south down X -4 to -1, then east to the garden door at X 15, Z 112 |

## How it works

| Part | File |
| --- | --- |
| Where the elephant may walk, and how it's steered: areas, curved tunnel routes, and funnels that guide it onto the rope and into the doors | `Runtime/CircusPath.cs` |
| Camera behind the elephant: along the rope, along each tunnel's curve, or chasing in open areas | `Runtime/CircusCamera.cs` |
| Balance, wind, falling, rope and streamer meshes | `Runtime/Tightrope.cs` |
| Camera tilt while wobbling, and the fall view | `Runtime/TightropeCamera.cs` |
| Tent (cut off at the backdrop), stands, ring floor and curb, bulb swags | `Runtime/CircusTent.cs` |
| Follow spot (fades out at the backdrop) | `Runtime/FollowSpot.cs` |
| Flickering lights (shared with the Dream course) | `../DreamTunnel/Runtime/FlickerLight.cs` |
| Tunnel walls (shared with the Dream course; now with an optional bend, and ends that can stay round) | `../DreamTunnel/Runtime/DreamTunnel.cs` |
| End of the World: wire trees, paper scraps, floor tiles, path, round door rings, and how drawn each spot is along the path | `Runtime/SketchWorld.cs` |
| End of the World: flakes peeling off and the fog closing in along the path | `Runtime/SketchDissolve.cs`, `Shaders/CircusFlake.shader` |
| Pencil-on-paper shader (hatching, outline hull, boiling lines, tinted and fluttering scraps) | `Shaders/CircusSketch.shader` |
| Fog, ambient light and background per zone | `Runtime/CircusAtmosphere.cs` |
| Garden: hedges, paths, stream, ponds, pumpkins, blossom trees, topiaries, lamp posts, arches, fountain, glasshouse, firs, light pools, stars and moon | `Runtime/GardenMeshes.cs` |
| Garden plants: grass, ferns, bells, tulips, daisies, orbs, lotus, ground leaves, fairy lights and wisteria, as one mesh | `Runtime/GardenFlora.cs`, shader `Shaders/CircusPlant.shader` |
| The overhead reveal | `Runtime/GardenReveal.cs` |
| Additive glow (lantern light on the ground, stars, moon); flat fog-free night backdrop | `Shaders/CircusGlow.shader`, `Shaders/CircusNight.shader` |
| Textures painted in code | `Editor/CircusTextures.cs` → `Textures/` |
| Scene builder | `Editor/CircusBuilder.cs`, menu **ABA > Circus > Create or Rebuild Circus Scene** |

## Tweak it

Select **Circus Course** and look at the **Tightrope** component:

- **Easier or harder:** `Fall Distance` (how far off you can drift), `Gust Strength`, `Balance Speed` (how strongly a head tilt moves the elephant), `Lean Gain` (how much of a tilt counts as a full one), `Instability` (how quickly being off-centre gets worse).
- **Wind timing:** `Warning Seconds`, `Gust Seconds`, `Min Pause` / `Max Pause` between gusts, `First Gust After`. Untick `Wind Enabled` to switch gusts off.
- **Look:** `Max Roll`, `Camera Tilt`, `Fall Message`.

The **Circus Path** component on **Circus Course** lists every region (platforms, rope, tunnels,
areas) with its walking width and camera settings:

- **Freedom in the tunnels:** `Half Width` (sideways room) and `Auto Align` (how strongly it turns to follow the curve).
- **Camera:** `Camera Back`, `Camera Height`, `Look Ahead`, `Field Of View`, `Fixed Heading` (chase areas: keep looking along the area's `Yaw` instead of turning with the elephant).

The tent's shape, stripes, stands and bulbs are on **Circus Course → Big Top**. Each tunnel's
shape (radius, tears, drift, layer spacing) is on its **DreamTunnel** component.

Rebuilding from the menu regenerates the course, its materials and the camera setup. Hand edits
inside **Circus Course** are lost when you rebuild. It never touches `ABA_P2` or `ABA_Tunnel`.

## Differences from the team scene (this scene only)

- **Starting point:** a copy of `ABA_P2_BeforeSavannah` (the elephant, controls and tracking, without the Savannah course).
- **Stage visuals:** the stage floor and grid are switched off, and the directional light is off. The tent and tunnels have their own lights.
- **Movement:** `DigiPhantLocomotion → Stage Radius` is 0, and `Follow Elephant` is off. `CircusPath`, `Tightrope` and `CircusCamera` handle movement limits, the rope and the camera instead. No control or mapping settings changed.

## Tested

A Play-mode run with the keyboard-style test sliders, walking straight ahead with no steering
in the tunnels:

| Run | Result |
| --- | --- |
| Crossing, leaning against the wind | Reached the far platform through 3 gusts (largest drift 0.42) |
| Crossing, not leaning | Fell during the first gust and restarted on the start platform |
| Left door | Followed the pretty tunnel's bend into the End of the World (at most 0.1 off the centre line) |
| Right door | Followed the nasty tunnel's bend into the Garden |
| Nasty connector | End of the World to the Garden |
| End of the World trees | Walked straight at each of the 7 reachable trees: stopped at the edge every time, never inside (the earlier, smaller version; not yet re-run with the bigger world) |
| End of the World look | Fog and background white there, back to the tent's dark look in the connector |
| Garden reveal | Walked from the nasty tunnel's door up the trunk path, through the pergola, over the bridge and up into the head to between the eyes. The camera rose to straight overhead, looking down on the whole garden from about 82 units |
| Leaving the garden | Turned round and walked back down the trunk into the nasty tunnel: the camera came back down behind the elephant |
| Garden collisions | Wandered the garden in loops for 2 minutes from the plaza side, walked the whole trunk both ways, walked off the trunk onto the fountain path and onto the side path, and out through the connector's round door into the connector. Never inside a hedge, pumpkin, pond, lamp post, arch, topiary, fountain or the glasshouse, and never left the garden |

Not yet tried with camera body tracking.
