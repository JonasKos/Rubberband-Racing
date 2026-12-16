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
2. **Scale** to realistic size: the factor is picked per track to hit the target lap length (4 km; saved throws land at ~14,000–16,500×). Centre near the world origin.
3. **Smooth** (Chaikin/Laplacian) and **enforce a minimum corner radius** (~15–20 m).
4. **Self-intersections:** **every crossing becomes a bridge/overpass** with ramps (Suzuka-style), at any angle and however many. **Loops are never untangled, closed or lost** (decided 2026-12-05: crazy loopy bands are the point of the game). See *Loops are never broken* in section 14.
5. **Near-miss separation:** non-adjacent sections closer than track width plus a margin get pushed apart with a few relaxation passes, or get a shared wall.
5b. **Elevation** (added 2026-12-04; built in M6c): a smooth height profile with hills, crests, compressions and downhill braking zones, deterministic from the band. It also gives bridge crossings their clearance. A completely flat track is boring.
6. **Validate** (length, straights, overlaps).
7. **Build:** closed `Spline` → extruded road (~12–15 m wide), kerbs on high curvature, run-off, barriers, checkpoints, sampled racing line, minimap.
- **Sync:** send the processed control points (`TrackLayout`: ~400 points at 10 m, x/height/z, ≈5 KB) plus width; every client builds the spline and meshes locally.

