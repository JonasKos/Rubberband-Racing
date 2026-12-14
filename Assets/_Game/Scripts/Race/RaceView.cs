using RubberbandRacing.Band;
using RubberbandRacing.CameraControl;
using RubberbandRacing.Core;
using RubberbandRacing.Look;
using RubberbandRacing.Net;
using RubberbandRacing.Track;
using RubberbandRacing.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RubberbandRacing.Race
{
    /// <summary>
    /// Client-side presentation from the start pick to the results: builds the full-size track world (hidden) as
    /// soon as the winning track is known, plays the dive (<see cref="ScaleSwapTransition"/>) in sync with everyone,
    /// hides the floor at the swap, then hands the camera to the chase cam on the local car. Tab spectates other cars.
    /// Going back to the lobby tears it all down and restores the floor.
    /// </summary>
    public class RaceView : MonoBehaviour
    {
        public FloorCameraController floorCamera;
        public CarCamera carCamera;
        public PhaseView phaseView;
        [Tooltip("The race world's materials (M6f).")]
        public TrackArt art;

        public static RaceView Instance { get; private set; }
        /// <summary>The car the camera follows (own car, or a spectated one).</summary>
        public NetworkCar Target { get; private set; }
        public bool InRace => _world != null && _world.Visible;
        /// <summary>The dive has finished and the chase cam is on.</summary>
        public bool DiveDone => _diveDone;

        GamePhaseManager _gm;
        bool _attached;
        TrackWorld _world;
        Coroutine _building;
        RaceTrack _worldTrack;
        bool _startLineSet;
        ScaleSwapTransition _dive;
        bool _diveDone;
        Camera _cam;
        // Saved floor camera state
        float _savedFov, _savedNear, _savedFar;
        CameraClearFlags _savedClear;
        Color _savedBg;
        bool _savedCam;

        void Awake()
        {
            Instance = this;
            _cam = floorCamera ? floorCamera.GetComponent<Camera>() : Camera.main;
            if (carCamera) carCamera.enabled = false;
        }

        void OnEnable() => GamePhaseManager.InstanceReady += Attach;
        void OnDisable() => GamePhaseManager.InstanceReady -= Attach;

        void Attach(GamePhaseManager gm)
        {
            if (_gm != null) _gm.PhaseChanged -= OnPhaseChanged;
            _gm = gm;
            _attached = true;
            gm.PhaseChanged += OnPhaseChanged;
        }

        void OnPhaseChanged(GamePhase from, GamePhase to)
        {
            if (to == GamePhase.Lobby || to == GamePhase.ThrowTug || to == GamePhase.Vote) Teardown();
        }

        void Update()
        {
            if (!_attached) return;
            if (_gm == null || !_gm.IsSpawned)
            {
                // Left the session (or the host went away).
                _attached = false;
                _gm = null;
                Teardown();
                return;
            }
            var phase = _gm.Phase.Value;
            bool racePhase = phase == GamePhase.Transition || phase == GamePhase.Racing || phase == GamePhase.Results;
            if (phase != GamePhase.StartPick && !racePhase) return;

            // Build the world as soon as this client has the winning track (before the dive, so it doesn't hitch).
            var track = RaceTrack.Current;
            if (track == null || !track.Valid) return;
            if (_world == null || _worldTrack != track) BuildWorld(track);
            // It is built over several frames (M6l); nothing below needs it until it is ready.
            if (!_world || !_world.Ready) return;
            if (TrackWorld.Current != _world) TrackWorld.Current = _world;
            if (!_startLineSet && _gm.StartChosen.Value)
            {
                _world.SetStartLine(track.grid, _gm.StartDistance.Value, _gm.StartReversed.Value);
                _startLineSet = true;
            }
            if (!racePhase || !_startLineSet) return;

            if (_dive == null && !_diveDone) BeginDive(track);
            if (_dive != null)
            {
                // Same clock on every client: time since the transition began (late joiners skip ahead).
                float t = phase == GamePhase.Transition ? (float)(_gm.ServerNow - _gm.PhaseStart.Value) : float.MaxValue;
                t = Mathf.Min(t, _dive.duration + 1f);
                _dive.Step(t);
                UpdateLook(t);
                if (_world) _world.SetSwell(_dive.Swell, _dive.SwellPivot);
                if (_dive.Done) EndDive();
            }
            else UpdateSpectate();
        }

        void BuildWorld(RaceTrack track)
        {
            if (_world) Destroy(_world.gameObject);
            if (_building != null) StopCoroutine(_building);
            _world = null;
            // Hidden until the dive's swap; built over frames while the start is picked (no hitch, M6l).
            _building = StartCoroutine(TrackWorld.BuildRoutine(track.Samples, track.Width, track.Layout.field, art, w => _world = w, null, false));
            _worldTrack = track;
            _startLineSet = false;
        }

        // ── Dive ───────────────────────────────────────────────────────────────────────────
        void BeginDive(RaceTrack track)
        {
            SaveCamera();
            if (floorCamera) floorCamera.enabled = false;
            var winner = GamePhaseManager.FindBand(_gm.WinnerBand.Value);
            Vector3[] nodes = winner && winner.Band ? (Vector3[])winner.Band.Sim.Positions.Clone() : null;
            if (winner && winner.Band) winner.Band.GetComponent<MeshRenderer>().enabled = false;
            if (phaseView) phaseView.SetOverlayVisible(false);
            // Late joiners skip the whoosh.
            if (Audio.AudioDirector.Instance && _gm.ServerNow - _gm.PhaseStart.Value < 0.5d) Audio.AudioDirector.Instance.PlayDiveWhoosh();

            var go = new GameObject("Dive");
            _dive = go.AddComponent<ScaleSwapTransition>();
            _dive.OnSwap += Swap;
            if (carCamera) _dive.endFov = carCamera.baseFov;
            if (_world && _world.Ground != null) { var g = _world.Ground; _dive.SetGround(g.HeightAt); }
            _dive.Begin(_cam, track, nodes, winner ? winner.Color : Color.white, _gm.StartDistance.Value, _gm.StartReversed.Value,
                () => ChasePose(track), art ? art.road : null, art ? art.grass : null);
        }

        /// <summary>Where the chase cam will sit behind the local car (or pole if this client has no car).</summary>
        ScaleSwapTransition.Pose ChasePose(RaceTrack track)
        {
            Vector3 pos;
            Quaternion rot;
            var car = PickTarget();
            if (car && car.Ready)
            {
                pos = car.transform.position;
                rot = car.transform.rotation;
            }
            else
            {
                var slot = track.grid.Slots(_gm.StartDistance.Value, _gm.StartReversed.Value, 1)[0];
                pos = slot.position;
                rot = slot.rotation;
            }
            Vector3 flat = Vector3.ProjectOnPlane(rot * Vector3.forward, Vector3.up);
            var yaw = Quaternion.LookRotation(flat.sqrMagnitude > 1e-4f ? flat : Vector3.forward, Vector3.up);
            float dist = carCamera ? carCamera.distance : 6.15f, height = carCamera ? carCamera.height : 2.22f;
            float ahead = carCamera ? carCamera.lookAhead : 5.5f, lookH = carCamera ? carCamera.lookHeight : 0.58f;
            return new ScaleSwapTransition.Pose
            {
                position = pos + yaw * new Vector3(0f, height, -dist),
                look = pos + yaw * new Vector3(0f, lookH, ahead),
            };
        }

        /// <summary>
        /// The circuit's lighting and post blend in over the dive while the floor is still on screen, so the swap doesn't
        /// change the colours; after it the haze fades in as the camera comes down (M6e).
        /// </summary>
        void UpdateLook(float t)
        {
            var look = CircuitLook.Instance;
            if (!look || !_dive) return;
            if (!_dive.Swapped) look.Blend(_cam, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_dive.morphStart, _dive.swapTime, t)));
            else look.SetHaze(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_dive.swapTime, _dive.duration, t)));
        }

        void Swap()
        {
            SetFloorVisible(false);
            if (CircuitLook.Instance && _dive && !_dive.Done) CircuitLook.Instance.SetHaze(0f);
            if (_world) _world.SetVisible(true);
            foreach (var c in NetworkCar.All) c.SetVisible(true);
            if (CircuitLook.Instance && _cam)
            {
                CircuitLook.Instance.Enter(_cam);
                // A first capture right away (the world is still flat): until a probe is rendered, rough surfaces
                // like the gravel pick up a stale default reflection and turn cyan. Captured again at the dive's end.
                var grid = RaceTrack.Current != null ? RaceTrack.Current.grid : null;
                if (grid != null)
                {
                    var line = grid.StartLine(_gm.StartDistance.Value, _gm.StartReversed.Value);
                    CircuitLook.Instance.RefreshReflections(line.position, line.rotation * Vector3.forward, true);
                }
            }
            else if (_cam && carCamera)
            {
                _cam.clearFlags = CameraClearFlags.SolidColor;
                _cam.backgroundColor = carCamera.skyColor;
            }
        }

        void EndDive()
        {
            if (_dive && !_dive.Swapped) Swap();
            if (_world) _world.SetSwell(1f, 0f);
            if (CircuitLook.Instance) CircuitLook.Instance.SetHaze(1f);
            if (_dive) Destroy(_dive.gameObject);
            _dive = null;
            _diveDone = true;
            Follow(PickTarget());
            // The world stands at full height now: capture it once for reflections.
            if (CircuitLook.Instance && carCamera && carCamera.target) CircuitLook.Instance.RefreshReflections(carCamera.target.transform.position, carCamera.target.transform.forward);
        }

        // ── Chase cam / spectating ─────────────────────────────────────────────────────────
        NetworkCar PickTarget()
        {
            NetworkCar pole = null;
            foreach (var c in NetworkCar.All)
            {
                if (c.IsLocalPlayerCar) return c;
                if (pole == null || c.Slot.Value < pole.Slot.Value) pole = c;
            }
            return pole;
        }

        void Follow(NetworkCar car)
        {
            Target = car;
            if (!carCamera) return;
            carCamera.target = car ? car.Car : null;
            if (car && !carCamera.enabled) carCamera.enabled = true;
            carCamera.Snap();
        }

        void UpdateSpectate()
        {
            if (!_diveDone) return;
            if (Target == null || !Target.IsSpawned) Follow(PickTarget());
            int n = NetworkCar.All.Count;
            if (n == 0) return;
            // Tab / RB / D-pad right: next car; LB / D-pad left: previous; Esc / B: back to your own.
            int step = GameInput.KeyPressed(Key.Tab) || GameInput.PadPressed(GamepadButton.RightShoulder) || GameInput.PadPressed(GamepadButton.DpadRight) ? 1
                : GameInput.PadPressed(GamepadButton.LeftShoulder) || GameInput.PadPressed(GamepadButton.DpadLeft) ? -1 : 0;
            if (step != 0)
            {
                int i = NetworkCar.All.IndexOf(Target);
                Follow(NetworkCar.All[((i + step) % n + n) % n]);
            }
            if (GameInput.BackPressed) Follow(PickTarget());
        }

        // ── Floor ──────────────────────────────────────────────────────────────────────────
        /// <summary>True while the race hides the floor (from the dive to the return).</summary>
        public static bool FloorHidden { get; private set; }

        static void SetFloorVisible(bool visible)
        {
            FloorHidden = !visible;
            if (PlayArea.Instance)
                foreach (var r in PlayArea.Instance.GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
            if (BandToyManager.Instance)
                foreach (var r in BandToyManager.Instance.GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
        }

        void SaveCamera()
        {
            if (_savedCam || !_cam) return;
            _savedCam = true;
            _savedFov = _cam.fieldOfView;
            _savedNear = _cam.nearClipPlane;
            _savedFar = _cam.farClipPlane;
            _savedClear = _cam.clearFlags;
            _savedBg = _cam.backgroundColor;
        }

        void RestoreCamera()
        {
            if (carCamera) { carCamera.target = null; carCamera.enabled = false; }
            if (CircuitLook.Instance) CircuitLook.Instance.Exit();
            if (_savedCam && _cam)
            {
                _cam.fieldOfView = _savedFov;
                _cam.nearClipPlane = _savedNear;
                _cam.farClipPlane = _savedFar;
                _cam.clearFlags = _savedClear;
                _cam.backgroundColor = _savedBg;
            }
            _savedCam = false;
            if (floorCamera) floorCamera.enabled = true;
        }

        void Teardown()
        {
            bool active = _world != null || _dive != null || _diveDone;
            if (_dive) Destroy(_dive.gameObject);
            _dive = null;
            _diveDone = false;
            if (_building != null) StopCoroutine(_building);
            _building = null;
            if (_world) Destroy(_world.gameObject);
            _world = null;
            _worldTrack = null;
            _startLineSet = false;
            TrackWorld.Current = null;
            RaceTrack.Current = null;
            Target = null;
            if (!active) return;
            RestoreCamera();
            SetFloorVisible(true);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
