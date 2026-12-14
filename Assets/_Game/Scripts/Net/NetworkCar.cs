using System.Collections.Generic;
using RubberbandRacing.Band;
using RubberbandRacing.Core;
using RubberbandRacing.Race;
using RubberbandRacing.Track;
using RubberbandRacing.Vehicle;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RubberbandRacing.Net
{
    /// <summary>
    /// One race car (plan 3.8, v1). The owner simulates it (player input, or the autopilot for bots, autoplay and
    /// after the finish), resets it when stuck, and streams its pose at ~30 Hz. Everyone else shows a kinematic proxy
    /// interpolated ~0.1 s in the past. The host runs a <see cref="LapTracker"/> per car (fed by the owner's
    /// snapshots) and writes the standings into server variables.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class NetworkCar : NetworkBehaviour
    {
        public float sendRate = 30f;
        [Tooltip("Remote cars are shown this far in the past so there is a snapshot on each side.")]
        public float interpolationDelay = 0.12f;
        public float maxExtrapolation = 0.3f;
        public float flippedResetDelay = 1.5f;
        public float stuckResetDelay = 3f;

        // Identity (server-written at spawn)
        public readonly NetworkVariable<FixedString32Bytes> DriverName = new NetworkVariable<FixedString32Bytes>();
        public readonly NetworkVariable<byte> ColorIndex = new NetworkVariable<byte>();
        public readonly NetworkVariable<bool> IsBot = new NetworkVariable<bool>();
        public readonly NetworkVariable<byte> Slot = new NetworkVariable<byte>();
        // Standings (server)
        public readonly NetworkVariable<byte> Lap = new NetworkVariable<byte>();
        public readonly NetworkVariable<byte> Position = new NetworkVariable<byte>();
        public readonly NetworkVariable<float> Progress = new NetworkVariable<float>();
        /// <summary>Race time at the finish (s), or -1 while racing.</summary>
        public readonly NetworkVariable<float> FinishTime = new NetworkVariable<float>(-1f);
        /// <summary>Best lap (s) as the owner timed it, or -1 (results screen).</summary>
        public readonly NetworkVariable<float> BestLapNet = new NetworkVariable<float>(-1f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public static readonly List<NetworkCar> All = new List<NetworkCar>();

        [System.NonSerialized] public string initName;
        [System.NonSerialized] public int initColor, initSlot;
        [System.NonSerialized] public bool initBot;

        public CarController Car { get; private set; }
        public bool IsLocalPlayerCar => IsOwner && !IsBot.Value;
        public string DisplayName => DriverName.Value.ToString();
        public Color Color => BandToyManager.Palette[ColorIndex.Value % BandToyManager.Palette.Length];
        public bool Finished => FinishTime.Value >= 0f;
        public bool Ready { get; private set; }
        /// <summary>Owner: progress along the lap (HUD, resets, autopilot).</summary>
        public LapTracker Tracker { get; private set; }
        /// <summary>Server: the tracker the standings come from (the owner's one for host-owned cars).</summary>
        public LapTracker ServerTracker { get; private set; }
        /// <summary>Owner: lap and sector times.</summary>
        public LapTiming Timing { get; } = new LapTiming();
        public double LastLap => Timing.LastLap;
        public double BestLap => Timing.BestLap;
        /// <summary>Owner: times the car was put back on the track.</summary>
        public int Resets { get; private set; }
        public bool Autopilot => _autopilot != null;
        /// <summary>Speed for the HUD: simulated on the owner, from the latest snapshot on a proxy.</summary>
        public float SpeedKmh => IsOwner ? Car.SpeedKmh : (_buffer.Count > 0 ? _buffer[_buffer.Count - 1].vel.magnitude * 3.6f : 0f);

        struct Snapshot
        {
            public double time;
            public Vector3 pos, vel;
            public Quaternion rot;
        }

        readonly List<Snapshot> _buffer = new List<Snapshot>();
        CarPlayerInput _playerInput;
        CarAutopilot _autopilot;
        bool _heldForDive;
        float _sendTimer, _flipTimer, _stuckTimer;
        byte _resetSeq, _recvResetSeq;

        GamePhaseManager Game => GamePhaseManager.Instance;
        RaceManager Race => RaceManager.Instance;
        double LocalNow => NetworkManager ? NetworkManager.LocalTime.Time : 0d;
        double ServerNow => NetworkManager ? NetworkManager.ServerTime.Time : 0d;

        void Awake()
        {
            Car = GetComponent<CarController>();
            _playerInput = GetComponent<CarPlayerInput>();
            if (_playerInput) _playerInput.enabled = false;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer && initName != null)
            {
                DriverName.Value = initName;
                ColorIndex.Value = (byte)initColor;
                IsBot.Value = initBot;
                Slot.Value = (byte)initSlot;
            }
            All.Add(this);
            ColorIndex.OnValueChanged += (_, _) => ApplyColor();
            DriverName.OnValueChanged += (_, _) => ApplyColor();
            ApplyColor();
            name = $"Car ({DisplayName})";
            if (!IsOwner)
            {
                Car.enabled = false;
                Car.Body.isKinematic = true;
                Car.Body.interpolation = RigidbodyInterpolation.Interpolate;
            }
            SetVisible(TrackWorld.Current && TrackWorld.Current.Visible);
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
        }

        /// <summary>The livery (M6j): band colour, the colour's race number and the driver's name.</summary>
        void ApplyColor()
        {
            if (TryGetComponent<CarModel>(out var model))
                model.SetLivery(Color, CarDecals.NumberFor(ColorIndex.Value), DisplayName);
        }

        public void SetVisible(bool visible)
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
            if (TryGetComponent<CarFeel>(out var feel)) feel.Visible = visible;
        }

        /// <summary>Waits for the local copy of the track and the chosen start (they arrive in separate messages).</summary>
        bool TryInit()
        {
            if (Ready) return true;
            var track = RaceTrack.Current;
            var world = TrackWorld.Current;
            var gm = Game;
            if (track == null || !track.Valid || world == null || gm == null || !gm.StartChosen.Value) return false;

            float start = gm.StartDistance.Value;
            bool rev = gm.StartReversed.Value;
            Car.roadSurface = world.Road; // proxies too: their tyre effects tell tarmac from grass
            if (IsOwner)
            {
                var slot = track.grid.Slots(start, rev, Slot.Value + 1)[Slot.Value];
                Car.Teleport(slot.position + Vector3.up * 0.1f, slot.rotation);
                // The dive compresses the whole road, including any overpass above the grid.
                // Hold the owner in its slot until that geometry has risen clear of the car.
                if (!world.GridReady)
                {
                    _heldForDive = true;
                    Car.enabled = false;
                    Car.Body.isKinematic = true;
                }
                Tracker = new LapTracker(track.Samples, start, rev, slot.position, LocalNow);
                Tracker.SectorCrossed += OnOwnerSector;
                if (IsServer) ServerTracker = Tracker;
            }
            else if (IsServer)
            {
                ServerTracker = new LapTracker(track.Samples, start, rev, transform.position, ServerNow);
            }
            if (ServerTracker != null) ServerTracker.SectorCrossed += OnServerSector;
            Ready = true;
            return true;
        }

        bool RaceStarted => Race && Race.LightsOut.Value > 0d && LocalNow >= Race.LightsOut.Value;

        // ── Owner ──────────────────────────────────────────────────────────────────────────
        void FixedUpdate()
        {
            if (!IsSpawned || !TryInit()) return;
            if (!IsOwner) { UpdateProxy(); return; }

            bool started = RaceStarted;
            if (_heldForDive && (started || (TrackWorld.Current && TrackWorld.Current.GridReady)))
            {
                _heldForDive = false;
                Car.Body.isKinematic = false;
                Car.enabled = true;
            }
            bool wantAutopilot = started && (IsBot.Value || BandToyManager.Autoplay || Finished);
            if (wantAutopilot && _autopilot == null) _autopilot = new CarAutopilot(RaceTrack.Current.Samples, Game.StartReversed.Value);
            if (!wantAutopilot) _autopilot = null;
            bool human = started && !wantAutopilot && IsLocalPlayerCar;
            if (_playerInput && _playerInput.enabled != human) _playerInput.enabled = human;

            if (!started) Car.input = default;
            else if (_autopilot != null) Car.input = _autopilot.Drive(Car, Tracker.TrackDistance);

            var rb = Car.Body;
            Tracker.Update(rb.position, rb.linearVelocity, LocalNow);

            _sendTimer -= Time.fixedDeltaTime;
            if (_sendTimer <= 0f)
            {
                _sendTimer = 1f / sendRate;
                StateRpc(LocalNow, rb.position, rb.rotation, rb.linearVelocity, _resetSeq);
            }
        }

        void Update()
        {
            if (!IsSpawned || !Ready || !IsOwner) return;
            if (!RaceStarted) return;
            if (IsLocalPlayerCar && (GameInput.KeyPressed(Key.R) || GameInput.PadPressed(UnityEngine.InputSystem.LowLevel.GamepadButton.North))) { ResetToTrack(); return; }

            // Auto reset: upside down, stuck, or fell off the world.
            Transform t = transform;
            _flipTimer = t.up.y < 0.3f ? _flipTimer + Time.deltaTime : 0f;
            bool stuck = Car.Body.linearVelocity.magnitude < 2f && Car.input.throttle > 0.5f;
            _stuckTimer = stuck ? _stuckTimer + Time.deltaTime : 0f;
            if (_flipTimer > flippedResetDelay || _stuckTimer > stuckResetDelay || t.position.y < FallHeight) ResetToTrack();
        }

        /// <summary>Below the track's lowest point by this much counts as fallen off the world.</summary>
        static float FallHeight
        {
            get
            {
                var t = RaceTrack.Current?.Samples;
                if (t != _fallFor) { _fallFor = t; _fall = (t != null ? t.MinHeight : 0f) - 30f; }
                return _fall;
            }
        }
        static TrackSamples _fallFor;
        static float _fall = -30f;

        public void ResetToTrack()
        {
            if (!IsOwner || Tracker == null) return;
            Tracker.ResetPose(out var pos, out var rot);
            Car.Teleport(pos + Vector3.up * 0.1f, rot);
            Tracker.Recover(pos, LocalNow);
            _flipTimer = _stuckTimer = 0f;
            _resetSeq++;
            _sendTimer = 0f;
            Resets++;
        }

        void OnOwnerSector(int sector, double time)
        {
            Timing.OnSector(sector, time);
            if (sector == 0 && Timing.BestLap >= 0 && !Mathf.Approximately(BestLapNet.Value, (float)Timing.BestLap))
                BestLapNet.Value = (float)Timing.BestLap;
        }

        /// <summary>Owner: current lap time (s), or -1 before the first line crossing.</summary>
        public double CurrentLapTime => Timing.Current(LocalNow);
        /// <summary>The clock the owner's lap times run on.</summary>
        public double OwnerNow => LocalNow;

        [Rpc(SendTo.NotMe, Delivery = RpcDelivery.Unreliable)]
        void StateRpc(double time, Vector3 pos, Quaternion rot, Vector3 vel, byte resetSeq)
        {
            if (IsOwner) return;
            if (resetSeq != _recvResetSeq)
            {
                // Teleported: don't interpolate across the jump.
                _recvResetSeq = resetSeq;
                _buffer.Clear();
                if (ServerTracker != null) ServerTracker.Recover(pos, time);
            }
            // Unreliable: drop anything older than what we already have.
            if (_buffer.Count > 0 && time <= _buffer[_buffer.Count - 1].time) return;
            _buffer.Add(new Snapshot { time = time, pos = pos, rot = rot, vel = vel });
            if (_buffer.Count > 40) _buffer.RemoveAt(0);
            if (IsServer && Ready) ServerTracker?.Update(pos, vel, time);
        }

        // ── Proxy ──────────────────────────────────────────────────────────────────────────
        void UpdateProxy()
        {
            if (_buffer.Count == 0) return;
            double rt = ServerNow - interpolationDelay;
            Vector3 p;
            Quaternion q;
            int n = _buffer.Count;
            if (rt <= _buffer[0].time || n == 1)
            {
                var s = _buffer[rt <= _buffer[0].time ? 0 : n - 1];
                float ex = Mathf.Clamp((float)(rt - s.time), 0f, maxExtrapolation);
                p = s.pos + s.vel * ex;
                q = s.rot;
            }
            else if (rt >= _buffer[n - 1].time)
            {
                var s = _buffer[n - 1];
                float ex = Mathf.Min((float)(rt - s.time), maxExtrapolation);
                p = s.pos + s.vel * ex;
                q = s.rot;
            }
            else
            {
                int i = n - 2;
                while (i > 0 && _buffer[i].time > rt) i--;
                var a = _buffer[i];
                var b = _buffer[i + 1];
                float dt = (float)(b.time - a.time);
                float f = Mathf.Clamp01((float)((rt - a.time) / Mathf.Max(dt, 1e-4f)));
                p = Hermite(a.pos, a.vel * dt, b.pos, b.vel * dt, f);
                q = Quaternion.Slerp(a.rot, b.rot, f);
                // Keep a little history only.
                if (i > 2) _buffer.RemoveRange(0, i - 2);
            }
            Car.Body.MovePosition(p);
            Car.Body.MoveRotation(q);
        }

        static Vector3 Hermite(Vector3 p0, Vector3 m0, Vector3 p1, Vector3 m1, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * p0 + (t3 - 2f * t2 + t) * m0 + (-2f * t3 + 3f * t2) * p1 + (t3 - t2) * m1;
        }

        // ── Server standings ───────────────────────────────────────────────────────────────
        void OnServerSector(int sector, double time)
        {
            if (!IsServer || sector != 0 || Finished || !Race) return;
            Race.ServerLineCrossed(this, ServerTracker.LineCrossings, time);
        }
    }
}
