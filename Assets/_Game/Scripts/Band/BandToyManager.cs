using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RubberbandRacing.Band
{
    /// <summary>
    /// Offline band toy (M1): spawns the local band plus test/bot bands on one shared floor, tracks which
    /// band the local player controls and which one the main view shows, and handles debug keys.
    /// In M4 the network layer replaces the bots with real players' streamed bands.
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

        void Awake()
        {
            Instance = this;
        }

        void Start()
        {
            LocalBand = SpawnBand("You", false);
            ViewedBand = LocalBand;
            for (int i = 0; i < botCount; i++) AddBot();
            BandsChanged?.Invoke();
        }

        public BandController AddBot()
        {
            if (_bands.Count >= MaxBands) return null;
            var band = SpawnBand(BotNames[(_bands.Count - 1 + BotNames.Length) % BotNames.Length], true);
            BandsChanged?.Invoke();
            return band;
        }

        BandController SpawnBand(string name, bool bot)
        {
            int index = _bands.Count;
            var go = new GameObject($"Band_{name}");
            go.SetActive(false); // configure before Awake runs
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = bandMaterial;
            go.AddComponent<BandRenderer>();
            var band = go.AddComponent<BandController>();
            band.settings = settings;
            band.SetIdentity(name, Palette[index % Palette.Length]);
            var audio = go.AddComponent<BandAudio>();
            audio.creakEnabled = !bot;
            go.AddComponent<BandBot>();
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
            if (band == null) return;
            ViewedBand = band;
            BandsChanged?.Invoke();
        }

        public void NewRound()
        {
            foreach (var b in _bands) b.ResetToHand();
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
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.tabKey.wasPressedThisFrame && _bands.Count > 1)
            {
                int i = _bands.IndexOf(LocalBand);
                SetLocalBand(_bands[(i + 1) % _bands.Count]);
                Message?.Invoke($"Controlling {LocalBand.displayName}");
            }
            if (kb.bKey.wasPressedThisFrame)
            {
                if (AddBot() == null) Message?.Invoke("Floor is full (8 bands)");
            }
            if (kb.rKey.wasPressedThisFrame && LocalBand.State != BandState.Pinching) LocalBand.ResetToHand();
            if (kb.spaceKey.wasPressedThisFrame) NewRound();
            if (kb.f5Key.wasPressedThisFrame) SaveShapes();
            if (kb.escapeKey.wasPressedThisFrame) ViewedBand = LocalBand;
        }
    }
}
