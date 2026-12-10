using RubberbandRacing.Race;
using RubberbandRacing.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RubberbandRacing.Floor
{
    /// <summary>
    /// The player's hand on the floor (plan M6k), as a big cartoon hand cursor in place of the system cursor. It is an
    /// open pinch (thumb and index apart, seen from the side) that follows the mouse, pinched shut where the band is held while swinging a throw
    /// (<see cref="Band.BandThrowController"/> calls <see cref="Grip"/>), and closes on the band for tugs
    /// (<see cref="Band.BandTugController"/> calls <see cref="Pinch"/>). Over the UI, and once the floor is hidden for
    /// the race, the system cursor comes back.
    /// </summary>
    [DefaultExecutionOrder(100)] // after the throw/tug controllers, which also set Cursor.visible
    public class HandCursor : MonoBehaviour
    {
        [Tooltip("Cursor height as a fraction of the screen height.")]
        public float size = 0.1f;
        [Tooltip("How fast it opens and closes (1/s).")]
        public float snapSpeed = 14f;

        public static HandCursor Instance { get; private set; }

        const int Steps = 4; // openness 0, 0.25 … 1
        readonly Texture2D[] _tex = new Texture2D[Steps + 1];
        bool _requested;
        Vector3 _at;
        float _wantOpen;
        float _shownOpen = 1f;
        Vector2 _screen;
        bool _visible;

        /// <summary>True while it replaces the system cursor this frame.</summary>
        public bool Visible => _visible;
        /// <summary>0 = fist, 1 = open (eased).</summary>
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

        /// <summary>This frame, the hand is at <paramref name="at"/> (world), <paramref name="open"/> 0 = fist, 1 = open.</summary>
        public void Pinch(Vector3 at, Vector3 forward, float open)
        {
            _requested = true;
            _at = at;
            _wantOpen = Mathf.Clamp01(open);
        }

        /// <summary>This frame, a fist holding the band at <paramref name="at"/> (world).</summary>
        public void Grip(Vector3 at) => Pinch(at, Vector3.forward, 0f);

        void LateUpdate()
        {
            var cam = Camera.main;
            var mouse = Mouse.current;
            bool show = false;
            float want = 1f;
            if (cam && mouse != null && !RaceView.FloorHidden)
            {
                Vector2 m = mouse.position.ReadValue();
                bool inWindow = m.x >= 0f && m.y >= 0f && m.x <= Screen.width && m.y <= Screen.height;
                if (_requested)
                {
                    Vector3 sp = cam.WorldToScreenPoint(_at);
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
            Cursor.visible = !show;
            _requested = false;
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
