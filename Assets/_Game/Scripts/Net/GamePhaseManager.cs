using System;
using System.Collections.Generic;
using RubberbandRacing.Band;
using RubberbandRacing.Race;
using RubberbandRacing.Track;
using Unity.Netcode;
using UnityEngine;

namespace RubberbandRacing.Net
{
    public enum GamePhase : byte
    {
        Lobby,
        ThrowTug,
        Vote,
        StartPick,
        /// <summary>Start chosen: everyone dives from the band into the full-size track (cars on the grid).</summary>
        Transition,
        /// <summary>Start lights, then the race.</summary>
        Racing,
        /// <summary>Classification, then back to the lobby.</summary>
        Results,
    }

    /// <summary>
    /// Host-authoritative round flow (plan 1 and 3.8): Lobby → ThrowTug → Vote → StartPick → Transition → Racing →
    /// Results → Lobby, with
    /// phase timers on the server clock. Also spawns a band per player (and host bots), collects candidate
    /// shapes, tallies the vote and relays the start pick. Clients react through <see cref="PhaseChanged"/>.
    /// </summary>
    public class GamePhaseManager : NetworkBehaviour
    {
        [Header("Timers (s)")]
        public float throwTugTime = 40f;
        public float voteTime = 20f;
        public float startPickTime = 15f;
        [Tooltip("The dive from the band into the race (all clients play it in sync).")]
        public float transitionTime = 6.5f;
        public float resultsTime = 15f;
        [Tooltip("Shapes still accepted this long into the vote (owners submit when the throw timer runs out).")]
        public float submitGrace = 1.5f;
        [Tooltip("A bot that wins the vote picks the longest straight after this long.")]
        public float botPickDelay = 2.5f;

        static readonly string[] BotNames = { "Ada", "Bruno", "Chen", "Dina", "Emil", "Fia", "Gus" };

        public readonly NetworkVariable<GamePhase> Phase = new NetworkVariable<GamePhase>(GamePhase.Lobby);
        /// <summary>Server time when the current phase ends (0 = no timer).</summary>
        public readonly NetworkVariable<double> PhaseEnd = new NetworkVariable<double>();
        /// <summary>Server time when the current phase began.</summary>
        public readonly NetworkVariable<double> PhaseStart = new NetworkVariable<double>();
        /// <summary>Race length (host's lobby setting).</summary>
        public readonly NetworkVariable<byte> Laps = new NetworkVariable<byte>(3);
        public readonly NetworkVariable<int> Round = new NetworkVariable<int>();
        public readonly NetworkVariable<bool> AllowSelfVote = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<ulong> WinnerBand = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<bool> StartChosen = new NetworkVariable<bool>();
        public readonly NetworkVariable<float> StartDistance = new NetworkVariable<float>();
        public readonly NetworkVariable<bool> StartReversed = new NetworkVariable<bool>();
        /// <summary>Bands (NetworkObjectIds) with a submitted candidate shape this round.</summary>
        public NetworkList<ulong> Candidates;

        public static GamePhaseManager Instance { get; private set; }
        public static event Action<GamePhaseManager> InstanceReady;

        /// <summary>(from, to), raised on every client including the host.</summary>
        public event Action<GamePhase, GamePhase> PhaseChanged;
        /// <summary>The winning band's shape arrived (band id, points). Every client builds the track from it.</summary>
        public event Action<ulong, Vector2[]> WinnerShapeReceived;
        /// <summary>The winner's live hover during the start pick (distance along the lap, exact = no snapping needed).</summary>
        public event Action<float, bool> PickCursorReceived;
        public event Action<string> Announcement;

        public VoteManager Votes { get; private set; }
        public RaceManager Race { get; private set; }
        public double ServerNow => NetworkManager ? NetworkManager.ServerTime.Time : 0d;
        public float TimeLeft => PhaseEnd.Value <= 0d ? 0f : Mathf.Max(0f, (float)(PhaseEnd.Value - ServerNow));
        public ulong LastWinnerShapeBand { get; private set; } = ulong.MaxValue;
        public Vector2[] LastWinnerShape { get; private set; }

