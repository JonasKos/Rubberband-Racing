using RubberbandRacing.Core;
using RubberbandRacing.Track;
using RubberbandRacing.UI;
using RubberbandRacing.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RubberbandRacing.Race
{
    /// <summary>
    /// Offline time trial (M3) on a generated track: spawns the car on pole, follows it with the chase cam,
    /// times laps and sectors, and resets the car to the track (R, or automatically when flipped/stuck).
    /// A lap is invalid after track limits (all four wheels past the edge), getting lost, or a reset.
    /// Keys while driving: R reset to track, Backspace back to the grid, P autopilot (dev).
    /// </summary>
    public class TimeTrial : MonoBehaviour
    {
        public CarController carPrefab;
        public CarCamera chaseCamera;
        public Material startLineMaterial;
        [Tooltip("Car centre this far past the road edge = all four wheels off.")]
        public float trackLimitMargin = 1.0f;
        public float flippedResetDelay = 1.5f;
        public float stuckResetDelay = 3f;

        public bool Active { get; private set; }
        public CarController Car => _car;
        public LapTracker Tracker => _tracker;
        public LapTiming Timing { get; private set; } = new LapTiming();
        public double LastLap => Timing.LastLap;
        public double BestLap => Timing.BestLap;
        public int Lap => Timing.Lap;
        public TrackSamples Samples => _samples;
        /// <summary>Start line pose (for the minimap).</summary>
        public GridSlot StartLine => _grid != null ? _grid.StartLine(_startDistance, _reversed) : default;
        /// <summary>A short message for the HUD: text and a style (good / bad / best / null).</summary>
        public event System.Action<string, string> Flashed;
        public double Now => Time.timeAsDouble;
        public int Resets { get; private set; }
        /// <summary>Dev stats since Begin: seconds with a wheel off the ground at speed (crests), and the most a
        /// wheel was off at once.</summary>
        public float AirTime { get; private set; }
        public float MaxSpeedKmh { get; private set; }
        /// <summary>Track distances where a wheel left the ground at speed (dev; one entry per 50 m).</summary>
        public readonly System.Collections.Generic.List<float> AirSpots = new System.Collections.Generic.List<float>();
        /// <summary>The <see cref="CarAutopilot"/> drives instead of the player.</summary>
        public bool Autopilot
        {
            get => _autopilot != null;
            set
            {
                _autopilot = value && _samples != null ? new CarAutopilot(_samples, _reversed) : null;
                if (_car && _car.TryGetComponent<CarPlayerInput>(out var pi)) pi.enabled = !value;
            }
        }

        TrackSamples _samples;
        float _fallHeight = -30f;
        StartGrid _grid;
        float _startDistance, _width;
        bool _reversed;
        Collider _road;
        CarController _car;
        LapTracker _tracker;
        GameObject _startLine;

        float _flipTimer, _stuckTimer;
        CarAutopilot _autopilot;

        public void Begin(TrackSamples samples, StartGrid grid, float startDistance, bool reversed, float width, Collider road)
        {
            End();
            _samples = samples;
            _fallHeight = samples.MinHeight - 30f;
            _grid = grid;
            _startDistance = startDistance;
            _reversed = reversed;
            _width = width;
            _road = road;
            Timing = new LapTiming();
            Timing.Changed += OnTiming;
            Resets = 0;
            AirTime = 0f;
            MaxSpeedKmh = 0f;
            AirSpots.Clear();
            _autopilot = null;

            Skidmarks.ClearAll();
            _car = Instantiate(carPrefab);
            _car.name = "Car (player)";
            if (_car.TryGetComponent<CarModel>(out var model))
            {
                string driver = PlayerPrefs.GetString("rbr.name", "");
                model.SetLivery(Band.BandToyManager.Palette[0], CarDecals.NumberFor(0), driver.Length > 0 ? driver : "Player");
            }
            _car.roadSurface = road;
            BuildStartLine();
            Active = true;
            ToGrid();
            if (chaseCamera)
            {
                chaseCamera.target = _car;
                chaseCamera.enabled = true;
                chaseCamera.Snap();
            }
            if (Look.CircuitLook.Instance) Look.CircuitLook.Instance.RefreshReflections(_car.transform.position, _car.transform.forward);
        }

        public void End()
        {
            if (_car) Destroy(_car.gameObject);
            if (_startLine) Destroy(_startLine);
            _car = null;
            _tracker = null;
            if (chaseCamera) chaseCamera.enabled = false;
            Active = false;
        }

        void BuildStartLine()
        {
            // The track world paints the proper markings (M6f); a plain bar only without one.
            if (TrackWorld.Current) { TrackWorld.Current.SetStartLine(_grid, _startDistance, _reversed); return; }
            var line = _grid.StartLine(_startDistance, _reversed);
            _startLine = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _startLine.name = "StartLine";
            Destroy(_startLine.GetComponent<Collider>());
            _startLine.transform.SetPositionAndRotation(line.position + Vector3.up * (TrackMeshBuilder.RoadLift + 0.01f), line.rotation);
            _startLine.transform.localScale = new Vector3(_width, 0.01f, 1.2f);
            if (startLineMaterial) _startLine.GetComponent<Renderer>().sharedMaterial = startLineMaterial;
        }

        /// <summary>Back to pole position; the current lap is abandoned (best lap is kept).</summary>
        void ToGrid()
        {
            var pole = _grid.Slots(_startDistance, _reversed, 1)[0];
            _car.Teleport(pole.position + Vector3.up * 0.1f, pole.rotation);
            _tracker = new LapTracker(_samples, _startDistance, _reversed, pole.position, Time.fixedTimeAsDouble);
            _tracker.SectorCrossed += Timing.OnSector;
            Timing.Restart();
            _flipTimer = _stuckTimer = 0f;
            if (chaseCamera && chaseCamera.enabled) chaseCamera.Snap();
        }

        void ResetToTrack(string why)
        {
            _tracker.ResetPose(out var pos, out var rot);
            _car.Teleport(pos + Vector3.up * 0.1f, rot);
            _tracker.Recover(pos, Time.fixedTimeAsDouble);
            Resets++;
            Invalidate(why);
            _flipTimer = _stuckTimer = 0f;
            if (chaseCamera && chaseCamera.enabled) chaseCamera.Snap();
        }

        void Invalidate(string why)
        {
            if (Timing.Invalidate()) Flash($"LAP INVALID · {why.ToUpperInvariant()}", "bad");
        }

        void Flash(string text, string style = null) => Flashed?.Invoke(text, style);

        void OnTiming(LapTiming.Event e)
        {
            var arches = TrackWorld.Current ? TrackWorld.Current.Arches : null;
            if (arches) arches.Pulse(e.kind == LapTiming.EventKind.LapDone ? 0 : e.sector);
            if (e.kind == LapTiming.EventKind.LapDone)
            {
                string time = HudFormat.Time(e.time);
                if (!e.valid) Flash($"LAP {e.lap}  {time}  INVALID", "bad");
                else if (double.IsNaN(e.delta)) Flash($"LAP {e.lap}  {time}");
                else if (e.newBest) Flash($"NEW BEST  {time}  {HudFormat.Delta(e.delta)}", "best");
                else Flash($"LAP {e.lap}  {time}  {HudFormat.Delta(e.delta)}", "bad");
            }
            else if (!double.IsNaN(e.delta)) Flash($"S{e.sector}  {HudFormat.Delta(e.delta)}", e.delta < 0 ? "good" : "bad");
        }

        void FixedUpdate()
        {
            if (!Active || !_car) return;
            var rb = _car.Body;
            if (_autopilot != null) _car.input = _autopilot.Drive(_car, _tracker.TrackDistance);
            _tracker.Update(rb.position, rb.linearVelocity, Time.fixedTimeAsDouble);
            if (_car.WheelsOnGround < 4 && _car.ForwardSpeed > 15f && _flipTimer == 0f)
            {
                AirTime += Time.fixedDeltaTime;
                float d = _tracker.TrackDistance;
                if (AirSpots.Count == 0 || Mathf.Abs(Mathf.DeltaAngle(AirSpots[AirSpots.Count - 1] / _samples.length * 360f, d / _samples.length * 360f)) > 50f / _samples.length * 360f)
                    AirSpots.Add(d);
            }
            MaxSpeedKmh = Mathf.Max(MaxSpeedKmh, _car.SpeedKmh);
            if (_tracker.Lost) Invalidate("left the track");
            else if (Mathf.Abs(_tracker.Lateral) > _width * 0.5f + trackLimitMargin) Invalidate("track limits");
        }

        void Update()
        {
            if (!Active || !_car) return;
            // Keyboard or gamepad: Y reset, View back to the grid, X autopilot.
            if (GameInput.KeyPressed(Key.R) || GameInput.PadPressed(UnityEngine.InputSystem.LowLevel.GamepadButton.North)) { ResetToTrack("reset"); return; }
            if (GameInput.KeyPressed(Key.Backspace) || GameInput.PadPressed(UnityEngine.InputSystem.LowLevel.GamepadButton.Select)) { ToGrid(); return; }
            if (GameInput.KeyPressed(Key.P) || GameInput.PadPressed(UnityEngine.InputSystem.LowLevel.GamepadButton.West)) { Autopilot = !Autopilot; Flash(Autopilot ? "AUTOPILOT ON" : "AUTOPILOT OFF"); }

            // Auto reset: upside down, stuck, or fell off the world.
            Transform t = _car.transform;
            _flipTimer = t.up.y < 0.3f ? _flipTimer + Time.deltaTime : 0f;
            bool stuck = _car.Body.linearVelocity.magnitude < 2f && _car.input.throttle > 0.5f;
            _stuckTimer = stuck ? _stuckTimer + Time.deltaTime : 0f;
            if (_flipTimer > flippedResetDelay) ResetToTrack("reset");
            else if (_stuckTimer > stuckResetDelay) ResetToTrack("reset");
            else if (t.position.y < _fallHeight) ResetToTrack("reset");
        }

        void OnDisable() => End();
    }
}
