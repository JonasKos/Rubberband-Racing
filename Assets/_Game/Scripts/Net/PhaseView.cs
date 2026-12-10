using RubberbandRacing.Band;
using RubberbandRacing.CameraControl;
using RubberbandRacing.Race;
using RubberbandRacing.Track;
using RubberbandRacing.UI;
using UnityEngine;

namespace RubberbandRacing.Net
{
    /// <summary>
    /// Client-side presentation of the round flow on the floor: who may throw, where the camera looks, which
    /// bands show, and the start pick (plan 3.5). For the pick, every client builds the track from the winning
    /// shape but doesn't draw it (the reveal is saved for the dive); the winner clicks a spot on the band
    /// (<see cref="BandStartPick"/>) and everyone else sees the start marker move live. Races run clockwise.
    /// </summary>
    public class PhaseView : MonoBehaviour
    {
        public FloorCameraController floorCamera;
        [Tooltip("Unlit material for the start marker.")]
        public Material ghostMaterial;
        [Tooltip("Camera framing of the winning band during the start pick (fraction of its bounds).")]
        public float pickFraming = 0.7f;
        public float cursorRate = 20f;

        GamePhaseManager _gm;
        GameObject _overlay;
        BandStartPick _picker;
        int _overlayRound = -1;
        bool _isPicker;
        float _cursorTimer;
        bool _attached;

        void OnEnable() => GamePhaseManager.InstanceReady += Attach;
        void OnDisable() => GamePhaseManager.InstanceReady -= Attach;

        void Attach(GamePhaseManager gm)
        {
            Detach();
            _gm = gm;
            _attached = true;
            gm.PhaseChanged += OnPhaseChanged;
            gm.WinnerShapeReceived += OnWinnerShape;
            gm.PickCursorReceived += OnPickCursor;
            gm.StartChosen.OnValueChanged += OnStartChosen;
            Apply(gm.Phase.Value);
        }

        void Detach()
        {
            if (_gm != null)
            {
                _gm.PhaseChanged -= OnPhaseChanged;
                _gm.WinnerShapeReceived -= OnWinnerShape;
                _gm.PickCursorReceived -= OnPickCursor;
                _gm.StartChosen.OnValueChanged -= OnStartChosen;
            }
            _gm = null;
            _attached = false;
            ClearOverlay();
            SetAllBandsVisible(true);
            if (floorCamera) floorCamera.FrameOverride = null;
            BandToyUI.HudHidden = false;
        }

        void OnPhaseChanged(GamePhase from, GamePhase to) => Apply(to);

        void Apply(GamePhase phase)
        {
            var mgr = BandToyManager.Instance;
            if (mgr)
            {
                mgr.LocalInputEnabled = phase == GamePhase.Lobby || phase == GamePhase.ThrowTug;
                mgr.BotsEnabled = phase == GamePhase.ThrowTug;
                if (phase == GamePhase.ThrowTug || phase == GamePhase.Lobby) mgr.SetViewedBand(mgr.LocalBand);
            }
            BandToyUI.HudHidden = phase != GamePhase.Lobby && phase != GamePhase.ThrowTug;

            bool picking = phase == GamePhase.StartPick || phase == GamePhase.Transition;
            bool onFloor = phase == GamePhase.Lobby || phase == GamePhase.ThrowTug || phase == GamePhase.Vote;
            if (!picking) ClearOverlay();
            // During the race RaceView owns what the floor shows.
            if (onFloor) SetAllBandsVisible(true);
            if (floorCamera)
            {
                if (phase == GamePhase.Vote && PlayArea.Instance)
                {
                    var r = PlayArea.Instance.MatRect;
                    floorCamera.FrameOverride = new Bounds(new Vector3(r.center.x, 0f, r.center.y), new Vector3(r.width, 0f, r.height) * 0.75f);
                }
                else if (onFloor) floorCamera.FrameOverride = null;
            }
            if (phase == GamePhase.StartPick) TryBuildOverlay();
        }

        void OnWinnerShape(ulong bandId, Vector2[] points) => TryBuildOverlay();

        void TryBuildOverlay()
        {
            if (_gm == null || _gm.Phase.Value != GamePhase.StartPick) return;
            if (_overlayRound == _gm.Round.Value && _overlay) return;
            if (_gm.LastWinnerShapeBand != _gm.WinnerBand.Value || _gm.LastWinnerShape == null) return; // shape not here yet
            // The track is generated on a worker thread (M6l); Update tries again until it is ready.
            if (!RaceTrack.TryGet(_gm.LastWinnerShape, out _)) return;
            BuildOverlay(_gm.LastWinnerShape);
        }

