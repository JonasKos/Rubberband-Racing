using System.Collections.Generic;
using RubberbandRacing.Band;
using RubberbandRacing.Core;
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

        const string NetHint = "Scroll to zoom     ·     Middle drag to pan     ·     F5  Save shapes";
        const string Hint = "R  Rethrow     ·     Tab  Switch band     ·     B  Add band     ·     Space  New round     ·     F5  Save";
        const string PadNetHint = "LB / RB  Zoom     ·     Right stick  Pan     ·     D-pad left / right  Watch others     ·     Start  Settings";
        const string PadHint = "Y  Rethrow     ·     L3  Switch band     ·     View  Add band     ·     X  New round     ·     LB / RB  Zoom     ·     Start  Settings";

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

            _hint = new Label(Hint) { pickingMode = PickingMode.Ignore };
            _hint.AddToClassList("hint");
            bottom.Add(_hint);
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
            if (!CanWatch()) return;
            var local = _mgr.LocalBand;
            _mgr.SetViewedBand(_mgr.ViewedBand == band ? local : band);
        }

        bool CanWatch()
        {
            var local = _mgr.LocalBand;
            if (local == null) return false;
            if (local.State == BandState.Done) return true;
            string other = GameInput.UsingPad ? "L3" : "Tab";
            ShowToast(_mgr.NetMode ? "Finish your own band first" : $"Finish your own band first (or {other} to take control of another)");
            return false;
        }

        /// <summary>Gamepad: steps the main view through the other bands' tiles (and back to your own).</summary>
        void StepWatched(int step)
        {
            if (_tileElements.Count == 0 || !CanWatch()) return;
            int n = _tileElements.Count + 1; // the tiles, then your own band
            int i = _tileElements.FindIndex(t => t.Band == _mgr.ViewedBand);
            if (i < 0) i = _tileElements.Count;
            i = ((i + step) % n + n) % n;
            _mgr.SetViewedBand(i < _tileElements.Count ? _tileElements[i].Band : _mgr.LocalBand);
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

            bool pad = GameInput.UsingPad;
            _hint.text = _mgr.NetMode ? (pad ? PadNetHint : NetHint) : (pad ? PadHint : Hint);
            var show = HudHidden ? DisplayStyle.None : DisplayStyle.Flex;
            if (!HudHidden)
            {
                if (GameInput.PadPressed(UnityEngine.InputSystem.LowLevel.GamepadButton.DpadRight)) StepWatched(1);
                if (GameInput.PadPressed(UnityEngine.InputSystem.LowLevel.GamepadButton.DpadLeft)) StepWatched(-1);
            }
            _tiles.style.display = show;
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
            _status.style.display = _status.text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        string LocalStatus(BandController band)
        {
            bool pad = GameInput.UsingPad;
            if (_mgr.ViewedBand != null && _mgr.ViewedBand != band) return $"Watching {_mgr.ViewedBand.displayName} · {(pad ? "B" : "Esc")} to return";
            return band.State switch
            {
                BandState.InHand => pad ? "Pull the right stick back, then flick it forward" : "Hold left click, swing forward and release",
                BandState.InAir => "",
                BandState.Ready => pad ? "Move the hand onto your band, hold A and pull to tug" : "Drag your band and release to tug",
                BandState.Pinching => "",
                BandState.Recovering => "",
                BandState.OffFloor => "Off the mat — free rethrow",
                BandState.Done => pad ? "Done · D-pad left / right to watch others" : "Done · click a tile to watch others",
                _ => "",
            };
        }
    }
}
