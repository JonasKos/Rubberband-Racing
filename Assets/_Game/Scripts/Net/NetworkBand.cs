using System.Collections.Generic;
using RubberbandRacing.Band;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RubberbandRacing.Net
{
    /// <summary>
    /// One band on the shared floor, owned by its player (or by the host for bot bands). The owner simulates the
    /// band locally (zero-latency throwing and tugging) and streams its node positions: unreliable at ~20 Hz while
    /// it moves, plus a reliable keyframe every couple of seconds while it rests and on every state change.
    /// Everyone else shows a smoothed puppet. When the owner's band is done, its flat shape goes to the host as
    /// that player's candidate.
    /// </summary>
    public class NetworkBand : NetworkBehaviour
    {
        [Tooltip("Position stream rate while the band moves (Hz).")]
        public float streamRate = 20f;
        [Tooltip("Reliable keyframe interval while the band rests (s).")]
        public float keyframeInterval = 2f;

        /// <summary>Position quantum: 0.1 mm, so a short covers ±3.27 m around the mat.</summary>
        const float Quantum = 1e-4f;

        public readonly NetworkVariable<FixedString32Bytes> PlayerName = new NetworkVariable<FixedString32Bytes>();
        public readonly NetworkVariable<byte> ColorIndex = new NetworkVariable<byte>();
        public readonly NetworkVariable<bool> IsBot = new NetworkVariable<bool>();
        readonly NetworkVariable<byte> _state = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<byte> _tugsLeft = new NetworkVariable<byte>(3, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public static readonly List<NetworkBand> All = new List<NetworkBand>();

        /// <summary>Server: identity to apply when spawned (NetworkVariables can't be written before spawn).</summary>
        [System.NonSerialized] public string initName;
        [System.NonSerialized] public int initColor;
        [System.NonSerialized] public bool initBot;

        public BandController Band { get; private set; }
        /// <summary>This client's own (human) band.</summary>
        public bool IsLocalPlayerBand => IsOwner && !IsBot.Value;
        public string DisplayName => PlayerName.Value.ToString();
        public Color Color => BandToyManager.Palette[ColorIndex.Value % BandToyManager.Palette.Length];
        public BandState State => (BandState)_state.Value;

        bool _submitted;
        ushort _sendSeq, _recvSeq;
        bool _hasRecv;
        float _sendTimer, _keyTimer;
        BandState _lastSentState;
        Vector3[] _decode;

        // ── Lifecycle ──────────────────────────────────────────────────────────────────────
        public override void OnNetworkSpawn()
        {
            if (IsServer && initName != null)
            {
                PlayerName.Value = initName;
                ColorIndex.Value = (byte)initColor;
                IsBot.Value = initBot;
            }
            All.Add(this);
            PlayerName.OnValueChanged += (_, _) => RefreshIdentity();
            ColorIndex.OnValueChanged += (_, _) => RefreshIdentity();
            if (!IsOwner)
            {
                _state.OnValueChanged += (_, _) => PushRemoteState();
                _tugsLeft.OnValueChanged += (_, _) => PushRemoteState();
            }
            if (GamePhaseManager.Instance) GamePhaseManager.Instance.PhaseChanged += OnPhaseChanged;
            GamePhaseManager.InstanceReady += OnManagerReady;

            CreateBand();
            if (IsLocalPlayerBand && SessionService.Instance) SetNameRpc(SessionService.Instance.PlayerName);
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            GamePhaseManager.InstanceReady -= OnManagerReady;
            if (GamePhaseManager.Instance) GamePhaseManager.Instance.PhaseChanged -= OnPhaseChanged;
            if (Band && BandToyManager.Instance) BandToyManager.Instance.RemoveBand(Band);
            Band = null;
        }

        void OnManagerReady(GamePhaseManager mgr)
        {
            mgr.PhaseChanged -= OnPhaseChanged;
            mgr.PhaseChanged += OnPhaseChanged;
        }

        void CreateBand()
        {
            var mgr = BandToyManager.Instance;
            if (mgr == null || Band != null) return;
            string name = PlayerName.Value.Length > 0 ? DisplayName : "…";
            Band = mgr.CreateBand(name, Color, remote: !IsOwner, bot: IsOwner && IsBot.Value, localPlayer: IsLocalPlayerBand);
            if (!IsOwner) PushRemoteState();
        }

        void RefreshIdentity()
        {
            if (Band == null) return;
            Band.SetIdentity(DisplayName, Color);
            BandToyManager.Instance?.NotifyBandsChanged();
        }

        [Rpc(SendTo.Server)]
        void SetNameRpc(FixedString32Bytes name)
        {
            string n = name.ToString().Trim();
            PlayerName.Value = n.Length > 0 ? n : "Player";
        }

        // ── Phases (owner) ─────────────────────────────────────────────────────────────────
        void OnPhaseChanged(GamePhase from, GamePhase to)
        {
            if (!IsOwner || Band == null) return;
            switch (to)
            {
                case GamePhase.ThrowTug:
                    _submitted = false;
                    Band.ResetToHand();
                    break;
                case GamePhase.Vote when from == GamePhase.ThrowTug:
                    // Time's up: whatever is on the mat now counts.
                    if (!_submitted && Band.ForceFinish()) Submit();
                    break;
                case GamePhase.Lobby:
                    if (Band.State != BandState.InHand) Band.ResetToHand();
                    break;
            }
        }

        void Submit()
        {
            _submitted = true;
            SendKeyframe();
            SubmitShapeRpc(Band.Sim.GetFlatShape(), Band.LastSeed);
        }

        [Rpc(SendTo.Server)]
        void SubmitShapeRpc(Vector2[] points, int seed)
        {
            if (GamePhaseManager.Instance) GamePhaseManager.Instance.ServerSubmitShape(this, points, seed);
        }

        // ── Streaming ──────────────────────────────────────────────────────────────────────
        void Update()
        {
            if (Band == null) { CreateBand(); return; }
            if (!IsOwner) return;

            var state = Band.State;
            if ((byte)state != _state.Value) _state.Value = (byte)state;
            if ((byte)Band.TugsLeft != _tugsLeft.Value) _tugsLeft.Value = (byte)Band.TugsLeft;

            var phase = GamePhaseManager.Instance ? GamePhaseManager.Instance.Phase.Value : GamePhase.Lobby;
            if (phase == GamePhase.ThrowTug && !_submitted && state == BandState.Done) Submit();

            bool stateChanged = state != _lastSentState;
            bool moving = !Band.Sim.Sleeping;
            _sendTimer -= Time.deltaTime;
            _keyTimer -= Time.deltaTime;
            if (stateChanged || _keyTimer <= 0f)
            {
                SendKeyframe();
            }
            else if (moving && _sendTimer <= 0f)
            {
                _sendTimer = 1f / streamRate;
                StreamRpc(++_sendSeq, Encode());
            }
        }

        void SendKeyframe()
        {
            _lastSentState = Band.State;
            _keyTimer = keyframeInterval;
            _sendTimer = 1f / streamRate;
            KeyframeRpc(++_sendSeq, Encode());
        }

        short[] Encode()
        {
            var pos = Band.Sim.Positions;
            var data = new short[pos.Length * 3];
            for (int i = 0; i < pos.Length; i++)
            {
                data[i * 3] = Q(pos[i].x);
                data[i * 3 + 1] = Q(pos[i].y);
                data[i * 3 + 2] = Q(pos[i].z);
            }
            return data;
        }

        static short Q(float v) => (short)Mathf.Clamp(Mathf.RoundToInt(v / Quantum), short.MinValue, short.MaxValue);

        [Rpc(SendTo.NotMe, Delivery = RpcDelivery.Unreliable)]
        void StreamRpc(ushort seq, short[] data) => Receive(seq, data, false);

        [Rpc(SendTo.NotMe)]
        void KeyframeRpc(ushort seq, short[] data) => Receive(seq, data, true);

        void Receive(ushort seq, short[] data, bool reliable)
        {
            if (IsOwner || Band == null || data == null) return;
            // Drop stale unreliable packets (ushort wrap-around aware); keyframes always apply.
            if (!reliable && _hasRecv && (short)(seq - _recvSeq) <= 0) return;
            _recvSeq = seq;
            _hasRecv = true;
            int n = data.Length / 3;
            if (_decode == null || _decode.Length != n) _decode = new Vector3[n];
            for (int i = 0; i < n; i++)
                _decode[i] = new Vector3(data[i * 3] * Quantum, data[i * 3 + 1] * Quantum, data[i * 3 + 2] * Quantum);
            Band.ApplyRemote(_decode, (BandState)_state.Value, _tugsLeft.Value, false);
        }

        void PushRemoteState()
        {
            if (Band != null && !IsOwner) Band.SetRemoteState((BandState)_state.Value, _tugsLeft.Value);
        }
    }
}
