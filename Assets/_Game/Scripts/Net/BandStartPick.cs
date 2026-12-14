using System;
using RubberbandRacing.Band;
using RubberbandRacing.Core;
using RubberbandRacing.Track;
using RubberbandRacing.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RubberbandRacing.Net
{
    /// <summary>
    /// Start pick on the winning band itself (plan 3.5), with no track drawn, so the track reveal is saved for the
    /// dive. The winner hovers the band: the point is mapped to the generated track, snapped to the nearest spot
    /// with a valid grid, and a start line + arrow (race direction, always clockwise) is drawn across the band
    /// there. Click to confirm. Spectators see the same marker from the winner's streamed hover.
    /// On a gamepad the stick slides the line along the band (push the way you want it to go) and A confirms.
    /// </summary>
    public class BandStartPick : MonoBehaviour
    {
        public Material material;
        public Color validColor = new Color(0.3f, 1f, 0.4f);
        public Color snappedColor = new Color(1f, 0.7f, 0.2f);
        public Color confirmedColor = Color.white;
        [Tooltip("How close (screen pixels) the cursor must be to the band.")]
        public float pickPixels = 30f;
        [Tooltip("Gamepad: seconds to slide the start line once round the lap at full stick.")]
        public float padLapTime = 10f;
        [Header("Marker size (m, band scale)")]
        public float lineLength = 0.015f;
        public float lineWidth = 0.002f;
        public float arrowLength = 0.011f;
        public float height = 0.0025f;

        public bool Active { get; private set; }
        public bool HasHover { get; private set; }
        public float HoverDistance { get; private set; }
        public bool HoverExact { get; private set; }
        /// <summary>Confirmed start: distance along the lap.</summary>
        public event Action<float> Confirmed;

        BandController _band;
        TrackLayout _layout;
        StartGrid _grid;
        bool _reversed;
        Camera _cam;
        Transform _root, _line, _shaft, _headL, _headR;
        float _padDistance = -1f;
        MaterialPropertyBlock _mpb;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public void Setup(BandController band, TrackLayout layout, StartGrid grid, bool reversed)
        {
            _band = band;
            _layout = layout;
            _grid = grid;
            _reversed = reversed;
            Active = false;
            HasHover = false;
            EnsureMarker();
            Hide();
        }

        public void BeginPicking(Camera cam)
        {
            _cam = cam;
            Active = true;
            _padDistance = -1f;
        }

        public void ShowConfirmed(float distance)
        {
            Active = false;
            HasHover = false;
            Show(distance, confirmedColor);
        }

        /// <summary>Confirms the longest straight (dev autoplay).</summary>
        public void ConfirmFallback()
        {
            if (!Active || _grid == null) return;
            float d = _grid.Fallback(_reversed);
            if (d < 0f) return;
            ShowConfirmed(d);
            Confirmed?.Invoke(d);
        }

        public void ShowRemote(float distance, bool exact) => Show(distance, exact ? validColor : snappedColor);

        public void Hide()
        {
            if (_root) _root.gameObject.SetActive(false);
        }

        void Update()
        {
            if (!Active || _band == null || _grid == null || _cam == null) return;
            if (GameInput.UsingPad) { PadUpdate(); return; }
            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 screen = mouse.position.ReadValue();
            HasHover = false;

            if (!PlayArea.RaycastFloor(_cam.ScreenPointToRay(screen), out Vector3 hit)) { Hide(); return; }
            float radius = WorldPerPixel(hit) * pickPixels;
            if (!NearestOnBand(new Vector2(hit.x, hit.z), out Vector2 onBand, out _, out float dist) || dist > radius) { Hide(); return; }

            var samples = _grid.Samples;
            float d = samples.NearestDistance(_layout.BandToTrack(onBand), out _);
            float snapped = _grid.NearestValid(d, _reversed);
            if (snapped < 0f) { Hide(); return; }
            bool exact = _grid.IsValid(d, _reversed);
            HasHover = true;
            HoverDistance = snapped;
            HoverExact = exact;
            Show(snapped, exact ? validColor : snappedColor);

            if (mouse.leftButton.wasPressedThisFrame && !BandToyUI.IsPointerOverUI(screen))
            {
                ShowConfirmed(snapped);
                Confirmed?.Invoke(snapped);
            }
        }

        /// <summary>
        /// Gamepad pick: the line starts on the longest straight (or where the mouse last hovered) and the stick
        /// slides it along the band, forward or back depending on which way the band runs on screen.
        /// </summary>
        void PadUpdate()
        {
            var samples = _grid.Samples;
            float lap = samples.length;
            if (_padDistance < 0f) _padDistance = HasHover ? HoverDistance : Mathf.Max(0f, _grid.Fallback(_reversed));

            Vector2 stick = GameInput.LeftStick;
            if (stick == Vector2.zero) stick = GameInput.RightStick;
            float amount = 0f;
            if (stick != Vector2.zero)
            {
                // Which way along the lap the stick points, seen through the camera.
                samples.Evaluate(_padDistance, out _, out Vector3 tangent, out _);
                Vector3 right = Vector3.ProjectOnPlane(_cam.transform.right, Vector3.up).normalized;
                Vector3 up = Vector3.ProjectOnPlane(_cam.transform.up + _cam.transform.forward, Vector3.up).normalized;
                Vector3 push = right * stick.x + up * stick.y;
                amount = Vector3.Dot(push, new Vector3(tangent.x, 0f, tangent.z).normalized);
            }
            // D-pad: right = further along the race, left = back.
            var pad = GameInput.Pad;
            if (GameInput.PadPlay)
            {
                float d = (pad.dpad.right.isPressed ? 1f : 0f) - (pad.dpad.left.isPressed ? 1f : 0f);
                if (d != 0f) amount = d * (_reversed ? -1f : 1f);
            }
            float delta = amount * lap / padLapTime * Time.unscaledDeltaTime;
            if (delta != 0f) _padDistance = PadStep(_padDistance, delta, lap);

            float snapped = _grid.NearestValid(_padDistance, _reversed);
            if (snapped < 0f) { HasHover = false; Hide(); return; }
            bool exact = _grid.IsValid(_padDistance, _reversed);
            HasHover = true;
            HoverDistance = snapped;
            HoverExact = exact;
            Show(snapped, exact ? validColor : snappedColor);
            // No idle hand where the pad's cursor was left: the stick moves the line, not the hand.
            var hand = Floor.HandCursor.Instance;
            if (hand) hand.HideThisFrame();

            if (GameInput.PadPressed(UnityEngine.InputSystem.LowLevel.GamepadButton.South))
            {
                ShowConfirmed(snapped);
                Confirmed?.Invoke(snapped);
            }
        }

        /// <summary>
        /// Moves the line by <paramref name="delta"/> metres along the lap, hopping over stretches with no room for the
        /// grid (corners) to the next valid spot that way, so the line never sits still while the stick is pushed.
        /// </summary>
        float PadStep(float from, float delta, float lap)
        {
            float next = Mathf.Repeat(from + delta, lap);
            if (_grid.IsValid(next, _reversed) || !_grid.IsValid(from, _reversed)) return next;
            float step = Mathf.Max(1f, _grid.Samples.spacing) * Mathf.Sign(delta);
            for (float probe = next, gone = 0f; gone < lap; gone += Mathf.Abs(step))
            {
                probe = Mathf.Repeat(probe + step, lap);
                if (_grid.IsValid(probe, _reversed)) return probe;
            }
            return from;
        }

        /// <summary>Draws the marker across the band where the track is <paramref name="distance"/> along the lap.</summary>
        void Show(float distance, Color color)
        {
            if (_band == null || _grid == null) return;
            EnsureMarker();
            _grid.Samples.Evaluate(distance, out Vector3 tp, out Vector3 tangent, out _);
            Vector2 bandPoint = _layout.bandCentroid + new Vector2(tp.x, tp.z) / Mathf.Max(_layout.scale, 1f);
            if (!NearestOnBand(bandPoint, out Vector2 at, out Vector2 segDir, out _)) return;

            // Point the arrow the way the race runs (clockwise), following the band.
            Vector2 race = new Vector2(tangent.x, tangent.z) * (_reversed ? -1f : 1f);
            if (Vector2.Dot(segDir, race) < 0f) segDir = -segDir;
            Vector3 fwd = new Vector3(segDir.x, 0f, segDir.y).normalized;
            var rot = Quaternion.LookRotation(fwd, Vector3.up);
            Vector3 pos = new Vector3(at.x, height, at.y);

            _root.gameObject.SetActive(true);
            _root.SetPositionAndRotation(pos, rot);
            _line.localPosition = Vector3.zero;
            _line.localScale = new Vector3(lineLength, lineWidth * 0.6f, lineWidth);
            _shaft.localPosition = Vector3.forward * (arrowLength * 0.5f + lineWidth);
            _shaft.localScale = new Vector3(lineWidth * 0.6f, lineWidth * 0.6f, arrowLength);
            float head = arrowLength * 0.45f;
            Vector3 tip = Vector3.forward * (arrowLength + lineWidth);
            _headL.localRotation = Quaternion.Euler(0f, -35f, 0f);
            _headR.localRotation = Quaternion.Euler(0f, 35f, 0f);
            _headL.localPosition = tip + _headL.localRotation * Vector3.back * (head * 0.5f);
            _headR.localPosition = tip + _headR.localRotation * Vector3.back * (head * 0.5f);
            _headL.localScale = _headR.localScale = new Vector3(lineWidth * 0.6f, lineWidth * 0.6f, head);
            foreach (var t in new[] { _line, _shaft, _headL, _headR }) Tint(t, color);
        }

        /// <summary>Nearest point (XZ) on the band's closed polyline, with that segment's direction.</summary>
        bool NearestOnBand(Vector2 p, out Vector2 nearest, out Vector2 segDir, out float distance)
        {
            nearest = p;
            segDir = Vector2.right;
            distance = float.MaxValue;
            var pos = _band != null ? _band.Sim.Positions : null;
            if (pos == null || pos.Length < 2) return false;
            for (int i = 0, n = pos.Length; i < n; i++)
            {
                Vector2 a = new Vector2(pos[i].x, pos[i].z), b = new Vector2(pos[(i + 1) % n].x, pos[(i + 1) % n].z);
                Vector2 ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-12f));
                Vector2 q = a + ab * t;
                float d = (p - q).magnitude;
                if (d < distance && ab.sqrMagnitude > 1e-12f)
                {
                    distance = d;
                    nearest = q;
                    segDir = ab.normalized;
                }
            }
            return distance < float.MaxValue;
        }

        float WorldPerPixel(Vector3 at)
        {
            float dist = Vector3.Distance(_cam.transform.position, at);
            return 2f * dist * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height;
        }

        void Tint(Transform t, Color c)
        {
            _mpb ??= new MaterialPropertyBlock();
            _mpb.SetColor(BaseColor, c);
            t.GetComponent<Renderer>().SetPropertyBlock(_mpb);
        }

        void EnsureMarker()
        {
            if (_root) return;
            _root = new GameObject("StartMarker").transform;
            _root.SetParent(transform, false);
            _line = MakeBox("Line");
            _shaft = MakeBox("Shaft");
            _headL = MakeBox("HeadL");
            _headR = MakeBox("HeadR");
        }

        Transform MakeBox(string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_root, false);
            var r = go.GetComponent<Renderer>();
            if (material) r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }
    }
}
