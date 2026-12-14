using RubberbandRacing.Band;
using RubberbandRacing.Core;
using RubberbandRacing.Race;
using RubberbandRacing.UI;
using UnityEngine;

namespace RubberbandRacing.Floor
{
    /// <summary>
    /// The floor cursor reaches down to the mouse (or the gamepad's virtual cursor) and pinches the band for
    /// swings and tugs. Over the UI and during the race the system cursor comes back (never while on the pad).
    /// </summary>
    [DefaultExecutionOrder(100)] // after the throw/tug controllers, which also set Cursor.visible
    public class HandCursor : MonoBehaviour
    {
        [Tooltip("Cursor height as a fraction of the screen height.")]
        public float size = 0.11f;
        [Tooltip("How fast it opens and closes (1/s).")]
        public float snapSpeed = 14f;

        public static HandCursor Instance { get; private set; }

        const int Steps = 4; // openness 0, 0.25 … 1
        readonly Texture2D[] _tex = new Texture2D[Steps + 1];
        bool _requested, _hide;
        Vector3 _at;
        BandSimulation _held;
        float _wantOpen;
        float _shownOpen = 1f;
        Vector2 _screen;
        bool _visible;

        /// <summary>True while it replaces the system cursor this frame.</summary>
        public bool Visible => _visible;
        /// <summary>0 = pinched, 1 = open (eased).</summary>
        public float Openness => _shownOpen;
        public Vector2 ScreenPosition => _screen;

        void Awake()
        {
            Instance = this;
            for (int i = 0; i <= Steps; i++) _tex[i] = HandCursorArt.Make(i / (float)Steps);
        }

        void OnDisable()
        {
            _visible = false;
            Cursor.visible = true;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var t in _tex) if (t) Destroy(t);
        }

        /// <summary>Follow the band in world space with the requested finger separation.</summary>
        public void Pinch(Vector3 at, Vector3 forward, float open, BandSimulation held = null)
        {
            _requested = true;
            _at = at;
            _held = held;
            _wantOpen = Mathf.Clamp01(open);
        }

        /// <summary>Hold the band between the fingertips at <paramref name="at"/> this frame.</summary>
        public void Grip(Vector3 at) => Pinch(at, Vector3.forward, 0f);

        /// <summary>No hand this frame (e.g. the gamepad start pick, where the stick moves the line).</summary>
        public void HideThisFrame() => _hide = true;

        void LateUpdate()
        {
            var cam = Camera.main;
            bool show = false;
            float want = 1f;
            bool padMenu = GameInput.UsingPad && GameInput.PadInMenu;
            if (cam && !RaceView.FloorHidden && !padMenu && !_hide)
            {
                Vector2 m = GameInput.PointerPosition;
                bool inWindow = m.x >= 0f && m.y >= 0f && m.x <= Screen.width && m.y <= Screen.height;
                if (_requested)
                {
                    // A tug can be requested before the simulation advances. Project the same
                    // node the ribbon uses, after both the simulation and camera have moved.
                    Vector3 at = _held != null && _held.IsPinched ? _held.Positions[_held.PinchedNode] : _at;
                    Vector3 sp = cam.WorldToScreenPoint(at);
                    if (sp.z > 0f) { _screen = sp; show = true; want = _wantOpen; }
                }
                else if (inWindow && !BandToyUI.IsPointerOverUI(m))
                {
                    _screen = m;
                    show = true;
                }
            }
            _shownOpen = Mathf.MoveTowards(_shownOpen, want, snapSpeed * Time.unscaledDeltaTime);
            if (!show) _shownOpen = 1f;
            _visible = show;
            Cursor.visible = !show && !GameInput.UsingPad;
            _requested = false;
            _hide = false;
            _held = null;
        }

        void OnGUI()
        {
            if (!_visible || Event.current.type != EventType.Repaint) return;
            GUI.depth = -1000;
            float s = Screen.height * size;
            var tex = _tex[Mathf.RoundToInt(_shownOpen * Steps)];
            var anchor = HandCursorArt.Anchor;
            var r = new Rect(_screen.x - anchor.x * s, Screen.height - _screen.y - (1f - anchor.y) * s, s, s);
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true);
        }
    }
}