        // Server state
        readonly Dictionary<ulong, Vector2[]> _shapes = new Dictionary<ulong, Vector2[]>();
        double _phaseStart;
        StartGrid _serverGrid;
        RaceTrack _serverTrack;
        bool _serverReversed;
        readonly System.Random _rng = new System.Random();

        void Awake()
        {
            Candidates = new NetworkList<ulong>();
            Votes = GetComponent<VoteManager>();
            Race = GetComponent<RaceManager>();
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            Phase.OnValueChanged += OnPhaseValueChanged;
            if (IsServer)
            {
                NetworkManager.OnClientConnectedCallback += ServerOnClientConnected;
                foreach (var id in NetworkManager.ConnectedClientsIds) ServerSpawnPlayerBand(id);
            }
            InstanceReady?.Invoke(this);
            // Late joiners see the current phase as a change from the lobby.
            if (!IsServer && Phase.Value != GamePhase.Lobby) PhaseChanged?.Invoke(GamePhase.Lobby, Phase.Value);
        }

        public override void OnNetworkDespawn()
        {
            Phase.OnValueChanged -= OnPhaseValueChanged;
            if (IsServer && NetworkManager) NetworkManager.OnClientConnectedCallback -= ServerOnClientConnected;
            if (Instance == this) Instance = null;
        }

        void OnPhaseValueChanged(GamePhase from, GamePhase to)
        {
            Debug.Log($"[Game] Phase {from} → {to} (round {Round.Value})");
            PhaseChanged?.Invoke(from, to);
        }

        // ── Players and bots (server) ──────────────────────────────────────────────────────
        void ServerOnClientConnected(ulong clientId)
        {
            // Make room by dropping a bot if the floor is full.
            if (NetworkBand.All.Count >= BandToyManager.MaxBands) ServerRemoveBot();
            ServerSpawnPlayerBand(clientId);
        }

        void ServerSpawnPlayerBand(ulong clientId)
        {
            foreach (var b in NetworkBand.All)
                if (b.OwnerClientId == clientId && !b.IsBot.Value) return;
            ServerSpawnBand(clientId, false, "Player");
        }

        NetworkBand ServerSpawnBand(ulong owner, bool bot, string name)
        {
            var prefab = SessionService.Instance ? SessionService.Instance.bandPrefab : null;
            if (prefab == null) { Debug.LogError("[Game] No band prefab"); return null; }
            var no = Instantiate(prefab);
            var band = no.GetComponent<NetworkBand>();
            band.initName = name;
            band.initColor = FreeColorIndex();
            band.initBot = bot;
            no.SpawnWithOwnership(owner);
            return band;
        }

        static int FreeColorIndex()
        {
            for (int i = 0; i < BandToyManager.Palette.Length; i++)
            {
                bool used = false;
                foreach (var b in NetworkBand.All) used |= b.ColorIndex.Value == i;
                if (!used) return i;
            }
            return NetworkBand.All.Count % BandToyManager.Palette.Length;
        }

        public void ServerAddBot()
        {
            if (!IsServer || NetworkBand.All.Count >= BandToyManager.MaxBands) return;
            int bots = 0;
            foreach (var b in NetworkBand.All) if (b.IsBot.Value) bots++;
            ServerSpawnBand(NetworkManager.ServerClientId, true, BotNames[bots % BotNames.Length] + " (bot)");
        }

        public void ServerRemoveBot()
        {
            if (!IsServer) return;
            for (int i = NetworkBand.All.Count - 1; i >= 0; i--)
            {
                if (!NetworkBand.All[i].IsBot.Value) continue;
                NetworkBand.All[i].NetworkObject.Despawn();
                return;
            }
        }

        // ── Phase flow (server) ────────────────────────────────────────────────────────────
        void SetPhase(GamePhase phase, float duration)
        {
            _phaseStart = ServerNow;
            PhaseStart.Value = _phaseStart;
            PhaseEnd.Value = duration > 0f ? ServerNow + duration : 0d;
            Phase.Value = phase;
        }

        /// <summary>Host: start a throw round (from the lobby, or after a reroll).</summary>
        public void ServerStartRound()
        {
            if (!IsServer) return;
            _shapes.Clear();
            Candidates.Clear();
            Votes.ServerClear();
            _serverGrid = null;
            WinnerBand.Value = ulong.MaxValue;
            StartChosen.Value = false;
            Round.Value++;
            SetPhase(GamePhase.ThrowTug, throwTugTime);
        }