### 3.5 Start point pick (vote winner)
- After the vote, the camera frames the winning band. **No track overlay**: the winner just clicks on the rubber band itself, and the track reveal is saved for the dive (3.6). *(Changed after M4 feedback: drawing the track over the band spoiled the reveal.)*
- Hovering the band shows a **start line with a direction arrow** across the band at the snapped spot; click to confirm.
- **Direction: always clockwise** seen from above (net winding of the generated lap). No sweep or flip. *(Changed after M4 feedback.)*
- **Guardrail:** the grid needs ~150–250 m of mostly straight track behind it. If the click lands in a tight corner, the line slides to the nearest valid spot (orange instead of green). A band with no valid clockwise start is rejected at the vote (new round).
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
    Net/      SessionService, GamePhaseManager, NetworkBand, NetworkCar, VoteManager, PhaseView
    Camera/   ScaleSwapTransition, FlyoverController
    Floor/    Bedroom (the child's room around the rug, its light and post), BedroomPlan, BedroomMeshes, RoomTextures, HandCursor
    UI/       Lobby, BandTiles (Painter2D), VoteScreen, HUD, Results
  Tests/EditMode/  track geometry tests
  Scenes/   Boot, Floor (lobby/throw), Race, TrackLab (dev test bench, not in build)
```

## 5. Milestones (do in order)

| # | Milestone | Done when |
|---|---|---|
| **M0** ✅ | Setup | Packages added (NGO, Multiplayer Services, Splines, Cinemachine); folder structure; Boot/Floor/Race scenes; .gitignore checked |
| **M1** ✅ | **Band toy (offline)** | Throwing feels fun and gives varied shapes; pinch-and-pull tugs with slip-out; tension visuals/audio; several local test bands on one floor; live tiles (Painter2D); shapes can be saved to JSON |
| **M2** ✅ | Track generator (offline) | Saved shapes → valid, smooth full-size tracks with bridges and separated near-misses; start-point picking + grid placement; debug gizmos; EditMode tests |
| **M3** ✅ | Driving (offline) | Arcade F1 car with chase cam, reset and lap timer; time trial on generated tracks |
| **M4** ✅ | Net: lobby | Sessions/Relay join code; simultaneous throws with streamed bands + tiles; vote + reroll; start pick; phase timers |
| **M5** ✅ | Net: race + dive transition | Scale-swap dive into the start point; grid; lights; laps; positions; results; back to lobby. **First full playable loop.** |
| **M6** | Feel & polish | Audio, **elevation (hills)**, HUD/UI, a real art direction (sky, lighting, post), terrain, foliage, trackside dressing, car model, floor scene art, dive polish, performance. Split into M6a–M6l (section 13) |

**Possible future ideas** (not planned milestones; removed from the plan as M7 on 2026-12-11): AI bots on the racing line (the autopilot is a seed), ghosts, track sharing (seed + points), chaos mode, weather, toys as obstacles the band can land on, other players' hands on the floor, a reverse dive at the results.

## 6. Main risks
1. **Bad tracks from odd throws** → validator, auto-repair, a library of saved real throws used as test inputs.
2. **Throw/tug not fun** → M1 first and tune by hand a lot.
3. **Car collisions under owner authority** → soft collisions or a ghost option in v1.
4. **Mesh building where sections run close or overlap** → near-miss separation and bridges.
5. **Hitches during the scale swap** → build the track before the dive.

## 7. Status & next step
- **M0 done.** Packages: Splines 2.9.2, Cinemachine 3.1.8, Netcode for GameObjects 2.14.0, Multiplayer Services 2.5.0. Scenes `Boot` → `Floor` → `Race` (placeholder) in `Assets/_Game/Scenes/`, in that build order. Runtime assembly `RubberbandRacing` (`Assets/_Game/Scripts/`), tests `RubberbandRacing.Tests.EditMode`.
- **M1 done** (signed off after playtesting). Throw changed to a natural fling. The band renders as a flat strip that rolls onto its edge in bends. Tuning can continue by feel in M6.
- **M2 done** (pending a hands-on playtest of the start picker in `TrackLab`). All 8 saved throws become valid tracks. 21 EditMode tests pass. See section 9.
- **M3 done** (signed off as a proof of concept after playtesting; fine-tune the feel in M6). The autopilot laps all 8 saved tracks in 57–81 s with no resets. 28 EditMode tests pass. See section 10.
- **M4 done** (pending a hands-on playtest with real players; start pick reworked after first feedback: click on the band, always clockwise, no track overlay). Verified with the Editor as host and a Windows build as client, both over LAN/localhost and over Relay with a join code: the client's streamed band, its candidate, votes, a client start pick and the confirmed start all reach the other side. 35 EditMode tests pass. See section 11.
- **M5 done** (pending a hands-on playtest with real players). The first full playable loop. Verified with the Editor as host and a Windows build as client (LAN/localhost, both on autoplay, plus a bot): dive, start lights, a 1-lap race with the client's car tracked on the host, results and back to the lobby on both sides. 37 EditMode tests pass. See section 12.
- **M6 in progress**, split into M6a–M6l (detailed in section 13), each signed off at proof-of-concept quality:
  - **M6a car audio + tyre effects: built and committed.** Feedback after a listen: the engine is **too high-pitched and annoying**. That is reworked in M6b. See section 14 for what was built.
  - **M6b audio pass: done** (signed off as "good enough" after two rounds of feedback: a hidden turbo squeal and a "rubbing on a carpet" wind loop, both fixed). A lower turbo-V6 engine from loops at four rpm points, a code mixer with phase snapshots, tyre/kerb/impact layers, start-light beeps, UI sounds and ambience. Recorded assets (engine pack, crowd, music) can replace the synth later. See section 14.
  - **M6c elevation** added to the plan (2026-12-04, after M6b): a completely flat track is boring. It goes first, because terrain, dressing, foliage and the dive all build on the road's heights.
  - **M6c elevation: built** (pending a hands-on drive). All 8 saved throws give valid hilly tracks (20–50 m of relief, one stepped down to 27 m), the autopilot laps all of them with no resets, the dive goes from the flat floor into the hills without a pop. 53 EditMode tests pass. See section 14.
  - **M6d HUD, minimap and results: built** (pending a hands-on look). A UI Toolkit race HUD shared by the online race and the TrackLab time trial (the OnGUI HUDs are gone), a Painter2D minimap, a results card, the bedroom-themed lobby/throw/vote screens and a settings panel. 58 EditMode tests pass. See section 14.
  - **M6e look foundation: built** (pending a hands-on look). A stylised sky, a warm high sun with 600 m shadow cascades, trilight ambient, horizon haze, a post Volume (ACES, contrast, bloom, vignette) and speed effects, switched on at the dive swap and restored on the floor. 58 EditMode tests pass. See section 14.
  - **M6f track surface and materials: built** (pending a hands-on drive). Textured glossy asphalt with a darker racing line, painted borders in a per-track accent colour, raised kerbs on corner insides and exits, painted arrows before hard braking, gravel traps (a real gravel surface) outside fast corners, a checkered start line, grid boxes and sector lines, and bridge decks with parapets and pillars. All 8 saved throws lap on the autopilot with no resets; the dive check shows no pops. 64 EditMode tests pass. See section 14.
  - **M6g terrain: built** (pending a hands-on look). A stadium park: mown lawn with stripes near the track, rougher patchy outer grass, soft backdrop hills (130–260 m) rising from ~400 m out, ending level in the horizon plain with no step. A custom ground shader, generated grass textures, a pure road-distance field (for M6h/M6i placement too) and a look-shots tool. The dive check shows only the expected flags. 70 EditMode tests pass. See section 14.
  - **M6h foliage: built** (pending a hands-on look). Procedural stylised trees (broadleaf, pine, poplar) and bushes with two LODs, ~50–67k per park in woods, clumps and tree lines along the circuit, none within 80 m of the road or across corner sight lines. One instanced shader with wind sway, drawn per camera in 500 m cells. The trees grow in a wave outward from the start point during the dive's swell. The dive check shows only the expected flags. 76 EditMode tests pass. See section 14.
  - **M6i trackside dressing: built** (pending a hands-on look). Barriers along both sides (concrete with accent caps, accent/white foam blocks behind the gravel), banners of made-up brands, chevron boards at corners by severity, 0–5 grandstands with a hopping crowd, roofs, flags and light towers, and start/finish + sector arches (the start gantry mirrors the race lights; an arch's strip flashes as you pass it). One vertex-coloured shader and a generated atlas. See section 14.
  - **M6j car model: built** (pending a hands-on look). An original chunky open-wheeler generated in code (tub, sidepods, wings, halo, helmeted driver, wheels with spokes and brake discs, moving suspension rods), two LODs, one CarPaint shader: the band colour as the livery with a crisp accent stripe, a race number per colour and the driver's name as decals. Proxies steer, spin and ride their wheels. VFX: sparks (plank on kerbs and at very high speed, hits, scrapes), exhaust flames with the crackles, glowing brake discs and a brake light, wingtip trails, flipbook tyre smoke. 91 EditMode tests pass. See section 14.
  - **M6k the child's bedroom and the dive: built** (pending a hands-on look and listen). A generated kid's bedroom around the rug: plank floor, a pale road-map play rug, wallpaper, a window with low warm sun and the frame's shadow, a bed, bookcase, toy box, beanbag, crayon drawings, and toys at the rug's edges (letter blocks, teddy, beach ball, toy cars, crayons, a wooden train set). A big cartoon hand cursor (a side view of a thumb-and-index pinch) replaces the system cursor on the floor: it pinches the band while swinging and closes on it for tugs. Glossy rubber with a contact shadow. The floor has its own post (warm, soft bloom, tilt-shift depth of field). In the dive the rug turns into the lawn from the start point and the room flattens into it (no grass disc), with a whoosh. A playful synthesised lobby loop. The dive check shows no jump at the swap. 100 EditMode tests pass. See section 14.
  - **M6l performance and quality settings: built** (pending a check on a mid-range PC and a laptop). The race world is planned on worker threads and built over frames during the start pick (2.0–2.4 s in one frame → ~60 ms of main-thread work over 7–8 frames, worst frame ~25 ms), track generation runs on a worker (the host starts every candidate's during the vote), the slow sounds are synthesised on workers at startup. Four presets (Low, Medium, High, Ultra) from one table. At the grid with 8 cars, High went from 4.4–6.6 M to ~1.5–1.9 M triangles and ~2.8 → 2.0 ms GPU on the dev PC (RTX 5080, release player at 1080p; roughly 10–11 ms on a GTX 1660 by scaling). 100 EditMode tests pass. See section 14.
  - **M6m fidelity pass: first round done** (2026-12-11): the circuit's look moved towards the reference shots in `Assets/Inspiration/` (ray-marched cumulus, light stadium road, calmer grade, park trees with leaf clusters, cantilever stand roofs, clear-coat paint). Self-grade ~3.7 → ~5.3 / 10 (round 1) → ~5.9 (round 2: light, leafy tree outlines, forest floor, white rounded walls, closer tree lines) → ~6.1 (round 3: road slabs, crowd) → ~6.5 (round 4: the car, and reflection probes that actually render) → ~6.8 (round 5: LED boards, tyre rubber) → ~7.0 (round 6: lakes, stand flash fixed) → ~7.2 (round 7: woods up to the circuit) → ~7.4 (round 8: leaf cards) → ~7.5 (round 9: the car's rear suspension) → ~7.7 (round 10: woods colour and depth) → ~7.8 (round 11: cloud streaks, stand roofs) → ~8.0 (round 12: billowy clouds, swept arches); the open problem areas are listed in section 14.
  - **Gamepad: the whole game plays on a controller** (2026-12-14; pending a hands-on try with a real pad). Menus, the on-screen keyboard, throw, tugs, camera, spectating, vote, start pick and the race. See section 15.
  - Then: sign off M6 with a hands-on pass. M6 is the last planned milestone; see "Possible future ideas" in section 5.

## 8. M1 implementation notes & decisions
**Scale.** Real tabletop units (metres). The band's relaxed circumference is 0.24 m with 64 nodes. The play mat is 2.4 × 3 m on a wooden floor. Throws start from a hand point above the mat's near edge. The band renders as a flat 4.5 × 0.8 mm strip. It rolls up onto its edge in tight bends: roll grows with in-plane curvature, follows the bend direction (so it passes through flat where a curve reverses), plus a little noise so it never lies perfectly flat. The rolled cross-section is lifted to rest on the floor. This is render-only; the physics is unchanged. Settings are on `BandRenderer`. The look gets a proper art pass in M6.

**Simulation** (`BandSimulation`, pure C#, fixed 300 Hz step, 6 iterations):
- Stretch/compress distance constraints.
- Bending as min-chord limits over 2 and 4 segments (max 60° turn per node), plus a weak "straighten" for rubbery springiness.
- Floor contact with static and kinetic friction, applied as position-level clamps.
- O(n²) node self-collision.
- It sleeps after 0.5 s at rest (= settled).

**Throw** = natural fling (replaced the first slingshot version after playtest feedback). Hold LMB to grab the band, which hangs from your hand and follows the cursor (relative to where you clicked, within reach of the hand point). Swing the mouse forward and let go:
- The mouse velocity over the last ~70 ms becomes the throw's speed and direction.
- A curved swing adds spin.
- Letting go with the hand nearly still just puts the band back.
- No aiming arc.

At release the band is a stretched (by throw speed), slightly wobbly ellipse with a random twist about its long axis:
- ~20 % half twist → figure-8 when it lands
- ~4 % full twist
- otherwise a small twist

**Air chaos** (2026-12-12, playtest: "way too often it lands as a boring circle or oval"). In flight, seeded turbulence bends the band: 2–4 travelling bend waves (2–4 lobes round the band, swirling direction, `airChaos` = 12 m/s²) plus 0–3 short local gusts (`airGust` = 25 m/s²). It switches off for the whole band at the first floor contact (playtest: while it kept pushing strands lying on other strands, the band crawled over the floor). Strength varies per throw (×0.6–1.6). The launch seed is now hashed first (`MixSeed`): nearby seeds gave correlated `System.Random` values. Measured over 200 throws by `BandVarietySweep.LogVariety` (Explicit; contact sheet in `Logs/BandVariety.png`): plain ovals (no crossing, < 1.8 % of the outline's Fourier energy beyond the best-fit ellipse) fell from 59 % to 24 %, and throws with a crossing rose from 23 % to 50 %. Stronger chaos (up to 25/50) gains little once it is limited to the flight. `FewThrowsAreBoringOvals` (100 throws, fails at ≥ 35 % ovals) guards this.

**Tuning findings** (measured with headless sweeps):
- *Smooth curves.* With a 60° max bend per node, landed shapes looked wiggly, like string. It is now 32° (min radius ≈ 7 mm at band scale, ≈ 130 m at track scale), with a stronger straighten (0.05) and less release wobble.
- *Scene values override code defaults.* `BandSimSettings` is serialized on the `BandToy` object, so values in the Floor scene override the code defaults. After changing defaults in code, reset them in the inspector.
- *Bounce makes thin loops.* Nodes leave the floor at different times while friction brakes others, which shears the loop. Restitution 0.3 gave a mean aspect of ~3.8; it is now 0.05. Current mean aspect is ~2.5, ~25 % of shapes are thin (aspect > 3), ~30 % have a crossing.
- *Grip mode.* After the first landing the band switches to `GripMode`: sliding is heavily damped (`tugGrip`) so tugs stay local and don't drag the whole band.
- *Pinched node is kinematic.* No inertia, speed-capped at 0.3 m/s. With inertia it accelerated without bound.
- *Tension uses horizontal strain only.* Lifting the pinched point 5 mm must not count as pulling.
- *Slip-out* needs tension ≥ 1 for 0.12 s, or ≥ 1.6× at once, so quick wiggles are tolerated.
- Current feel: slip-out around 7–9 cm of pull. A 2 cm outward tug leaves ~1 cm of lasting change, a 4 cm tug ~2.5 cm. Inward tugs mostly stay, because the band is slack that way.

**Audio** is synthesised procedurally (creak whose pitch rises with tension, a thwip on slip, a tap on landing) until the M6 audio pass.

**Offline test harness** (`BandToyManager`):
- Starts with your band plus 3 bot bands. Bots throw and tug randomly (`BandBot`); they stand in for remote players until M4.
- Keys: Tab = control another band, B = add a bot band (max 8), R = rethrow, Space = new round, F5 = save all landed shapes, Esc = back to own view.
- Clicking a tile spectates that band once your own is done.

**Saved shapes** are `BandShape` JSON: a closed XZ polyline in metres, plus seed and circumference. In the Editor they go to `Assets/_Game/Data/BandShapes/` so M2 tests can load them; builds save to `persistentDataPath`.

## 9. M2 implementation notes & decisions
**Pipeline** (`Scripts/Track/`, pure C#, deterministic, ~50–110 ms per track):
`TrackGenerator.Generate(bandPoints, TrackGenSettings)` → `TrackGenResult { layout, samples, report }`.
1. Clean the band, then scale it so the lap is `targetLength` (4 km), centred on the origin.
2. Resample at 8 m and smooth with Laplacian passes, which removes the band's 64-node polygon.
3. **Crossings** (`ResolveCrossings`). *Superseded 2026-12-05:* every crossing becomes a bridge (no 2-opt untangling any more); see *Loops are never broken* in section 14. The upper/lower pass of each bridge is chosen for the most clearance in a hump-and-dip model.
4. **Relax** (`Relax`, up to 80 iterations). This uses pairwise distance constraints with true arc length along the lap:
   - Points far apart along the lap must be ≥ track width + margin (14 + 10 m) apart. This is the near-miss separation.
   - Points close together along the lap must be ≥ the chord of a min-radius arc apart. This is a bending constraint like the band sim's, and it widens hairpins whose sides are too close to round.
   - After a hairpin the required distance tapers back down over 150 m, so there is no sharp "keyhole" neck.
   - The two passes of a bridge are exempt near the crossing (flat-top zone = separation / sin(angle) + 10 m).
   - Corners are relaxed to 1.15 × the min radius, because the spline through the knots rounds a little tighter. Validation allows 0.8×.
   - Relaxing can move crossings. They are re-matched to their bridges, and the whole step repeats if a new crossing appears.
5. **Heights.** Each bridge gets a flat top plus 160 m smoothstep ramps (max grade ≈ 7.5 %).
6. **Knots** every 10 m → closed `Spline` (AutoSmooth) → `TrackSamples` every 2 m: positions, tangents, right vectors, signed curvature. Everything downstream (validation, start grid, meshes, later lap progress) runs on the samples.
7. **Start straight.** If no grid fits, the least-curvy flat stretch of grid length + 120 m is pulled onto its chord, blended at the ends. Then steps 3–6 run again. Curvy throws need this (1 of 8 so far), and a plain circle becomes a D shape.
8. **Validate** (`TrackValidator` → `TrackReport`): length 2.5–6 km, corner radius, grade ≤ 12 %, overlaps/near misses/low bridges between non-adjacent sections, and that a start grid exists.

**Start point** (`StartGrid`, pure): a start distance is valid when the 200 m behind it and the 40 m ahead of it turn ≤ 12° in total and change height ≤ 1.5 m. "Reversed" = racing against the samples' native order.
- `NearestValid` slides a click to the closest valid spot.
- `Fallback` (timer runs out) puts the line 35 % into the longest valid run, so there is grid behind it and straight ahead of it.
- `Slots` = staggered two-wide grid: 8 m between slots, ±3.5 m lateral, pole on the left.

`StartPointPicker` (MonoBehaviour) does the interaction:
- A ghost line, direction arrow and 8 slot boxes. Green = valid at the cursor, amber = slid to the nearest valid spot.
- The direction follows the cursor's sweep speed along the track (> 60 m/s). Right-click flips it, left-click confirms.

**Meshes** (`TrackMeshBuilder`, placeholder until M6):
- Road ribbon (submesh 0), plus skirts under raised road (submesh 1) so bridges read as bridges.
- Red/white kerbs where the radius is < 150 m.

**TrackLab scene** (dev bench) cycles through the saved shapes and shows the band overlay, the report and issue markers, and has start picking.
- Keys: ←/→ shape, G regenerate after inspector tweaks, B band overlay, V top/3D view, Q/E rotate, C re-pick, F fallback start.
- Wheel zooms, MMB pans.

**Notes for later milestones.**
- Relaxing and straightening move the track away from the exact band shape (by tens of metres, sometimes more after untangling). The M5 dive should morph band → track, or draw the processed shape at band scale; `TrackLayout.scale`/`bandCentroid` map between the two.
- `NearestDistance` is 2D, so at a bridge it can pick the wrong level. Lap progress in M3 should search near the previous distance instead (done: `LapTracker`).

## 10. M3 implementation notes & decisions
**Physics step** is now 100 Hz (`Fixed Timestep` 0.01) for the stiff suspension. The band sim keeps its own 300 Hz step.

**Car** (`Scripts/Vehicle/`). `CarController` is a Rigidbody on 4 raycast wheels; all tuning is in `CarSpec` (`Data/Cars/CarSpec_F1.asset`).
- The root sits at ground level, halfway along the wheelbase. Wheel order is FL, FR, RL, RR. The car is on layer 2 (Ignore Raycast), so wheels never stand on car bodies.
- Suspension is a spring-damper per wheel plus anti-roll bars.
- Lateral tyre force comes from the slip angle through `lateralCurve` × grip × load. It is clamped so it never more than stops the sideways motion in one step, which keeps parking speeds calm.
- Longitudinal force: power-limited rear drive, brakes with front bias, engine braking, rolling resistance.
- Friction circle: with TC/ABS on, the longitudinal force gives way and cornering grip is kept. Without them, the whole tyre slides at 85 %.
- Downforce k·v² is split front/rear; drag is c·v².
- Assists: steering that gets less sensitive with speed, counter-steer past a 5° body-slip deadzone (without the deadzone it ate normal cornering), and yaw damping.
- Measured: ~315–330 km/h top speed, 0.8 g on grass, 2.4 g at 150 km/h and ~3.6 g at 240 km/h. A full-lock yank at 240 km/h stays planted.
- *Grass* = any wheel hit that isn't the road `MeshCollider`. It has less grip, plus drag applied to the body. The drag first ran through the tyre friction circle, which wiped out cornering on grass.
- The gearbox (8 speeds by top speed per gear) only drives the HUD and later the sound.
- `CarInput` (throttle/brake/steer) is filled by `CarPlayerInput` (WASD/arrows, gamepad triggers + stick), by `CarAutopilot`, or in M5 by the network. Holding brake at a standstill reverses.
- The placeholder car is built from primitives by `PlaceholderCarBuilder` and saved as `Prefabs/Car.prefab`.

**Chase cam** (`CarCamera`) has lagged yaw and smoothed height (for bridges), its FOV widens with speed, and it looks backwards when reversing. It is a placeholder for the Cinemachine rig in M5/M6.

**Road collider.** `TrackMeshBuilder.BuildRoadCollider` builds the road surface only. Bridge skirts are now left out where the road passes over another section, so the lower road isn't walled off.

**Lap progress** (`Race/LapTracker`, pure, one per car; the host runs these in M5):
- It searches only ±60 m around the last progress, in 3D, so it stays on the right level at bridges.
- More than 35 m from the centreline makes it *lost*: progress freezes. It re-acquires only where the change in progress (either way) is ≤ the distance driven since, plus 40 m. Cutting across the infield gains nothing, and this replaces discrete checkpoints.
- `RaceDistance` runs from the start line (negative on the grid). The line and 2 sector boundaries fire once each with an interpolated time; backing over the line doesn't count again.
- `WrongWay` = velocity against the race direction.

**Time trial** (`Race/TimeTrial`, in `TrackLab`). Pick a start (or not), press **Enter** to drive from pole; **Esc** goes back to the lab.
- The clock starts at the first line crossing. The HUD shows last/best lap and sector deltas to the best lap.
- A lap is invalidated by track limits (car centre > half width + 1 m, i.e. all four wheels off), getting lost, or a reset.
- Reset puts the car on the centreline at the current progress, facing the race direction. It happens on **R**, or automatically when flipped for 1.5 s, stuck with throttle for 3 s, or fallen below −30 m.
- **Backspace** goes back to the grid; **P** toggles the autopilot.
- The HUD is OnGUI, a placeholder until M6.

**Autopilot** (`Race/CarAutopilot`, dev tool and the seed of possible future bots): pure-pursuit steering toward a point 8 m + 0.35 s·v ahead. Its target speed is the slowest corner within braking reach, using grip with downforce at 80 % of the theoretical limit.

## 11. M4 implementation notes & decisions
**Everything happens in the Floor scene.** The offline band toy still runs when not connected; a menu (top left) hosts or joins. Netcode scene management is **off**: the floor and the race track are built locally from synced data, so there is no scene to sync. M5 can revisit this if the race moves to its own scene.

**Sessions** (`Net/SessionService`, on the `Net` object in Floor). It creates the `NetworkManager` + `UnityTransport` at runtime and registers `Prefabs/NetGame.prefab` and `Prefabs/NetworkBand.prefab`.
- *Online:* Multiplayer Services session over Relay (private, max 8), with anonymous sign-in. The host gets a 6-letter join code (Copy button in the lobby).
- *LAN / same PC:* direct UDP on port 7777, no Unity services. This is the quick way to test.
- Each process signs in with its own auth profile (`p<pid>`, or `-rbr-profile`). Otherwise two instances on one PC are the same anonymous player and Relay rejects the second. This means a new anonymous player each launch; give real players a stable profile later.
- Command line for testing: `-rbr-name N`, `-rbr-host`, `-rbr-join CODE`, `-rbr-host-direct`, `-rbr-join-direct IP`, `-rbr-port P`, and `-rbr-autoplay` (a bot plays this client's band, votes for a random eligible band, and picks the longest straight if it wins).
- Leaving, or the host going away, shuts down the NetworkManager and switches the floor back to the offline toy.

**Round flow** (`Net/GamePhaseManager`, host-authoritative, on the NetGame object the host spawns):
- Phases: Lobby → ThrowTug (40 s) → Vote (20 s) → StartPick (15 s) → Transition (6 s, M5 placeholder) → Lobby. The timer is a server-time end stamp. Throw/tug is 40 s rather than ~30 s, because three tugs that each have to settle, plus rethrows, didn't fit in 30.
- Lobby: players can warm up with their band. The host has *Start round*, *+ Bot / − Bot* (host-owned bot bands, max 8 bands; a joining player replaces a bot when full), and *Allow voting for your own band*.
- ThrowTug ends early once every band has submitted. When time runs out, each owner submits whatever is on the mat (`BandController.ForceFinish`: a band still in the hand, in the air or off the mat has no candidate). Shapes are accepted for 1.5 s into the vote.
- Host sanity checks on a candidate: 64 points, perimeter 0.7–1.4× the rest length, all points on the mat.
- Vote: no candidates → new round. Reroll wins → new round. The host generates the winning track first. If it has no valid start in either direction it says so and starts a new round; an invalid report is only logged.
- StartPick: a bot winner (or a winner who left) gets the longest straight after 2.5 s. A timeout does the same. The direction is always clockwise (`StartGrid.ClockwiseIsReversed`), decided on the host; a client only sends a distance. The host snaps a client's confirmed start to the nearest valid spot again.

**Bands** (`Net/NetworkBand`, one per player plus bots, owned by the player; the host owns bots):
- The owner simulates; everyone else sees a puppet (`BandController.MakeRemote`). The puppet isn't stepped; it eases toward the latest snapshot and snaps on jumps over 20 cm.
- Positions are quantised to 0.1 mm in shorts, 64 × 6 bytes = 384 B. They go out unreliable at 20 Hz while the band moves or is in the hand, and as a reliable keyframe on every state change and every 2 s at rest (so late joiners catch up). Stale unreliable packets are dropped by sequence number.
- State and tugs left are owner-written NetworkVariables. Name, colour index and bot flag are server-written, set in `OnNetworkSpawn` from `init*` fields (writing NetworkVariables before spawn logs warnings).
- `BandToyManager` stays the floor's band registry. In net mode it starts empty and the network bands create their `BandController`s through `CreateBand`. Offline debug keys (Tab, B, R, Space) only work offline.

**Votes** (`Net/VoteManager`): a `NetworkList` of (voter client id, target). Votes can be changed until the phase ends. The vote ends early once every connected player has voted. `VoteManager.Tally` is pure and tested: most votes wins, ties are broken at random among the tied, no votes picks a random candidate.

**Start pick on the band** (`Net/PhaseView`, client side):
- Every client generates the track from the winning shape, which the host sends as exact floats. The generator is deterministic, so the host and the client logged identical reports.
- The track is **not drawn** (see 3.5). `Net/BandStartPick` maps the hovered point on the band to the track (`TrackLayout.BandToTrack` → nearest distance), snaps it with `StartGrid.NearestValid` in the clockwise direction, and maps the snapped track point back onto the band polyline. There it draws a start line plus an arrow pointing the race direction along the band (green = exact, orange = snapped, white = confirmed). Only the winning band stays visible.
- A first version drew the road and kerbs scaled down over the band, with TrackLab's `StartPointPicker` in a scaled space. It was dropped after feedback; `StartPointPicker` is TrackLab-only again (its sweep/flip direction stays there as a dev tool).
- The winner streams their hover at 20 Hz (unreliable) so others see the marker move. The confirmed start shows white for everyone.
- *Message order:* the phase change, the winner id and the shape RPC can arrive in any order on a client. The pick setup is retried every frame during StartPick until all three are there; trying only once was a real bug found in the two-instance test.
- Camera: the vote frames the whole mat; the start pick frames the winning band (`FloorCameraController.FrameOverride`). The throw/tug HUD hides during vote and pick (`BandToyUI.HudHidden`).

**UI** (`UI/LobbyUI` + `LobbyUI.uss`, a second UIDocument on the HUD panel): menu, lobby, phase banner with timer, and vote cards (live band drawing, vote count, your vote highlighted, your own card disabled unless allowed, plus a Reroll card). The look is a placeholder until M6.

**Testing two instances.** Build `Builds/Win/` from the Editor (Development). Run the Editor as host (*Host LAN* or *Host online*), then start `RubberbandRacing.exe -rbr-join-direct 127.0.0.1 -rbr-autoplay` (or `-rbr-join CODE`). Windows Firewall asks about the build the first time; loopback works either way.

**Known gaps / later:**
- A client that joins mid-StartPick misses the winner shape.
- Bandwidth is unoptimised: a host relaying 8 moving bands sends ~0.4 MB/s, but only while bands move.
- No host migration. No kick or ready-check.
- Votes are cast only on the cards, not by clicking bands on the mat.


## 12. M5 implementation notes & decisions
**Phases.** Transition is now the dive (6.5 s); then Racing (start lights + race) → Results (15 s) → Lobby. `GamePhaseManager.PhaseStart` (server time) lets every client play the dive on the same clock. The host sets the race length in the lobby (*Laps* button: 1/2/3/5/10, default 3).

**Shared track** (`Race/RaceTrack`). The winning shape is generated once per client and cached, so the host's server code and its own view share one copy. `RaceTrack.Current` is the round's track. It also maps band ↔ track space (`BandToTrack` / `TrackToBand`, uniform scale about the band centroid).

**Race world** (`Track/TrackWorld`). It holds the road (with its MeshCollider), kerbs, the start line and a 120 km grass box. It is built hidden as soon as the winner is known (during the start pick), so the dive doesn't hitch. Its colliders work while it's hidden, so cars can sit on the grid before the swap. Everything stays in the Floor scene: the floor world (mat, wooden floor, bands, fingers) and the track world overlap near the origin, and only one of them renders at a time.

**Dive** (`Camera/ScaleSwapTransition`, driven by `Race/RaceView`).
- One camera path in track space, from the tabletop shot to the chase-cam pose behind the local car. The look point moves early, the view direction turns late, and the distance to the look point shrinks exponentially (log-lerp), so it reads as one continuous dive.
- Before the swap the path is drawn in the floor world: the pose is mapped back to band scale, with clip planes scaled to match. Meanwhile the band morphs into the track centreline ribbon: shape, width (4.5 mm → track width / scale) and colour (band → asphalt). The two loops are matched by arc length from the start point, in whichever direction fits better. Grass spreads over the floor from the start point as an exponentially growing disc.
- **Swap at 2.7 s** (camera ≈ 200 m up at track scale): the floor hides and the track world and cars show. The image is the same, except that kerbs appear. That was confirmed frame by frame.
- At the end of the dive the chase cam (`CarCamera`) takes over, with the same pose and FOV.
- The mat's felt texture doesn't morph; the grass disc covers it. A shader-based morph is left for M6.
- **Morph correspondence (fixed in M6).** The first version paired band and track points by arc length from the start point. Bands with loops broke that: untangling reverses whole stretches (2-opt), and tiny loops are widened to the minimum corner radius. Loops crumpled into spikes or flattened into lines mid-morph, then reappeared elsewhere. Now the generator tags every work point with its band arc position (`TrackGenResult.bandParams`). The tag is permuted with the points through 2-opt and carried over to the samples. Each sample morphs from the exact band point it came from, so loops grow out of their own spot. The arc-length pairing remains only as a fallback. Tested by `BandParams_FollowPointsThroughUntangling`. On real throws with 3–6 crossings, samples stay within ~1 % of the band length of their source.
- Known: the ribbon is lifted 0.5 mm in band space (= ~7.5 m at track scale) to win the depth test over the mat. That shifts it slightly toward the camera, so at the swap the outer parts of the frame jump by up to ~1 % (a few pixels).

**Cars** (`Net/NetworkCar`, `Prefabs/NetworkCar.prefab` = Car prefab variant + `NetworkObject`).
- The host spawns one per band on the grid in random order. Players own theirs; the host owns the bot cars. Body colour = band colour.
- The owner simulates the car with zero input until lights out, then runs player input or `CarAutopilot` (bots, `-rbr-autoplay`, and after the finish).
- The owner streams pose + velocity at 30 Hz (unreliable), stamped with `LocalTime`. Proxies are kinematic and Hermite-interpolated 0.12 s behind `ServerTime`, extrapolating up to 0.3 s.
- Resets (R, or automatically when flipped/stuck/fallen) bump a counter, so proxies snap instead of sweeping across the jump.
- Car-to-car contact: your dynamic car hits kinematic proxies (one-sided). No ghost toggle yet.

**Race logic** (`Race/RaceManager` on NetGame, host).
- Lights: the first light 1 s into Racing, then one every 0.9 s, then a random 0.4–1.8 s hold before lights out.
- Each car has a server `LapTracker`. For host-owned cars it is the owner's tracker; for remote cars it is fed from their snapshots with the snapshot timestamps, so finish times don't depend on latency.
- A line crossing past the lap count is a finish (race time since lights out). Ranking (`RaceStandings.Rank`, pure + tested): finishers by time, then by race distance.
- The race ends when everyone has finished, 45 s after the winner, or at a safety cap of 240 s per lap.

**HUD** (`UI/RaceHUD`, OnGUI placeholder): start lights, position, lap, race clock, standings with gaps, speed/gear, own lap times, wrong way, name tags, results table. Tab spectates the next car; Esc goes back to your own.

**Known gaps / later:**
- Players who join during a race only see the floor until the next round.
- No host checks on owner-reported car movement yet (speed, teleports).
- The other cars' wheels don't turn or steer on proxies.
- Ties on progress before the start are broken by object id (the grid order isn't used).


## 13. M6 polish plan
The goal is for the game to look and sound properly good, not like a prototype. **Two worlds, two looks** (decided 2026-12-04):
- **The circuit:** a clean, bright **arcade-stadium racer** look, in the spirit of Trackmania (our own original assets and designs; nothing copied from it).
- **The throw:** a **child's bedroom / play area**. The band is flicked onto a play rug among toys, and the dive goes from the rug down into the stadium.

The order puts the "look foundation" (sky, light, post) before content, because every later asset is judged under that light. Each chunk ends with before/after screenshots from a fixed set of camera shots (grid, a fast corner, a bridge, the dive at 2 s, the floor during a throw).

### Ground rules for assets
- **Folders:** `Assets/_Game/Art/{Sky,Terrain,Foliage,Trackside,Car,Floor,VFX}` and `Assets/_Game/Audio/{Engine,Tyres,Ambience,UI,Music}`. Third-party packs stay in their own folders until we curate them into `_Game`.
- **Licences:** prefer CC0 (Poly Haven HDRIs/textures/models, ambientCG textures, Kenney and Quaternius models). Then Unity Asset Store packs with the standard licence. Sounds from Freesound only if CC0/CC-BY (credit it). Every asset gets a line in `Docs/AssetCredits.md` (source, licence, author).
- **No real brands:** no F1 team liveries, sponsor logos, real circuit names or real car designs. Billboards carry made-up brands.
- **Dive check tool (use it):** every chunk that touches what the dive shows (sky, terrain, foliage, dressing, car, the bedroom, the swap or swell) ends with a run of `Tools/divecheck.sh` and a look at its sheets, next to the fixed camera shots. See *Dive check* in section 14.
- **Performance budget:** 60 fps at 1080p on a mid-range PC (GTX 1660 / RX 6600 class) with 8 cars on track. Measured at the end of every chunk; fixed properly in M6l.
- **Art direction (decided):**
  - **Circuit = arcade stadium.** Bright and readable at 300 km/h. Big open sky with a strong sun, crisp shadows, saturated but clean colours, smooth simple surfaces (glossy asphalt, painted concrete, plastic-like barriers) rather than gritty realism. Bold graphic track furniture: coloured kerbs and road borders, big arrow/chevron boards on corners, start/finish and sector arches, banners and flags, large modern grandstands. Punchy post-processing (bloom, contrast, slight saturation), and speed effects that sell velocity. Assets are stylised-clean (simple forms with good materials), not low-poly and not photoreal.
  - **Floor = child's bedroom.** A warm, sunny kid's room seen at toy scale: a play rug (a road-map or colourful patterned rug) as the throw area, a wooden floor around it, toys scattered at the edges (building blocks, toy cars, a ball, crayons, a plush toy, a toy box), the edge of a bed and a window with daylight. It should read instantly as "a kid playing on the floor", cosy and soft (warm light, a little depth of field), so the cut to the clean stadium is a fun contrast.

### M6b Audio pass (rework of M6a's sound)
- **Engine:** replace the synthesised V10 whine. It sits too high (a 750 Hz firing note pitched up to 1.4×) and sounds thin.
  - Preferred: **recorded loops** at several rpm points (e.g. 4 on-load + 4 off-load, 3–12k rpm) crossfaded by rpm, with only a small pitch shift inside each band. This is the standard approach for racing games. Source: a licensed engine sound pack (Asset Store) or CC0/CC-BY recordings.
  - Fallback: re-voice the synth lower and rounder. Modern V6 turbo hybrid character: half the firing frequency, strong low harmonics, a high band filtered off, a turbo whistle as a separate quiet layer.
  - Two perspectives: **own car** (low-passed, more intake/turbo, less exhaust, louder and "inside") and **other cars** (exhaust-heavy, with distance filtering).
  - Gear shifts: a short ignition cut (volume dip + crackle) on every upshift. Downshifts blip.
- **Mixer** (`Audio/Main.mixer`): groups Master → {Engines, Tyres, Impacts, Ambience, UI, Music}. Snapshots: *Floor* (room tone, band sounds up), *Dive* (engines fade in from silence through the swap), *Race*, *Results* (engines ducked, music up). Volume sliders in a settings menu.
- **Engines of others:** voice limit (the nearest 4 at full quality, the rest on a cheaper single loop). A low-pass by distance on top of the log rolloff, so far cars sound far.
- **Tyres:** squeal from recorded loops (two layers: scrub and full slide). Kerb rumble when a wheel is on a kerb (needs kerb detection in `CarFeel`). Gravel crunch distinct from grass. Wheelspin layer at launch.
- **Impacts:** car–car and car–barrier hits by impulse (light thud / heavy crunch), scrapes while sliding along a barrier.
- **Race ambience:** stadium crowd near the grandstands (3D, placed in M6i) that cheers on overtakes and at the finish, PA/announcer-style stings (non-verbal), wind and birds far from the stands. **Start sequence:** a beep per red light, a low "lights out" tone, a crowd swell.
- **Bedroom:** room tone, birds outside the window, the band's sounds re-voiced (creak, snap, tap on the rug), toy clatter when the band hits a toy.
- **Music:** a playful lobby/menu track (bedroom), an upbeat arcade track for the race (toggle) and a results sting.
- **UI sounds:** hover, click, vote cast, countdown ticks, position gained/lost (subtle).

### M6c Elevation: hills, crests and dips
A completely flat track is boring (decided 2026-12-04). Tracks get real height changes: uphill and downhill straights, crests you go light over, compressions at the bottom of dips, downhill braking zones into hairpins. It is still fully deterministic from the band.
- **Where the heights come from.** The band has no height of its own, so heights come from a **smooth height field under the band's footprint**, seeded from a hash of the winning shape. Every client generates the same field from the same points, so nothing extra is synced (`TrackLayout` already carries height). The field is a few octaves of smooth noise with long wavelengths (≥ ~600 m at track scale), sampled along the centreline. A per-track "hilliness" (also from the seed) gives variety from gently rolling to properly hilly (about 10–50 m of total relief).
  - **Theme tie-in (with M6l, the bedroom):** the same field can become **bumps and wrinkles in the play rug** (a few mm, × ~15,000 = tens of metres). The band then physically lies on them during the throw, players can see the hills before the vote, and the dive matches exactly. The PoC uses the field only in the track generator; the rug and band sim adopt it in M6l.
- **Shaping rules** (a new pure step in `TrackGenerator`, replacing today's bridge-only heights step 5):
  - Smooth along the lap: no height features shorter than ~150–200 m.
  - **Grade ≤ ~10 %** (the validator allows 12 %).
  - **Crest radius** large enough that the car stays planted at the speed it will be doing there: v²/R ≤ ~0.6–0.7 g. Speed comes from a curvature-based speed estimate along the lap (like the autopilot's). Tight crests are allowed only where the car is slow. One deliberate "light" crest per track may be fun, but cars must never take off.
  - **Compressions** (dips) can be tighter than crests, ~250 m radius and up.
  - **Bridges become height constraints.** At each crossing the upper pass must be ≥ 8 m above the lower one. The profile is solved with those constraints (an iterative constrained relaxation of the heights), so hills can carry a crossing naturally instead of a lone ramp-up/ramp-down. The current flat-top + 160 m ramps remain the fallback.
  - **Start grid:** the grid needs flat ground (`StartGrid` allows ≤ 1.5 m height change over 240 m). After shaping, if fewer than ~2 valid start stretches remain, flatten the longest straight (like the start-straight step does for curvature).
  - **Nearby sections at different heights** need embankments or retaining walls between them. Terrain (M6g) builds the slopes; dressing (M6i) builds the walls.
  - **Optional banking** in long corners (camber up to ~6–8°): the road mesh, collider and kerbs tilt about the centreline. Try it once the hills work.
- **Driving and camera:** check the car on crests and in compressions (suspension travel, bottoming out, downforce). Check the autopilot's speed plan on downhill braking zones and blind crests. The chase cam must follow pitch smoothly, so it doesn't stare into a hill or the sky.
- **The dive:** the floor is flat and the track now isn't. PoC: the road and ground are flat at the swap and **swell up into their hills over ~1 s right after it**, while the cars sit on the flat grid. That finishes long before the lights. Final (M6l): the band already lies on the rug bumps, so the morph matches exactly.
- **Tools:** a height profile graph and grade/crest-radius gizmos in TrackLab. Validator rules for grade, crest radius (against the speed estimate) and bridge clearance.
- **Tests (EditMode):** deterministic heights from the same shape; grade and crest limits hold on all saved throws; bridge clearance ≥ 8 m; a valid start exists; seeds give meaningfully different relief.
- **Done when:** all saved throws give tracks with clearly visible relief (most ≥ 15 m), the autopilot laps them with no resets and no airborne wheels, the dive into a hilly track has no visible pop, and a time trial feels better than on the flat version.

### M6d HUD, minimap and results (UI Toolkit)
Replaces the OnGUI `RaceHUD` and the time trial HUD.
- **Style:** the race HUD is bold arcade-racer style (big italic numbers, clean panels, high contrast, quick animated transitions). The lobby, throw and vote screens take the bedroom theme (playful: paper/sticker/crayon touches, rounded shapes), so the UI follows the two worlds.
- **Layout:** position + lap (top left), standings tower with gaps and colour chips (left), speed/gear/rpm bar (bottom centre or bottom right), lap/sector times with deltas (top right), start lights as a proper gantry graphic.
- **Minimap:** the track polyline drawn with Painter2D (like the band tiles), car dots in band colours, the start line, your car highlighted. Option: draw the track *as the original band* in rubber colour, which ties back to the theme.
- **Results:** podium order, times/gaps, best lap, a "back to lobby" timer. Later: replay the dive in reverse (track shrinks back into the band).
- **Lobby/menu:** a real look (fonts, panels, colours) for the screens that are placeholders since M4. A settings menu (audio, graphics quality, controls).
- **Fonts:** one display font for numbers/titles and one UI font (both free licences, listed in the credits file).

### M6e Look foundation: sky, lighting, post-processing (circuit)
- 2–3 mood shots first (grid, a fast corner, wide stadium shot) to lock the look before content.
- **Sky:** a bright clear or fair-weather sky: a CC0 HDRI (Poly Haven) or a stylised gradient sky + soft cloud layer shader, whichever reads cleaner. It is also the ambient light source.
- **Sun:** one strong directional light, fairly high, slightly warm; crisp shadows (cascades tuned for the chase cam: sharp to ~80 m, out to ~600 m).
- **Ambient:** skybox ambient + one realtime reflection probe rendered once after the track world is built (tracks are generated, so nothing is baked). Glossy surfaces need the reflections.
- **Post-processing** (URP Volume): Neutral/ACES tonemapping with a contrasty curve, bloom on highlights and lights, saturation up a little, **speed effects** (subtle radial motion blur and FOV kick at high speed, plus speed lines/particles near the camera), light vignette. SSAO for contact shadows.
- **Atmosphere:** light haze toward the horizon so the circuit edge and terrain fade cleanly.

### M6f Track surface and materials
- **Asphalt:** smooth, slightly glossy dark asphalt with a fine tiling texture (no heavy cracks), and a subtle darker racing line from the autopilot's line.
- **Road borders:** a bold painted border along both edges (white line + a coloured strip), and **kerbs** as raised, glossy, high-contrast blocks (red/white, or a team-colour variant per track) on every corner apex and exit.
- **Markings:** start/finish line, grid boxes, sector lines, big painted arrows on the road before tricky corners.
- **Run-off:** clean coloured run-off areas (painted tarmac or bright gravel) on the outside of fast corners. Gravel slows the car (physics surface type) and throws dust.
- **Bridges:** chunky clean bridge structures (deck, pillars, side barriers) instead of skirts, so loops/crossings in the band become a feature.

### M6g Terrain
- **A stadium park:** mostly flat, well-kept bright grass around the circuit (stadium feel), rising into soft rolling hills at a distance so the horizon is never empty. About 8 × 8 km centred on the track, plus a low-detail ring beyond.
- **Generated from the track**, deterministic (every client builds the same one). Flat and exactly at road height under the road, run-off and stands.
- **Implementation:** Unity Terrain (heightmap + splatmap) built during the start pick. Fallback if too slow: our own chunked mesh with LODs.
- **Surfaces:** a clean lawn grass (with subtle mowing stripes near the track) and a slightly different grass further out, sand/gravel at run-offs, a few paths. Stylised-clean textures, not muddy.
- The ground collider is the terrain collider. Off-track physics keeps "not the road = grass", plus gravel.

### M6h Foliage
- **Trees:** 2–4 stylised-clean species (rounded broadleaf, tall conical pines) with LODs and impostors. Placed in clusters and tree lines outside the stadium zone (> 80 m from the centreline), never in sight lines.
- **Small greenery:** bushes and hedges around stands and buildings, low grass tufts and flowers in the outer areas (instanced, faded out at ~150 m, wind sway in the shader). Keep the area near the track clean, like a stadium.
- **Rendering:** GPU instancing / GPU Resident Drawer, LOD cross-fade, a per-shot budget.
- Placement is deterministic from the track seed.
- **The dive:** after the swap, trees grow in a wave outward from the start point (it matches the spreading grass), so they never pop.

### M6i Trackside dressing (stadium)
- **Barriers:** clean, chunky barriers along the track edge: concrete walls with coloured caps, plastic/foam blocks at corners, fencing in front of stands. Instanced segments along the spline, with colliders (cars bounce off; sparks on scrapes).
- **Corner signs:** big arrow/chevron boards on the outside of corners, sized and coloured by corner severity, so the track reads at speed.
- **Arches:** a start/finish arch with the start lights on it (the HUD lights mirror it), and sector arches that light up as you pass (they also give the HUD's sector timing a physical moment).
- **Stadium:** large modern grandstands along the main straight and the best corners, light towers, big screens showing the race (render texture), flags, banners and inflatable structures with made-up brands. Crowds as cheap animated instances.
- **Placement rules** from the track data (corner severity, approach speed, straights), deterministic from the seed; nothing on the road, run-off or sight lines.

### M6j Car model
- An original, **chunky arcade open-wheel racer** (not a copy of any real or game car): big wheels, clean surfaces, glossy paint. Either an Asset Store/CC0 model adapted, or made in Blender. Separate wheel pivots (as today), a driver helmet, LODs.
- **Livery:** the band colour as the main colour, a dark secondary, a number and the player name as decals.
- **Proxies:** wheels turn and steer on network cars too (estimated from `CarFeel`), suspension movement.
- **VFX:** stylised tyre smoke (soft flipbook), sparks on hits and kerbs, dust on gravel/grass, glowing brake discs, exhaust flame pops on downshifts, speed trails at very high speed.

### M6k The child's bedroom (floor scene) and the dive
- **The room:** a kid's bedroom built around the throw area at real scale: wooden floor, the **play rug** (the 2.4 × 3 m mat becomes a colourful kid's rug; a road-map rug is a nice wink at the game), bed edge, toy box, shelf, a window with sunlight and soft shadows, wallpaper or painted walls, a few posters/drawings (original art).
- **Toys** as set dressing and backdrop at the rug's edges: wooden building blocks, toy cars, a ball, crayons, a plush animal, a toy train track. They stay off the throw area (or later become obstacles the band can land on: a possible future idea).
- **Lighting and post:** warm indoor light from the window plus a soft room light, gentle depth of field (toy/tilt-shift feel), soft bloom. Its own Volume profile, separate from the circuit's.
- **The band:** a glossy coloured rubber material with better thickness and roll in bends (left over from M1), a contact shadow on the rug.
- **Hands/fingers:** a friendly stylised hand (a kid's hand fits the theme).
- **Audio:** room tone, distant household sounds, a kid-like playful music track in the lobby (ties into M6b).
- **The dive:** a real material morph from the start point outward (rug → stadium grass, band rubber → asphalt) instead of the grass disc; the room fades into the sky; trees grow in after the swap; a whoosh in the audio; fix the ~1 % ribbon-lift pop at the swap.
- **Results → lobby:** optionally the reverse (pull back out of the track into the band on the rug) so the loop feels closed.

### M6l Performance and quality settings
- Quality presets (Low/Medium/High/Ultra): shadow distance/cascades, foliage density and draw distance, SSAO, post effects, render scale.
- Profile the worst shot (grid start with 8 cars, near grandstands, dense trees) with the Profiler and Frame Debugger; fix the top items.
- Generation cost: the track, terrain, foliage and dressing must all be built during the start pick (≤ 15 s, ideally < 3 s) without a frame hitch. Spread the work over frames or a background thread.
- Final build check on a mid-range PC and a laptop.

## 14. M6 implementation notes & decisions
**M6a: car audio and tyre effects** (`Scripts/Vehicle/`, all three on `Car.prefab`, so `NetworkCar.prefab` inherits them):
- `CarFeel` gives the telemetry the audio and effects use. It works the same on a simulated car and on a network proxy (whose `CarController` is disabled). Proxy velocity and angular velocity come from finite differences of the body pose. Each wheel does its own ground raycast. A proxy's throttle is estimated from acceleration against drag. Its front wheels borrow the rear slip angle, because the steer angle isn't sent.
  - Slip is 0..1 from the slip angle (5.5° → 12°; peak grip is 5–8°), plus launch wheelspin on the rear (throttle below 80 km/h), which also revs the engine.
  - The car is very planted: a full-lock flick at 104 km/h only reaches ~9°. So squeal and marks mostly come from real slides, launches and spins. That is fine for an F1 car.
  - `Visible` is off while the car is hidden before the dive swap (`NetworkCar.SetVisible`).
- The gearbox moved to `CarSpec.GearFor`, so proxies get gear and rpm from their speed.
- `CarAudio` synthesises everything at startup (no assets yet). The engine is a V10 (pulse train at 9000 rpm with per-cylinder variation and two exhaust resonances) in two 1 s loops: on-load, and off-load with overrun pops. They are crossfaded by load and pitched by rpm. There are also tyre squeal, grass rumble and wind loops. Every layer is 3D (log rolloff, min 12 m, Doppler 0.6), so other cars pass by naturally. Recorded samples can replace the synth later without changing the interface.
- `CarEffects`: one world-space particle system per car, with particles emitted by hand at each wheel: white smoke on tarmac above slip 0.35, brown dust on grass. Skid marks go into `Skidmarks`, one shared dynamic mesh: a ring buffer of 4096 quads with alpha in vertex colour. It is parented under `TrackWorld.Current`, so it hides and is destroyed with the race world. The time trial clears it on start.
- Materials: `Smoke.mat` and `Skidmark.mat` (URP Particles/Unlit, transparent) and `Textures/SoftDot.png`.
- Proxies now also get `roadSurface`, so their effects can tell tarmac from grass.

**M6b: audio pass** (`Scripts/Audio/`, `CarAudio` rewritten). Everything is still synthesised at startup, because the preferred recorded engine pack needs a purchase/licence decision. The players of the sounds don't care where a clip comes from, so recordings can replace any generator later.
- **Engine** (`EngineSynth`, pure): a turbo-hybrid V6 instead of the V10 whine. A train of firing impulses (3 per revolution) with bank, cylinder and per-stroke strength variation. That puts energy at half and crank orders, well below the firing note, which gives a low growl. The pulses ring through fixed exhaust resonances (120/380/950 Hz) and a 24 dB/oct low-pass at 1.5 kHz. Loops at **5000/7500/10000/12500 rpm**, on-load and off-load (with overrun pops), each a whole number of engine cycles long, so they loop seamlessly. At runtime they are crossfaded by rpm (equal power) and load, and pitched only by ~0.8–1.1 (× `enginePitch` 0.92). Level is set by RMS with a tanh soft clip, so pops can't dominate. Test: the spectral centroid at 10k rpm is < 900 Hz (the V10 sat far higher).
- **Engine events:** an ignition cut on upshift (90 ms dip + crackle), a blip on downshift (+1800 rpm for 0.14 s, sometimes a crackle), a turbo whistle that builds with load at high rpm, and a blow-off hiss when lifting from boost.
- **Feedback after the first listen: "better, but a high squeal hidden in there".** The cause was the turbo whistle: pure 3.2/4.8 kHz sines (75 % of its energy above 2.5 kHz), pitched up to ~1.2 and audible on almost every lap, since boost is high whenever you're on throttle at high revs. The engine loops themselves are 2–3 % above 2.5 kHz. The turbo is now airy noise band-passed around 1.4 kHz with only a faint tone (15 % above 2.5 kHz), at 0.05 volume instead of 0.12 × 1.6. Pitch is 0.85–1.1, and the own-car low-pass is 4 kHz instead of 5. A test keeps the constant layers dark.
- **Feedback: "a constant weird sound like something rubbing on a carpet".** That was the wind loop: band-passed noise only 1 s long (the pattern repeats every second) with a 2 Hz swell (a back-and-forth rub). It played on your own car whenever it moved (~0.2 volume) and as the constant outdoor bed at the circuit. Now every noise bed (`Sfx.NoiseBed`) is a long loop (wind 6 s, outdoor breeze 8 s, room tone 6 s), darker (24 dB/oct low-pass at 900/450/250 Hz) and with slow, irregular gusts instead of a rhythmic swell. Levels are lower too: car wind 0.15 (was 0.3) with less pitch sweep, outdoor 0.06 (was 0.12), room tone 0.1 (was 0.18). A test checks that the beds are long, dark and seamless.
- **Perspectives:** the car the chase cam follows ("own") is low-passed at 5 kHz, half 2D, louder turbo, with wind and no Doppler. Other cars are fully 3D, with a distance low-pass (22 kHz at ≤ 25 m → 1.5 kHz at 700 m, log scale) on top of the log rolloff. **Voice limit:** the nearest 4 other cars get every layer; the rest play one engine loop and no tyres. Real voices raised from 32 to 64 (`ProjectSettings/AudioManager.asset`).
- **Tyres:** scrub (slip > 0) and squeal (slip > 0.4) layers, a launch-wheelspin layer (`CarFeel.Wheelspin`), grass rumble, and **kerb rumble**. Kerbs are render-only (no collider, so grip is unchanged), so `Track/KerbMap` (pure, tested) answers "on a kerb?" from the same kerbed segments as the kerb mesh, using a 25 m grid and a height check for bridges. `CarFeel` sets `Wheel.onKerb` per wheel. Gravel waits for a gravel surface (M6f).
- **Impacts:** `OnCollisionEnter` → Δv = impulse / mass: thud (0.8–4 m/s) or crunch (> 4). Ground contacts (the road, or upward normals with no rigidbody) need 3 m/s more, so only hard landings sound. A scrape loop plays while sliding along a wall or car (`OnCollisionStay`). Barriers come in M6i.
- **Mixer** (`Audio/Mix`): **a mixer in code, not an `AudioMixer` asset**. Unity has no public API to build mixer assets from code, and every source here is created at runtime anyway. Buses: Engines, Tyres, Impacts, Band, Room, Outdoor, UI, Music. Level = master × player volume (PlayerPrefs, API ready for the M6d settings menu) × snapshot. Snapshots blend linearly: *Floor* (room + band, no cars), *Dive* (4 s blend: engines rise from silence through the swap, room fades out, outdoor in), *Race*, *Results* (engines 35 %, tyres 40 %).
- **AudioDirector** (created automatically at startup, kept across scenes): picks the snapshot from the game phase (offline: band toy = Floor, TrackLab = Race). It plays the **ambience** (bedroom room tone, birds outside the window low-passed at 2.2 kHz; outdoor wind + open-air birds at the circuit). It hooks **UI sounds** onto every UI Toolkit panel (hover/click on any `Button`, no per-screen code), plus vote cast and **countdown ticks** in the last 5 s of throw/vote/start pick. **Race signals:** a beep per red light, a low tone at lights out, position gained/lost chimes (from 2 s after the start, rate-limited) and a finish sting.
- **Band:** `BandAudio` goes through the Band bus; the landing tap is softer and duller (a rug).
- **Not done (needs assets or later chunks):** music (lobby/race/results), the stadium crowd and PA stings (with the grandstands in M6i), toy clatter (toys in M6k), gravel crunch (M6f), volume sliders (M6d settings menu).
- **Verified:** 44 EditMode tests pass (6 new: loop seams, cycle-exact loop length, engine centroid, all generators finite/unclipped, KerbMap corners/straights/bridges, snapshot blending). In TrackLab with the autopilot, the engine crossfades between the 10k/12.5k loops with pitch 0.8–1.1, off-load takes over on lifts, and turbo and wind follow load and speed. A car placed on a kerb reports its right wheels on it.

**M6c: elevation** (`Scripts/Track/`, all pure except `GroundBuilder`/`TrackWorld`).
- **Field** (`HeightField`): three Perlin octaves (1300/750/480 m wavelength), seeded by an FNV hash of the band points (quantised to 0.01 mm), so every client builds the same hills with nothing synced. The seed also picks a *hilliness*: the field is fitted so its range along the centreline is 16–50 m and its mean is 0. It travels in `TrackLayout.field`.
- **Speed estimate** (`SpeedProfile`): corner speed from grip + downforce, braking and power limits, in the race direction (always clockwise, known at generation). Its constants mirror the default `CarSpec` in `TrackGenSettings`.
- **Height solve** (`TrackElevation`, replaces the old bridge-only step 5 on the work points):
  1. Field along the lap, Gaussian-smoothed (σ 40 m).
  2. The start-grid zone (if any) is blended to its mean height over 320 m.
  3. Each bridge whose deck (the upper pass within 27 m of the lower one, not just the crossing point) lacks 8.6 m clearance gets a smooth hump on the upper pass and a dip on the lower one, sized for the grade and crest limits.
  4. Iterative constraint projection (Gauss–Seidel, ≤ 1200 sweeps, alternating direction): bridge clearance; *embankments* (nearby unconnected sections may differ by ≤ 0.5 × the gap between their edges); crest curvature ≤ 0.65 g / v² (reduced by up to 65 % where the corner uses most of the grip, because the inside wheels are light there); dips ≥ 250 m radius; grade ≤ 9 %, halved in tight corners (R ≤ 45 m, full from 200 m) and ≤ 0.2 % in the start zone.
  5. If the checks fail, retry at 60 %, 30 % and 0 % relief; the old flat-top ramps remain the last fallback. `ElevationResult.rejected` says why.
  - Lessons: hard pins (a flat zone re-set every sweep, or deck points pushed one by one) leave kinks the local solver can't smooth over hundreds of metres. Pre-shaping them with smooth blends first and keeping every rule as a projection is what made it converge.
- **Start grid on hills.** Straightening (step 7) now looks at turning only. Afterwards, if fewer than 2 start stretches are valid in the race direction, the generator holds the most level other straight flat (away from bridge decks if possible; one throw's only straight is on a bridge, so the deck itself is levelled) and re-solves. Most tracks end with 1–2 stretches; where the other straights carry bridges only one is possible.
- **Validator:** a crest check (vertical g at the estimated speed, reported above 0.85 g), plus relief, worst crest, tightest dip and the number of start stretches in the report. TrackLab's settings now use 10 m knots like the game (it had 20 m, whose spline overshoot made crests sharper).
- **Ground** (`GroundSurface` pure, `GroundBuilder` meshes): the field away from the road; near it, an inverse-distance blend of nearby road heights (full within 6 m of the edge, back to the field by 140 m), so the nearest section wins where two run close; 0.15 m under the road surface; bridge decks are left out (weight 0 over the lower road, back to 1 within 60 m), so the ground follows the lower road and the deck stands on skirts. Meshes: a 5 m grid over the track + 400 m in 64×64 chunks, a 40 m ring out to ±7 km (flattening to 0 from 4 km), a 6 m skirt on the fine grid's edge against cracks, MeshColliders on all of it. A flat box under the lowest ground fills the horizon. Road skirts now drop from the road edge to the ground wherever the road is ≥ 0.4 m above it (bridge decks, embankment edges).
- **Dive:** until the swap the floor stands for the world flattened at the start line's height, so the band ↔ track camera mapping is offset by it and the morph ribbon is flat. After the swap `TrackWorld.SetSwell` scales the world root's Y about that height from ~0 to 1 over 1.1 s (the cars sit on the level grid, which barely moves); the horizon box is hidden until then, or it would cover the squashed world. The dive camera is lifted so it and its view of the look point clear the swelling ground (2.3 m at the camera tapering to 0.3 m at the look point, so the chase-cam handover needs no lift). Swell and lift use mesh scaling, so the M6g Unity Terrain would need another way to swell (Terrain ignores transform scale).
- **Chase cam:** tilts with the car's pitch (80 %, 0.25 s lag) and follows height with only 0.06 s lag, so it looks up hills and over crests.
- **Fall reset** is 30 m below the track's lowest point (was y < −30).
- **Tools:** TrackLab builds the hilly ground, draws a height profile (grade-coloured, crest issues in red; H toggles) and colours the centreline gizmo by grade. `TimeTrial` counts air time (a wheel off the ground above 15 m/s) and where it happened.
- **Verified:** 53 EditMode tests (7 new: determinism, saved throws within relief/grade/crest limits with most ≥ 15 m, bridge clearance on hills, seeds give different relief, hills off = flat, ground under the road and equal to the field far away, speed profile). Autopilot laps on all 8 throws: 59–86 s, 0 resets, no wheel lift on 7; one (Bruno_1, untangled twice) lifts a wheel for 0.09 s per lap in one hairpin where the solver leaves the grade slightly over target. Full loop in the Floor scene (host + 2 bots, autoplay): flat at the swap, hills swell in, camera stays clear, race on the road.
- **Not done / later:** banking (optional in the plan); embankment *slopes* and retaining-wall art (skirts are plain vertical walls for now; M6g/M6i); the race world build takes ~0.5 s during the start pick (M6l); at ±7 km the ground ring ends in a step down to the horizon box (M6g); the rug bumps that would let players see the hills before the vote (M6k).

**M6d: HUD, minimap and results** (`Scripts/UI/`, `Scripts/UI/Hud/`, `Race/LapTiming.cs`).
- **Fonts** (`Art/UI/Fonts/`, OFL, listed in `Docs/AssetCredits.md`): **Titillium Web** (Bold/Bold Italic) for the race HUD's italic numbers, **Titan One** for the bedroom screens' sticker titles and toy buttons. Set in USS with `-unity-font-definition` on the TTF files directly.
- **`RaceHudView`** builds the HUD tree in code, styled by `RaceHud.uss` (dark clean panels, yellow accent, big italic numbers). It only shows what it is given and takes no pointer input. Two drivers feed it: **`RaceHUD`** (online, on `Net` in Floor) and **`TimeTrialHUD`** (on `TrackLab`). Each creates its own `UIDocument` on `HudPanelSettings` at runtime.
  - Top left: position with ordinal (flashes green/red when it changes), lap + race clock, standings tower (colour chip, gap in metres or laps, finishers' times, your row highlighted).
  - Top right: current lap, three sector cells (green/amber against the best lap's sector, the running one underlined), last and best.
  - Bottom right: speed, gear (turns red at the redline) and an rpm arc of segments drawn with Painter2D. Spectated proxies get gear/rpm from `CarSpec.GearFor`.
  - Bottom left: **minimap** drawn like the band it came from (thick rubber stroke in the winning band's colour with a dark outline), start line, a dot per car in its colour (the followed one bigger with a white ring). Only the dots repaint every frame.
  - Centre: a start-light gantry (5 pods × 2 lamps), GO!, WRONG WAY, toasts (lap times, sector deltas, resets) and a big FINISHED P# message. Name tags over other cars via `RuntimePanelUtils.CameraTransformWorldToPanel`, faded with distance.
  - **Results:** a card with rows sliding in one by one, podium colours, time/gap and each driver's best lap (`NetworkCar.BestLapNet`, an owner-written variable), plus the back-to-lobby countdown.
- **`LapTiming`** (pure) replaces the separate lap/sector bookkeeping in `TimeTrial` and `NetworkCar`: splits, last/best lap, the best lap's splits, invalid laps, and change events that the HUDs turn into toasts.
- **Number formatting** is culture-invariant (`HudFormat`): a Norwegian locale showed "0:18,403".
- **Bedroom theme** (`LobbyUI.uss`, `BandToyUI.uss`): cream paper panels with ink borders and a thicker bottom edge, chunky rounded toy buttons that press down, Titan One titles with an ink drop shadow, the phase banner as a crooked sticker with a round timer badge (red under 5 s), vote cards as slightly rotated polaroids, paper band tiles. Text outlines on Titan One ate the letter fill, so it uses drop shadows instead.
- **Settings** (`SettingsPanel`, from the menu and the lobby): master + 6 grouped volume sliders (through `Mix`), quality level (saved, applied at startup), fullscreen, and the controls. Hidden during the race (the HUD owns the screen then), as is Leave, which overlapped the minimap.
- **Verified:** 58 EditMode tests (5 new: invariant time/delta formatting, gaps and ordinals, lap timing with invalid laps and new bests, sector cells against the best lap, minimap fit). TrackLab time trial on the autopilot shows sectors filling in. Full online loop (host + 2 bots, 1 lap): lights, tower, timing, minimap and the results card with synced best laps.
- **Helmet intro: removed** (2026-12-10, playtest feedback). It dropped a helmet visor over the screen when the camera settled on the car, with the HUD panels gliding out of the visor; the race now starts straight on the chase cam and the driving HUD fades in over 0.8 s (`RaceHudView.FadeInRace`, also when a time trial starts).
- **Fix on the way:** `Mix.SetSnapshot(s, 0)` now always jumps, even when `s` is already current. The mixer is static, so after a play session it could be left mid-blend, and the snapshot test failed when it ran after Play mode.
- **Not done / later:** settings during the race (needs an Esc pause menu; Esc spectates today); a controls rebind screen; the results' reverse dive (M6k); a sector-arch tie-in (M6i).

**M6e: look foundation** (`Scripts/Look/CircuitLook.cs`, `Art/Sky/`, `Settings/CircuitVolume.asset`).
- **One camera, two worlds.** The floor and the circuit share the Floor scene and its camera, so `CircuitLook` (a scene object in Floor and TrackLab) switches the environment: `Enter(cam)` at the dive's swap (`RaceView.Swap`) or when the chase cam turns on (`CarCamera.OnEnable`, which covers the time trial), `Exit()` when the chase cam turns off or the race is torn down. Every change is saved and restored: skybox, fog, ambient, the sun (rotation, colour, intensity, shadows), the camera (clear flags, post on/off, AA), and the **shared URP asset's shadow distance and cascades**. That is an asset, so it would otherwise stay changed after Play mode; `OnDisable`/quit also restore it. Without a `CircuitLook` the old flat sky colour is the fallback.
- **Sky** (`RubberbandRacing/StylisedSky`, an HLSL skybox): horizon haze → upper sky → zenith gradient, a sun glow and an HDR disc (so it blooms), 5-octave fbm clouds on a plane, lit on the sun side and thinning to the horizon. The horizon colour **is `unity_FogColor`**, so the fogged ground meets the sky with no seam. The runtime copy gets the sun direction from the light.
- **Haze:** exponential-squared fog, density 0.00026: clear up close (~6 % at 1 km), ~98 % by the 8 km far clip, so the ground ring and the plain fade into the horizon.
- **Sun:** 52° elevation, warm white, intensity 2.1, soft shadows at 0.85 strength. **Shadows:** 600 m, 4 cascades ending at 22/75/230/600 m (the floor keeps its 6 m). **Ambient:** trilight (sky blue / pale equator / green-grey ground) rather than sampling the skybox, which is predictable and cheap.
- **Reflections:** the default reflection is the skybox, plus one realtime `ReflectionProbe` (128 px, 20 km box, time-sliced) rendered once when the world stands at full height: at the end of the dive (`RaceView.EndDive`) and at time-trial start. It shows little until M6f makes surfaces glossy.
- **Post** (`CircuitVolume.asset`, instanced at runtime so speed effects don't touch the asset): ACES, exposure +0.3, contrast 18, saturation 8, bloom (threshold 1.1, intensity 0.5), vignette 0.2. SMAA on the camera while on the circuit. SSAO was already on in `PC_Renderer`. A first pass at saturation 20 made the grass neon and clipped the red car.
- **Speed effects** (`SetSpeed` from `CarCamera`, squared ramp from 45 to 90 m/s): motion blur in camera+objects mode up to 0.18, so the car stays sharp (0.3 blurred it), and **speed lines**: stretched particles in a ring 42 m ahead of the camera, flying past at 120 m/s, so they spread outward on screen (`Art/VFX/SpeedLine.mat`). The FOV kick was already in `CarCamera`.
- **Verified:** mood shots in the TrackLab time trial (grid, a kerbed corner, at 230+ km/h). Full online loop in Floor (host + 2 bots, autoplay, 1 lap): the look turns on at the swap, the race renders with it, and back in the lobby the fog, skybox, 6 m shadows, post and clear flags are all restored. 58 EditMode tests pass.
- **Fix: grass turned greener in one frame at the dive's swap.** The floor before the swap had no post and a 1.3 sun; the swap switched on ACES + exposure + contrast/saturation, the 2.1 sun, the circuit ambient and full haze all at once. Now `CircuitLook.Blend` moves the sun (direction, colour, intensity), ambient and post weight from the floor's to the circuit's between the morph start and the swap, so the floor is already in the circuit's light when it is replaced; sky, fog and shadow range still switch at the swap (the camera looks down at the floor then). The haze starts at 0 at the swap and fades in until the dive ends (`SetHaze`), since the camera is still high up there. Verified with frames captured just before and after the swap.
- **Frame-by-frame check of the dive** (every frame captured with a state log, 2026-12-05) found two more jumps:
  - *The floor darkened in one frame at the start of the blend* (average brightness 58 → 27 at blend 0.01). Volume blending can't interpolate enums: the tonemapping **mode** switches as soon as a volume's weight is above 0, so the circuit's ACES snapped on. Now both worlds share one tonemapper: `CircuitLook` adds a base volume (priority 0) with ACES and `floorExposure` 0.8, which keeps the floor's brightness within a few levels of the old untonemapped floor, and the camera always has post on. The circuit profile only blends floats over it. Also, `PC_RPAsset`/`Mobile_RPAsset` still pointed at the URP template's `SampleSceneProfile` (ACES, bloom, vignette) as their default volume profile; it is cleared, so the base volume is the only one in charge.
  - *The ground showed through the road at the swap.* Squashed to 0.2 % height, the 0.15 m road–ground gap is ~0.3 mm, which the depth buffer can't resolve from 335 m up. `TrackWorld.SetSwell` lowers the ground by 0.3 m (world) × (1 − swell) while squashed.
  - After both fixes the average colour changes smoothly through the whole dive (the remaining steps are the grass disc spreading and the sky coming into view). Left as is: the cars and start line appear at the swap (a few pixels from 335 m up), and the helmet intro's bounce briefly shows a strip of sky above the helmet.
- **Not done / later:** the floor's own Volume profile (M6k); bright yellow cars blow out a little under ACES + exposure (car paint, M6j); speed lines and blur strength are worth a hands-on judgement; the quality presets for shadows/post (M6l).

**Dive check: a tool to verify the band → car transition** (built 2026-12-05, after the frame-by-frame M6e check; for all later chunks).
- **Run it:** `Tools/divecheck.sh [bots]` with the Editor open (it retries while the Editor reloads). Or the Editor menu *Rubberband Racing ▸ Verify dive transition*, or `RubberbandRacing.EditorTools.DiveCheck.Run(outDir, bots)` from `unity command script eval`. It saves nothing; if the open scene has unsaved changes and isn't Floor, it refuses. About 80 s.
- **What it does:** opens Floor, enters Play mode, hosts a LAN round with autoplay and bots (vote 3 s, start pick ≤ 6 s, 1 lap), and records **every rendered frame** from the start of the Transition until 3 s into the race (downscaled to 384×216, UI included), with one state line per frame (phase, dive time, swapped/swell, look on/blend, fog, camera pose/FOV/clip planes, world visible/scale). Then it leaves Play mode.
- **Output** in `Logs/DiveCheck/latest/` (gitignored, replaced on each run): `report.txt` (summary, **flagged frames** worst first, events: swap / phase / look changes, the per-frame log), `overview.png` (the whole dive on one sheet), `swap.png` (±6 frames around the swap), `flag_K.png` (frames around the K-th worst flag), `frames/NNN.png`. Tiles carry their frame number; red border = flagged, yellow = swap.
- **Flags:** a frame is flagged when its average colour (whole image, or the worst of 4×4 screen cells) changes more than a threshold from the frame before (mean Δ > 10 or cell Δ > 30, summed |ΔR|+|ΔG|+|ΔB|). That catches one-frame look changes (the M6e tonemapper snap) and local pops (the ground through the road). Expected flags: frame 1 (the start-pick overlay hides) and the helmet intro in the first ~1 s of the race. Gradual changes (the grass spreading, the sky coming into view) stay under the thresholds.
- **Extending it:** add per-frame state with `DiveRecorder.Probes["name"] = () => value` (e.g. terrain or foliage counts, a swell stage), and it appears in every log line. `DiveRecorder.Arm(options)` also works without the auto round (it waits for the next transition), and a build accepts `-rbr-divecheck [outDir]` (e.g. to check the client side of a two-instance test).
- **Limits:** the dive runs on the server clock, so capturing slows the frame rate (~100 fps → ~75 in the Editor) and frames are skipped rather than slowed: deltas during fast camera moves are a bit larger than in play. It is an image heuristic: it finds jumps, then a person looks at the sheet.
- Code: `Scripts/Dev/DiveRecorder.cs` (runtime), `Scripts/Editor/DiveCheck.cs` (Editor assembly `RubberbandRacing.Editor`), `Tools/divecheck.sh`.

**M6f: track surface and materials** (`Track/TrackDressing.cs`, `TrackDetailBuilder.cs`, `TrackSurfaces.cs`, `TrackArt.cs`; `Editor/TrackArtBuilder.cs`; `Art/Track/`).
- **`TrackDressing`** (pure, deterministic from the samples; races always run clockwise, so the direction is known): corners as runs of same-sign curvature (> 1/600 m), apex = halfway through the corner's turning (a "peak curvature" apex latched onto spikes at the corner ends), each with the estimated entry/apex speed from `SpeedProfile`.
  - **Kerbs:** inside where tighter than 150 m (padded 10 m), outside from 10 m before the apex to 30 m past the exit. `KerbMap` now takes the sides from the plan.
  - **Gravel run-off:** outside of corners with apex R ≤ 500 m and entry ≥ 32 m/s, 10–26 m wide by entry speed, from just before the apex to 70 m past the exit, tapered over 40 m, clipped so it never comes within 3 m of another section's road edge.
  - **Arrows:** before corners with a speed drop ≥ 22 m/s or R < 60 m, at 30 and 85 m before the braking point (not inside another corner), bent the way the corner turns, in the outside lane, stretched 3:1 along the road.
  - **Racing line:** gradient descent on the squared second differences (coarse to fine, kept 2.2 m inside the edges). Plain midpoint relaxation shrinks a closed loop toward its inside and gave no wide entry.
  - **Accent colour:** a hash of the samples picks one of six (`TrackArt.accents`).
- **Meshes** (`TrackDetailBuilder`): edge paint (0.5 m accent strip at the edge, a 0.25 m white line inside it), the racing line as vertex colours for `RubberbandRacing/RoadMultiply` (a multiply shader, so it darkens lit and shadowed road alike and fades to no change in the fog), raised kerbs (sloped lip, 7 cm top, outer face, stripes 3 m, red/white; still render-only), arrows, gravel lying 0.2 m over the ground (its 5 m grid bulges between samples near the road), start markings (built at `SetStartLine`: checkered line, grid boxes, sector lines at 1/3 and 2/3 of the race distance) and **bridges**: samples ≥ 2.5 m above the ground get parapets (0.9 m, with a MeshCollider), a 1.2 m deck slab and pillars every 28 m that never stand on the lower road. Road skirts are left out there.
- **Surfaces:** `TrackSurfaces` maps colliders to Tarmac / Grass / Gravel (the car's road collider = tarmac, registered = their own, anything else = grass). `CarController` and `CarFeel` report the surface per wheel. Gravel: grip 0.45, drag 40 (`CarSpec`; 70 stopped a car from 180 km/h in under a second, like a wall). Paler and more dust (`CarEffects`), and a synthesised crunch (`Sfx.Gravel`: stone clicks over a low rumble, 2 s loop) in `CarAudio`.
- **Art:** *Rubberband Racing ▸ Build track art* generates tileable 512 px asphalt (grain, mottling, light/dark aggregate) and gravel (cellular pebbles) albedo + normal maps and a concrete texture from noise (no third-party assets), sets up the Lit materials (asphalt smoothness 0.42, glossy kerbs 0.72) and fills `Art/Track/TrackArt.asset`. `RaceView` and `TrackLab` take that one asset instead of loose material fields. TrackLab now builds its world with `TrackWorld.Build` (so the lab and the race always look the same) and the time trial uses the world's start markings.
- **The dive:** at the swap the paint, kerbs, arrows, markings and gravel appeared in one frame against the plain grey morph ribbon. Now they start looking like what lies under them (paint/kerbs as the road's average colour, gravel tinted so its texture averages to the grass, racing line off) and fade to their own colours with the swell (`TrackWorld.SetDetailFade`, per-slot property blocks; the tints are computed by the art builder into `TrackArt`). The overlays are also lifted 0.12 m (world) while squashed, like the ground's drop. **Gravel turned cyan until the dive's end:** no reflection probe had been rendered yet, so the rough gravel picked up a stale default reflection. The probe is now also rendered at the swap.
- **Verified:** 64 EditMode tests (6 new: kerb sides, racing line apex/entry, run-off and arrows placement, run-off clear of other road, surface lookup, saved throws deterministic and every mesh builds without NaN, some with bridge decks). Autopilot laps on all 8 throws: 59–86 s, 0 resets (as in M6c). A car dropped onto gravel at 180 km/h is down to ~90 km/h in about a second. Dive check: only the expected flags (frame 1, helmet intro).
- **Not done / later:** a gravel/grass edge treatment (the trap just ends against the grass), kerbs with collision (render-only, so riding them doesn't lift the car), kerb colour variants per track, painted tarmac run-off for slow corners, a hands-on judgement of the arrow count on twisty tracks (one throw gets 22), bridge abutments (the deck ends in the embankment).

**M6g: terrain** (`Track/GroundSurface.cs`, `RoadDistance.cs`, `GroundBuilder.cs`; `Art/Terrain/Ground.shader`; `Dev/LookShots.cs`, `Editor/LookShotsTool.cs`).
- **Chunked meshes, not Unity Terrain** (the plan's fallback, chosen up front): the dive's swell scales the world root's Y, which Terrain ignores, and the M6c mesh ground already had colliders, chunks and the fine/coarse split.
- **`RoadDistance`** (pure): distance to the centreline over ±7.2 km on a 25 m grid, seeded with the nearest sample next to the road and propagated as nearest *points* (forward + backward pass), so it is near-exact (a plain chamfer was ~7 % off at 3 km and failed its test). `GroundSurface.HeightAt(x, z, out roadDistance)` gives the exact distance near the road. Meant for M6h/M6i placement too.
- **Park shape** (`GroundSurface.FieldAt`): the track's field + **backdrop hills**: two Perlin octaves (1900/820 m) shaped so the big hills leave gaps (hills, not a bowl), rising from 400 m to 2000 m from the road, 130–260 m high per track (from the field's seed). Far away (4.5–6.8 km, square distance from the centre) it flattens into **`PlainHeight`** (below the road and the field everywhere, −4 m margin), and the plain is now a quad 0.3 m under it, so the old step down at the ring's edge is gone. Within 400 m of the road nothing changed (the M6c road blend), so driving is unaffected.
- **Zones** as vertex colours (`GroundSurface.Zones`): r = mown stadium lawn (full to 70 m from the centreline, gone by 240 m), g = outer grass (350 → 1400 m).
- **Ground shader** (`RubberbandRacing/Ground`, hand-written URP: ForwardLit with shadows/SSAO/fog/Forward+, DepthOnly, DepthNormals): lawn → outer colour by zone, two scales of colour variation (stronger, with dry yellow patches, in the outer grass), anti-aliased **mowing stripes** (11 m) on the lawn that fade out where they get too thin on screen, a world-planar grass albedo + normal (5 m tile, times a 0.27× offset copy to hide the repetition). The ground no longer casts shadows (gentle hills under a high sun; saves the 600 m cascades).
- **Art** (*Build track art*): generated tileable `GrassAlbedo`/`GrassNormal` (blade streaks along both axes, clumps, hue variation) and `GroundNoise` (linear) in `Art/Terrain/Textures`, `Ground.mat`, and **`Grass.mat` is now set to the lawn colour × the grass texture's mean**, so the dive's grass disc matches the ground with its detail off. `TrackArt.ground` is the new slot.
- **The dive:** the global `_RbrGroundDetail` follows `TrackWorld.SetDetailFade` (the swell), so stripes, texture and variation fade in with the hills; at the swap the ground is the disc's plain lawn. Dive check: only the expected flags (frame 1, helmet intro); the swap sheet shows no change.
- **First look feedback (self):** the first pass was too saturated and the 70–180 m backdrop barely showed from the chase cam; colours were pulled back and the hills raised.
- **Look shots tool:** `LookShotsTool.Run("Logs/LookShots/<name>", "0,3")` (or *Rubberband Racing ▸ Take look shots*) opens TrackLab, drives each listed track on the autopilot and saves `chase_start`, `wide`, `aerial`, `horizon`, `chase_mid` (no UI, post on) plus `done.txt`. Caveat: once, entering Play mode from a script eval left the player loop stuck at frame 1 (the Editor stayed responsive); starting Play mode first and then calling `LookShots.Arm(...)` in the running session worked.
- **Verified:** 70 EditMode tests (6 new: road distance accuracy, zone ramps, backdrop flat near the track and rising far away, the park ends level at a plain below everything near the track, no cliffs (< 40 % grade on a 40 m grid), deterministic and different per track). World build is still ~1.1 s (unchanged). Look shots on two tracks, dive check.
- **Fix: loops in the band were broken up** (playtest, 2026-12-05). `maxBridges` was 2, so a band with three or more loops had the extra crossings untangled (2-opt), which cuts a loop open into a pinched pair of hairpins. Now up to **6** crossings become bridges (default and TrackLab scene); beyond that, or for crossings shallower than 35°, untangling is still the fallback, as is a bridge set whose levels can't all get clearance. Bruno_1 (4 loops) now keeps all 4 as bridges: valid, autopilot 74.4 s laps, 0 resets, no air time. The params-through-untangling test now forces a 2-bridge limit so it still exercises untangling.
- **Not done / later:** paths (they need destinations: stands and buildings, M6i); sand areas beyond the gravel traps; embankment slopes and retaining walls; a faint seam can show along the fine/coarse ground border (40 m vs 5 m interpolation of normals and zones); from high up (aerial shots only) the far clip at 8 km cuts the ground before the horizon; the grass saturation is worth a hands-on judgement.

**M6h: foliage** (`Track/FoliagePlacer.cs`, `FoliageMeshes.cs`, `FoliageRenderer.cs`; `Art/Foliage/Foliage.shader` + `Foliage.mat`, `TrackArt.foliage`).
- **Placement** (`FoliagePlacer`, pure, deterministic from the field's seed): a jittered 30 m grid over the park (to 300 m inside the far fade). **Woods** from 1100 m noise, with up to 3 trees per cell inside them and trees up to 1.4× bigger, so the canopy closes. **Clumps** from 210 m noise. Density thins from 200 m down to 80 m from the centreline, where it stops (`MinRoadDistance`), and fades out with the far plain. **Pines** take over with distance (20 % → 75 % from 0.5 to 2.5 km). **Bushes** fringe the woods. **Tree lines** (poplar or broadleaf stretches) run 100–140 m out along straight-ish parts of the lap, only where no other part of the track comes closer. **Sight lines:** nothing within 14 m (+ canopy radius) of a chord 90 or 180 m ahead along the lap, every 15 m. An optional `blocked(x, z)` reserves areas for M6i's stands. ~50–67k instances on the saved throws in 110–150 ms (all 8 throws in `SavedThrows_ParksPlant`).
- **Meshes** (`FoliageMeshes`, built at runtime and shared): broadleaf = trunk + 5 soft blobs (lumpy icospheres), pine = 4 drooping cone tiers with dark undersides, poplar = a tall ellipsoid, bush = 3 blobs. Canopy normals bend out from the crown centre, so a clump shades as one shape. Vertex colours carry the albedo with baked AO (rgb) and the sway weight (a). LOD1 is under half the triangles (pine ~40). Trunks reach 2 m below the base, so trees never float on a slope (the coarse ground's 40 m interpolation can be off by ~1 m).
- **Shader** `RubberbandRacing/Foliage`: instanced URP lit (ForwardLit, ShadowCaster, DepthOnly, DepthNormals), wind sway (a travelling gust, grows with height, the same in every pass), per-tree brightness and a warm hue shift from a position hash. A blue shift read as teal under the sky light, so it was dropped. Also a soft back-light glow.
- **Rendering** (`FoliageRenderer`, on the ground object, so it follows the swell and the ground drop): instances binned into 500 m cells. Each camera draws in `beginCameraRendering` with its own frustum test and LODs (LOD0 within 520 m; shadows within 650 m; reflection probes get LOD1 without shadows). Drawing per camera is required: draws submitted in `LateUpdate` were missed by hand-rendered cameras (look shots), and the trees didn't show. Matrices are rebuilt only when the world's transform or the growth changes. **Measured** (TrackLab chase cam, track 3): ~17.6k instances, ~0.94M triangles, ~650 instanced calls, 0.7 ms CPU to submit. World build ~1.25–1.4 s (was ~1.1).
- **The dive:** `TrackWorld.SetSwell` → `FoliageRenderer.SetGrow(swell, start point)`: a wave front grows from 40 m to 12 km exponentially over the swell (`GrowAt`, tested monotonic), and each tree scales up from nothing as it passes. The tree keeps its own shape (only its base follows the squashed world). Hidden while the world is hidden. Dive check: only the expected flags; trees appear gradually from ~1 s after the swap.
- **Not done / later:** impostors and LOD cross-fade (LODs switch per cell at ~520 m+, unnoticed in the shots); grass tufts and flowers (from the chase cam the lawn near the track is meant to be clean, and tufts > 80 m out would barely show; revisit with the stands); hedges around stands and buildings (M6i, via `blocked`); the GPU frame time on the mid-range target (M6l); the woods' density and colours are worth a hands-on judgement; the pre-existing white specks far out on the ground in horizon shots (not foliage, seen before M6h).

**M6i: trackside dressing** (`Track/StadiumPlan.cs`, `StadiumBuilder.cs`, `StadiumAtlas.cs`, `TrackArches.cs`; `Audio/StadiumCrowd.cs`; `Art/Trackside/Dressing.shader` + `Dressing.mat` + `Textures/DressingAtlas.png`, `TrackArt.dressing`; `Dev/AutopilotLaps.cs`, `Editor/AutopilotLapsTool.cs`).
- **Placement** (`StadiumPlan`, pure, deterministic from the track): **barriers** on both sides, 5 m past the road edge, or 3 m past the gravel (there they are accent/white **foam blocks**, elsewhere **concrete walls with an accent cap**), smoothed, pulled in to ≤ 0.7 × the bend radius on the inside of tight corners (dropped where even that doesn't fit), left out on bridge decks (parapets) and within 14 m of them, under decks, and wherever another part of the road comes within 3.5 m of the road edge; runs shorter than 20 m are dropped. **Banners** (6 m panels, made-up brands) on concrete walls along straights. **Corner signs** on the outside from turn-in to apex for corners with ≥ 8 m/s of braking or a radius < 90 m: 1 yellow / 2 orange / 3 red boards by apex speed (32 / 20 m/s), facing a point 70 m back along the lap, chevrons pointing the way the corner turns. **Grandstands**: up to 3 on the longest straights (≥ 140 m, the side with more room) and 2 at the slowest corners (radius < 120 m, outside, facing the apex), front 5 m behind the barrier, pushed out until no road is closer, the whole footprint clear of every road and on ground level within 8 m, no overlaps; **light towers** behind both ends. `Blocked(x, z)` keeps the foliage 20 m clear of stands and towers. **Arches** (`Arch(distance)`): legs just behind the barriers on both sides; start/finish at the start line, sector arches at a third and two thirds (where LapTracker splits).
- **Meshes** (`StadiumBuilder`): barriers swept along the samples with analytic normals (hard colour blocks for the foam), end caps, a separate collider (road-side face 0.3 m taller than the wall, top, back). Signs: posts, slab, chevron face. Stands (one mesh each, ~3k spectators): banner-clad front wall, 14 rows (accent risers face the track), back wall, stepped side walls, a cantilever roof on back columns with an accent fascia, flags along the back, and the **crowd** as two boxes per spectator (shirt, head) with a hop phase and height in UV1. Towers: pole + lamp panel. Arches: legs (box colliders), a beam with brand or "SECTOR n" panels (checkers at the start beam's ends), a glow strip on both faces, and on the start arch a board with **5 lamp pods** facing the grid.
- **Shader** `RubberbandRacing/Dressing` (hand-written URP lit, all passes): vertex colour = albedo + smoothness, UV0 = the atlas (untextured parts sample its white tile; constant UVs always hit mip 0), UV1 = phase / hop height / flag wave / emission (× `_GlowColor` × texel, so only the bright lamp texels glow). The crowd hops by `_RbrCrowdExcite`, flags ripple; the same displacement runs in the shadow and depth passes. **Atlas** (*Build track art*): chevron, checker, lamp grid, lens, sector labels and 5 made-up brands (SNAPFIZZ, LOOPWAY TYRES, TWANGO, RUBBO OIL, FLINGO, each with a rubber-band ring logo) drawn with a small 5 × 7 pixel font, 4 × 4 supersampled.
- **Arches live** (`TrackArches`, built in `SetStartLine`): the gantry mirrors the race's start lights (RaceHUD feeds it the same lit count; lights out = all off), an arch's strip flashes white-hot then fades to the accent when the local car crosses its line (RaceHUD / TimeTrial timing events), and the crowd's excitement rises during the lights (0.25–0.75), jumps to 1 at lights out and 0.8 at the line, decaying over 5 s. **Crowd sound** (`StadiumCrowd`): a synthesised murmur (18 voice-band noise groups with 3–7 Hz chatter envelopes, 8 s loop, `Sfx.Crowd`) as a 3D source per stand on the Outdoor bus, louder and slightly higher with the excitement.
- **The dive:** the dressing sits on the ground (the arches with the overlays) and is squashed with the world, so it rises with the hills. It is hidden for the first 2 % of the swell, then coloured like what lies under it (lawn, or road for the arches via a material copy with `_FadeToRoad`) with its normals bent up, fading to its own colours as swell² (`_RbrDressFade`; linear made the white roofs stand out within a few frames). **Reflection fix:** the swap's probe capture now renders all six faces at once (`RefreshReflections(.., immediate: true)`); time-sliced, glossy surfaces showed the stale default reflection as a cyan cast for ~40 frames, which popped on the roofs, caps and arches.
- **Verified:** 82 EditMode tests (`StadiumTests`: barriers off every road and past the gravel, lining most of the lap, never on decks; signs outside the road facing the cars; stands clear of the road and each other, blocked for foliage, with fences and two towers each; deterministic, all meshes build without NaN on the 8 saved throws + a blob; atlas rects; plus the crowd loop is seamless and murmurs). **Autopilot on all 8 throws:** 56–78 s laps, 0 resets, 0 hits on barriers/arches/stands, no air time; 3–5 stands and 4–11 signs per track. A car pushed into a wall at ~25 m/s lateral bounces back (colliders work). World build ~1.4–1.7 s (was ~1.25–1.4). Look shots (start arch, a stand, wide, aerial) on two tracks; dive check: only frame 1, the helmet intro, the crowd hopping in a nearby stand and the gantry lighting up with the race lights.
- **Dev tool:** `AutopilotLapsTool.Run("Logs/Laps", "0,1,...", laps)` (or, if Play mode sticks at frame 1, start Play mode first and call `AutopilotLaps.Arm(...)`) laps each track on the autopilot and writes `report.txt`: lap times, resets, air time and hits on barriers / arch legs / stands.
- **Catch fences** (posts every ~4 m, wires and a top rail) stand on the barrier in front of each stand and 12 m either side.
- **Not done / later:** big screens showing the race (a render-texture camera; worth it with M6l's budget in hand); inflatables; sparks on barrier scrapes (M6j VFX; the scrape sound already plays); PA stings; paths to the stands; a crowd LOD (each stand is one ~65k-triangle mesh); impostor-free distant stands are fine in the shots; the stand count and the barrier gap (5 m) are worth a hands-on judgement.

**M6j: car model** (`Vehicle/CarModelMeshes.cs`, `CarModel.cs`, `CarDecals.cs`, `Core/PixelFont.cs`; `Art/Car/CarPaint.shader` + `Car.mat`; `Art/VFX/Fx.shader` + `Spark/Flame/SpeedTrail.mat`, `Textures/SmokePuffs.png`; `Editor/CarArtBuilder.cs`; `Dev/ProxyMirror.cs`).
- **Generated, not modelled** (like the foliage and the stadium): no Blender or store asset to license. `CarModelMeshes` (pure, tested) lofts superellipse sections into the tub (nose, cockpit, airbox, engine cover) and the coke-bottle sidepods, extrudes cambered aerofoils for the wings (two flaps per side at the front, main plane + flap + beam wing at the back), adds the floor, diffuser with fences, engine fin, mirrors, exhaust, rear light, a Catmull-Rom halo and a helmet. Wheels are lathed: rounded tyre with a sidewall stripe, rim barrel and lip, brake disc, five spokes and a hub cap. Every triangle is wound by its vertex normals, so nothing comes out inside-out (tested). Car space and the wheel radius match `CarController`; the collider is unchanged, so the handling is untouched.
- **LODs:** LOD0 ~9.1k triangles (with 18 suspension rods), LOD1 ~3.5k (fewer segments, no spokes or rods), culled below 0.6 % of the screen. Meshes are built once and shared by all cars.
- **Shader** `RubberbandRacing/CarPaint` (hand-written URP lit like Dressing): vertex colour = albedo + smoothness, uv1 = primary weight / accent weight / metallic / kind. Kinds 4 (body) and 5 (helmet) are painted **per pixel from the object-space position** (two-tone below the waist, accent stripe and nose tip, dark cockpit, airbox and underside; helmet stripe, visor, collar). Vertex colours smeared the stripe into a blur. Kind 1 = brake disc (glows with `_BrakeHeat`), 2 = rear light (`_BrakeLight`), 3 = decal quad (alpha-clipped in every pass, no shadow).
- **Livery** (`CarModel.SetLivery`, from `NetworkCar` and `TimeTrial`): primary = the band colour, the accent white (dark on light colours like yellow and cyan), a race number per colour index (`CarDecals.Numbers`: 7, 21, 3, 44, 12, 77, 9, 55) in a roundel on the nose and plain on the sidepods and engine fin, and the driver name on the rear wing, readable from the chase cam. `CarDecals` paints a 512² texture per car with the shared 5×7 `PixelFont` (now A–Z, 0–9 and a few symbols; the stadium banners use it too) with exact box coverage and a chamfer-distance outline. The number layer is cached per number; ~14 ms per car in the Editor, so 8 cars cost ~0.1 s once when they spawn.
- **Proxies** (`CarModel.AnimateProxyWheels`): with no `CarController` running, the wheels steer by the bicycle model from the yaw rate (`atan(wheelbase · yaw rate / v)`), spin with speed and ride on `CarFeel`'s ground rays (`Wheel.hitDistance`). Checked with `ProxyMirror` (a kinematic copy of the time-trial car beside it): steer and spin follow the real car.
- **Brakes:** `CarFeel.Braking` is the pedal on a simulated car, estimated on a proxy from deceleration beyond drag and engine braking (noisy from snapshots, so a margin and slow smoothing). The discs heat with braking at speed and cool slowly; the glow is linear in the heat; the rear light follows the pedal.
- **VFX** (`CarEffects`): **sparks** (stretched additive particles that bounce off the road) from the plank on kerbs above 30 m/s and now and then above 72 m/s, bursts on hits and a shower while scraping walls or cars (the owner's car only: kinematic proxies get no collision events); **exhaust flames** on the crackles (`CarAudio.Crackled`, so sound and flame match); **wingtip trails** off the rear wing above 62 m/s (short: the front wing's ran along the road like painted lines); **tyre smoke** picks a random puff from a 4×4 flipbook.
- **Prefab:** *Rubberband Racing ▸ Build car art* (`CarArtBuilder`) makes the materials and smoke texture and rewires `Car.prefab` (NetworkCar inherits): the placeholder primitives are gone, `CarModel` builds the car at runtime (so the prefab shows only its wheel pivots in the Editor). `PlaceholderCarBuilder` was removed.
- **Look shots:** `LookShotsTool.Run(dir, tracks, car: true)` (or `LookShots.Arm(.. car = true)` in a running session) takes car close-ups: front ¾, rear ¾, side, top, cockpit, wheel, then the chase cam at launch and speed, and a trackside shot.
- **Verified:** 91 EditMode tests (`CarModelTests`, 7 new: both LODs sane and wound outwards, LOD1 much lighter, body inside the car and clear of the wheels, the wheel radius matches the sim, decal quads sample their rects and plain parts the clear corner, number/name drawn, distinct numbers per colour, the pixel font). Autopilot laps on tracks 0, 3, 5: 66 / 59 / 74 s, 0 resets, 0 hits (as in M6i). Dive check: the cars look right on the grid during the dive; the flags are the expected ones (frame 1, helmet intro, the crowd hopping in the stand beside the grid).
- **Found, not from M6j:** the dive check shows a jump at the swap (frame 187 → 188): the morph ribbon and the real track don't line up. M6g recorded "the swap sheet shows no change", and no dive check is noted after the "loops are never broken" change (grown loops, longer laps), the likely cause. To fix with M6k's dive work, or before.
- **Not done / later:** the rear wing name is small from the chase cam; sparks from bottoming out over crests (the plank doesn't know its clearance); brake caliper; liveries beyond colour + number + name (patterns); impostors (LOD1 is cheap enough so far); a GPU check on the mid-range target (M6l). Worth a hands-on judgement: the wingtip trails (they angle down-screen from the chase cam), spark amounts, brake glow strength, proportions (wheel size, wing endplates).

**M6k: the child's bedroom and the dive** (`Scripts/Floor/`: `Bedroom.cs`, `BedroomPlan.cs`, `BedroomMeshes.cs`, `RoomTextures.cs`, `MeshKit.cs`, `HandCursor.cs`, `HandCursorArt.cs`; `Audio/Music.cs`; `Art/Floor/Room.shader` + `Room.mat`, `ContactShadow.shader` + `.mat`; `Editor/FloorArtBuilder.cs`; `Dev/FloorShots.cs`, `Tools/floorshots.sh`).
- **Generated, like the stadium and the car** (no assets to license). `BedroomPlan` (pure, tested) places everything relative to the rug: a 6 × 6.5 m room, furniture against the walls (bed, bookcase, toy box, beanbag), toys around the rug's edges, never on it, clear of the hand and of each other. `BedroomMeshes` builds the floor, the rug (top at y = 0, the floor the band lies on; planks 4 mm lower), wallpapered walls with the window opening, one props mesh, and a shadow-only lid and wall backs. `MeshKit` (pure, tested) is the small builder behind it and the hand: rounded boxes (also spheres and capsules), cylinders/prisms/cones, banded spheres, textured quads; vertex colour = albedo + smoothness.
- **Textures** (`RoomTextures`, generated at load, ~0.5 s for the whole room): a **road-map rug** (ring road, cross streets, a winding lane, a river, parks with trees, little roofs, a teal border marking the throw area). It is pale on purpose (average luminance > 0.55, tested), so the saturated bands stay the brightest thing on it. Also oak planks, striped wallpaper with stars, a props atlas (letter-block faces, three crayon drawings: rainbow, rocket, a race car "VROOM") and a weave detail tiled in world space on the rug.
- **Shader** `RubberbandRacing/Room` (hand-written URP lit like Dressing): texture × vertex colour, a detail multiplier, and the dive's morph. **Its shadow pass is two-sided**: the walls are single quads facing in, and the lid faces down, but the sun comes from outside (with back faces culled, the sun spilled over the walls).
- **Light:** the sun shines in low (34°) through the window in the left wall: a warm patch with the window bars' shadow on the floor and rug. The shadow-only lid keeps the sun from falling over the walls. Trilight ambient, a soft warm point fill, and the URP asset's shadow distance is now 14 m (it was 6) so the vote overview keeps its shadows (the circuit sets its own at runtime).
- **Floor post** (`Bedroom`, two runtime Volumes): bloom 0.35, white balance +14 (warm), vignette, +6 saturation at weight 1 − the circuit blend. **Depth of field** (Bokeh) is on its own volume, driven by parameters, not weight (blending towards the defaults would mean a 10 m focus at toy scale). It focuses on the viewed band (its hand point while held, else its centre) when on screen, otherwise on the floor point the camera looks at. The aperture is set so the far blur stays ~1.2 % of the screen at any distance (tilt-shift, not a smear up close). In the dive it fades by shortening the lens, gone by the swap.
- **The hand** (`HandCursor`, added to the band toy at start) follows the mouse over the rug. It grips the front of the band during a swing and closes on the held point during a tug. The system cursor returns over UI and while the race hides the floor. The bedroom uses a screen-space illustration to leave the band visible even when the camera zooms in. The two placeholder fingertips are only used in scenes without the bedroom hand. See Round 17 for the current artwork and grip tracking.
- **The band:** smoothness 0.35 → 0.72 (glossy rubber). `BandRenderer` adds a **contact shadow**: a soft multiply strip 3.2× the band's width under each node, fading as the node lifts (2 cm), and hidden with the band.
- **The dive's material morph** (replaces the grass disc when a bedroom exists): `ScaleSwapTransition` sets the globals `_RbrMorph` (start point, radius) and `_RbrMorphGrass` (TrackArt.grass, converted to linear: a global colour isn't converted like a material's). The radius grows exponentially to 6 m by 2.5 s. Inside it the rug and planks *are* lawn (per pixel, an irregular noisy edge whose shape scales with the radius), and walls, furniture and toys flatten into the floor as the front passes them (in the vertex, shadow and depth passes), turning grass-coloured and facing up. The band ribbon morphs into asphalt as before. **The room's sun shadow fades out with the circuit blend** (otherwise the lawn sits in the room's shadow and jumps into sun at the swap). Reset at the swap and when the dive ends.
- **Audio** (`Music`, pure, tested): a playful **lobby loop**, 8 bars at 104 bpm (marimba tune over C–Am–F–G, music-box sparkles, plucked bass, shaker, woodblock; note tails wrap, so the seam is clean). It plays while the floor is shown and fades out with the Room bus in the dive. A **dive whoosh** (state-variable band-pass noise sweeping up to the swap, then away, plus rising music-box notes) plays when the transition starts (not for late joiners).
- **Builder:** *Rubberband Racing ▸ Build floor art* (`FloorArtBuilder`) makes `Room.mat` / `ContactShadow.mat`, puts a `Bedroom` on the Floor scene's PlayArea, sets the band material and the shadow distance. `PlayArea` keeps its old placeholder visuals only when there is no `Bedroom`.
- **Floor shots:** `Tools/floorshots.sh` (or `RubberbandRacing.Dev.FloorShots.Run()` in Play mode) captures the throw view, the vote overview, toys from low down on both sides, the room from a corner, a band close-up and the hand pinching it, into `Logs/FloorShots/latest/`.
- **Verified:** 100 EditMode tests (`BedroomTests`, 9 new: props off the rug / inside the room / clear of the hand and each other, the window fits its wall, every room mesh sane and wound outwards with nothing over the throw area, MeshKit primitives face out, the hand pinches at its origin, textures keep a white corner, the rug is pale with a darker border, the music loops seamlessly at 8 bars, the whoosh peaks at the swap). Dive check: **no jump at the swap** (the frames either side match); the expected flags (frame 1, the helmet intro) plus the lawn front sweeping over the bright rug at ~1.5 s (gradual over many frames, not a pop). The M6j "jump at the swap" didn't show up in four runs on different tracks.
- **Seen, not from M6k:** light-green strips (paint or gravel at their swap colour) show for a few frames just after the swap, in the baseline run before M6k too.
- **Not done / later:** the reverse dive at the results (optional in the plan); distant household sounds (the room tone and muffled birds exist); the rug bumps that would show the hills before the vote (M6c note); other players' hands; toys as obstacles the band can land on (a future idea); baking the generated textures to PNGs to save the ~0.5 s at load (M6l); the lobby music is synthesised (a recorded track can replace it). Worth a hands-on judgement: the overall brightness and warmth, the depth of field strength, the morph speed, the music's level and tune.

**M6l: performance and quality settings** (`Track/TrackWorld.cs` `BuildRoutine`, `MeshData.cs`; `Race/RaceTrack.cs`; `Look/GraphicsQuality.cs`; `Core/StageTimer.cs`; `Dev/PerfProbe.cs`; `Editor/QualityPresetsBuilder.cs`, `PerfCheck.cs`, `HitchWatch.cs`; `Tools/perfcheck.sh`).
- **The race world builds over frames** (`TrackWorld.BuildRoutine`, a coroutine on `RaceView`; `TrackWorld.Build` drains it at once for the track lab and tests). Measured first: 2.0–2.4 s in one frame during the start pick (surface + dressing plan 350 ms, ground heights 550, gravel heights 250, stadium 140–730, foliage plan 150). Now:
  - **Worker threads** make every plan and the heavy mesh arrays (`Plans.Make`): the ground surface, dressing plan and deck flags, then in parallel the ground chunks (`GroundBuilder.MakePlan` → `MeshData`), the road (`TrackMeshBuilder.RoadBufs`), the gravel (`RunoffBuf`), the stadium plan, barriers and stands (`BarrierBufs`, `StandBuf`) and the foliage plan. Only managed code there: no Unity objects, `Mathf.PerlinNoise` is thread-safe.
  - **The main thread** turns them into meshes and objects, yielding when a frame's budget (6 ms) is used. **Colliders are cooked on a worker** (`Physics.BakeMesh` with the default options, so adding the `MeshCollider` later reuses the baked data). The world stays **inactive** until it is `Ready` (nothing renders, nothing cooks on activation); `TrackWorld.Current` is set only then, so cars wait for it as before. Destroying it cancels the build.
  - Result: ~60 ms of main-thread work over 7–8 frames (worst ~25 ms), ~0.8 s in all. The log line gives the stages and the worker's times.
- **Track generation runs on a worker** (`RaceTrack.Prepare` / `TryGet` / `Generate`, a small cache of tasks by band shape). The host starts every candidate's track as its shape arrives, so the winner's is ready when the vote ends; clients generate the winner's off the main thread and show the start-pick overlay when it is done. `TrackSamples.FromSpline` now samples the Bézier curves itself: `Spline.GetLength`/`EvaluatePosition` build length tables with a `Temp` native allocation, which throws off the main thread. Tracks come out marginally different (still deterministic; all tests and laps unchanged).
- **Sound prewarming** (`Sfx.Prewarm`, at startup): the slow synthesised sounds are made on workers (crowd 0.6 s, lobby music 0.5 s, dive whoosh 50 ms, engine loops ~60 ms, wind, room tone…); first use takes the finished samples (waiting if needed). The crowd used to hitch the first stand build, the whoosh the dive's first frame.
- **Graphics presets** (`GraphicsQuality.Presets`, one table; *Rubberband Racing ▸ Build quality presets* makes the URP assets `Settings/Quality_{Low,Medium,High,Ultra}_RPAsset` and the quality levels from it, replacing the template's Mobile/PC; High is the default, its asset is the old PC one). Settings ▸ Quality preset saves the name (`gfx.preset`).

  | | Low | Medium | High | Ultra |
  |---|---|---|---|---|
  | Render scale | 0.77 + FSR | 1 | 1 | 1 |
  | Sun shadows | 1024, hard, 250 m, 2 cascades | 2048, soft low, 400 m, 3 | 2048, soft medium, 600 m, 4 | 4096, soft high, 900 m, 4 |
  | SSAO | off | off | after opaques | full |
  | Anti-aliasing | FXAA | SMAA medium | SMAA high | SMAA high |
  | Motion blur | off | on | on | on |
  | Trees: share / distance / near LOD / shadows | 45 % / 2.2 km / 300 m / 120 m | 70 % / 3.8 km / 420 m / 200 m | all / all / 520 m / 300 m | all / all / 800 m / 600 m |
  | Floor depth of field | off | on | on | on |
  | LOD bias, probe | 1, 64 px | 1.5, 128 | 2, 128 | 3, 256 |

  `CircuitLook` writes the preset's shadow range and cascades into the active level's URP asset (and restores the floor's 14 m), sets the camera's AA, and follows a level change mid-race. Trees are thinned by a fixed random number per instance, so a lower preset only removes trees.
- **Settings ▸ Graphics** has two independent overrides in `Look/GraphicsOptions.cs`. Both default to Off and stay unavailable on unsupported hardware.
  - **NVIDIA DLSS** (`gfx.dlss`) uses URP 17.4's upscaler framework, enabled by `ENABLE_UPSCALER_FRAMEWORK` on Standalone and Unity's built-in NVIDIA module. The preset builder stores the upscaler options in each URP asset. Quality, Balanced, Performance and Ultra Performance let the driver choose the input size. DLAA runs at native resolution. Only the post-processed game view gets this override, so the sky and reflection cameras leave its history alone. Off restores the preset's scaling and anti-aliasing.
  - **Ray tracing** (`gfx.rayReflections`) uses DirectX 12 inline rays on any preset once the circuit has risen. Off (0) keeps screen-space road reflections on High and Ultra. Road reflections (1) keeps the original saved setting and traces the lower-detail cars, bridges and opaque stadium structures. The road and car coats use a small depth bias so projection jitter under DLAA or DLSS cannot discard entire triangles on a depth rounding difference.
  - **Full ray tracing** (2) adds reflections on glossy car paint, soft sun shadows and one diffuse bounce. `CircuitRayTracing` shares a single acceleration structure among these effects and updates the moving car parts each frame. It uses the near car meshes, track, terrain and instanced tree canopies. Visible reflections reuse shaded colour for fine detail. Secondary and off-camera hits use approximate materials and trace visibility to the sun. `RayLightingPass` traces two sun samples and four diffuse samples per nearby pixel, with two depth- and normal-aware filter passes. Indirect light fades back to sky lighting by 72 m and shadows return to cascades by 180 m.
  - During the band morph, a job reads mesh snapshots and packs per-triangle ray materials. A dedicated mapped upload buffer and one GPU copy keep the large table out of Unity's shared DX12 scratch allocator. While the hills rise, `CircuitRayTracing` adds meshes in batches. It updates the final transforms before the first trace. `FoliageRenderer.RayCells` includes off-screen sun blockers with a 50 m margin and retains cells for another 100 m to avoid repeatedly rebuilding the same batches at their boundaries.
  - **Dive pacing**. With Full selected in the lobby, a small offscreen render primes the circuit shaders and caches the sky for the swap. The race probe captures the raised circuit one face at a time. During voting, the game prepares driver decals and shared meshes. The host spreads car creation over the opening 150 ms of the transition. The track worker groups the foliage and prepares its local transforms. Only cells needed by a camera or its shadows update during the growth wave.
  - The camera starts following the server clock as soon as the start is chosen, even while the hidden world finishes building. It aims at the chosen straight by the swap. Terrain clearance lifts the eye and aim together, then eases out as the path reaches the chase rig. The path respects the network prefab's transition length. When checking pacing, measure wall time between frames in a Windows release player and keep frame readbacks in a separate run. Check for a continuous ribbon at the swap and compare the final pose to the first stationary chase frame.
  - Run the Windows player with `-rbr-raycheck` to record 16 consecutive frames each on the starting grid in both modes and driving in Full. The check requests DLAA when supported, uses the current preset and leaves the two saved options alone. Inspect the frames and report under `Logs/RayCheck` in the working directory. Also test launching with Full and DLAA already saved and driving past the lights. The capture alone can miss a crash during the transition to the grid.
- **Measured at the worst shot** (the grid with 8 cars, stands at the start, the park's trees; `Tools/perfcheck.sh`): ablations showed trees, sun shadows and SSAO as the top costs, the rest (stadium, cars, ground, post) ≤ 0.3 ms each. Fixes:
  - **SSAO** reconstructs normals from depth (its depth-normals source re-drew the whole scene: −1.6 M triangles, ~2 ms render thread); on High it runs **after the opaques**, so no depth prepass at all (another −1.8 M triangles). Three renderers: `Renderer_AO` (Ultra), `Renderer_AOFast` (High), `Renderer_NoAO`.
  - **Trees** in 250 m cells (was 500), gathered per frame into one buffer per kind × LOD × shadow mode and drawn in ~20–30 instanced calls (was one per cell and kind in every pass: ~3 ms render thread); they cast shadows only within the preset's tree-shadow range (300 m on High, was 650).
  - High's soft-shadow filter is medium (Ultra keeps high).
  - Result on High: ~1.5–1.9 M triangles (was 4.4–6.6 M), ~130–160 SetPass calls (was ~240–280). In a release player at 1080p on the dev PC (RTX 5080, Ryzen 7 5800X3D): **GPU 2.0 ms** median / 2.2 ms 95th (Low 0.7, Medium 0.9, Ultra 2.4), main thread 2.9 ms, render thread 0.9 ms. A GTX 1660 is roughly 5× slower, so ~10–11 ms on High: inside the 60 fps budget, to be confirmed on real hardware.
- **Tools:**
  - `Tools/perfcheck.sh` (or *Rubberband Racing ▸ Check performance*): plays a bot round in the Editor at a 1080p Game view, holds the 8 cars on the grid (lights held off) and measures each preset (CPU main/render and GPU times, median and 95th percentile, SetPass, triangles, shadow casters, trees drawn), then the default preset with one part off at a time, plus a screenshot per preset. Report in `Logs/PerfCheck/latest/`. A player started with `-rbr-perfcheck [outDir]` does the same and quits (use `-screen-width 1920 -screen-height 1080 -screen-fullscreen 0`); that is the number to trust. Frame-timing stats are on in the player settings for this.
  - `HitchWatch` (Editor): `RubberbandRacing.EditorTools.HitchWatch.Start("Logs/hitches.txt", 30)`, play (e.g. `Tools/divecheck.sh`), `HitchWatch.Stop()`: records the Profiler and logs every frame over the threshold with its heaviest samples and hot path. `Mono.JIT` in it is Editor/Mono only.
  - `StageTimer`: the stage breakdown in the world build's log line.
- **Verified:** 100 EditMode tests; autopilot laps on tracks 0, 3, 5: 66 / 59 / 74 s, 0 resets, 0 hits (as before); dive check: no hitch over 30 ms from the vote to the dive (the build's worst frame ~25 ms), the dive looks as before; a Windows release build runs the perf check.
- **Not done / later:** a check on a mid-range PC and a laptop (needs the hardware: run the build with `-rbr-perfcheck`); the dive's first frame still has ~40 ms inside Netcode's car spawn (`RaceManager.SpawnCar` marker; partly first-use cost) plus Editor-only JIT; the bedroom's generated textures (~0.5 s at load, not mid-game); tree impostors for the far woods; a resolution option and V-sync / frame cap in the settings; dynamic resolution.

**M6m: fidelity pass towards the reference shots** (`Assets/Inspiration/`: four shots of a Trackmania-like stadium racer: light concrete road with coloured borders, big cumulus sky, soft bright daylight, dense realistic park woods, large roofed stands, glossy detailed cars). Shots before/after: `Tools/lookshots.sh <dir> <tracks> [car]` (`Logs/LookShots/m6m_before`, `m6m_7`).
- **Sky** (`StylisedSky.shader`): the flat fbm cloud plane became **ray-marched cumulus**: 28 steps through a slab above the camera, a domain-warped 2D coverage field that rises from a flat base to a rounded top, one light step towards the sun (shaded bases and sides), a silver lining near the sun, far clouds sinking into the haze. Interleaved-gradient jitter hides the step slices (plain per-pixel noise read as grain without TAA; no jitter showed bands). Sky colours less saturated (zenith 0.30/0.52/0.84).
- **Grade** (`CircuitVolume`): contrast 18 → 6, saturation +8 → −6, exposure 0.35. ACES stays (the floor shares it; see the dive's tonemapper note).
- **Road**: light grey stadium surface (tint 0.27 → 0.64) with a calmer, finer texture (fewer, softer speckles). The dive ribbon follows (`roadAverage`).
- **Grass**: cooler and less neon (lawn 0.33/0.49/0.38).
- **Trees** (`FoliageMeshes`, `Foliage.shader`): broadleaf crowns are a core plus 10 lumpy clumps on a golden-angle shell with limbs to the lower ones (was one blob + 4); in the shader, two octaves of 3D noise around each tree give **leaf clusters** (darker gaps, brighter tips, tilted normals; faded out by 90–320 m). About 1 in 8 trees turns yellow-ochre and some deep green. Leaves a little darker; fewer pines (6–50 % by distance, was 20–75 %).
- **Park**: trees can stand from 55 m off the centreline (was 80), thin out less near the track (50 % → full at 150 m), and the small clumps are more common; the big woods are as before (the 80 000-instance budget).
- **Stands** (`StadiumBuilder.StandBuf`): a cantilevered roof reaching 2.5 m past the front wall, a dark underside with tapering girders at each column and lamp panels along the front edge.
- **Car** (`CarPaint.shader`): a clear coat (URP `_CLEARCOAT`) on painted parts.
- **Cost:** High at the grid 2.5 → 2.8 ms GPU in the Editor (1.9 → 3.5 M triangles, mostly the trees' near LOD; Ultra 11.5 M). 100 EditMode tests pass; the dive check shows only the expected flags.
- **Self-grade** (1–10, closeness to the references; before → after): sky and clouds 4 → 7; grade and light 4 → 6; road 3 → 6; grass 4 → 5; trees 3 → 5; park density and composition 3 → 4; stands 3 → 5; barriers and edges 5 → 5; car 4 → 4.5. Overall ~3.7 → ~5.3.
- **Problem areas (next rounds, biggest first):**
  1. *Light:* the references are path-traced-looking (bounce light, soft sky occlusion under trees and stands, warm sunlit / cool shade split). Ours is sun + flat ambient + SSAO. Options: a stronger, bluer sky ambient with darker ground bounce, contact shadows, baked AO into the generated meshes (stands, barriers), a sun-glare / lens flare.
  2. *Trees:* still smooth blobs up close; real crowns need alpha-tested leaf cards (with a shadow/depth pass and an impostor for the far woods to pay for them).
  3. *Composition:* wide open mown lawns. The references have woods right up to the track, water, and roads crossing over each other. Forest floor (darker, undergrowth) under the woods; bushes along the barriers; a lake option in the ground.
  4. *Barriers:* flat slabs with an accent top; the references use a rounded white profile with an accent band and lights.
  5. *Stands and crowd:* voxel spectators and plain concrete; big screens, seat colours in blocks, LED ribbons.
  6. *Car:* simple shapes and decals; more panel detail, a halo, a darker diffuser and number boards.
  7. *Road detail:* panel seams, painted logos and tyre marks.
- **Round 2** (problem areas 1–4):
  - *Light:* sun lower (52° → 42°, longer shadows and more modelling), warmer (1/0.93/0.82) and a little stronger (2.1 → 2.5); sky ambient bluer (0.50/0.64/0.92) and the ground bounce darker, for a warm-sun / cool-shade split. Set on `CircuitLook` in both Floor and TrackLab.
  - *Trees:* **leafy outlines**: near the crown's silhouette the leaf-cluster noise clips holes (`LeafCut`, the same cut in the forward, depth, depth-normals and shadow passes, so depth and shadows match; fades out by 120–380 m). The material is in the alpha-test queue now. Crown tops are no longer brightened (the woods read lime from above).
  - *Forest floor:* the ground's vertex colour carries the woods cover in blue (`FoliagePlacer.WoodsAt`, the same noise the planting uses); the ground shader darkens and browns it with patchy litter under the woods.
  - *Walls:* a white wall with a rounded bull-nose top and an accent band at its foot (was grey concrete with an accent cap), like the references' barriers.
  - *Composition:* tree lines run 66–115 m out (was 100–140), on more of the lap, with a looser broadleaf row behind most of them.
  - Measured: High 2.7 ms GPU at the grid (unchanged); 100 tests pass. Dive check: 40 flags (was ~28); the extra ones are the grass disc spreading (stronger contrast now) and, after the swap, the trees' grow wave, now closer to the camera. Both gradual, no pops.
  - Grades: light 6 → 6.5, trees 5 → 6, composition 4 → 5, barriers 5 → 6.5. Overall ~5.9.
  - Still open: 2 (impostors / leaf cards), 3 (water, crossings), 5 (crowd, screens), 6 (car), 7 (road detail).
- **Round 3** (problem areas 5 and 7):
  - *Road slabs:* the road texture carries a thin sawn joint along two tile edges, so the surface reads as ~4 m concrete slabs with a joint down each third of the road, like the references' stadium surface (mipmaps fade it out in the distance).
  - *Crowd:* everyday clothes (whites, greys, denim, navy, black, a few brights) plus 30 % in the team colour, instead of ten saturated colours; the stands read as a crowd, not confetti.
  - Grades: road 6 → 7, stands 5 → 5.5. Overall ~6.1.
  - Still open: leaf cards / far impostors, water and road crossings, big screens and LED ribbons on the stands, the car's detail, tyre rubber on the racing line.
- **Round 4** (the car):
  - *Reflections were never rendered* (bug since the project template): every quality level had **realtime reflection probes off**, so `CircuitLook`'s on-demand probe never got a texture, and our custom shaders lacked the `_REFLECTION_PROBE_BLENDING / _BOX_PROJECTION / _ATLAS` variants that Forward+ needs to sample probes at all. Both fixed (`QualityPresetsBuilder` turns the probes on; `CarPaint` and `Dressing` compile the variants; Ground and Foliage are rough and skip them). The paint's clear coat and the metal rims now reflect sky and road. Cost: none in steady state (High 2.6 / 2.9 ms GPU, as before); the dive swap's all-faces probe render gives no frame over 20 ms.
  - *Livery:* a big number roundel draped over the engine cover (`ConformingDecal`, a grid that follows the loft) reads from the chase cam, like the references' top numbers; the fin and its small numbers are gone. Accent pinstripe on the two-tone split and panel seams (nose cone, engine cover, sidepod hatch) in the shader, anti-aliased and faded below a pixel.
  - *Parts:* carbon rear wing endplates with a painted top edge (the rear no longer reads as two red slabs), a gearbox crash structure carrying the rain light (brighter at rest), and tyre rubber, carbon and rims at believable albedos (they were ~0.6 % linear, i.e. black holes).
  - Grades: car 4.5 → 6.5 (shape is still simple: no suspension springs, bargeboards or a detailed floor; one livery layout). Overall ~6.5.
  - Still open: leaf cards / far impostors, water and road crossings, big screens and LED ribbons on the stands, tyre rubber on the racing line, the car's shape detail.
- **Round 5** (stands and road):
  - *LED:* every stand carries an LED ribbon along the top of its front wall (brand boards glowing on a black band, like the references' logo ribbons) and a big 8:1 LED board on two legs on the roof's front edge, facing the track. Both are emission through the dressing atlas (`uv1.w`), so they fade with the dive's dressing fade.
  - *Rubber:* the racing line is laid as two tyre tracks (±0.85 m) with a lighter strip between, patchy along the lap (Perlin on distance), and stronger (26–48 % darker × 0.6–1.3) so it reads on the light concrete.
  - *Dive:* the band ribbon ends the morph at `ribbonEndGain` (1.8) × the road colour. It is lit by the bedroom until the swap and by the circuit's sun after, so on the light road the strip jumped ~2.3× brighter on the swap frame. How bright the bedroom lights the band depends on where it lands (1.5–2.3× measured), so 1.8 is a compromise; the swap frame is no longer flagged.
  - Grades: stands 5.5 → 6.5, road 7 → 7.5. Overall ~6.8.
  - Still open: leaf cards / far impostors, water and road crossings, the car's shape detail, video content on the boards (they show static brands), and a pale flash when a stand next to the start grows in during the swell (the lawn-coloured fade lit by the sun on the roof slope; since M6i).
- **Round 6** (water, and two fixes):
  - *Pale stand flash fixed:* not the sun on the roof slope after all. `Shader.SetGlobalColor` passes its value through as is (unlike `Material.SetColor`, which converts sRGB colours in a linear project), so the lawn and road colours the dressing fades from were 3–6× too bright: a faded stand (and the barriers, as thin white lines) showed as a pale slab during the swell. Both are now passed `.linear`; a flat stand at swell 0.03 matches the lawn to within 1/255.
  - *Lakes* (`GroundLakes`, pure): 1–3 irregular basins per park (radius 55–150 m, three-harmonic shoreline) on level ground (the bank rises ≤ 8 % of the radius), with the whole bank ≥ 85 m from the centreline (stands and towers reach ~70 m) and inside the fine ground grid. The first one is a small lake beside the circuit if one fits. They are cut into the ground after the road's height blend (`GroundSurface.HeightAt`/`FieldAt`): bed below the level inside the shore, a gentle bank outside so the water mesh's edge (s = 1.06) tucks under it. Trees keep their trunks ≥ 2.5 m from the shore. Tested: `Lakes_HoldLevelWater_ClearOfTheRoad`, `Lakes_AreDeterministic_AndTreesStayOnDryLand`.
  - *Water* (`Water.shader`): opaque and glossy, URP BRDF for the sun's glints and diffuse, wind ripples from drifting layers of the ground noise (finite differences), Fresnel reflection of the bare sky with a dark band at the horizon for the woods around. Faded in from the lawn like the dressing, hidden with it at the swap.
  - *Sky cubemap:* the reflection probe at the start sees stands, arches and tree lines all round (one lake reflected trunks and canopy brown), so `CircuitLook` also renders the skybox alone into a 128² cubemap (`_RbrSkyCube`) for the water.
  - *Probe set back:* the probe sat right under the start arch, whose accent paint filled the top of every reflection (car roofs looked tinted all lap). It now renders 40 m behind the start / followed car (`ProbeSetBack`).
  - Checks: 102 tests pass; perf unchanged (High 2.7/3.0 ms GPU); divecheck 30 flags (53 before); the swell is clean apart from the camera's fast spin at the swap (mean Δ 1–5), where a very faint outline of a stand next to the start is still just visible.
  - Grades: woods & park 6.5 → 7 (water in the park; from the road a lake 120+ m off on level ground is only a sliver, the references see theirs from raised roads). Overall ~7.0.
  - Still open: leaf cards / far impostors, roads crossing over each other away from the track, the car's shape detail, video content on the boards, a sea or lake horizon behind the backdrop hills.
- **Round 7** (the woods come up to the circuit):
  - *Cover:* the big woods (1100 m noise) cover about half the park (was a fifth), smaller copses (380 m noise) sit between them, and along about half the lap a belt of woods runs 40–220 m from the road, so the forest reaches the circuit wherever the big woods don't. Trees may stand from 40 m off the centreline (was 55; gravel ends ≤ 32 m out), full density from 120 m (was 150). On the backdrop hills (2.6–4 km out) the big woods shrink back to round 6's cover.
  - *Density:* up to four trees per 30 m cell inside the woods (was three; cover thresholds 0.35/0.65/0.9). From 850 m to 1.9 km out this fades to one tree per cell, up to 1.45× bigger (seen only from the air or the hills).
  - *Wall of leaves:* undergrowth at the woods' edge (bushes 1.1–2.1× size, at 60 % of edge trees) and young trees/bushes between the trunks inside the woods, so from the road the woods read as a mass of leaves, not an orchard of trunks. Crowns are stretched 0.82–1.3× tall (`FoliageInstance.stretch`). Bark is grey-brown (the warm one read orange in the sun). Bushes cast no shadows.
  - *Cost:* the plan stays within the 80k-instance test budget (the backdrop thinning keeps it there; ~77k on the test blob). Near-tree LOD and tree shadow distance shortened on every preset (High 520 → 290 m / 300 → 220 m). A/B in the Editor at the grid, High: GPU 2.8–3.1 → 3.4–3.5 ms (trees ~0.9 → ~1.3 ms), so ~2.4 ms in a player and ~12 ms on a GTX 1660, inside the 60 fps budget.
  - Checks: 102 tests pass; divecheck 37 flags, all in the bedroom part apart from the swap frame (the woods grow in cleanly).
  - Grades: woods & park 7 → 8 (shots `Logs/LookShots/m6m_25`). Overall ~7.2.
  - Still open: leaf cards / far impostors (the trees are still smooth blobs up close), roads crossing over each other away from the track, the car's shape detail, video content on the boards.
- **Round 8** (leaf cards):
  - *Cards:* the near broadleaf, poplar and bush meshes keep a slightly shrunk solid core inside a shell of alpha-tested leaf cards (`FoliageMeshes.Builder.Cards`: 8 per clump, 24 per poplar, 12 per bush; 1.2–2.1 m, mostly outside the core, tilted off the surface at random, both windings, normals from the crown like the blobs). uv.z = 1 marks a card; the shader cuts it to the leaf texture in every depth-writing pass (forward, shadow, depth, depth-normals) and skips the blob silhouette cut there. Cost: +220 / +96 / +48 triangles (broadleaf 1176, under the 1400 budget).
  - *Leaf texture* (`FoliageMeshes.LeafTexture`, drawn in code, 256², global `_RbrLeafCards`): ~300 small pointed leaves filling a disc (34 % coverage), each a little lighter or darker with a midrib. Every mip's alpha is rescaled so the same fraction passes the 0.5 cut, so cards keep their fill in the distance. (A first try with ~90 larger leaves fanning out from the middle left the centre empty: every card read as a ring.)
  - *Shade:* the near core is darker (× 0.68, the shaded inside of a crown), so the cards read as the lit outer leaves rather than dark patches on a bright blob; the far meshes' leaves × 0.86 to match the average at the LOD switch. Card casters are pushed 0.35 m away from the light (a thin double-sided plane with the crown's normal shadows itself in blotches otherwise).
  - Note: `unity recompile` does not reimport shaders: after editing a `.shader` from outside, `AssetDatabase.ImportAsset(path, ForceUpdate)` (or focus the Editor) before taking shots.
  - Checks: 102 tests pass; perf unchanged (High 3.4/3.7 ms GPU at the grid, trees ~1.3 ms); divecheck 28 flags: the post-swap ones are camera motion plus leaf-card shimmer in the check's 384×216 frames, gradual, no pops.
  - Grades: trees 6 → 7 (shots `Logs/LookShots/m6m_27`). Overall ~7.4.
  - Still open: far impostors (the woods beyond 290 m are still the blob LOD), roads crossing over each other away from the track, the car's shape detail, video content on the boards.
- **Round 9** (the car's rear end):
  - *Exposed rear suspension:* the engine cover now ends at z = −2.08 (was −2.42) with a carbon cap, and the gearbox runs forward to meet it, so the back of the car shows its mechanics like the references' cars: a rocker per side on the gearbox, and two coil-overs (chrome damper in a bright yellow `Spring` coil, `CarModelMeshes.Helix`) lying across the gearbox to a centre mount. They sit just above the beam wing's line, where they show from the chase cam (laid back along the gearbox, the beam wing hid them). The exhaust has a bracket to the gearbox. Near LOD only.
  - *Pushrods:* an animated rod per wheel from the bottom of the upright up to the chassis (front) or the rocker (rear), via `CarModel.AddRod`; all suspension rods are round tubes now (flat boxes read as slats).
  - Checks: 102 tests pass; perf unchanged (High 3.4/3.8 ms GPU; the cars ~0.3 ms); divecheck 29 flags, the racing ones are the start lights.
  - Grades: car 6.5 → 7 (shots `Logs/LookShots/m6m_28`, car views). Overall ~7.5.
  - Still open: far impostors, roads crossing over each other away from the track, the car's front (wing detail, bargeboards), video content on the boards.
- **Round 10** (the woods' colour and depth):
  - *Darker leaves:* `Foliage.mat` tint 1 → 0.76/0.74/0.66. The foliage vertex colours are linear albedo, and green 0.32 linear (~0.6 sRGB) is two to three times brighter than real foliage: the woods read lime against the references' deep greens, and from the air they barely separated from the lawn. Now they read as forest, and the yellow-ochre trees stand out. (0.68 went black-green seen from above, as in the dive.)
  - *Far crown shade* (`Foliage.shader`, vertex): beyond the trees' shadow distance nothing shades the woods, so they read flat; from 150 to 600 m each crown darkens towards its foot (× 0.6 → 1.05 by its height in the crown, from the sway weight), as neighbouring crowns shade each other. Cost: a few vertex instructions.
  - Checks: 102 tests pass; divecheck 43 flags (14 after the swap, was ~6): camera motion over the woods, whose higher contrast with the lawn now crosses the per-cell threshold more often; frame diffs show edges moving, no pops.
  - Grades: trees 7 → 7.5, woods & park 8 → 8.5 (shots `Logs/LookShots/m6m_30`). Overall ~7.7.
  - Still open: far impostors (the far crowns are still faceted at ~300–600 m), roads crossing over each other away from the track, the car's front, video content on the boards.
- **Round 11** (clouds and stand roofs):
  - *Cloud streaks:* the cumulus showed vertical streaks down their sides, worst near the horizon. Two causes. (1) The march: a coarse step there is long and a cloud went opaque within one or two steps, so the step slices showed through the dither. Now the march takes coarse steps through clear air; on the first hit it steps back (never past the last sample) and marches the cloud at 0.3 of a step, going coarse again after four clear fine steps so farther clouds still get samples (up to 44 iterations, was 28). (2) The shape: a 2D field extruded straight up, so its fbm detail ran down the walls. The domain warp now grows with height (clouds lean and twist), and a height-slanted erosion noise, strongest near the base, breaks up the columns.
  - *Stand roofs:* from the arch, the wide shot and the air the roof top was one blank light slab. It is sheet metal now: bays between the columns in three greys, a glazed strip across each bay, a dark gutter along the back and standing-seam ribs every 2 m down the slope (`StadiumBuilder`, `RoofSheet`/`RoofRib`/`RoofGlass`).
  - *Tools:* the shot, dive, perf and autopilot-lap tools set `Application.runInBackground` on entering Play mode. Driven from the command line, the Editor usually lacks focus, and Play mode then stalled at frame 2 (the project setting is off and stays off).
  - Checks: 102 tests pass; perf unchanged (High 3.4/3.9 ms GPU at the grid); divecheck 35 flags, the swap clean, the post-swap ones camera motion.
  - Grades: sky and clouds 7 → 7.5, stands 6.5 → 7 (shots `Logs/LookShots/m6m_34`). Overall ~7.8.
  - Still open: far impostors, roads crossing over each other away from the track, the car's front, video content on the boards, roof ribs that alias a little at the far end of a long stand.
- **Round 12** (clouds and arches):
  - *Billowy clouds* (`StylisedSky.shader`): the cumulus read as soft smears, the references' as crisp heaps. Near a cloud's surface a billow term (two octaves of `|2n−1|` noise, slanted with height like the erosion) erodes along the creases, so the surface splits into rounded puffs, more towards the top than the flat base. Crisper edges: softness 0.12 → 0.07 (`StylisedSky.mat`), extinction 14 → 26. Towards the horizon the slab is seen edge-on and perspective drew the billows out into horizontal brush strokes, so there (`d.y` < 0.22) the billows fade to 20 % and the edges soften to 2.5×. Cost: two noise lookups per sample, only near a cloud's surface.
  - *Swept arches* (`StadiumBuilder.BuildArch`): the start and sector arches were box gantries; now each is a rounded tube (rounded-rectangle profile, colours changing at the middle of each corner) swept along a half-ellipse from leg to leg, with a white crown, graphite faces and an accent underside. The feet run straight down into the ground. The start arch (tube 1.8 × 2.1 m, 9.5–12 m high) carries the brand along the curve on both faces of each haunch (a band mapped to the atlas in the face's plane) and a sign box at the apex with the brand between checkers; the start lights hang under it. Sector arches are slimmer (1.1 × 1.3 m, 8–10 m) with the sector label on a small apex sign. The glow strips follow the inner edge of the arc. Colliders: the two feet up to 4 m above the road.
  - Checks: 103 tests pass. Divecheck 48 flags: in the bedroom part, the grass disc spreading (as in round 2), and after the swap, camera motion over the start stand. The new arch grows in with the dressing, no pop. The perf check plays a different bot round each run (two runs drew 15.5k and 25.3k trees), so the run with the old sky shader can't be compared with the run with the new one. High at the grid measured 4.0–5.0 ms GPU here, depending on the round.
  - Grades: sky and clouds 7.5 → 8, stands and dressing 7 → 7.5 (shots `Logs/LookShots/m6m_41`). Overall ~8.0.
  - Still open: far impostors, roads crossing over each other away from the track, the car's front, video content on the boards, heavy haze in the aerial shot (the references see a clear far horizon), a perf check with a fixed track so A/B runs compare.

- **Round 13** (bedroom, circuit and sound, 2026-12-13)
  - The bedroom and the race share a chequered motif. The rug has a woven border, two-tone treetops and water highlights. The lens eases its blur as the throw leaves the hand. The UI Toolkit lobby now has a toy-box title, compact controls and blueprint-style previews. Player names use dark ink for legibility. The race HUD gives position and speed a dark backing.
  - The stadium includes twelve drifting hot-air balloons in one mesh, with repeatable placement based on the circuit accent. Layered distant hills, brighter clouds and lighter fog give the horizon more depth. Cars have wing and sidepod details, endplate numbers and tyre contact shading driven by the existing suspension hits. These are visual changes only.
  - A local throw plucks as the band leaves the hand. The bedroom theme fades during the dive. The race loop *Slipstream* starts at lights out, ducks when the local car finishes and gives way to the one-shot *Podium* theme at results. Both use the existing Music and Master settings. Car one-shots have their own audible source level, with a single blow-off per throttle lift.
  - The eight-car grid check exposed an overpass rising through cars as the world unfolded, flipping them before the start. Each owner now holds its car in place until the visible circuit reaches its full height. In a forced figure-eight test, all eight cars settled on four tyres and launched without resets. This does not change driving physics or limit where the track can cross itself.
  - In the recorded launch, nearby engines and birds competed with the score. The running mix now favours the local car and music, with quieter birds at speed and more variation in the V6 firing pulses.
  - All 107 Edit Mode cases passed, including checks for the imported score, exhaust attack, decal coverage and balloon placement.

- **Round 14** (park circuit fidelity, 2026-12-13)
  - The four images in `Assets/Inspiration` informed the daylight park, the long sun reflections and the illuminated stadium. The game keeps its own cars, branding and procedurally generated tracks. The chase camera follows at 6.15 m with a 58° to 66° field of view. The dive uses the same end pose.
  - The new concrete shader uses road UVs for brushed aggregate, recessed joints and grip dimples. The ribbon and the road share a flat finish during the scale swap. Wider shoulders, kerbs, barrier trim and bridge fascia share each circuit's accent. The collision meshes and driving model are unchanged.
  - The double arch, LED seams, roof framing and spectator sections share the existing dressing material. The board atlas uses the project's Titillium Web Black font. Run **Rubberband Racing → Art → Refresh circuit finishes** to bake the signs and assign the road shader without rebuilding terrain or other materials.
  - The engine cover carries a larger slanted number. The wing houses brake lamps and three live speed digits on both detail levels. The emitter and trail positions still follow the car mesh. The world uses a 23° sun, warm and green tree clusters, layered ridges and a denser tree line along straights.
  - All 108 Edit Mode tests passed, including rear display fit on both meshes. TrackLab captures covered routes 0 and 3. The 1080p, eight-car Editor check on an RTX 5080 measured median GPU times of 3.9 ms on High and 5.3 ms on Ultra. The dive check retained a small grass and edge change at the swap after the road brightness was matched.
- **Round 15** (the bedroom on the horizon, 2026-12-13)
  - The bear, alphabet blocks, toy car, ball and locomotive reappear as weathered stone shapes on distant hills. `ParkToys.Plan` chooses up to one dry site per toy, each at least 2.55 km from the track centreline and 1.8 km from the others. The bear lies on its side. Tilted blocks and half-buried forms sit in broken rock, with the original toy meshes and lettering supplying the relief. The room keeps the toys in full colour.
  - The ruins share one mesh without colliders. `Art/Sky/RidgeLight.hlsl` supplies the slate and forest colours for the sky and the visible ridgelines. The air between the camera and the far hills softens the terrain, trees and stone together.
  - Branched broadleaf trees, layered conifers and irregular poplar crowns have separate near and far meshes. Leaf sprays, bark streaks, backlighting, local colour variations and a gradual change in leaf detail keep the woods readable from the chase camera and through the descent.
  - Spectators sit, lean, stand, wave and hold scarves. Their clothes, hair, eyewear, caps and poses vary within each section. Each stand still uses one mesh, with aisle rails, ribbed end panels and a lit roof. The existing crowd response drives the animation.
  - `LookShots` includes the crowd, a view across the valley and long-lens views of each ruin. The landmark test checks the saved throws and a synthetic loop for repeatability, unique sites, road and lake clearance, spacing, partial burial and mesh budget.
  - The 1080p grid check with seven bots on the RTX 5080 measured median GPU times of 4.0 ms on High and 5.0 ms on Ultra in the Editor. TrackLab routes 0 and 3 show how intervening hills and trees hide parts of the ruins. The handoff from the band still has a slight change at the grass edge.
- **Round 16** (toys in the high mountains, 2026-12-13)
  - The toys moved from sites on the playable terrain to the far ridge in `StylisedSky`. The sky has a fixed horizon, so each toy keeps its bearing alongside the same peaks as the camera moves. The darker ridge, the actual hills, trees, balloons and track sit in front. The track builder no longer clears trees for toys or creates a toy mesh or material override.
  - On the route 3 start straight, the bear leans against the right summit at 342° and the blocks appear on the left at 310.5°. The train, car and ball interrupt the skyline on other bearings. The summit heights are 0.147 to 0.155 in the sky shader's vertical direction coordinate, around 8.5° to 8.9° above the horizon.
  - `ParkToys.Bake` projects the actual toy meshes into a linear atlas of surface normals, occlusion and coverage. After changing the poses or toy geometry, run **Rubberband Racing → Art → Bake mountain relief** to regenerate `Art/Sky/MountainRelief.png` and its material binding. The sky shader adds stone fractures, sun and snow, with haze towards the feet of the mountains. The room geometry, band throw and driving rules are unchanged.
  - The summit test checks each bearing, separation, snow line and the area of visible relief. The camera checks use the full track, the driving view and a long lens on the high mountains.
- **Round 17** (pinching the rubber band, 2026-12-13)
  - `HandCursorArt` draws a child's hand with three fingers tucked under the palm, a moving thumb and index finger, and a blue racing cuff. Five poses share one grip point. The cursor builds the textures once at startup and selects the pose as the hand opens or closes.
  - During a tug, `HandCursor` projects the pinched node after the simulation and camera move. The inside edge of the contact shadow narrows at tight turns to prevent dark spikes beneath the fingers. Throw and tug rules are unchanged.
  - `BedroomTests.HandCursor_PinchesAtItsAnchor` checks that both fingertips reach the grip line, meet at the anchor and move farther apart with each pose. It also checks the outline and the space around the whole hand.

**Loops are never broken** (playtest feedback, 2026-12-05: "loops are still being broken up… that ruins the entire point of the game. Tracks should be allowed to get crazy"). Every crossing of the thrown band is now a bridge in the driven track, guaranteed by `LoopTests` over a corpus of 70 crazy bands (`Tests/EditMode/LoopyBands.cs`: 1–8 curls, rings of loops, random harmonics; 211 crossings) plus the saved throws. What used to break loops, and what replaced it:
- **Untangling** (2-opt) for crossings under 35°, beyond 6 bridges, or when the bridge levels "didn't fit": gone. All crossings become bridges at any angle (shallow ones get a longer deck). The level check was a two-level model (lower road always at ground level), so any loop shorter than ~two ramp lengths "had no clearance" and was cut open; now it only picks which pass goes up, in a model where the upper pass humps and the lower one dips (superposed; exhaustive up to 12 bridges, then greedy flips).
- **Relaxing pulled loops shut like a slipknot** (pushing the tails of a crossing apart drags the crossing into the loop): `Relax` now has a topology guard. An iteration that changes the number of crossings is undone and retried at half strength (`Polyline.CountCrossings`, a fast grid-based count).
- **Smoothing and resampling** shrank tiny loops or cut them off at a band node: the band is resampled keeping every node, smoothing stops before it would close a loop, and straightening for the grid only accepts a stretch that keeps every crossing.
- **Small loops are grown** (`InflateLoops`): a loop shorter than 440 m is scaled about its own crossing point (shape and crossing angle kept) so its bridge has room for ramps; halved if it would hit another part of the track.
- **Room:** bands with more than two loops get a longer lap (+350 m per extra loop, up to 5.8 km).
- **Heights:** if the height solve can't meet its limits, it retries without hills and with ever steeper ramps and sharper crests (limits × 1.35 … 4) instead of giving up. Worst case in the corpus: 16 % ramps; every crossing keeps ≥ 8 m clearance.
- **The grid:** a knot of loops may have no proper 200 m straight. The host used to throw such a winning band away ("can't become a track"); now `StartGrid` falls back to the best stretch available (least turning and height change; `Relaxed(..)`, still reported as `NoStartStraight`), so a crazy band is always raced. The grid straightening window is longer and may run over/under a bridge when nothing else is free; the flat zone first keeps clear of bridge ramps.
- Settings `bridgeMinAngle` and `maxBridges` are gone. Generation is slower on knotty bands (up to ~1.2 s for 7–8 loops; ~0.4 s average over the corpus).

**Alpine festival visual pass (2026-12-14)**

- The bedroom's illustrated Alpine Playmat previews the same bear, balloons and observation wheel found in the race. `Bedroom.playmat` holds the print, with the original generated town as a fallback. A teddy holds a chequered flag at the far edge. The window light reaches across the rug and the grass spreads with a gold edge during the dive.
- Floor and TrackLab share a lower circuit sun and blue skylight. The mountain silhouettes rise above the trees. Amber haze separates the nearer slopes facing the sun. The graphite road reflects the sky cube used by the lakes and keeps the original flat colour at the scale swap.
- `StadiumPlan` searches beside the stands for level, dry ground at least 85 metres from the centreline. When a site fits, `FestivalWheel` builds the structure, spinning rims and 24 level cabins in one mesh. The dressing shader rotates them around the axle in all passes. The footprint excludes trees. Trackside flags follow concrete barriers clear of the stands. The start arch emits confetti at lights out and on each completed lap.

**Sunlight and road reflections (2026-12-14)**

- `CircuitOptics` runs in the three URP renderers after the opaque image is available and before particles. It follows `CircuitLook` through the dive. The room, probes, UI cameras and Low preset skip the feature.
- Medium, High and Ultra integrate 14, 24 and 40 shadow samples per ray at 1/4, 1/3 and 1/2 resolution per dimension. A depth-aware filter reconstructs the light. The valley and sky share a drifting cloud field. The visible fraction of the solar disc controls flare.
- High and Ultra redraw only the visible road surface with `CircuitReflection`. Rays trace the current frame's opaque image and depth, falling back to the sky cube for missed or offscreen hits. Transparent effects are excluded from reflections. The rear tyres kick up spray on the same broad wet patches. Moisture affects visuals only. Grip, braking and handling stay the same.

## 15. Gamepad support (2026-12-14)

Goal: the whole game can be played with only a controller (no mouse or keyboard). Mouse and keyboard keep working; whichever device was used last is in charge (hints, cursor and controls switch with it).

**Layout** (Xbox names; the Input System maps other pads to the same positions)

| Where | Control |
|---|---|
| Menus (offline menu, lobby, vote, settings) | D-pad / left stick move, A press, B back, left/right change sliders and dropdowns, Start opens/closes settings |
| Text fields (driver name, join code, LAN address) | A opens an on-screen keyboard (A types, X deletes, B or DONE closes) |
| Throw | Right (or left) stick: pull back to grab the band, flick forward to throw; a curved flick spins it. Letting the stick spring back just drops it into the hand |
| Tug | Left stick moves the hand cursor, hold A (or RT) on the band and pull, let go |
| Floor camera | LB / RB zoom, right stick pans (not while the band is in hand: that stick throws) |
| Watching other bands | D-pad left / right steps through the tiles (once your band is done), B back to yours |
| Start pick (winner) | Stick slides the start line along the band (the way you push on screen), D-pad right / left forward / back along the race; hops over corners with no room for the grid; A confirms |
| Race | RT throttle, LT brake, left stick steer (unchanged), Y reset, RB / D-pad right next car, LB / D-pad left previous, B back to your car |
| Practice (offline rug) | Y rethrow, X new round, View add a band, L3 switch band |
| Time trial (TrackLab) | Y reset, View back to the grid, X autopilot, B exit; Start drives from the lab |

**How it is built**
- `Core/GameInput` (created at startup, runs first each frame): tracks the last-used device, owns the pad's virtual pointer (left stick, 0.85 screen heights/s at full tilt, squared response for fine aim) and exposes `PointerPosition / PointerPressed / PointerHeld` (mouse or pad), `PadPressed`, `KeyPressed` (off while a text field has the keyboard) and `BackPressed`. While a menu owns the pad (`PadInMenu`, latched for the frame) gameplay never sees the pad's sticks or buttons, so A on a menu button can't also grab the band and B leaving a menu doesn't also leave spectating.
- `UI/PadNav`: our own pad navigation for the code-built UI Toolkit screens. **UI Toolkit's built-in pad navigation is switched off**: the project-wide `InputSystem_Actions` UI map now binds Navigate/Submit/Cancel to the keyboard only. Left in, it focused menu buttons on any stick push and fought the hand cursor on the rug. Each frame `LobbyUI` names the screen the pad drives (keyboard → settings → vote cards → offline menu → lobby, plus the corner Leave/Settings buttons) and a preferred control. PadNav moves a `pad-focus` highlight spatially between controls, presses buttons (a `NavigationSubmitEvent`, plus a synthetic `ClickEvent` for the click sound and for vote cards, which are marked `pad-item`), toggles toggles, steps dropdowns and sliders. A new screen takes the pad automatically; in the menu and the lobby B hands the pad back to the rug (to warm up), D-pad up returns to the menu. A screen that was just shown has no layout yet, so the preferred control is taken once it does.
- `UI/OnScreenKeyboard`: digits, letters (aA for lower case), `. - _`, space, delete, done. Edits go straight into the field.
- The settings panel shows a *Leave session* button in a session, so a pad can leave mid-round (the corner Leave button is only reachable from menus).
- Throw tuning: release speed = stick speed × `padSpeedPerUnit` (0.13 m/s per stick-unit/s): the scripted test flick (~19 units/s, back to front in ~0.1 s) gives ≈ 2.5 m/s and lands mid-mat; at 0.18–0.21 the same flick slid off the far edge. Like `BandSimSettings`, the Floor scene's serialized value overrides the code default.

**Verified** in play mode with a virtual gamepad injected through the Input System (no mouse or keyboard input): menu → keyboard name edit → settings sliders → host LAN → bots, laps, self-vote toggle → start round → flick throw (lands on the mat) → tug (pinch, pull, release, tug used) → vote → start pick slid with the D-pad and stick and confirmed (the host used the picked spot) → race throttle, Y reset, RB / D-pad spectate, B back → results → back to the lobby with *Start round* selected.

**Open:** a hands-on try with a real pad (flick speeds vary by hand and pad: tune `padSpeedPerUnit`; cursor speed; whether right-stick panning is wanted). Button glyphs are text ("A", "LB"), Xbox-style.
