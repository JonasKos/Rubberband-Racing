using System.Collections.Generic;
using RubberbandRacing.Band;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>
    /// Throw/tug phase HUD (UI Toolkit, built in code): live tiles of the other bands, three tug dots and a
    /// one-line status for the local band, a controls hint and short toasts. Deliberately minimal.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class BandToyUI : MonoBehaviour
    {
        public StyleSheet styleSheet;
        [Tooltip("Tile redraw rate (Hz), matching the planned network stream rate.")]
        public float tileRate = 20f;

        static BandToyUI s_instance;
        /// <summary>Hides the throw/tug HUD (tiles, dots, status) while the round flow shows its own screens.</summary>
        public static bool HudHidden { get; set; }
        static readonly System.Collections.Generic.List<VisualElement> s_extraRoots = new System.Collections.Generic.List<VisualElement>();

        /// <summary>Other UI documents on the same panel register their (non-interactive) roots here.</summary>
        public static void RegisterRoot(VisualElement root)
        {
            if (!s_extraRoots.Contains(root)) s_extraRoots.Add(root);
        }
        UIDocument _doc;
        VisualElement _root, _tiles;
        Label _status, _toast, _hint;
        VisualElement[] _dots;
        readonly List<BandTileElement> _tileElements = new List<BandTileElement>();
        float _tileTimer, _toastTimer;
        BandToyManager _mgr;

        const string NetHint =
            "THROW  hold LMB to grab, swing the mouse forward and let go · curve the swing for spin\n" +
            "TUG  press on your band, pull, release\n" +
            "Wheel zoom · MMB pan · click a tile to watch (when done) · Esc back to your band · F5 save shapes";

        const string Hint =
            "THROW  hold LMB to grab, swing the mouse forward and let go · curve the swing for spin\n" +
            "TUG  press on your band, pull, release\n" +
            "Wheel zoom · MMB pan · Tab switch band · B add band · R rethrow · Space new round · F5 save shapes";

        /// <summary>True if the screen position (Input System coordinates, origin bottom-left) is over interactive UI.</summary>
        public static bool IsPointerOverUI(Vector2 screenPos)
        {
            if (s_instance == null || s_instance._root?.panel == null) return false;
            var panel = s_instance._root.panel;
            Vector2 p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screenPos.x, Screen.height - screenPos.y));
            var picked = panel.Pick(p);
            return picked != null && picked != s_instance._root && !s_extraRoots.Contains(picked);
        }

        void OnEnable()
        {
            s_instance = this;
            _doc = GetComponent<UIDocument>();
            Build();
        }

        void Start()
        {
            _mgr = BandToyManager.Instance;
            if (_mgr == null) return;
            _mgr.BandsChanged += RebuildTiles;
            _mgr.Message += ShowToast;
            RebuildTiles();
        }

        void OnDestroy()
        {
            if (_mgr == null) return;
            _mgr.BandsChanged -= RebuildTiles;
            _mgr.Message -= ShowToast;
        }

        void Build()
        {
            _root = _doc.rootVisualElement;
            _root.Clear();
            if (styleSheet) _root.styleSheets.Add(styleSheet);
            _root.AddToClassList("band-hud");
            _root.pickingMode = PickingMode.Ignore;

            _hint = new Label(Hint);
            _hint.AddToClassList("hint");
            _hint.pickingMode = PickingMode.Ignore;
            _root.Add(_hint);

            _toast = new Label();
            _toast.AddToClassList("toast");
            _toast.pickingMode = PickingMode.Ignore;
            _root.Add(_toast);

            _tiles = new VisualElement();
            _tiles.AddToClassList("tiles");
            _tiles.pickingMode = PickingMode.Ignore;
            _root.Add(_tiles);

            var bottom = new VisualElement();
            bottom.AddToClassList("bottom");
            bottom.pickingMode = PickingMode.Ignore;
            _root.Add(bottom);

            var dots = new VisualElement();
            dots.AddToClassList("dots");
            dots.pickingMode = PickingMode.Ignore;
            bottom.Add(dots);
            _dots = new VisualElement[3];
            for (int i = 0; i < _dots.Length; i++)
            {
                _dots[i] = new VisualElement();
                _dots[i].AddToClassList("dot");
                _dots[i].pickingMode = PickingMode.Ignore;
                dots.Add(_dots[i]);
            }

            _status = new Label();
            _status.AddToClassList("status");
            _status.pickingMode = PickingMode.Ignore;
            bottom.Add(_status);
        }

        void RebuildTiles()
        {
            _tiles.Clear();
            _tileElements.Clear();
            if (_mgr == null) return;
            foreach (var band in _mgr.Bands)
            {
                if (band == _mgr.LocalBand) continue;
                var tile = new BandTileElement(band);
                var b = band;
                tile.RegisterCallback<ClickEvent>(_ => OnTileClicked(b));
                _tiles.Add(tile);
                _tileElements.Add(tile);
            }
        }

        void OnTileClicked(BandController band)
        {
            var local = _mgr.LocalBand;
            if (local == null) return;
            if (local.State != BandState.Done)
            {
                ShowToast(_mgr.NetMode ? "Finish your own band first" : "Finish your own band first (or Tab to take control of another)");
                return;
            }
            _mgr.SetViewedBand(_mgr.ViewedBand == band ? local : band);
        }

        void ShowToast(string msg)
        {
            _toast.text = msg;
            _toast.style.opacity = 1f;
            _toastTimer = 2.5f;
        }

        void Update()
        {
            if (_mgr == null) return;

            _hint.text = _mgr.NetMode ? NetHint : Hint;
            var show = HudHidden ? DisplayStyle.None : DisplayStyle.Flex;
            _tiles.style.display = show;
            _hint.style.display = show;
            _status.parent.style.display = show;

            _toastTimer -= Time.deltaTime;
            if (_toastTimer < 0.5f) _toast.style.opacity = Mathf.Clamp01(_toastTimer / 0.5f);

            _tileTimer -= Time.deltaTime;
            if (_tileTimer <= 0f)
            {
                _tileTimer = 1f / tileRate;
                foreach (var t in _tileElements) t.Refresh(t.Band == _mgr.ViewedBand);
            }

            var band = _mgr.LocalBand;
            if (band == null) return;
            for (int i = 0; i < _dots.Length; i++)
            {
                _dots[i].style.display = i < band.maxTugs ? DisplayStyle.Flex : DisplayStyle.None;
                _dots[i].EnableInClassList("dot-used", i >= band.TugsLeft);
            }
            _status.text = LocalStatus(band);
            _status.style.color = band.color;
        }

        string LocalStatus(BandController band)
        {
            if (_mgr.ViewedBand != null && _mgr.ViewedBand != band) return $"Watching {_mgr.ViewedBand.displayName} · Esc to return";
            return band.State switch
            {
                BandState.InHand => "Grab (hold LMB), swing forward and let go",
                BandState.InAir => "",
                BandState.Ready => "Pinch your band to tug it",
                BandState.Pinching => "",
                BandState.Recovering => "",
                BandState.OffFloor => "Off the mat — free rethrow",
                BandState.Done => "Done · click a tile to watch others",
                _ => "",
            };
        }
    }
}
