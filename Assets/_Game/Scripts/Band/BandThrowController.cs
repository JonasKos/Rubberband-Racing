using System.Collections.Generic;
using RubberbandRacing.Core;
using RubberbandRacing.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RubberbandRacing.Band
{
    /// <summary>
    /// Natural fling throw for the local band: hold LMB to grab the band (it hangs from your hand at the
    /// cursor), swing the mouse forward and let go. The hand's speed and direction at release are the throw;
    /// a curved swing adds spin. Letting go while the hand is (nearly) still just puts the band back.
    /// On a gamepad the stick is the hand: pull it back to grab, flick it forward to throw (a curved flick spins).
    /// </summary>
    public class BandThrowController : MonoBehaviour
    {
        public Camera cam;
        [Tooltip("Unused since the slingshot was replaced; kept so existing scene references stay valid.")]
        public Material lineMaterial;

        [Header("Hand")]
        [Tooltip("Height the band is held at (m).")]
        public float handHeight = 0.32f;
        [Tooltip("How far the hand can move from the launch point (m): x = sideways, y = forward/back.")]
        public Vector2 handRange = new Vector2(0.5f, 0.35f);
        [Tooltip("How quickly the held band follows the cursor.")]
        public float handFollow = 25f;

        [Header("Release")]
        [Tooltip("Throw speed (m/s) per screen-height/s of mouse speed at release.")]
        public float speedPerScreen = 1.2f;
        public float minThrowSpeed = 0.8f;
        public float maxSpeed = 5.5f;
        [Tooltip("Launch elevation (deg).")]
        public float elevation = 30f;
        [Tooltip("Max aim angle left/right of straight ahead (deg).")]
        public float maxYaw = 45f;
        [Tooltip("Velocity is measured over this much of the swing before release (s).")]
        public float releaseWindow = 0.07f;
        [Tooltip("Spin (rad/s) per rad/s of hand-path turning at release.")]
        public float curveToSpin = 1.5f;
        public float maxSpin = 30f;

        [Header("Gamepad flick")]
        [Tooltip("Throw speed (m/s) per stick unit/s of flick at the release (a hard thumb flick is ~25 units/s).")]
        public float padSpeedPerUnit = 0.13f;
        [Tooltip("Pull the stick back past this to grab the band.")]
        public float padGrab = 0.5f;
        [Tooltip("The band is let go when the stick passes this far forward.")]
        public float padRelease = 0.55f;

        [Header("Held band look")]
        [Tooltip("Below this hand speed (m/s) the band doesn't turn to trail the motion.")]
        public float trailMinSpeed = 0.35f;
        [Tooltip("At this hand speed (m/s) the band turns at the full rate.")]
        public float trailFullSpeed = 1.5f;
        [Tooltip("How fast (rad/s) the band swings round to trail the hand at full speed.")]
        public float trailTurnRate = 7f;
        [Tooltip("How fast (rad/s) it drifts back to hanging straight when the hand is still.")]
        public float trailReturnRate = 1.5f;
        [Tooltip("How quickly the shown stretch follows the swing speed.")]
        public float stretchFollow = 8f;

        bool _holding;
        Vector3 _hand;
        Vector3 _trailDir = Vector3.forward;
        float _shownStretch;
        Vector3 _grabOffset;
        readonly List<(float t, Vector2 p)> _samples = new List<(float, Vector2)>();
        bool _padHold;
        int _padStick; // 0 = right stick, 1 = left stick
        float _padIdle;

        BandToyManager Manager => BandToyManager.Instance;

        void Awake()
        {
            if (!cam) cam = Camera.main;
        }

        void Update()
        {
            var band = Manager ? Manager.LocalBand : null;
            var mouse = Mouse.current;
            if (band == null) return;

            if (band.State != BandState.InHand || !Manager.LocalInputEnabled)
            {
                if (_holding) Cursor.visible = true;
                _holding = false;
                _padHold = false;
                return;
            }

            var area = PlayArea.Instance;
            Vector3 launch = area ? area.launchPoint : new Vector3(0f, handHeight, -1f);
            if (_padHold || (!_holding && GameInput.PadPlay)) { PadUpdate(band, launch); return; }
            if (mouse == null) return;
            Vector2 screen = mouse.position.ReadValue();
            float now = Time.unscaledTime;

            if (!_holding)
            {
                _hand = launch;
                if (mouse.leftButton.wasPressedThisFrame && !BandToyUI.IsPointerOverUI(screen))
                {
                    _holding = true;
                    _samples.Clear();
                    _trailDir = Vector3.forward;
                    _shownStretch = 0f;
                    // Grab wherever you click: the hand moves relative to the press point.
                    _grabOffset = cam && PlayArea.RaycastFloor(cam.ScreenPointToRay(screen), out Vector3 hit, handHeight)
                        ? launch - hit : Vector3.zero;
                    Cursor.visible = false;
                }
                else return;
            }

            _samples.Add((now, screen));
            while (_samples.Count > 2 && now - _samples[0].t > 0.25f) _samples.RemoveAt(0);

            // Hand follows the cursor on a horizontal plane, within reach of the launch point.
            Vector3 target = _hand;
            if (cam && PlayArea.RaycastFloor(cam.ScreenPointToRay(screen), out Vector3 p, handHeight))
            {
                p += _grabOffset;
                target = new Vector3(
                    Mathf.Clamp(p.x, launch.x - handRange.x, launch.x + handRange.x),
                    handHeight,
                    Mathf.Clamp(p.z, launch.z - handRange.y, launch.z + handRange.y));
            }
            _hand = Vector3.Lerp(_hand, target, 1f - Mathf.Exp(-handFollow * Time.deltaTime));

            // While swinging, the band trails behind the hand and stretches with speed. Smoothed so small mouse
            // jitter doesn't whip the loop round the hand: it only turns to trail the motion once the hand is
            // really moving (faster swing = faster turn), and eases back when still.
            Vector2 vel = Velocity(releaseWindow);
            float speed = Mathf.Min(maxSpeed, vel.magnitude / Screen.height * speedPerScreen);
            ShowHeld(band, vel, speed);

            if (mouse.leftButton.wasReleasedThisFrame || !mouse.leftButton.isPressed)
            {
                _holding = false;
                Cursor.visible = true;
                if (speed < minThrowSpeed || vel.y <= 0f)
                {
                    band.ShowInHand(0f, Vector3.forward); // dropped back into the hand
                    return;
                }

                Release(vel, speed, PathTurnRate(2f));
            }
        }

        /// <summary>
        /// Gamepad throw: the stick is the hand within reach of the launch point. Pulling it back grabs the band;
        /// flicking it forward past <see cref="padRelease"/> lets go at the stick's speed. A curved flick spins it.
        /// Letting the stick spring back to the centre just puts the band back.
        /// </summary>
        void PadUpdate(BandController band, Vector3 launch)
        {
            var pad = GameInput.Pad;
            if (pad == null || !GameInput.PadPlay) { DropPad(band); return; }
            float now = Time.unscaledTime;
            if (!_padHold)
            {
                _hand = launch;
                Vector2 r = pad.rightStick.ReadValue(), l = pad.leftStick.ReadValue();
                if (r.y < -padGrab) _padStick = 0;
                else if (l.y < -padGrab) _padStick = 1;
                else return;
                _padHold = true;
                _padIdle = 0f;
                _samples.Clear();
                _trailDir = Vector3.forward;
                _shownStretch = 0f;
            }

            Vector2 s = _padStick == 0 ? pad.rightStick.ReadValue() : pad.leftStick.ReadValue();
            if (s.sqrMagnitude > 1f) s.Normalize();
            _samples.Add((now, s));
            while (_samples.Count > 2 && now - _samples[0].t > 0.25f) _samples.RemoveAt(0);

            Vector3 target = new Vector3(launch.x + s.x * handRange.x, handHeight, launch.z + s.y * handRange.y);
            _hand = Vector3.Lerp(_hand, target, 1f - Mathf.Exp(-handFollow * Time.deltaTime));

            Vector2 vel = Velocity(releaseWindow);
            float speed = Mathf.Min(maxSpeed, vel.magnitude * padSpeedPerUnit);
            ShowHeld(band, vel, speed);

            if (s.y > padRelease && vel.y > 0f)
            {
                _padHold = false;
                if (speed < minThrowSpeed) { band.ShowInHand(0f, Vector3.forward); return; }
                Release(vel, speed, PathTurnRate(0.05f));
                return;
            }
            // Let go of the stick without a flick: the band goes back into the hand.
            _padIdle = s.magnitude < 0.25f ? _padIdle + Time.unscaledDeltaTime : 0f;
            if (_padIdle > 0.2f) DropPad(band);
        }

        void DropPad(BandController band)
        {
            if (!_padHold) return;
            _padHold = false;
            band.ShowInHand(0f, Vector3.forward);
        }

        /// <summary>The held band trails the hand's motion and stretches with its speed.</summary>
        void ShowHeld(BandController band, Vector2 vel, float speed)
        {
            float dt = Time.deltaTime;
            float drive = Mathf.InverseLerp(trailMinSpeed, trailFullSpeed, speed);
            if (drive > 0f)
                _trailDir = Vector3.RotateTowards(_trailDir, new Vector3(vel.x, 0f, vel.y).normalized, trailTurnRate * drive * dt, 0f);
            else
                _trailDir = Vector3.RotateTowards(_trailDir, Vector3.forward, trailReturnRate * dt, 0f);
            float targetStretch = Mathf.Clamp01((speed - trailMinSpeed) / (maxSpeed - trailMinSpeed)) * 0.6f;
            _shownStretch = Mathf.Lerp(_shownStretch, targetStretch, 1f - Mathf.Exp(-stretchFollow * dt));
            band.ShowInHand(_hand, _shownStretch, _trailDir);
            // The bedroom's hand cursor grips the band where it hangs (M6k).
            var cursor = Floor.HandCursor.Instance;
            if (cursor) cursor.Grip(band.HandPoint);
        }

        /// <summary>Throws from the hand with the release velocity (screen/stick space) and path turn rate.</summary>
        void Release(Vector2 vel, float speed, float turnRate)
        {
            var band = Manager ? Manager.LocalBand : null;
            if (band == null) return;
            float yaw = Mathf.Clamp(Mathf.Atan2(vel.x, vel.y) * Mathf.Rad2Deg, -maxYaw, maxYaw);
            float spin = Mathf.Clamp(-turnRate * curveToSpin, -maxSpin, maxSpin);
            band.Throw(MakeLaunch(_hand, speed, yaw, spin, Random.Range(int.MinValue, int.MaxValue)));
        }

        /// <summary>Sample velocity (units/s) over the last <paramref name="window"/> seconds.</summary>
        Vector2 Velocity(float window)
        {
            if (_samples.Count < 2) return Vector2.zero;
            var last = _samples[_samples.Count - 1];
            int i = _samples.Count - 2;
            while (i > 0 && last.t - _samples[i].t < window) i--;
            float dt = last.t - _samples[i].t;
            return dt > 1e-4f ? (last.p - _samples[i].p) / dt : Vector2.zero;
        }

        /// <summary>How fast the swing direction was turning at release (rad/s, + = counter-clockwise on screen).</summary>
        float PathTurnRate(float minStep)
        {
            if (_samples.Count < 4) return 0f;
            var last = _samples[_samples.Count - 1];
            // Compare direction over the last window with the window before it.
            int mid = _samples.Count - 2;
            while (mid > 0 && last.t - _samples[mid].t < releaseWindow) mid--;
            int start = mid;
            while (start > 0 && _samples[mid].t - _samples[start].t < releaseWindow) start--;
            Vector2 a = _samples[mid].p - _samples[start].p, b = last.p - _samples[mid].p;
            float dt = last.t - _samples[mid].t;
            if (a.sqrMagnitude < minStep * minStep || b.sqrMagnitude < minStep * minStep || dt < 1e-4f) return 0f;
            return Vector2.SignedAngle(a, b) * Mathf.Deg2Rad / dt;
        }

        /// <summary>Builds launch parameters from the hand position and release velocity.</summary>
        public BandLaunchParams MakeLaunch(Vector3 origin, float speed, float yaw, float spin, int seed)
        {
            return new BandLaunchParams
            {
                origin = origin,
                velocity = Quaternion.Euler(-elevation, yaw, 0f) * Vector3.forward * speed,
                spin = spin,
                stretch = Mathf.Clamp01(speed / maxSpeed),
                seed = seed,
            };
        }

        /// <summary>Launch from the default hand point with power 0..1 (used by bots).</summary>
        public BandLaunchParams MakeLaunch(float power, float yaw, float spin, int seed)
        {
            var area = PlayArea.Instance;
            Vector3 origin = area ? area.launchPoint : new Vector3(0f, handHeight, -1f);
            return MakeLaunch(origin, Mathf.Lerp(minThrowSpeed + 0.4f, maxSpeed, power), yaw, spin, seed);
        }

        void OnDisable() => Cursor.visible = true;
    }
}