        void BuildOverlay(Vector2[] shape)
        {
            ClearOverlay();
            // Every client builds the same track (deterministic); it becomes the race track after the pick.
            var track = RaceTrack.Generate(shape);
            if (!track.Valid) return;
            RaceTrack.Current = track;
            var grid = track.grid;
            var layout = track.Layout;
            Debug.Log($"[PhaseView] Winner track built: {track.result.report}");

            var winner = GamePhaseManager.FindBand(_gm.WinnerBand.Value);
            if (winner == null || winner.Band == null) return;

            _overlay = new GameObject("StartPick");
            _picker = _overlay.AddComponent<BandStartPick>();
            _picker.material = ghostMaterial;
            _picker.Setup(winner.Band, layout, grid, track.clockwiseReversed);
            _isPicker = winner.IsLocalPlayerBand;
            if (_isPicker)
            {
                _picker.BeginPicking(Camera.main);
                _picker.Confirmed += d => _gm.ConfirmStart(d);
            }
            _overlayRound = _gm.Round.Value;

            // Only the winning band stays on the mat; the camera frames it.
            SetAllBandsVisible(false, winner ? winner.Band : null);
            if (floorCamera && winner && winner.Band)
            {
                var b = winner.Band.GetBounds();
                b.extents *= pickFraming;
                floorCamera.FrameOverride = b;
            }
            if (_gm.StartChosen.Value) OnStartChosen(false, true);
        }

        void OnPickCursor(float distance, bool exact)
        {
            if (_picker && !_isPicker && _gm != null && !_gm.StartChosen.Value) _picker.ShowRemote(distance, exact);
        }

        void OnStartChosen(bool _, bool chosen)
        {
            if (!chosen || !_picker || _gm == null) return;
            _picker.ShowConfirmed(_gm.StartDistance.Value);
        }

        float _autoTimer;

        /// <summary>Dev autoplay: vote for a random eligible band, and pick the longest straight when this client wins.</summary>
        void UpdateAutoplay()
        {
            var phase = _gm.Phase.Value;
            if (phase != GamePhase.Vote && phase != GamePhase.StartPick) { _autoTimer = 0f; return; }
            _autoTimer += Time.deltaTime;
            if (phase == GamePhase.Vote && _autoTimer > 2.5f && _gm.Votes.MyVote == null)
            {
                var options = new System.Collections.Generic.List<ulong>();
                foreach (var id in _gm.Candidates) if (_gm.Votes.CanVoteFor(id)) options.Add(id);
                if (options.Count > 0) _gm.Votes.CastVote(options[Random.Range(0, options.Count)]);
            }
            if (phase == GamePhase.StartPick && _isPicker && _picker && _picker.Active && _autoTimer > 3f) _picker.ConfirmFallback();
        }

        void Update()
        {
            if (!_attached) return;
            if (_gm == null || !_gm.IsSpawned) { Detach(); return; }
            if (BandToyManager.Autoplay) UpdateAutoplay();
            // The phase, winner id and shape arrive in separate messages, in any order: keep trying until all are here.
            if (!_overlay && _gm.Phase.Value == GamePhase.StartPick) TryBuildOverlay();
            if (_isPicker && _picker && _picker.Active && _gm.Phase.Value == GamePhase.StartPick)
            {
                _cursorTimer -= Time.deltaTime;
                if (_cursorTimer <= 0f && _picker.HasHover)
                {
                    _cursorTimer = 1f / cursorRate;
                    _gm.SendPickCursor(_picker.HoverDistance, _picker.HoverExact);
                }
            }
        }

        /// <summary>Hides the start marker (the dive takes over from it).</summary>
        public void SetOverlayVisible(bool visible)
        {
            if (_overlay) _overlay.SetActive(visible);
        }

        void ClearOverlay()
        {
            if (_overlay) Destroy(_overlay);
            _overlay = null;
            _picker = null;
            _isPicker = false;
            _overlayRound = -1;
        }

        static void SetAllBandsVisible(bool visible, BandController except = null)
        {
            var mgr = BandToyManager.Instance;
            if (!mgr) return;
            foreach (var b in mgr.Bands)
            {
                if (!b) continue;
                var r = b.GetComponent<MeshRenderer>();
                if (r) r.enabled = visible || b == except;
            }
        }
    }
}
