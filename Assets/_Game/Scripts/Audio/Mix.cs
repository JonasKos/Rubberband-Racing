using UnityEngine;

namespace RubberbandRacing.Audio
{
    public enum Bus { Engines, Tyres, Impacts, Band, Room, Outdoor, UI, Music }
    public enum Snapshot { Floor, Dive, Race, Results }

    /// <summary>
    /// The game's mixer (plan M6b), in code: every sound belongs to a <see cref="Bus"/>, whose level is
    /// master × the player's volume for it × the current <see cref="Snapshot"/>'s level. Snapshots blend linearly,
    /// so e.g. the engines fade in through the dive. Sources read <see cref="Volume"/> every frame.
    /// (A code mixer instead of an AudioMixer asset: Unity has no public API to build mixer assets from code,
    /// and every source here is created at runtime anyway.)
    /// </summary>
    public static class Mix
    {
        public const int BusCount = 8;

        //                                          Eng   Tyre  Imp   Band  Room  Out   UI    Music
        static readonly float[] FloorLevels   = { 0f,   0f,   0f,   1f,   1f,   0f,   1f,   1f };
        static readonly float[] DiveLevels    = { 1f,   1f,   1f,   0.5f, 0f,   1f,   1f,   0.6f };
        static readonly float[] RaceLevels    = { 1f,   1f,   1f,   0f,   0f,   1f,   1f,   1f };
        static readonly float[] ResultsLevels = { 0.35f, 0.4f, 0.5f, 0f,  0f,   0.8f, 1f,   1f };

        static readonly float[] s_level = (float[])FloorLevels.Clone();
        static readonly float[] s_user = new float[BusCount];
        static float s_master = -1f, s_blendRate = 1f;

        public static Snapshot Current { get; private set; } = Snapshot.Floor;

        static float[] Levels(Snapshot s) => s switch
        {
            Snapshot.Dive => DiveLevels,
            Snapshot.Race => RaceLevels,
            Snapshot.Results => ResultsLevels,
            _ => FloorLevels,
        };

        /// <summary>Starts blending to a snapshot over <paramref name="seconds"/> (0 = jump).</summary>
        public static void SetSnapshot(Snapshot s, float seconds)
        {
            if (s == Current && seconds > 0f) return; // a 0 s set always jumps, even mid-blend
            Current = s;
            if (seconds <= 0f) Levels(s).CopyTo(s_level, 0);
            else s_blendRate = 1f / seconds;
        }

        public static void Tick(float dt)
        {
            var target = Levels(Current);
            for (int i = 0; i < BusCount; i++) s_level[i] = Mathf.MoveTowards(s_level[i], target[i], s_blendRate * dt);
        }

        public static float SnapshotLevel(Bus b) => s_level[(int)b];

        public static float Volume(Bus b)
        {
            LoadUser();
            return s_master * s_user[(int)b] * s_level[(int)b];
        }

        public static float MasterVolume
        {
            get { LoadUser(); return s_master; }
            set { LoadUser(); s_master = Mathf.Clamp01(value); PlayerPrefs.SetFloat("vol.master", s_master); }
        }

        public static float GetUserVolume(Bus b) { LoadUser(); return s_user[(int)b]; }

        public static void SetUserVolume(Bus b, float v)
        {
            LoadUser();
            s_user[(int)b] = Mathf.Clamp01(v);
            PlayerPrefs.SetFloat("vol." + b, s_user[(int)b]);
        }

        static void LoadUser()
        {
            if (s_master >= 0f) return;
            s_master = PlayerPrefs.GetFloat("vol.master", 1f);
            for (int i = 0; i < BusCount; i++) s_user[i] = PlayerPrefs.GetFloat("vol." + (Bus)i, 1f);
        }

        // ── 2D one-shots (UI, race signals) ───────────────────────────────────────────────────
        static AudioSource s_ui;

        public static void Play2D(AudioClip clip, Bus bus, float volume = 1f)
        {
            if (!clip) return;
            if (!s_ui)
            {
                var go = new GameObject("Mix2D") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(go);
                s_ui = go.AddComponent<AudioSource>();
                s_ui.playOnAwake = false;
                s_ui.spatialBlend = 0f;
                s_ui.priority = 8;
            }
            float v = volume * Volume(bus);
            if (v <= 0.001f) return;
            s_ui.PlayOneShot(clip, v);
        }
    }
}
