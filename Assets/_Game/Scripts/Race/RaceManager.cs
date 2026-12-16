using System.Collections.Generic;
using RubberbandRacing.Net;
using RubberbandRacing.Track;
using Unity.Netcode;
using UnityEngine;

namespace RubberbandRacing.Race
{
    /// <summary>
    /// Host race logic (plan 3.8), on the NetGame object next to <see cref="GamePhaseManager"/>: spawns a car per band
    /// on the grid (players own theirs, the host owns bot cars), runs the start lights, counts laps from each car's
    /// server <see cref="LapTracker"/>, ranks the field and ends the race when everyone is in (or after a DNF timer).
    /// </summary>
    public class RaceManager : NetworkBehaviour
    {
        [Header("Start lights")]
        public int lightCount = 5;
        [Tooltip("Racing phase start → first light on (s); the camera settles meanwhile.")]
        public float firstLightDelay = 1f;
        public float lightInterval = 0.9f;
        [Tooltip("Random hold with all lights on before they go out (s).")]
        public Vector2 holdRange = new Vector2(0.4f, 1.8f);
        [Header("End")]
        [Tooltip("After the winner finishes, the rest get this long (s).")]
        public float dnfTime = 45f;
        [Tooltip("Safety cap per lap (s) in case nobody can finish.")]
        public float maxLapTime = 240f;

        /// <summary>Server time when the first light comes on (0 = no race).</summary>
        public readonly NetworkVariable<double> LightsStart = new NetworkVariable<double>();
        /// <summary>Server time when the lights go out and the race starts (0 = no race).</summary>
        public readonly NetworkVariable<double> LightsOut = new NetworkVariable<double>();
        public readonly NetworkVariable<byte> Laps = new NetworkVariable<byte>(3);
        /// <summary>Server time the winner finished (0 = nobody yet).</summary>
        public readonly NetworkVariable<double> FirstFinish = new NetworkVariable<double>();

        public static RaceManager Instance { get; private set; }

        double ServerNow => NetworkManager ? NetworkManager.ServerTime.Time : 0d;
        readonly List<RaceStandings.Entry> _entries = new List<RaceStandings.Entry>();
        readonly List<NetworkCar> _cars = new List<NetworkCar>();
        readonly System.Random _rng = new System.Random();

        public override void OnNetworkSpawn() => Instance = this;

        Coroutine _spawning;

        void StopSpawning()
        {
            if (_spawning != null) StopCoroutine(_spawning);
            _spawning = null;
        }

        public override void OnNetworkDespawn()
        {
            StopSpawning();
            if (Instance == this) Instance = null;
        }

        /// <summary>Lights lit right now (0..lightCount); 0 after lights out.</summary>
        public int LitLights(double now)
        {
            if (LightsStart.Value <= 0d || now < LightsStart.Value || now >= LightsOut.Value) return 0;
            return Mathf.Min(lightCount, 1 + (int)((now - LightsStart.Value) / lightInterval));
        }

        /// <summary>Seconds since lights out (negative before).</summary>
        public double RaceTime(double now) => LightsOut.Value > 0d ? now - LightsOut.Value : -1d;

        // ── Server ─────────────────────────────────────────────────────────────────────────
        /// <summary>Spawns a car per band on the grid, in random order (they sit still until lights out).</summary>
        static readonly Unity.Profiling.ProfilerMarker s_instantiate = new Unity.Profiling.ProfilerMarker("RaceManager.InstantiateCar"),
            s_spawn = new Unity.Profiling.ProfilerMarker("RaceManager.SpawnCar");

        public void ServerSpawnCars(RaceTrack track, float startDistance, bool reversed, int laps)
        {
            if (!IsServer) return;
            ServerCleanup();
            Laps.Value = (byte)Mathf.Clamp(laps, 1, 99);
            var prefab = SessionService.Instance ? SessionService.Instance.carPrefab : null;
            if (prefab == null || track == null || !track.Valid) { Debug.LogError("[Race] No car prefab or track"); return; }

            _spawning = StartCoroutine(SpawnGrid(prefab, track, startDistance, reversed));
        }

