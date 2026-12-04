using RubberbandRacing.Track;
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
        public double LastLap => _lastLap;
        public double BestLap => _bestLap;
        public int Lap => _lap;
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

        double _lapStart = -1;
        int _lap;
        bool _lapValid;
        readonly double[] _splits = new double[LapTracker.Sectors];
        double[] _bestSplits;
        double _lastLap = -1, _bestLap = -1;
        bool _lastValid;
        string _message;
        float _messageUntil;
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
            _bestLap = -1;
            _bestSplits = null;
            _lastLap = -1;
            Resets = 0;
            AirTime = 0f;
            MaxSpeedKmh = 0f;
            AirSpots.Clear();
            _autopilot = null;

            Skidmarks.ClearAll();
            _car = Instantiate(carPrefab);
            _car.name = "Car (player)";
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
            _tracker.SectorCrossed += OnSector;
            _lapStart = -1;
            _lap = 0;
            _lapValid = true;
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
            if (_lapStart < 0 || !_lapValid) return;
            _lapValid = false;
            Flash($"Lap invalidated: {why}");
        }

        void Flash(string text, float seconds = 2.5f)
        {
            _message = text;
            _messageUntil = Time.time + seconds;
        }

        void OnSector(int sector, double time)
        {
            if (sector == 0)
            {
                if (_lapStart >= 0)
                {
                    double lapTime = time - _lapStart;
                    _lastLap = lapTime;
                    _lastValid = _lapValid;
                    if (_lapValid && (_bestLap < 0 || lapTime < _bestLap))
                    {
                        Flash(_bestLap < 0 ? $"Lap {_lap}: {Format(lapTime)}" : $"New best! {Format(lapTime)} ({Delta(lapTime - _bestLap)})");
                        _bestLap = lapTime;
                        _splits[0] = lapTime;
                        _bestSplits = (double[])_splits.Clone();
                    }
                    else Flash($"Lap {_lap}: {Format(lapTime)}{(_lapValid ? "" : " (invalid)")}");
                }
                _lapStart = time;
                _lap++;
                _lapValid = true;
                for (int i = 0; i < _splits.Length; i++) _splits[i] = -1;
            }
            else if (_lapStart >= 0)
            {
                double split = time - _lapStart;
                _splits[sector] = split;
                if (_bestSplits != null && _bestSplits[sector] > 0) Flash($"S{sector}  {Delta(split - _bestSplits[sector])}", 2f);
            }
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
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame) { ResetToTrack("reset"); return; }
                if (kb.backspaceKey.wasPressedThisFrame) { ToGrid(); return; }
                if (kb.pKey.wasPressedThisFrame) { Autopilot = !Autopilot; Flash(Autopilot ? "Autopilot on" : "Autopilot off", 1.5f); }
            }

            // Auto reset: upside down, stuck, or fell off the world.
            Transform t = _car.transform;
            _flipTimer = t.up.y < 0.3f ? _flipTimer + Time.deltaTime : 0f;
            bool stuck = _car.Body.linearVelocity.magnitude < 2f && _car.input.throttle > 0.5f;
            _stuckTimer = stuck ? _stuckTimer + Time.deltaTime : 0f;
            if (_flipTimer > flippedResetDelay) ResetToTrack("reset");
            else if (_stuckTimer > stuckResetDelay) ResetToTrack("reset");
            else if (t.position.y < _fallHeight) ResetToTrack("reset");
        }

        // ------------------------------------------------------------ HUD (placeholder until M6)

        static string Format(double t)
        {
            if (t < 0) return "-:--.---";
            int m = (int)(t / 60.0);
            return $"{m}:{t - m * 60.0:00.000}";
        }

        static string Delta(double d) => (d >= 0 ? "+" : "−") + System.Math.Abs(d).ToString("0.000");

        GUIStyle _big, _mid, _box, _center;

        void OnGUI()
        {
            if (!Active || !_car) return;
            _big ??= new GUIStyle(GUI.skin.label) { fontSize = 46, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerLeft };
            _mid ??= new GUIStyle(GUI.skin.label) { fontSize = 18, richText = true };
            _box ??= new GUIStyle(GUI.skin.box) { fontSize = 16, richText = true, alignment = TextAnchor.UpperLeft, padding = new RectOffset(10, 10, 8, 8) };
            _center ??= new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };

            // Speed + gear, bottom left.
            string gear = _car.Gear < 0 ? "R" : _car.Gear.ToString();
            GUI.Label(new Rect(24, Screen.height - 110, 400, 60), $"{_car.SpeedKmh:0} km/h", _big);
            GUI.Label(new Rect(28, Screen.height - 48, 400, 30), $"Gear <b>{gear}</b>   {_car.Rpm:0} rpm{(_car.WheelsOnGrass > 0 ? "   <color=#8f8>grass</color>" : "")}", _mid);

            // Timing, top right.
            double now = Time.timeAsDouble;
            double current = _lapStart >= 0 ? now - _lapStart : -1;
            string valid = _lapStart >= 0 && !_lapValid ? "  <color=#f66>invalid</color>" : "";
            string text = $"<b>Lap {Mathf.Max(_lap, 1)}</b>{valid}\n" +
                          $"Current  {Format(current)}\n" +
                          $"Last     {Format(_lastLap)}{(_lastLap >= 0 && !_lastValid ? " <color=#f66>×</color>" : "")}\n" +
                          $"Best     {Format(_bestLap)}\n";
            for (int s = 1; s < LapTracker.Sectors; s++)
                if (_splits[s] > 0) text += $"S{s}  {Format(_splits[s])}{(_bestSplits != null && _bestSplits[s] > 0 ? "  " + Delta(_splits[s] - _bestSplits[s]) : "")}\n";
            text += $"<size=12>Track {_samples.length / 1000f:0.00} km · R reset · Backspace grid · P autopilot · Esc exit</size>";
            GUI.Box(new Rect(Screen.width - 350, 10, 340, 175), text, _box);

            if (_tracker.WrongWay) GUI.Label(new Rect(0, Screen.height * 0.25f, Screen.width, 40), "<color=#f44>WRONG WAY</color>", _center);
            else if (_lapStart < 0) GUI.Label(new Rect(0, Screen.height * 0.25f, Screen.width, 40), "Cross the line to start the clock", _center);
            if (Time.time < _messageUntil) GUI.Label(new Rect(0, Screen.height * 0.32f, Screen.width, 40), _message, _center);
        }

        void OnDisable() => End();
    }
}
