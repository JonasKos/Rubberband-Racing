using System;
using UnityEngine;

namespace RubberbandRacing.Band
{
    public enum BandState
    {
        /// <summary>Waiting to be thrown.</summary>
        InHand,
        /// <summary>Thrown, not yet settled.</summary>
        InAir,
        /// <summary>On the floor, tugs left.</summary>
        Ready,
        /// <summary>Being pinched and pulled.</summary>
        Pinching,
        /// <summary>Released after a tug; the tug counts once it settles.</summary>
        Recovering,
        /// <summary>Landed (partly) off the mat — free rethrow.</summary>
        OffFloor,
        /// <summary>No tugs left and settled: this is the player's candidate shape.</summary>
        Done,
    }

    /// <summary>
    /// One player's band: owns the simulation, its state machine (throw → settle → 3 tugs → done),
    /// and drives the renderer and audio. Input lives in the throw/tug controllers and the bot.
    /// </summary>
    [RequireComponent(typeof(BandRenderer))]
    public class BandController : MonoBehaviour
    {
        public BandSimSettings settings = new BandSimSettings();
        public string displayName = "Player";
        public Color color = new Color(0.9f, 0.25f, 0.2f);
        public int maxTugs = 3;
        [Tooltip("Safety: force-settle a band that is still moving after this long (s).")]
        public float maxAirTime = 12f;
        [Tooltip("Delay before an off-floor band returns to the hand (s).")]
        public float offFloorResetDelay = 1.2f;

        public BandSimulation Sim { get; private set; }
        public BandState State { get; private set; } = BandState.InHand;
        public int TugsLeft { get; private set; }
        public int LastSeed { get; private set; }
        public float StateTime { get; private set; }

        /// <summary>Tension at the pinch, 0..1 (1 = slip).</summary>
        public float Tension => Sim != null ? Mathf.Clamp01(Sim.PinchTension) : 0f;
        public bool IsSettled => State == BandState.Ready || State == BandState.Done;
        public bool HasShape => State == BandState.Ready || State == BandState.Done || State == BandState.Pinching || State == BandState.Recovering;

        public event Action<BandController> StateChanged;
        public event Action<BandController> Slipped;
        public event Action<BandController, float> Landed;

        /// <summary>
        /// Remote puppet: the simulation is not stepped; positions and state come from the network
        /// (<see cref="ApplyRemote"/>) and are smoothed toward the latest snapshot.
        /// </summary>
        public bool IsRemote { get; private set; }

        BandRenderer _renderer;
        bool _hasTouchedFloor;
        Vector3[] _remoteTarget;
        bool _remoteSnap;

        void Awake()
        {
            _renderer = GetComponent<BandRenderer>();
            _renderer.contactHeight = settings.tubeRadius;
            Sim = new BandSimulation(settings);
            Sim.Slipped += OnSlipped;
            TugsLeft = maxTugs;
        }

        void Start()
        {
            _renderer.SetColor(color);
            ResetToHand();
        }

        void OnValidate()
        {
            if (_renderer != null) _renderer.SetColor(color);
        }

        public void SetIdentity(string name, Color c)
        {
            displayName = name;
            color = c;
            gameObject.name = $"Band_{name}";
            if (_renderer != null) _renderer.SetColor(c);
        }

        // ── Throwing ───────────────────────────────────────────────────────────────────────
        /// <summary>Puts the band back in the hand (start of a round, or a free rethrow).</summary>
        public void ResetToHand()
        {
            if (IsRemote) return;
            TugsLeft = maxTugs;
            _hasTouchedFloor = false;
            ShowInHand(0f, Vector3.forward);
            SetState(BandState.InHand);
        }

        /// <summary>Where the fingers hold the band while it is in the hand (its front tip), and the swing direction.</summary>
        public Vector3 HandPoint { get; private set; }
        public Vector3 HandAim { get; private set; } = Vector3.forward;

        /// <summary>Shows the band hanging from the fingers at the launch point.</summary>
        public void ShowInHand(float stretch, Vector3 aimDir)
        {
            var area = PlayArea.Instance;
            ShowInHand(area ? area.launchPoint : new Vector3(0f, 0.3f, -1f), stretch, aimDir);
        }

        /// <summary>
        /// Shows the band hanging from the fingers at <paramref name="hand"/>, trailing behind the hand's
        /// motion (<paramref name="aimDir"/> = direction of motion) and stretched by <paramref name="stretch"/>.
        /// </summary>
        public void ShowInHand(Vector3 hand, float stretch, Vector3 aimDir)
        {
            aimDir.y = 0f;
            if (aimDir.sqrMagnitude < 1e-6f) aimDir = Vector3.forward;
            aimDir.Normalize();
            HandPoint = hand;
            HandAim = aimDir;
            Vector3 side = Vector3.Cross(Vector3.up, aimDir);

            int n = Sim.NodeCount;
            float perim = settings.restCircumference * (1f + 0.35f * stretch);
            // Long thin loop pulled back from the "finger" at the hand point.
            float aspect = 1.2f + 4f * stretch;
            float b = perim / (Mathf.PI * (3f * (aspect + 1f) - Mathf.Sqrt((3f * aspect + 1f) * (aspect + 3f))));
            float a = aspect * b;
            var pts = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float t = i * Mathf.PI * 2f / n;
                pts[i] = hand - aimDir * (a + Mathf.Cos(t) * a) + side * (Mathf.Sin(t) * b) + Vector3.up * (Mathf.Sin(t) * b * 0.15f);
            }
            Sim.SetPositions(pts);
        }

        public void Throw(BandLaunchParams p)
        {
            if (State != BandState.InHand) return;
            LastSeed = p.seed;
            _hasTouchedFloor = false;
            Sim.Launch(p);
            SetState(BandState.InAir);
        }