        public void ServerBackToLobby()
        {
            if (!IsServer) return;
            if (Race) Race.ServerCleanup();
            SetPhase(GamePhase.Lobby, 0f);
        }

        public static readonly byte[] LapOptions = { 1, 2, 3, 5, 10 };

        public void ServerCycleLaps()
        {
            if (!IsServer) return;
            int i = Array.IndexOf(LapOptions, Laps.Value);
            Laps.Value = LapOptions[(i + 1) % LapOptions.Length];
        }

        public void ServerSetAllowSelfVote(bool allow)
        {
            if (IsServer) AllowSelfVote.Value = allow;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            float elapsed = (float)(ServerNow - _phaseStart);
            bool timeUp = PhaseEnd.Value > 0d && ServerNow >= PhaseEnd.Value;

            switch (Phase.Value)
            {
                case GamePhase.ThrowTug:
                    // Everyone done early → straight to the vote.
                    if (timeUp || (elapsed > 3f && NetworkBand.All.Count > 0 && Candidates.Count >= NetworkBand.All.Count))
                        SetPhase(GamePhase.Vote, voteTime);
                    break;

                case GamePhase.Vote:
                    if (elapsed < submitGrace) break;
                    if (Candidates.Count == 0) { Announce("No band landed on the mat, new round!"); ServerStartRound(); break; }
                    if (timeUp || Votes.ServerAllHumansVoted()) ServerFinishVote();
                    break;

                case GamePhase.StartPick:
                    var winner = FindBand(WinnerBand.Value);
                    bool botWinner = winner == null || winner.IsBot.Value;
                    if (timeUp || (botWinner && elapsed > botPickDelay)) ServerPickFallback();
                    break;

                case GamePhase.Transition:
                    if (timeUp)
                    {
                        SetPhase(GamePhase.Racing, 0f);
                        if (Race) Race.ServerBeginRace();
                    }
                    break;

                case GamePhase.Racing:
                    if (!Race || Race.ServerUpdateRace()) SetPhase(GamePhase.Results, resultsTime);
                    break;

                case GamePhase.Results:
                    if (timeUp) ServerBackToLobby();
                    break;
            }
        }

        // ── Candidates ─────────────────────────────────────────────────────────────────────
        public void ServerSubmitShape(NetworkBand band, Vector2[] points, int seed)
        {
            if (!IsServer || band == null) return;
            bool open = Phase.Value == GamePhase.ThrowTug
                        || (Phase.Value == GamePhase.Vote && ServerNow - _phaseStart < submitGrace);
            if (!open) return;

            // Sanity checks: length roughly preserved, every point on the mat.
            float rest = band.Band ? band.Band.settings.restCircumference : 0.24f;
            float perim = BandShape.PerimeterOf(points);
            var area = PlayArea.Instance;
            int expected = band.Band ? band.Band.Sim.NodeCount : points.Length;
            if (points == null || points.Length != expected || perim < rest * 0.7f || perim > rest * 1.4f
                || (area != null && !area.ContainsAll(points)))
            {
                Debug.LogWarning($"[Game] Rejected shape from {band.DisplayName}: {points?.Length} pts, perimeter {perim:0.000} m");
                return;
            }
            ulong id = band.NetworkObjectId;
            _shapes[id] = points;
            if (!Candidates.Contains(id)) Candidates.Add(id);
            // Generate its track in the background now, so the winner's is ready when the vote ends (M6l).
            RaceTrack.Prepare(points);
            Debug.Log($"[Game] Candidate from {band.DisplayName} (seed {seed}, perimeter {perim:0.000} m)");
        }

        public static NetworkBand FindBand(ulong id)
        {
            foreach (var b in NetworkBand.All) if (b.NetworkObjectId == id) return b;
            return null;
        }

