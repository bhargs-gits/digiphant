# Circus course

The elephant crosses a tightrope high above a circus ring, fighting gusts of wind. On the far
platform it picks one of two doors: a pretty felt tunnel or a nasty one full of roots and junk.

This is stage 3 of the full course. The pretty tunnel leads to the End of the World, a white
world drawn in pencil. The elephant-face garden is still a plain placeholder pad (stage 4).

Everything is generated in code (geometry, textures, materials). It's inspired by *Coraline*
(2009), but no images, characters or sets from the film are used.

## Open it

Open `Assets/StudentWork/Scenes/ABA_Circus.unity` and press Play. Controls work as in `ABA_P2`:
left hand moves the elephant forward, lean steers. The temporary keyboard drive in the editor
works too: W/S, A/D, Shift, R.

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
| Balancing | On the rope, leaning no longer turns the elephant: it shifts its weight sideways. Off-centre, it slowly tips further, rolls, and the rope and camera sway. |
| Wind | Before each gust, the streamers on the side the wind comes from lift toward the rope, and a **WIND →** arrow flashes at the top of the screen (about 1.3 seconds). Then the gust pushes the elephant the other way for about 2 seconds, with streaks blowing across. Lean into the wind. |
| Falling | More than 1.15 units off the rope and the elephant falls. The camera watches it drop, the screen fades, and it starts again on the start platform. |

The rope is 40 units long and 16 units above the ring floor.

## How the tunnels play

- Walk toward a door and the elephant is guided into it.
- Inside, it turns to follow the tunnel's curve by itself. Lean to look around or turn back; it can't walk into the walls.
- The camera stays behind the elephant along the tunnel's centre line, round the bends.
- In the open areas, the camera follows the elephant's heading. Just outside a doorway the tunnel's camera carries the elephant out first.

| Tunnel | Look |
| --- | --- |
| Pretty | The Dream course's felt tunnel, bending left out of the tent. Blue to violet to pink, with warm pink lights. |
| Nasty | The same torn felt in grimy olive and brown, bending right. It has roots across the walls, hanging rags, cobwebs, crates, bottles, a broken chair and dim flickering yellow-green lights. |
| Nasty connector | A straight nasty tunnel from the End of the World to the Garden. |

## The End of the World

The pretty tunnel opens onto white paper. Everything there is drawn in pencil:

- **Trees and ground:** bare trees, a pencilled path to the nasty connector's door, grass tufts and pebbles, and a hatched shadow under the elephant.
- **Hand-drawn feel:** the lines redraw slightly six times a second, like hand-drawn animation.
- **Fading out:** near the middle everything is fully drawn. Further out the trees lose their twigs, fade from the top down and their lines break up. Past them there's only white fog.
- **Doorways:** the two tunnel mouths are framed with drawn door frames.
- **Trees block the way:** the seven trees the elephant can reach are solid.
- **Light and fog:** as the elephant nears the tunnel's exit, the fog, ambient light and background turn white. They fade back to the dark tent look in the nasty connector.

| Setting | Where |
| --- | --- |
| How far out things fade (`Fade Start`, `Fade End`), tree list, path, tufts and pebbles | **Circus Course → End of the World → Pencil Drawing → Sketch World**; edit, then disable and re-enable it to redraw |
| Pencil colour, hatching, line wobble and gaps, redraws per second | Materials `Circus_SketchTree`, `Circus_SketchLines`, `Circus_SketchMarks` |
| White fog distance, ambient light, how early it turns white | **Circus Course → Circus Atmosphere** |
| Which trees block the elephant | **Circus Path → Obstacles** |

## Layout (course units; X is sideways, Z is forward)

| Part | Where |
| --- | --- |
| Start platform | Z -6 to 5 |
| Tightrope | Z 5 to 45 |
| Far platform | Z 45 to 60; doors at X -6 (pretty) and X +6 (nasty) |
| Backdrop (velvet curtain wall, where the tent ends) | Z 60.4 to 61.2 |
| Pretty tunnel | 59 long, from the left door to X -30, Z 93 |
| Nasty tunnel | 59 long, from the right door to X +30, Z 93 |
| End of the World | Walkable X -46 to -15, Z 93 to 128; paper and fog out to X -95, Z 175 |
| Garden (placeholder) | X 15 to 46, Z 93 to 128 |
| Nasty connector | 44 long, along Z 112 from X -22 to 22 |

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
| Tunnel walls (shared with the Dream course; now with an optional bend) | `../DreamTunnel/Runtime/DreamTunnel.cs` |
| End of the World: pencil trees, path, tufts, pebbles, door frames | `Runtime/SketchWorld.cs` |
| Pencil-on-paper shader (hatching, outline hull, boiling lines) | `Shaders/CircusSketch.shader` |
| The elephant's pencil shadow | `Runtime/SketchShadow.cs` |
| Fog, ambient light and background per zone | `Runtime/CircusAtmosphere.cs` |
| Textures painted in code | `Editor/CircusTextures.cs` → `Textures/` |
| Scene builder | `Editor/CircusBuilder.cs`, menu **ABA > Circus > Create or Rebuild Circus Scene** |

## Tweak it

Select **Circus Course** and look at the **Tightrope** component:

- **Easier or harder:** `Fall Distance` (how far off you can drift), `Gust Strength`, `Balance Speed` (how strongly leaning moves the elephant), `Instability` (how quickly being off-centre gets worse).
- **Wind timing:** `Warning Seconds`, `Gust Seconds`, `Min Pause` / `Max Pause` between gusts, `First Gust After`. Untick `Wind Enabled` to switch gusts off.
- **Look:** `Max Roll`, `Camera Tilt`, `Fall Message`.

The **Circus Path** component on **Circus Course** lists every region (platforms, rope, tunnels,
areas) with its walking width and camera settings:

- **Freedom in the tunnels:** `Half Width` (sideways room) and `Auto Align` (how strongly it turns to follow the curve).
- **Camera:** `Camera Back`, `Camera Height`, `Look Ahead`, `Field Of View`.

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
| End of the World trees | Walked straight at each of the 7 reachable trees: stopped at the edge every time, never inside |
| End of the World look | Fog and background white there, back to the tent's dark look in the connector |

Not yet tried with camera body tracking.