        // ── Tugging ────────────────────────────────────────────────────────────────────────
        public bool CanTug => State == BandState.Ready && TugsLeft > 0;

        /// <summary>Tries to pinch the node nearest <paramref name="floorPoint"/>. Returns true if pinched.</summary>
        public bool TryBeginPinch(Vector3 floorPoint, float pickRadius)
        {
            if (!CanTug) return false;
            int node = Sim.FindNearestNode(floorPoint, pickRadius);
            if (node < 0) return false;
            Sim.BeginPinch(node, Sim.Positions[node]);
            Sim.UpdatePinchTarget(floorPoint);
            SetState(BandState.Pinching);
            return true;
        }

        public void UpdatePinch(Vector3 floorPoint)
        {
            if (State == BandState.Pinching) Sim.UpdatePinchTarget(floorPoint);
        }

        public void EndPinch()
        {
            if (State != BandState.Pinching) return;
            Sim.EndPinch();
            SetState(BandState.Recovering);
        }

        void OnSlipped()
        {
            if (State == BandState.Pinching) SetState(BandState.Recovering);
            Slipped?.Invoke(this);
        }

        /// <summary>
        /// Ends this band's turn now (phase timer ran out): a pinch is released, motion stops, and a band that has
        /// a shape on the mat becomes Done. Returns true if the band has a usable shape.
        /// </summary>
        public bool ForceFinish()
        {
            if (IsRemote) return State == BandState.Done;
            if (State == BandState.Pinching) Sim.EndPinch();
            if (State == BandState.InHand || State == BandState.OffFloor) return false;
            if (State == BandState.InAir && !_hasTouchedFloor) return false;
            Sim.ForceSleep();
            var area = PlayArea.Instance;
            if (area != null && !area.ContainsAll(Sim.GetFlatShape())) return false;
            if (State != BandState.Done) SetState(BandState.Done);
            return true;
        }

        // ── Remote puppet ──────────────────────────────────────────────────────────────────
        public void MakeRemote()
        {
            IsRemote = true;
            _remoteTarget = (Vector3[])Sim.Positions.Clone();
        }

        /// <summary>Latest streamed node positions and state for a remote band.</summary>
        public void ApplyRemote(Vector3[] positions, BandState state, int tugsLeft, bool snap)
        {
            if (!IsRemote || positions == null || positions.Length != Sim.NodeCount) return;
            Array.Copy(positions, _remoteTarget, positions.Length);
            _remoteSnap |= snap;
            SetRemoteState(state, tugsLeft);
        }

        public void SetRemoteState(BandState state, int tugsLeft)
        {
            if (!IsRemote) return;
            TugsLeft = tugsLeft;
            if (state != State) SetState(state);
        }

        void UpdateRemote()
        {
            var pos = Sim.Positions;
            float k = _remoteSnap ? 1f : 1f - Mathf.Exp(-18f * Time.deltaTime);
            for (int i = 0; i < pos.Length; i++)
            {
                // Big jumps (back to the hand, a new throw) snap instead of sliding across the mat.
                if ((pos[i] - _remoteTarget[i]).sqrMagnitude > 0.04f) pos[i] = _remoteTarget[i];
                else pos[i] = Vector3.Lerp(pos[i], _remoteTarget[i], k);
            }
            _remoteSnap = false;
            _renderer.UpdateMesh(pos, Sim.RestSegmentLength);
        }

        // ── Update ─────────────────────────────────────────────────────────────────────────
        void Update()
        {
            StateTime += Time.deltaTime;
            if (IsRemote) { UpdateRemote(); return; }
            if (State != BandState.InHand)
                Sim.Advance(Time.deltaTime);

            switch (State)
            {
                case BandState.InAir:
                    if (!_hasTouchedFloor && LowestNodeY() < settings.tubeRadius * 1.5f)
                    {
                        _hasTouchedFloor = true;
                        Landed?.Invoke(this, Sim.MaxSpeed);
                    }
                    if (StateTime > maxAirTime) Sim.ForceSleep();
                    if (Sim.Sleeping)
                    {
                        var area = PlayArea.Instance;
                        if (area != null && !area.ContainsAll(Sim.GetFlatShape())) SetState(BandState.OffFloor);
                        else
                        {
                            Sim.GripMode = true;
                            SetState(BandState.Ready);
                        }
                    }
                    break;

                case BandState.OffFloor:
                    if (StateTime > offFloorResetDelay) ResetToHand();
                    break;

                case BandState.Recovering:
                    if (StateTime > maxAirTime) Sim.ForceSleep();
                    if (Sim.Sleeping)
                    {
                        TugsLeft--;
                        SetState(TugsLeft > 0 ? BandState.Ready : BandState.Done);
                    }
                    break;
            }

            _renderer.UpdateMesh(Sim.Positions, Sim.RestSegmentLength);
        }

        float LowestNodeY()
        {
            float min = float.MaxValue;
            foreach (var p in Sim.Positions) min = Mathf.Min(min, p.y);
            return min;
        }

        void SetState(BandState s)
        {
            State = s;
            StateTime = 0f;
            StateChanged?.Invoke(this);
        }

        /// <summary>Saves the current (settled) shape to the JSON library. Returns the file path or null.</summary>
        public string SaveShape()
        {
            if (!HasShape) return null;
            return BandShape.FromSimulation(Sim, displayName, LastSeed).Save();
        }

        public Bounds GetBounds()
        {
            var b = new Bounds(Sim.Positions[0], Vector3.zero);
            foreach (var p in Sim.Positions) b.Encapsulate(p);
            return b;
        }
    }
}
