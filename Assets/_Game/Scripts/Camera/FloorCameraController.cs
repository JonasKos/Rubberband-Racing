using RubberbandRacing.Band;
using RubberbandRacing.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RubberbandRacing.CameraControl
{
    /// <summary>
    /// Tabletop camera for the throw/tug phase: overview from behind the hand while aiming, follows the
    /// band in flight, then frames the viewed band from above for tugging. Wheel zooms, MMB drag pans;
    /// on a gamepad LB/RB zoom and the right stick pans (except while the band is in hand: that stick throws).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class FloorCameraController : MonoBehaviour
    {
        public Vector3 overviewOffset = new Vector3(0f, 0.3f, -0.45f);
        public Vector3 overviewLookAhead = new Vector3(0f, 0f, 0.9f);
        [Tooltip("Pitch when framing a band on the floor (deg).")]
        public float focusPitch = 68f;
        public float minFocusRadius = 0.07f;
        public float framing = 1.35f;
        public float smoothTime = 0.35f;
        [Tooltip("Gamepad pan speed at full stick (screen heights per second).")]
        public float padPanSpeed = 0.9f;
        [Tooltip("Gamepad zoom rate (zoom factor change per second, log scale).")]
        public float padZoomRate = 1.4f;

        /// <summary>Set by the round flow: frame fixed bounds (vote overview, start pick) instead of the viewed band.</summary>
        public Bounds? FrameOverride { get; set; }

        Camera _cam;
        Vector3 _pos, _posVel, _look, _lookVel;
        float _zoom = 1f;
        Vector3 _pan;
        BandController _lastBand;
        BandState _lastState;
        bool _lastOverride;

        void Awake()
        {
            _cam = GetComponent<Camera>();
            _pos = transform.position;
            _look = transform.position + transform.forward;
        }

        void LateUpdate()
        {
            var mgr = BandToyManager.Instance;
            var band = mgr ? mgr.ViewedBand : null;
            var area = PlayArea.Instance;
            Vector3 hand = area ? area.launchPoint : Vector3.zero;

            HandleUserInput(band);

            Vector3 targetPos, targetLook;
            if (FrameOverride is Bounds fb)
            {
                float radius = Mathf.Max(minFocusRadius, fb.extents.magnitude) * framing;
                float dist = radius / Mathf.Sin(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * _zoom;
                targetLook = new Vector3(fb.center.x, 0f, fb.center.z) + _pan;
                targetPos = targetLook + Quaternion.Euler(focusPitch, 0f, 0f) * Vector3.back * dist;
            }
            else if (band == null || band.State == BandState.InHand || band.State == BandState.OffFloor)
            {
                targetLook = new Vector3(hand.x, 0f, hand.z) + overviewLookAhead + _pan;
                targetPos = hand + overviewOffset * _zoom + _pan;
            }
            else if (band.State == BandState.InAir)
            {
                Vector3 c = band.Sim.Centroid;
                targetLook = Vector3.Lerp(c, new Vector3(c.x, 0f, c.z), 0.5f);
                targetPos = targetLook + new Vector3(0f, 0.55f, -0.65f) * _zoom;
            }
            else
            {
                var b = band.GetBounds();
                float radius = Mathf.Max(minFocusRadius, b.extents.magnitude) * framing;
                float dist = radius / Mathf.Sin(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * _zoom;
                targetLook = new Vector3(b.center.x, 0f, b.center.z) + _pan;
                targetPos = targetLook + Quaternion.Euler(focusPitch, 0f, 0f) * Vector3.back * dist;
            }

            float st = band != null && band.State == BandState.InAir ? smoothTime * 0.6f : smoothTime;
            _pos = Vector3.SmoothDamp(_pos, targetPos, ref _posVel, st);
            _look = Vector3.SmoothDamp(_look, targetLook, ref _lookVel, st);
            transform.position = _pos;
            transform.rotation = Quaternion.LookRotation(_look - _pos, Vector3.up);

            // Keep clip planes sensible at millimetre scale.
            float camDist = Vector3.Distance(_pos, _look);
            _cam.nearClipPlane = Mathf.Clamp(camDist * 0.01f, 0.002f, 0.05f);
            _cam.farClipPlane = 50f;
        }

        void HandleUserInput(BandController band)
        {
            var mouse = Mouse.current;

            // Reset pan/zoom when the subject or its phase changes.
            bool overrideNow = FrameOverride.HasValue;
            if (band != _lastBand || (band != null && Phase(band.State) != Phase(_lastState)) || overrideNow != _lastOverride)
            {
                _lastOverride = overrideNow;
                _pan = Vector3.zero;
                _zoom = 1f;
                _lastBand = band;
            }
            if (band != null) _lastState = band.State;

            if (GameInput.PadPlay)
            {
                var pad = GameInput.Pad;
                float z = (pad.leftShoulder.isPressed ? 1f : 0f) - (pad.rightShoulder.isPressed ? 1f : 0f);
                if (z != 0f) _zoom = Mathf.Clamp(_zoom * Mathf.Exp(z * padZoomRate * Time.unscaledDeltaTime), 0.35f, 4f);
                // In hand, the right stick is the throwing hand.
                Vector2 s = band != null && band.State == BandState.InHand ? Vector2.zero : GameInput.RightStick;
                if (s != Vector2.zero)
                {
                    float px = padPanSpeed * Screen.height * Time.unscaledDeltaTime;
                    Pan(-s * px);
                }
            }
            if (mouse == null) return;

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f) _zoom = Mathf.Clamp(_zoom * Mathf.Pow(0.9f, Mathf.Sign(scroll)), 0.35f, 4f);

            if (mouse.middleButton.isPressed) Pan(mouse.delta.ReadValue());
        }

        /// <summary>Drags the view by <paramref name="d"/> screen pixels (grab-the-floor direction).</summary>
        void Pan(Vector2 d)
        {
            float dist = Vector3.Distance(_pos, _look);
            float wpp = 2f * dist * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height;
            Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.up + transform.forward, Vector3.up).normalized;
            _pan -= (right * d.x + fwd * d.y) * wpp;
        }

        static int Phase(BandState s) => s switch
        {
            BandState.InHand or BandState.OffFloor => 0,
            BandState.InAir => 1,
            _ => 2,
        };
    }
}
