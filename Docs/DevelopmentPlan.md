# Rubberband Racing — Development Plan

Players throw a rubber band onto a floor; its settled shape becomes a full-size F1-style circuit that they race on together online with slightly arcadey F1 handling.

**Platform:** PC only · **Players:** 2–8 online · **Engine:** Unity 6.4 (6000.4.5f1), URP, Input System

---

## 1. Core loop

```
LOBBY
 ──► THROW + TUG PHASE (simultaneous, ~30 s timer)
       All players throw their own coloured band onto the shared floor at the same time,
       then get 3 tugs on their own band. Live tiles show everyone else's band.
 ──► VOTE PHASE (~20 s)
       Camera pulls back over the floor; click a band to vote. "Reroll" = vote for a new round.
       Tie → random among tied. Voting for your own band: lobby toggle.
 ──► START PICK (winner only, ~15 s; others see the winner's cursor live)
 ──► TRANSITION (camera dives into the chosen start point → chase cam on grid)
 ──► RACE ──► RESULTS ──► LOBBY
```

## 2. Tech stack

| Area | Choice |
|---|---|
| Networking | Netcode for GameObjects + Unity Multiplayer Services (Sessions, Relay; host with join code) |
| Track geometry | com.unity.splines (closed spline, extrusion, sampling) |
| Cameras | Cinemachine (flyover dolly, chase cam, blends) |
| Input | Input System (installed) |
| Rendering | URP (installed) |
| Tests | Unity Test Framework (installed) — EditMode tests for track geometry |

Packages to add: `com.unity.netcode.gameobjects`, `com.unity.services.multiplayer`, `com.unity.splines`, `com.unity.cinemachine`.

## 3. Systems

### 3.1 Rubber band simulation
- **Custom Verlet ring** (48–64 point masses in a closed loop), not jointed rigidbodies.
  - Distance constraints with slight stretch (rubbery springback).
  - Bending stiffness (avoid micro-kinks → impossible corners).
  - Floor collision with friction + slight bounce; self-collision so it can't pass through itself.
  - Random twist and shape changes at release → occasional figure-8s/crossings and variety.
- **Throw inputs:** aim, power, spin/flick.
- **Settled** = total kinetic energy below a threshold for ~0.5 s → record a closed (x, z) polyline.
- Band lands off the floor → free rethrow.
- **Multiple bands on one shared floor, not colliding with each other** (each its own sim, player colour). Possible later "chaos mode" with colliding bands.

### 3.2 Tugs (3 per player, natural/physical)
- **Press the mouse on the band** → pinch the nearest node. **Drag** → the node is pulled toward the cursor by a stiff spring; the rest of the band follows through stretch, bend and floor friction. **Release** → it springs back and settles. That's one tug.
- **Kept small with no UI:**
  - **Slip-out:** if tension gets too high the pinch slips and the band snaps back (like rubber escaping your fingers).
  - Floor friction keeps the change local.
  - The pinched point lifts slightly so it can be pulled over itself.
- **Feedback is purely physical:** hand/pinch cursor, the band thinning visibly under stretch, a creak sound that rises in pitch with tension, a "thwip" on slip. The only UI is three small dots for tugs remaining.
- **No problem-spot overlays or track ratings during tugging** — keep it pure fun.
- A tug only counts once the band has settled again.

### 3.3 Live tiles of other players' bands
- A column of small tiles (up to 7), one per other player: top-down live band shape in their colour, name, tugs left (●●○), status (*in the air → tugging → done ✓*).
- **Drawn as 2D UI lines** (UI Toolkit `Painter2D`) from the streamed node positions, not with extra cameras (cheap, and isolates overlapping bands).
- Each tile auto-fits its band (scaled and centred).
- When you're done, click a tile to swap that band into the main view to spectate.
- The tiles carry over into the vote screen.

### 3.4 Track generator (polyline → raceable circuit)
Pure, testable pipeline:
1. **Resample** to evenly spaced points.
2. **Scale** to realistic size: ~15,000–25,000× (≈20 cm band → 3–5 km lap; factor picked per track to hit the target length). Centre near the world origin.
3. **Smooth** (Chaikin/Laplacian) and **enforce a minimum corner radius** (~15–20 m).
4. **Self-intersections:** a crossing at a good angle becomes a **bridge/overpass** with ramps (Suzuka-style). Shallow crossings or more than ~2 crossings → auto-untangle, or flag the band as invalid.
5. **Near-miss separation:** non-adjacent sections closer than track width plus a margin get pushed apart with a few relaxation passes, or get a shared wall.
6. **Validate** (length, straights, overlaps).
7. **Build:** closed `Spline` → extruded road (~12–15 m wide), kerbs on high curvature, run-off, barriers, checkpoints, sampled racing line, minimap.
- **Sync:** send the processed control points (~64) plus a seed; every client builds the meshes locally.

### 3.5 Start point pick (vote winner)
- After the vote, the camera frames the winning band and a track overlay (outline plus kerbs) fades in on top of it.
- The winner hovers to see a **ghost start line and grid** snapped to the nearest point on the spline, then clicks to confirm.
- **Direction:** follows the direction of the cursor sweep by default; right-click or a ⟲ button flips it.
- **Guardrail:** the grid needs ~150–250 m of mostly straight track behind it. If the click lands in a tight corner, the line slides to the nearest valid spot (shown live on the ghost grid).
- Timer runs out → longest straight.
- **The chosen start point is the pivot for the scale swap** (see 3.6).

