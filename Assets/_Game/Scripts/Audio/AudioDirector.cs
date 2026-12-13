using System.Collections.Generic;
using RubberbandRacing.Band;
using RubberbandRacing.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.Audio
{
    /// <summary>
    /// Game-wide sound that isn't tied to one object (plan M6b). Created automatically at startup and kept across
    /// scenes. It:
    /// <list type="bullet">
    /// <item>picks the <see cref="Mix"/> snapshot from the game phase (Floor / Dive / Race / Results);</item>
    /// <item>plays the ambience beds: bedroom room tone with muffled birds outside the window, and outdoor wind + birds
    /// at the circuit;</item>
    /// <item>adds UI sounds to every UI Toolkit panel (hover/click on buttons), vote cast, and countdown ticks in the last
    /// seconds of the throw, vote and start-pick phases;</item>
    /// <item>plays the start sequence (a beep per red light, a low tone at lights out), position gained/lost chimes and a
    /// finish sting for the local player.</item>
    /// </list>
    /// </summary>
    public class AudioDirector : MonoBehaviour
    {
        public static AudioDirector Instance { get; private set; }

        [Range(0f, 1f)] public float roomToneVolume = 0.1f;
        [Range(0f, 1f)] public float outdoorWindVolume = 0.06f;
        [Range(0f, 1f)] public float birdVolume = 0.25f;
        [Tooltip("The kid's-room music loop on the floor (M6k); it fades out with the room in the dive.")]
        [Range(0f, 1f)] public float musicVolume = 0.32f;
        [Range(0f, 1f)] public float raceMusicVolume = 0.36f;
        [Range(0f, 1f)] public float podiumVolume = 0.36f;
        [Range(0f, 1f)] public float whooshVolume = 0.55f;
        [Range(0f, 1f)] public float uiVolume = 0.5f;
        [Range(0f, 1f)] public float signalVolume = 0.7f;

        AudioSource _room, _outdoor, _birds, _music, _raceMusic, _podium;
        float _raceFade, _podiumFade;
        bool _inResults;
        AudioLowPassFilter _birdLpf;
        float _nextBird;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Instance) return;
            var go = new GameObject("AudioDirector");
            DontDestroyOnLoad(go);
            go.AddComponent<AudioDirector>();
        }

        void Awake()
        {
            Instance = this;
            _room = Bed(Sfx.RoomTone);
            _outdoor = Bed(Sfx.Breeze);
            _music = Bed(Sfx.LobbyMusic);
            _raceMusic = Bed(Resources.Load<AudioClip>("Score/Slipstream"));
            _podium = Bed(Resources.Load<AudioClip>("Score/Podium"));
            _podium.loop = false;
            var birdGo = new GameObject("Birds");
            birdGo.transform.SetParent(transform, false);
            _birds = birdGo.AddComponent<AudioSource>();
            _birds.playOnAwake = false;
            _birds.spatialBlend = 0f;
            _birdLpf = birdGo.AddComponent<AudioLowPassFilter>();
            _nextBird = Time.time + 2f;
        }

        AudioSource Bed(AudioClip clip)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.volume = 0f;
            s.priority = 32;
            return s;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>The band → car dive's whoosh (M6k), at the start of the transition.</summary>
        public void PlayDiveWhoosh() => Mix.Play2D(Sfx.DiveWhoosh, Bus.UI, whooshVolume);

        void Update()
        {
            var gm = GamePhaseManager.Instance;
            bool net = gm && gm.IsSpawned;
            Mix.SetSnapshot(PickSnapshot(gm, net), SnapshotBlend(net ? gm.Phase.Value : GamePhase.Lobby));
            Mix.Tick(Time.unscaledDeltaTime);

            UpdateAmbience();
            HookPanels();
            if (net)
            {
                UpdateCountdown(gm);
                UpdateVote(gm);
                UpdateRace(gm);
            }
            UpdateMusic(net);
        }

        static Snapshot PickSnapshot(GamePhaseManager gm, bool net)
        {
            if (!net) return PlayArea.Instance ? Snapshot.Floor : Snapshot.Race; // offline: band toy or TrackLab
            return gm.Phase.Value switch
            {
                GamePhase.Transition => Snapshot.Dive,
                GamePhase.Racing => Snapshot.Race,
                GamePhase.Results => Snapshot.Results,
                _ => Snapshot.Floor,
            };
        }

        static float SnapshotBlend(GamePhase p) => p switch
        {
            GamePhase.Transition => 4f, // engines fade in from silence through the dive
            GamePhase.Results => 2f,
            _ => 1f,
        };

        // ── ambience ─────────────────────────────────────────────────────────────────────────
        void UpdateAmbience()
        {
            float room = Mix.Volume(Bus.Room), outdoor = Mix.Volume(Bus.Outdoor);
            Level(_room, room * roomToneVolume);
            Level(_outdoor, outdoor * outdoorWindVolume);
            // Birds: muffled through the window in the bedroom, open air at the circuit.
            float roomness = Mix.SnapshotLevel(Bus.Room);
            _birdLpf.cutoffFrequency = Mathf.Lerp(22000f, 2200f, roomness);
            // Keep the park audible on the grid. Pull birds back behind the music at launch,
            // including calls that were already playing when the lights went out.
            _birds.volume = Mathf.Max(room * 0.6f, outdoor) * birdVolume * Mathf.Lerp(1f, 0.08f, _raceFade);
            if (Time.time >= _nextBird)
            {
                _nextBird = Time.time + Random.Range(1.5f, 6f);
                if (_birds.volume > 0.002f)
                {
                    _birds.panStereo = Random.Range(-0.7f, 0.7f);
                    _birds.PlayOneShot(Sfx.Bird(Random.Range(0, 6)), Random.Range(0.4f, 1f));
                }
            }
        }

        void UpdateMusic(bool net)
        {
            float music = Mix.Volume(Bus.Music);
            Level(_music, PlayArea.Instance ? music * Mix.SnapshotLevel(Bus.Room) * musicVolume : 0f);

            // Keep the countdown clear. A time trial skips the grid lights entirely.
            bool racing = Mix.Current == Snapshot.Race &&
                (net ? _outPlayed : Look.CircuitLook.Instance && Look.CircuitLook.Instance.Active);
            bool results = Mix.Current == Snapshot.Results;
            float dt = Time.unscaledDeltaTime;
            float target = racing ? (net && _finishPlayed ? 0.38f : 1f) : 0f;
            _raceFade = Mathf.MoveTowards(_raceFade, target, dt * (racing ? 3f : 5f));
            Level(_raceMusic, music * raceMusicVolume * _raceFade);

            // Start once per results screen, even if the player moves the Music slider during the sting.
            if (results && !_inResults)
            {
                _podiumFade = 1f;
                _podium.volume = music * podiumVolume;
                if (_podium.clip && music > 0f) _podium.Play();
            }
            _inResults = results;
            if (!results) _podiumFade = Mathf.MoveTowards(_podiumFade, 0f, dt * 3f);
            _podium.volume = music * podiumVolume * _podiumFade;
            if (_podiumFade == 0f && _podium.isPlaying) _podium.Stop();
        }

        static void Level(AudioSource s, float v)
        {
            if (!s.clip) return;
            s.volume = v;
            if (v > 0.001f) { if (!s.isPlaying) s.Play(); }
            else if (s.isPlaying) s.Stop();
        }

        // ── UI ───────────────────────────────────────────────────────────────────────────────
        readonly HashSet<VisualElement> _hooked = new HashSet<VisualElement>();
        float _nextScan;
        VisualElement _hovered;

        void HookPanels()
        {
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 1f;
            _hooked.RemoveWhere(e => e == null || e.panel == null);
            foreach (var doc in FindObjectsByType<UIDocument>())
            {
                var root = doc.rootVisualElement;
                if (root == null || !_hooked.Add(root)) continue;
                root.RegisterCallback<PointerOverEvent>(OnPointerOver, TrickleDown.TrickleDown);
                root.RegisterCallback<ClickEvent>(OnClick, TrickleDown.TrickleDown);
            }
        }

        static Button ButtonOf(IEventHandler target)
        {
            for (var e = target as VisualElement; e != null; e = e.parent)
                if (e is Button b) return b;
            return null;
        }

        void OnPointerOver(PointerOverEvent evt)
        {
            var b = ButtonOf(evt.target);
            if (b == _hovered) return;
            _hovered = b;
            if (b != null && b.enabledInHierarchy) Mix.Play2D(Sfx.Hover, Bus.UI, uiVolume);
        }

        void OnClick(ClickEvent evt)
        {
            var b = ButtonOf(evt.target);
            if (b != null && b.enabledInHierarchy) Mix.Play2D(Sfx.Click, Bus.UI, uiVolume);
        }

        int _lastSecond = -1;
        GamePhase _countPhase;

        void UpdateCountdown(GamePhaseManager gm)
        {
            var p = gm.Phase.Value;
            bool timed = p == GamePhase.ThrowTug || p == GamePhase.Vote || p == GamePhase.StartPick;
            int sec = timed ? Mathf.CeilToInt(gm.TimeLeft) : -1;
            if (p != _countPhase) { _countPhase = p; _lastSecond = sec; return; }
            if (sec != _lastSecond && sec >= 1 && sec <= 5 && _lastSecond > sec)
                Mix.Play2D(sec == 1 ? Sfx.TickFinal : Sfx.Tick, Bus.UI, uiVolume * (sec == 1 ? 0.9f : 0.6f));
            _lastSecond = sec;
        }

        ulong? _lastVote;

        void UpdateVote(GamePhaseManager gm)
        {
            var v = gm.Votes ? gm.Votes.MyVote : null;
            if (v != null && v != _lastVote && gm.Phase.Value == GamePhase.Vote) Mix.Play2D(Sfx.Vote, Bus.UI, uiVolume);
            _lastVote = v;
        }

        // ── race signals ─────────────────────────────────────────────────────────────────────
        int _lastLit;
        double _outAt;
        bool _outPlayed, _finishPlayed;
        int _lastPos;
        float _posCooldown;

        void UpdateRace(GamePhaseManager gm)
        {
            var race = gm.Race;
            if (!race || gm.Phase.Value != GamePhase.Racing)
            {
                _lastLit = 0; _outPlayed = _finishPlayed = false; _lastPos = 0;
                return;
            }
            double now = gm.ServerNow;
            if (race.LightsOut.Value != _outAt) { _outAt = race.LightsOut.Value; _outPlayed = false; _lastLit = 0; }
            int lit = race.LitLights(now);
            if (lit > _lastLit) Mix.Play2D(Sfx.LightBeep, Bus.UI, signalVolume);
            _lastLit = lit;
            if (!_outPlayed && _outAt > 0d && now >= _outAt)
            {
                _outPlayed = true;
                if (now - _outAt < 1d) Mix.Play2D(Sfx.LightsOut, Bus.UI, signalVolume);
            }

            NetworkCar me = null;
            foreach (var c in NetworkCar.All) if (c && c.IsLocalPlayerCar) { me = c; break; }
            if (!me) return;
            int pos = me.Position.Value;
            _posCooldown -= Time.deltaTime;
            // Positions only matter once racing (the grid order is shuffled at spawn); rate-limited for side-by-side battles.
            if (_outPlayed && now - _outAt > 2d && pos > 0 && _lastPos > 0 && pos != _lastPos && _posCooldown <= 0f && !me.Finished)
            {
                Mix.Play2D(pos < _lastPos ? Sfx.PositionUp : Sfx.PositionDown, Bus.UI, uiVolume * 0.6f);
                _posCooldown = 1.5f;
            }
            if (pos > 0) _lastPos = pos;
            if (me.Finished && !_finishPlayed)
            {
                _finishPlayed = true;
                Mix.Play2D(Sfx.Finish, Bus.UI, signalVolume);
            }
        }
    }
}
