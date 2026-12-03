using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Start-point picking (plan 3.5): hover the track to see a ghost start line + grid snapped to the
    /// nearest valid spot; the race direction follows the cursor's sweep along the track; right-click
    /// flips it; left-click confirms. Works in track space (metres); M4 will drive it over the band view.
    /// </summary>
    public class StartPointPicker : MonoBehaviour
    {
        [Tooltip("Opaque unlit material; tinted per state with a property block.")]
        public Material ghostMaterial;
        public float hoverRange = 250f;
        [Tooltip("Sweep speed along the track (m/s) needed to set the direction.")]
        public float sweepThreshold = 60f;
        public Color validColor = new Color(0.3f, 1f, 0.4f);
        public Color snappedColor = new Color(1f, 0.7f, 0.2f);
        public Color confirmedColor = Color.white;
        public Color cursorColor = new Color(1f, 1f, 1f, 0.35f);

        public bool Active { get; private set; }
        public bool HasPick { get; private set; }
        public float PickedDistance { get; private set; }
        public bool PickedReversed { get; private set; }
        /// <summary>Distance along the lap, reversed.</summary>
        public event Action<float, bool> Confirmed;

        StartGrid _grid;
        Camera _cam;
        float _width = 14f;
        bool _sweepReversed, _flipped;
        float _lastCursorDist = -1f, _sweepVel;
        Transform _ghostRoot, _cursorMarker, _line, _arrow;
        readonly List<Transform> _slots = new List<Transform>();
        MaterialPropertyBlock _mpb;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public void Begin(StartGrid grid, Camera cam, float trackWidth)
        {
            _grid = grid;
            _cam = cam;
            _width = trackWidth;
            _flipped = false;
            _sweepReversed = false;
            _lastCursorDist = -1f;
            HasPick = false;
            Active = true;
            EnsureGhost();
            _ghostRoot.gameObject.SetActive(false);
        }

        public void End()
        {
            Active = false;
            if (_ghostRoot && !HasPick) _ghostRoot.gameObject.SetActive(false);
        }

        /// <summary>Timer ran out: start on the longest straight in the current direction.</summary>
        public void ConfirmFallback()
        {
            if (_grid == null) return;
            bool rev = _sweepReversed ^ _flipped;
            float d = _grid.Fallback(rev);
            if (d < 0f) { rev = !rev; d = _grid.Fallback(rev); }
            if (d < 0f) return;
            Confirm(d, rev);
        }

        void Confirm(float distance, bool reversed)
        {
            HasPick = true;
            PickedDistance = distance;
            PickedReversed = reversed;
            Active = false;
            ShowGhost(distance, reversed, confirmedColor);
            _cursorMarker.gameObject.SetActive(false);
            Confirmed?.Invoke(distance, reversed);
        }

        void Update()
        {
            if (!Active || _grid == null || _cam == null) return;
            var mouse = Mouse.current;
            if (mouse == null) return;

            var ray = _cam.ScreenPointToRay(mouse.position.ReadValue());
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter)) { HideGhost(); return; }
            Vector3 hit = ray.GetPoint(enter);
            var samples = _grid.Samples;
            float d = samples.NearestDistance(hit, out float lateral);
            if (Mathf.Abs(lateral) > hoverRange) { HideGhost(); _lastCursorDist = -1f; return; }

            // Direction from the sweep along the track.
            if (_lastCursorDist >= 0f && Time.deltaTime > 0f)
            {
                float delta = d - _lastCursorDist;
                if (delta > samples.length * 0.5f) delta -= samples.length;
                if (delta < -samples.length * 0.5f) delta += samples.length;
                _sweepVel = Mathf.Lerp(_sweepVel, delta / Time.deltaTime, 1f - Mathf.Exp(-Time.deltaTime * 12f));
                if (Mathf.Abs(_sweepVel) > sweepThreshold) _sweepReversed = _sweepVel < 0f;
            }
            _lastCursorDist = d;
            if (mouse.rightButton.wasPressedThisFrame) _flipped = !_flipped;
            bool reversed = _sweepReversed ^ _flipped;

            float snapped = _grid.NearestValid(d, reversed);
            if (snapped < 0f) { HideGhost(); return; }
            bool exact = _grid.IsValid(d, reversed);
            ShowGhost(snapped, reversed, exact ? validColor : snappedColor);

            samples.Evaluate(d, out var cp, out _, out _);
            _cursorMarker.gameObject.SetActive(!exact);
            _cursorMarker.position = cp + Vector3.up * 0.3f;
            _cursorMarker.localScale = new Vector3(6f, 0.1f, 6f);
            Tint(_cursorMarker, cursorColor);

            if (mouse.leftButton.wasPressedThisFrame) Confirm(snapped, reversed);
        }

        /// <summary>Hide/show the ghost (e.g. while driving) without touching the pick.</summary>
        public void SetGhostVisible(bool visible)
        {
            if (_ghostRoot) _ghostRoot.gameObject.SetActive(visible && HasPick);
        }

        void HideGhost()
        {
            if (_ghostRoot) _ghostRoot.gameObject.SetActive(false);
        }

        void ShowGhost(float distance, bool reversed, Color color)
        {
            EnsureGhost();
            _ghostRoot.gameObject.SetActive(true);
            var line = _grid.StartLine(distance, reversed);
            _line.SetPositionAndRotation(line.position + Vector3.up * 0.1f, line.rotation);
            _line.localScale = new Vector3(_width + 2f, 0.15f, 1.5f);
            Tint(_line, color);

            Vector3 fwd = line.rotation * Vector3.forward;
            _arrow.SetPositionAndRotation(line.position + fwd * 25f + Vector3.up * 0.1f, line.rotation);
            _arrow.localScale = new Vector3(1.5f, 0.15f, 30f);
            Tint(_arrow, color);

            var slots = _grid.Slots(distance, reversed, _slots.Count);
            for (int i = 0; i < _slots.Count; i++)
            {
                _slots[i].SetPositionAndRotation(slots[i].position + Vector3.up * 0.4f, slots[i].rotation);
                _slots[i].localScale = new Vector3(2f, 0.6f, 5.4f);
                Tint(_slots[i], color);
            }
        }

        void Tint(Transform t, Color c)
        {
            _mpb ??= new MaterialPropertyBlock();
            _mpb.SetColor(BaseColor, c);
            t.GetComponent<Renderer>().SetPropertyBlock(_mpb);
        }

        void EnsureGhost()
        {
            if (_ghostRoot) return;
            _ghostRoot = new GameObject("StartGhost").transform;
            _ghostRoot.SetParent(transform, false);
            _line = MakeBox("Line");
            _arrow = MakeBox("Direction");
            for (int i = 0; i < StartGrid.DefaultSlots; i++) _slots.Add(MakeBox("Slot" + i));
            _cursorMarker = MakeBox("Cursor");
        }

        Transform MakeBox(string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_ghostRoot, false);
            var r = go.GetComponent<Renderer>();
            if (ghostMaterial) r.sharedMaterial = ghostMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }
    }
}