### 3.6 Band → car camera transition
Principle: scaling the scene uniformly about a pivot, together with the camera's position about that same pivot, renders an identical image.
1. Tabletop shot of the winning band.
2. The camera dives toward the chosen start point.
3. **Invisible swap** at ~30 cm above the floor: switch from the floor/band world to the full-size track world. Camera position = pivot + (cam − pivot)·S, same rotation and FOV, near/far clip planes adjusted.
4. **Material morph:** band rubber → tarmac with kerbs; floor → grass/run-off/terrain; trackside props grow out of the ground.
5. Cinemachine dolly sweep onto the grid → blend into each player's chase cam.
6. Start lights come on as the blend completes.
- Build the full-size track during the vote/start pick, before the dive, to avoid hitches. All clients play the transition together.

### 3.7 Arcade F1 driving model
- **Raycast/spherecast wheels** on a Rigidbody (not WheelColliders); stiff spring-damper suspension.
- **Tyres:** lateral force from slip angle through an `AnimationCurve` (simplified Pacejka); longitudinal force from throttle/brake; both scaled by wheel load.
- **Downforce = k·v²**, **drag = c·v²** (top speed ~320–340 km/h). High grip in fast corners; brake hard into slow ones.
- **Assists:** steering that gets less sensitive with speed, yaw damping, counter-steer assist, ABS/TC toggles, automatic 8-speed gearbox (mainly for engine sound).
- **Multiplayer extras:** slipstream; optional DRS/ERS zone on the longest straight.
- All tuning in a `CarSpec` ScriptableObject.
- Off-track (grass/gravel) = less grip, more drag. Auto-reset to the nearest spline point when stuck or flipped.

### 3.8 Networking model
- **Phase state machine** on the host (`NetworkVariable`): Lobby / ThrowTug / Vote / StartPick / Transition / Racing / Results, with phase timers.
- **Bands:** each player **simulates their own band locally** (zero-latency tugging) and streams its node positions at ~20 Hz for spectating and the tiles. On settle, the owner's final shape is that player's candidate. The host runs sanity checks (length roughly preserved, band on the floor).
- **Votes / start pick:** ServerRpc → host decides → broadcast.
- **Cars (v1):** owner-authoritative movement with interpolation, plus host sanity checks (speed, teleporting). Car-to-car contact may feel soft; fall back to softer collisions or a ghost-cars toggle. Server-authoritative with client prediction is a possible later upgrade.
- **Race logic (host):** progress = laps × length + distance along the spline; ordered checkpoints (anti-shortcut); lights-out start; finish order; DNF timer.

## 4. Project structure

```
Assets/_Game/
  Scripts/
    Band/     BandSimulator (Verlet), BandThrowController, BandTugController, BandRenderer
    Track/    TrackGenerator (pure), TrackBuilder (meshes), TrackValidator, StartPointPicker, Checkpoints
    Vehicle/  CarController, WheelRaycast, CarSpec (SO), CarAudio, CarCamera
    Race/     RaceManager, LapTracker, Grid, StartLights
    Net/      SessionService, GamePhaseManager, NetworkBand, NetworkCar, VoteManager
    Camera/   ScaleSwapTransition, FlyoverController
    UI/       Lobby, BandTiles (Painter2D), VoteScreen, HUD, Results
  Tests/EditMode/  track geometry tests
  Scenes/   Boot, Floor (lobby/throw), Race
```

## 5. Milestones (do in order)

| # | Milestone | Done when |
|---|---|---|
| **M0** | Setup | Packages added (NGO, Multiplayer Services, Splines, Cinemachine); folder structure; Boot/Floor/Race scenes; .gitignore checked |
| **M1** | **Band toy (offline)** | Throwing feels fun and gives varied shapes; pinch-and-pull tugs with slip-out; tension visuals/audio; several local test bands on one floor; live tiles (Painter2D); shapes can be saved to JSON |
| **M2** | Track generator (offline) | Saved shapes → valid, smooth full-size tracks with bridges and separated near-misses; start-point picking + grid placement; debug gizmos; EditMode tests |
| **M3** | Driving (offline) | Arcade F1 car with chase cam, reset and lap timer; time trial on generated tracks |
| **M4** | Net: lobby | Sessions/Relay join code; simultaneous throws with streamed bands + tiles; vote + reroll; start pick; phase timers |
| **M5** | Net: race + dive transition | Scale-swap dive into the start point; grid; lights; laps; positions; results; back to lobby. **First full playable loop.** |
| **M6** | Feel & polish | Engine/tyre audio, VFX, HUD, minimap, art pass, trackside dressing |
| **M7** | Extras | AI bots on the racing line, ghosts, track sharing (seed + points), chaos mode, weather |

## 6. Main risks
1. **Bad tracks from odd throws** → validator, auto-repair, a library of saved real throws used as test inputs.
2. **Throw/tug not fun** → M1 first and tune by hand a lot.
3. **Car collisions under owner authority** → soft collisions or a ghost option in v1.
4. **Mesh building where sections run close or overlap** → near-miss separation and bridges.
5. **Hitches during the scale swap** → build the track before the dive.

## 7. Next step
**Start M0 + M1.**