        // ── Vote result ────────────────────────────────────────────────────────────────────
        void ServerFinishVote()
        {
            ulong pick = Votes.ServerTally(Candidates, _rng, out bool tie, out int votes);
            if (pick == VoteManager.Reroll)
            {
                Announce("Reroll! Everyone throws again.");
                ServerStartRound();
                return;
            }
            if (!_shapes.TryGetValue(pick, out var shape)) { ServerStartRound(); return; }

            // Validate on the host before anyone commits to it.
            var track = RaceTrack.Generate(shape);
            var result = track.result;
            var grid = track.grid;
            // Races always run clockwise, so the band needs a valid grid spot in that direction.
            bool rev = track.clockwiseReversed;
            if (grid == null || grid.Fallback(rev) < 0f)
            {
                Announce("That band can't become a track, new round!");
                ServerStartRound();
                return;
            }
            if (!result.report.IsValid) Debug.LogWarning($"[Game] Winning track has issues: {result.report}");
            _serverGrid = grid;
            _serverReversed = rev;
            _serverTrack = track;

            var band = FindBand(pick);
            string name = band ? band.DisplayName : "?";
            Announce(votes == 0 ? $"No votes, random pick: {name}" : tie ? $"Tie, random pick: {name}" : $"{name}'s band wins!");
            WinnerBand.Value = pick;
            WinnerShapeRpc(pick, shape);
            SetPhase(GamePhase.StartPick, startPickTime);
        }

        [Rpc(SendTo.Everyone)]
        void WinnerShapeRpc(ulong bandId, Vector2[] points)
        {
            LastWinnerShapeBand = bandId;
            LastWinnerShape = points;
            WinnerShapeReceived?.Invoke(bandId, points);
        }

        // ── Start pick ─────────────────────────────────────────────────────────────────────
        /// <summary>Winner's client: live hover so everyone sees the ghost grid move.</summary>
        public void SendPickCursor(float distance, bool exact) => PickCursorRpc(distance, exact);

        [Rpc(SendTo.NotMe, Delivery = RpcDelivery.Unreliable)]
        void PickCursorRpc(float distance, bool exact)
        {
            PickCursorReceived?.Invoke(distance, exact);
        }

        /// <summary>Winner's client: confirm the start (distance along the lap; the direction is always clockwise).</summary>
        public void ConfirmStart(float distance) => ConfirmStartRpc(distance);

        [Rpc(SendTo.Server)]
        void ConfirmStartRpc(float distance, RpcParams rpcParams = default)
        {
            if (Phase.Value != GamePhase.StartPick) return;
            var winner = FindBand(WinnerBand.Value);
            if (winner == null || winner.OwnerClientId != rpcParams.Receive.SenderClientId || winner.IsBot.Value) return;
            // Guardrail on the host too: snap to a valid spot.
            if (_serverGrid != null)
            {
                float snapped = _serverGrid.NearestValid(distance, _serverReversed);
                if (snapped >= 0f) distance = snapped;
            }
            ServerSetStart(distance, _serverReversed);
        }

        void ServerPickFallback()
        {
            if (_serverGrid == null) { ServerBackToLobby(); return; }
            bool rev = _serverReversed;
            float d = _serverGrid.Fallback(rev);
            Announce("Start on the longest straight");
            Debug.Log("[Game] Start pick timed out (or bot winner): longest straight");
            ServerSetStart(Mathf.Max(0f, d), rev);
        }

        static readonly Unity.Profiling.ProfilerMarker s_setPhase = new Unity.Profiling.ProfilerMarker("Game.SetPhase"),
            s_spawnCars = new Unity.Profiling.ProfilerMarker("Game.SpawnCars");

        void ServerSetStart(float distance, bool reversed)
        {
            StartDistance.Value = distance;
            StartReversed.Value = reversed;
            StartChosen.Value = true;
            Debug.Log($"[Game] Start at {distance:0} m, {(reversed ? "reversed" : "native")}");
            using (s_setPhase.Auto()) SetPhase(GamePhase.Transition, transitionTime);
            using (s_spawnCars.Auto()) if (Race) Race.ServerSpawnCars(_serverTrack, distance, reversed, Laps.Value);
        }

        // ── Announcements ──────────────────────────────────────────────────────────────────
        void Announce(string msg) => AnnounceRpc(msg);

        public void ServerAnnounce(string msg)
        {
            if (IsServer) AnnounceRpc(msg);
        }

        [Rpc(SendTo.Everyone)]
        void AnnounceRpc(string msg)
        {
            Announcement?.Invoke(msg);
            if (BandToyManager.Instance) BandToyManager.Instance.ShowMessage(msg);
        }
    }
}
