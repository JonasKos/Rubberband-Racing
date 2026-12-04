using System;
using System.Threading.Tasks;
using RubberbandRacing.Band;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace RubberbandRacing.Net
{
    /// <summary>
    /// Hosting and joining. Online play uses Multiplayer Services sessions over Relay (host gets a join code).
    /// A direct UDP mode (LAN / localhost) skips the services entirely, for testing several instances on one PC.
    /// Creates the <see cref="NetworkManager"/> at runtime and spawns the shared game object when hosting.
    /// Command-line (testing): <c>-rbr-name N</c>, <c>-rbr-host</c>, <c>-rbr-join CODE</c>,
    /// <c>-rbr-host-direct</c>, <c>-rbr-join-direct IP</c>, <c>-rbr-port P</c>.
    /// </summary>
    public class SessionService : MonoBehaviour
    {
        public const int MaxPlayers = 8;

        [Tooltip("Prefab with NetworkObject + GamePhaseManager + VoteManager, spawned by the host.")]
        public NetworkObject netGamePrefab;
        [Tooltip("Prefab with NetworkObject + NetworkBand, one per player (and per host bot).")]
        public NetworkObject bandPrefab;
        [Tooltip("Prefab with NetworkObject + NetworkCar (+ CarController), one per band in the race.")]
        public NetworkObject carPrefab;
        public ushort directPort = 7777;

        public static SessionService Instance { get; private set; }

        public string PlayerName { get; set; }
        public string JoinCode { get; private set; }
        public string Status { get; private set; } = "";
        public bool Busy { get; private set; }
        public bool IsDirect { get; private set; }
        public bool InSession => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        public bool IsHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;

        public event Action SessionChanged;

        ISession _session;
        bool _servicesReady;

        void Awake()
        {
            Instance = this;
            PlayerName = PlayerPrefs.GetString("rbr.name", "");
            if (string.IsNullOrWhiteSpace(PlayerName)) PlayerName = "Player" + UnityEngine.Random.Range(100, 1000);
            string argName = Arg("-rbr-name");
            if (argName != null) PlayerName = argName;
            string port = Arg("-rbr-port");
            if (port != null && ushort.TryParse(port, out var p)) directPort = p;
            EnsureNetworkManager();
        }

        void Start()
        {
            // Command-line shortcuts for multi-instance testing.
            if (HasArg("-rbr-host-direct")) HostDirect();
            else if (Arg("-rbr-join-direct") is string ip) JoinDirect(ip);
            else if (HasArg("-rbr-host")) _ = HostRelay();
            else if (Arg("-rbr-join") is string code) _ = JoinRelay(code);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            var nm = NetworkManager.Singleton;
            if (nm != null)
            {
                nm.OnClientStopped -= OnClientStopped;
                nm.OnServerStarted -= OnServerStarted;
            }
        }

        public void SaveName(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length > 16) name = name.Substring(0, 16);
            if (name.Length == 0) return;
            PlayerName = name;
            PlayerPrefs.SetString("rbr.name", name);
        }

        // ── Setup ──────────────────────────────────────────────────────────────────────────
        void EnsureNetworkManager()
        {
            if (NetworkManager.Singleton != null) return;
            var go = new GameObject("NetworkManager");
            go.SetActive(false);
            var transport = go.AddComponent<UnityTransport>();
            var nm = go.AddComponent<NetworkManager>();
            nm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                // The floor and the race track are built locally from synced data, so there is no scene to sync.
                EnableSceneManagement = false,
                TickRate = 30,
                ConnectionApproval = false,
            };
            go.SetActive(true);
            if (netGamePrefab) nm.AddNetworkPrefab(netGamePrefab.gameObject);
            if (bandPrefab) nm.AddNetworkPrefab(bandPrefab.gameObject);
            if (carPrefab) nm.AddNetworkPrefab(carPrefab.gameObject);
            nm.OnClientStopped += OnClientStopped;
            nm.OnServerStarted += OnServerStarted;
        }

        async Task EnsureServicesAsync()
        {
            if (_servicesReady) return;
            SetStatus("Connecting to Unity services…");
            var options = new InitializationOptions();
            // Several instances on one PC must not share an anonymous player (Relay would reject the second one).
            string profile = Arg("-rbr-profile") ?? "p" + System.Diagnostics.Process.GetCurrentProcess().Id;
            options.SetProfile(profile);
            await UnityServices.InitializeAsync(options);
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            _servicesReady = true;
        }

        // ── Relay (online) ─────────────────────────────────────────────────────────────────
        public async Task HostRelay()
        {
            if (Busy || InSession) return;
            Busy = true;
            try
            {
                await EnsureServicesAsync();
                SetStatus("Creating session…");
                EnterNetMode();
                var options = new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = true }.WithRelayNetwork();
                _session = await MultiplayerService.Instance.CreateSessionAsync(options);
                JoinCode = _session.Code;
                IsDirect = false;
                SetStatus("");
                Debug.Log($"[Session] Hosting, join code {JoinCode}");
            }
            catch (Exception e)
            {
                Fail("Could not host", e);
            }
            finally { Busy = false; Changed(); }
        }

        public async Task JoinRelay(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (Busy || InSession || code.Length == 0) return;
            Busy = true;
            try
            {
                await EnsureServicesAsync();
                SetStatus($"Joining {code}…");
                EnterNetMode();
                _session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                JoinCode = _session.Code ?? code;
                IsDirect = false;
                SetStatus("");
                Debug.Log($"[Session] Joined {JoinCode}");
            }
            catch (Exception e)
            {
                Fail("Could not join", e);
            }
            finally { Busy = false; Changed(); }
        }

        // ── Direct (LAN / localhost testing) ───────────────────────────────────────────────
        public void HostDirect()
        {
            if (Busy || InSession) return;
            var nm = NetworkManager.Singleton;
            ((UnityTransport)nm.NetworkConfig.NetworkTransport).SetConnectionData("0.0.0.0", directPort, "0.0.0.0");
            EnterNetMode();
            IsDirect = true;
            if (!nm.StartHost()) { Fail("Could not host on port " + directPort, null); return; }
            JoinCode = $"host, port {directPort}";
            SetStatus("");
            Debug.Log($"[Session] Hosting direct on port {directPort}");
            Changed();
        }

        public void JoinDirect(string address)
        {
            if (Busy || InSession) return;
            address = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
            var nm = NetworkManager.Singleton;
            ((UnityTransport)nm.NetworkConfig.NetworkTransport).SetConnectionData(address, directPort);
            EnterNetMode();
            IsDirect = true;
            if (!nm.StartClient()) { Fail("Could not connect to " + address, null); return; }
            JoinCode = $"{address}:{directPort}";
            SetStatus($"Connecting to {address}…");
            Debug.Log($"[Session] Joining direct {address}:{directPort}");
            Changed();
        }

        // ── Leaving ────────────────────────────────────────────────────────────────────────
        public async void Leave()
        {
            var session = _session;
            _session = null;
            try
            {
                if (session != null) await session.LeaveAsync();
            }
            catch (Exception e) { Debug.LogWarning($"[Session] Leave: {e.Message}"); }
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening) nm.Shutdown();
            else BackToOffline("");
        }

        void OnServerStarted()
        {
            var nm = NetworkManager.Singleton;
            if (netGamePrefab) nm.SpawnManager.InstantiateAndSpawn(netGamePrefab);
            SetStatus("");
        }

        void OnClientStopped(bool wasHost)
        {
            BackToOffline(wasHost ? "" : "Disconnected from the session");
        }

        void BackToOffline(string message)
        {
            _session = null;
            JoinCode = null;
            if (BandToyManager.Instance) BandToyManager.Instance.ExitNetMode();
            SetStatus(message);
            if (!string.IsNullOrEmpty(message) && BandToyManager.Instance) BandToyManager.Instance.ShowMessage(message);
            Changed();
        }

        void EnterNetMode()
        {
            if (BandToyManager.Instance) BandToyManager.Instance.EnterNetMode();
        }

        void Fail(string what, Exception e)
        {
            Debug.LogWarning($"[Session] {what}: {e}");
            SetStatus($"{what}: {(e != null ? e.Message : "")}");
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening) nm.Shutdown();
            else if (BandToyManager.Instance) BandToyManager.Instance.ExitNetMode();
            Changed();
        }

        void SetStatus(string s)
        {
            Status = s;
            Changed();
        }

        void Changed() => SessionChanged?.Invoke();

        // ── Command line ───────────────────────────────────────────────────────────────────
        static bool HasArg(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