        // Keep the shuffled slots and owners fixed. Give each car a frame to initialise
        // while the floor is visible, bounded to the opening hold of the camera path.
        System.Collections.IEnumerator SpawnGrid(NetworkObject prefab, RaceTrack track, float startDistance, bool reversed)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + .15;
            var bands = new List<NetworkBand>(NetworkBand.All);
            for (int i = bands.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (bands[i], bands[j]) = (bands[j], bands[i]);
            }
            var slots = track.grid.Slots(startDistance, reversed, Mathf.Max(1, bands.Count));
            for (int i = 0; i < bands.Count; i++)
            {
                if (i > 0 && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                if (!IsSpawned || !IsServer) yield break;
                var band = bands[i];
                if (!band || !band.IsSpawned) continue;
                NetworkObject no;
                using (s_instantiate.Auto()) no = Instantiate(prefab, slots[i].position + Vector3.up * 0.1f, slots[i].rotation);
                var car = no.GetComponent<NetworkCar>();
                car.initName = band.DisplayName;
                car.initColor = band.ColorIndex.Value;
                car.initBot = band.IsBot.Value;
                car.initSlot = i;
                using (s_spawn.Auto()) no.SpawnWithOwnership(band.OwnerClientId);
            }
            _spawning = null;
            Debug.Log($"[Race] Spawned {NetworkCar.All.Count} cars, {Laps.Value} laps");
        }

        public void ServerBeginRace()
        {
            if (!IsServer) return;
            FirstFinish.Value = 0d;
            float hold = Mathf.Lerp(holdRange.x, holdRange.y, (float)_rng.NextDouble());
            LightsStart.Value = ServerNow + firstLightDelay;
            LightsOut.Value = LightsStart.Value + (lightCount - 1) * lightInterval + hold;
        }

        /// <summary>A car crossed the line (<paramref name="crossings"/> so far; the first one starts lap 1).</summary>
        public void ServerLineCrossed(NetworkCar car, int crossings, double time)
        {
            if (!IsServer || LightsOut.Value <= 0d) return;
            if (crossings > Laps.Value)
            {
                car.FinishTime.Value = (float)(time - LightsOut.Value);
                bool first = FirstFinish.Value <= 0d;
                if (first) FirstFinish.Value = ServerNow;
                GamePhaseManager.Instance?.ServerAnnounce(first ? $"{car.DisplayName} wins!" : $"{car.DisplayName} finishes P{car.Position.Value}");
            }
            else car.Lap.Value = (byte)crossings;
        }

        /// <summary>Updates the standings; true once the race is over.</summary>
        public bool ServerUpdateRace()
        {
            if (!IsServer) return true;
            _cars.Clear();
            _entries.Clear();
            foreach (var c in NetworkCar.All)
            {
                if (!c.IsSpawned || c.ServerTracker == null) continue;
                _cars.Add(c);
                _entries.Add(new RaceStandings.Entry
                {
                    id = c.NetworkObjectId,
                    finished = c.Finished,
                    finishTime = c.FinishTime.Value,
                    progress = c.ServerTracker.RaceDistance,
                });
            }
            var order = RaceStandings.Rank(_entries);
            for (int p = 0; p < order.Length; p++)
            {
                var c = _cars[order[p]];
                if (c.Position.Value != p + 1) c.Position.Value = (byte)(p + 1);
                if (!c.Finished) c.Progress.Value = Mathf.Round(c.ServerTracker.RaceDistance);
            }

            double now = ServerNow;
            if (LightsOut.Value <= 0d || now < LightsOut.Value) return false;
            if (NetworkCar.All.Count == 0) return true;
            bool allIn = true;
            foreach (var c in NetworkCar.All) allIn &= c.Finished;
            if (allIn) return true;
            if (FirstFinish.Value > 0d && now > FirstFinish.Value + dnfTime) return true;
            return now > LightsOut.Value + Laps.Value * maxLapTime;
        }

        /// <summary>Removes the cars and clears the race (back to the lobby).</summary>
        public void ServerCleanup()
        {
            if (!IsServer) return;
            StopSpawning();
            for (int i = NetworkCar.All.Count - 1; i >= 0; i--)
            {
                var c = NetworkCar.All[i];
                if (c && c.IsSpawned) c.NetworkObject.Despawn(true);
            }
            LightsStart.Value = 0d;
            LightsOut.Value = 0d;
            FirstFinish.Value = 0d;
        }
    }
}
