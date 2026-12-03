# Dream course: real world → tunnel → other world

The elephant starts in a muted **real-world room**, squeezes through a small door into a
**tunnel of layered felt**, and comes out through a second small door into a saturated
**other-world room**. It's inspired by *Coraline* (2009):

- **Real world:** deliberately dull. Faded blue-grey wallpaper with a throwaway sprig pattern, water stains, grey floorboards, rain on the windows, moving boxes, a bare bulb.
- **Small door:** the film shrank the book's carved door into a little crawlspace hidden behind the wallpaper. Here it's papered over, swung open, with loose bricks on the floor.
- **Tunnel:** cobalt and teal layers near the viewer, then violet, then a magenta glow. The torn layers narrow into the door shape at each end.
- **Other world:** brighter and saturated, with odd angles. Red damask with gold, crooked gold-framed pictures, a fire, a plump velvet chair, a night-garden window, and a rug of concentric rings that echoes the tunnel.

Everything is generated in code (geometry, textures, materials). No images, characters or
assets from the film are used.

## Open it

Open `Assets/StudentWork/Scenes/ABA_Tunnel.unity` and press Play. Controls work as in `ABA_P2`:
left hand moves the elephant forward, lean steers. The temporary keyboard drive in the editor
works too: W/S, A/D, Shift to run, hold F to go three times as fast, R to go back to the start.

## Layout and camera

| Section | Course Z | Camera shot |
| --- | --- | --- |
| Real room | -14 to 8 | Fixed, high in the back corner, watching the elephant walk to the little door |
| Tunnel | 8.6 to 42.6 | Behind the elephant and just above its back, looking ahead down the tunnel, so steering matches what you see. It stays on until the elephant is halfway out of the far door. |
| Other room | 43.2 to 65.2 | Fixed, facing the little door: you see the elephant coming down the glowing tunnel through it, then stepping out |

The camera cuts between shots. When the elephant gets close to a door, it's gently lined up
with it, so performers don't need perfect steering.

## How it works

| Part | File |
| --- | --- |
| Tunnel mesh | `Runtime/DreamTunnel.cs` |
| Room walls, floor, ceiling, trim, doorway | `Runtime/DreamRoom.cs` |
| Where the elephant can go (rooms, doorways, tunnel, door funnels) | `Runtime/CourseBounds.cs` (pink boxes in the Scene view) |
| Camera shots | `Runtime/CourseCamera.cs` |
| Lights that fade in by section (pink tunnel rim and fill) | `Runtime/ZoneLights.cs` |
| Fire and bulb flicker | `Runtime/FlickerLight.cs` |
| Tunnel look | `Shaders/DreamTunnelFelt.shader`, `Materials/DreamTunnelFelt.mat` |
| Textures painted in code | `Editor/DreamTextures.cs` → `Textures/` |
| Scene builder | `Editor/DreamTunnelBuilder.cs`, menu **ABA > Tunnel > Create or Rebuild Course Scene** |

## Tweak it

- **Tunnel shape:** select **Dream Course → Dream Tunnel**. **Tunnel colours and texture:** select `Materials/DreamTunnelFelt.mat`.
- **Rooms:** select **Real World Room** or **Other World Room**. Size, door size and trim update live. Props are ordinary objects you can move.
- **Camera shots:** select **Dream Course → Course Camera** to change the positions, field of view and the point where each shot starts.

Rebuilding from the menu regenerates the course, its materials and the camera setup. Hand edits
inside **Dream Course** and to the room materials are lost when you rebuild. It never touches `ABA_P2`.

## Differences from the team scene (this scene only)

- **Starting point:** a copy of `ABA_P2_BeforeSavannah` (the elephant, controls and tracking, without the Savannah course).
- **Stage visuals:** the stage floor and grid are switched off, and the directional light is off. The rooms have their own lamps and windows.
- **Movement:** `DigiPhantLocomotion → Stage Radius` is 0, and `Follow Elephant` is off. `CourseBounds` and `CourseCamera` handle movement limits and the camera instead. No control or mapping settings changed.

## Not done yet

- A Play-mode run with camera tracking.
- Obstacles, or anything that needs a specific performer's action.
