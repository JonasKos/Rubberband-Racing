using System;
using System.Collections.Generic;
using RubberbandRacing.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RubberbandRacing.Band
{
    /// <summary>
    /// Registry of the bands on the shared floor: which band the local player controls and which one the main
    /// view shows. Offline (M1 toy) it spawns the local band plus bot bands and handles debug keys. In net mode
    /// (M4) it starts empty and <c>NetworkBand</c>s create their bands through <see cref="CreateBand"/>.
    /// </summary>
    public class BandToyManager : MonoBehaviour
    {
        public static readonly Color[] Palette =
        {
            new Color(0.93f, 0.26f, 0.21f), // red
            new Color(0.20f, 0.55f, 0.95f), // blue
            new Color(1.00f, 0.80f, 0.15f), // yellow
            new Color(0.35f, 0.80f, 0.30f), // green
            new Color(0.95f, 0.50f, 0.10f), // orange
            new Color(0.70f, 0.35f, 0.90f), // purple
            new Color(0.10f, 0.85f, 0.85f), // cyan
            new Color(0.98f, 0.45f, 0.70f), // pink
        };
        static readonly string[] BotNames = { "Ada", "Bruno", "Chen", "Dina", "Emil", "Fia", "Gus" };

        public Material bandMaterial;
        public BandSimSettings settings = new BandSimSettings();
        [Range(0, 7)] public int botCount = 3;
        public const int MaxBands = 8;

        public static BandToyManager Instance { get; private set; }

        readonly List<BandController> _bands = new List<BandController>();
        public IReadOnlyList<BandController> Bands => _bands;
        public BandController LocalBand { get; private set; }
        public BandController ViewedBand { get; private set; }

        public event Action BandsChanged;
        public event Action<string> Message;

        /// <summary>True while a network session drives the bands (no offline bots or debug keys).</summary>
        public bool NetMode { get; private set; }
        /// <summary>Whether the local player may throw/tug right now (false during vote, start pick, …).</summary>
        public bool LocalInputEnabled { get; set; } = true;
        /// <summary>Dev (<c>-rbr-autoplay</c>): a bot plays this client's band, votes and picks the start, for multi-instance tests.</summary>
        public static bool Autoplay { get; set; } = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-rbr-autoplay") >= 0;
        /// <summary>Whether bot bands act right now.</summary>
        public bool BotsEnabled { get; set; } = true;

        void Awake()
        {
            Instance = this;
        }

        void Start()
        {
            if (!NetMode) SpawnOfflineBands();
        }

        void SpawnOfflineBands()
        {
            LocalBand = SpawnBand("You", Palette[0], false, true);
            ViewedBand = LocalBand;
            for (int i = 0; i < botCount; i++) AddBot();
            BandsChanged?.Invoke();
        }

        /// <summary>Switches to net mode: clears the offline bands; network bands register themselves.</summary>
        public void EnterNetMode()
        {
            if (NetMode) return;
            NetMode = true;
            ClearBands();
            BandsChanged?.Invoke();
        }

        /// <summary>Back to the offline toy after leaving a session.</summary>
        public void ExitNetMode()
        {
            if (!NetMode) return;
            NetMode = false;
            LocalInputEnabled = true;
            BotsEnabled = true;
            ClearBands();
            SpawnOfflineBands();
        }

        void ClearBands()
        {
            foreach (var b in _bands) if (b) Destroy(b.gameObject);
            _bands.Clear();
            LocalBand = null;
            ViewedBand = null;
        }

        /// <summary>
        /// Creates a band on the floor (used by the network layer). A remote band is a puppet fed by the stream;
        /// a bot band is driven by <see cref="BandBot"/>; the local player's band becomes <see cref="LocalBand"/>.
        /// </summary>
        public BandController CreateBand(string name, Color color, bool remote, bool bot, bool localPlayer)
        {
            var band = SpawnBand(name, color, bot, localPlayer);
            if (remote) band.MakeRemote();
            if (localPlayer)
            {
                LocalBand = band;
                ViewedBand = band;
            }
            BandsChanged?.Invoke();
            return band;
        }

        public void RemoveBand(BandController band)
        {
            if (band == null) return;
            _bands.Remove(band);
            if (LocalBand == band) LocalBand = null;
            if (ViewedBand == band) ViewedBand = LocalBand;
            Destroy(band.gameObject);
            BandsChanged?.Invoke();
        }

        /// <summary>Name or colour changed (network identity arrived).</summary>
        public void NotifyBandsChanged() => BandsChanged?.Invoke();

        public void ShowMessage(string msg) => Message?.Invoke(msg);

        public BandController AddBot()
        {
            if (_bands.Count >= MaxBands) return null;
            var band = SpawnBand(BotNames[(_bands.Count - 1 + BotNames.Length) % BotNames.Length], Palette[_bands.Count % Palette.Length], true, false);
            BandsChanged?.Invoke();
            return band;
        }

        BandController SpawnBand(string name, Color color, bool bot, bool localPlayer)
        {
            var go = new GameObject($"Band_{name}");
            go.SetActive(false); // configure before Awake runs
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = bandMaterial;
            go.AddComponent<BandRenderer>();
            var band = go.AddComponent<BandController>();
            band.settings = settings;
            band.SetIdentity(name, color);
            var audio = go.AddComponent<BandAudio>();
            audio.creakEnabled = localPlayer;
            // Offline, every band can be a bot (Tab hands control to the player); online only real bots are.
            if (bot || !NetMode || (localPlayer && Autoplay)) go.AddComponent<BandBot>().autoplay = localPlayer && Autoplay;
            go.SetActive(true);
            band.Slipped += b => { if (b == LocalBand) Message?.Invoke("Slipped!"); };
            _bands.Add(band);
            return band;
        }

        /// <summary>Takes control of another band (offline testing).</summary>
        public void SetLocalBand(BandController band)
        {
            if (band == null || band == LocalBand) return;
            if (LocalBand != null) LocalBand.GetComponent<BandAudio>().creakEnabled = false;
            LocalBand = band;
            LocalBand.GetComponent<BandAudio>().creakEnabled = true;
            ViewedBand = band;
            BandsChanged?.Invoke();
        }

        /// <summary>Swaps which band the main view shows (spectating once your own band is done).</summary>
        public void SetViewedBand(BandController band)
        {
            if (band == null) band = LocalBand;
            if (band == null) return;
            ViewedBand = band;
            BandsChanged?.Invoke();
        }

        public void NewRound()
        {
            foreach (var b in _bands) if (!b.IsRemote) b.ResetToHand();
            ViewedBand = LocalBand;
            BandsChanged?.Invoke();
        }

        public void SaveShapes()
        {
            int saved = 0;
            string last = null;
            foreach (var b in _bands)
            {
                var path = b.SaveShape();
                if (path != null) { saved++; last = path; }
            }
#if UNITY_EDITOR
            if (saved > 0) UnityEditor.AssetDatabase.Refresh();
#endif
            Message?.Invoke(saved > 0 ? $"Saved {saved} shape(s) → {System.IO.Path.GetDirectoryName(last)}" : "No landed bands to save");
            if (saved > 0) Debug.Log($"[BandToy] Saved {saved} band shape(s) to {System.IO.Path.GetDirectoryName(last)}");
        }

        void Update()
        {
            // Keyboard or gamepad (practice mode: Y rethrow, X new round, View add band, L3 switch band).
            if (GameInput.KeyPressed(Key.F5)) SaveShapes();
            if (GameInput.BackPressed && LocalBand != null) SetViewedBand(LocalBand);
            if (NetMode || LocalBand == null) return;

            if ((GameInput.KeyPressed(Key.Tab) || GameInput.PadPressed(GamepadButton.LeftStick)) && _bands.Count > 1)
            {
                int i = _bands.IndexOf(LocalBand);
                SetLocalBand(_bands[(i + 1) % _bands.Count]);
                Message?.Invoke($"Controlling {LocalBand.displayName}");
            }
            if (GameInput.KeyPressed(Key.B) || GameInput.PadPressed(GamepadButton.Select))
            {
                if (AddBot() == null) Message?.Invoke("Floor is full (8 bands)");
            }
            if ((GameInput.KeyPressed(Key.R) || GameInput.PadPressed(GamepadButton.North)) && LocalBand.State != BandState.Pinching) LocalBand.ResetToHand();
            if (GameInput.KeyPressed(Key.Space) || GameInput.PadPressed(GamepadButton.West)) NewRound();
        }
    }
}
