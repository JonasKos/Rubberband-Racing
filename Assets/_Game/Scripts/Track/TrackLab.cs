using System.Collections.Generic;
using System.IO;
using RubberbandRacing.Band;
using RubberbandRacing.Race;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Offline M2 test bench (TrackLab scene): loads the saved band shapes, generates a track for each,
    /// builds placeholder meshes, shows the validation report and lets you pick a start point.
    /// Keys: ←/→ (or P/N) previous/next shape, G regenerate (after inspector tweaks), B band overlay,
    /// C pick the start again, F fallback start, V top/3D view, Q/E rotate 3D view. Wheel zoom, MMB drag pan.
    /// Enter drives the track (M3 time trial) from the picked start, or the longest straight; Esc comes back.
    /// </summary>
    public class TrackLab : MonoBehaviour
    {
        public TrackGenSettings settings = new TrackGenSettings();
        public Camera cam;
        public StartPointPicker picker;
        public TimeTrial timeTrial;
        public Material roadMaterial, skirtMaterial, kerbRedMaterial, kerbWhiteMaterial, overlayMaterial;
        public Color bandOverlayColor = new Color(1f, 0.25f, 0.6f);
        public Color centrelineColor = new Color(1f, 1f, 1f, 0.6f);

        string[] _files = new string[0];
        int _index;
        TrackGenResult _result;
        StartGrid _grid;
        GameObject _trackRoot;
        MeshCollider _roadCollider;
        LineRenderer _bandLine;
        bool _showBand = true, _perspective;
        float _genMs;

        Vector3 _center;
        float _zoom = 1500f, _yaw;

        void Start()
        {
            if (!cam) cam = Camera.main;
            string folder = BandShape.DefaultFolder;
            if (Directory.Exists(folder))
            {
                _files = Directory.GetFiles(folder, "*.json");
                System.Array.Sort(_files, System.StringComparer.Ordinal);
            }
            if (picker) picker.Confirmed += (d, rev) => Debug.Log($"[TrackLab] Start confirmed at {d:0} m, {(rev ? "reversed" : "native")} direction");
            Load(0);
        }

        void Load(int index)
        {
            if (timeTrial && timeTrial.Active) StopDriving();
            if (_files.Length == 0) { Debug.LogWarning($"[TrackLab] No band shapes in {BandShape.DefaultFolder}. Save some in the Floor scene (F5)."); return; }
            _index = (index % _files.Length + _files.Length) % _files.Length;
            var shape = BandShape.Load(_files[_index]);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            _result = TrackGenerator.Generate(shape.points, settings);
            _genMs = (float)sw.Elapsed.TotalMilliseconds;
            Debug.Log($"[TrackLab] {Path.GetFileName(_files[_index])} ({_genMs:0} ms): {_result.report}");

            BuildScene();
            _grid = _result.samples != null ? new StartGrid(_result.samples, settings) : null;
            if (picker && _grid != null) picker.Begin(_grid, cam, settings.trackWidth);
            FrameTrack();
        }

        void BuildScene()
        {
            if (_trackRoot) Destroy(_trackRoot);
            _trackRoot = new GameObject("GeneratedTrack");
            if (_result.samples == null) return;

            var road = new GameObject("Road", typeof(MeshFilter), typeof(MeshRenderer));
            road.transform.SetParent(_trackRoot.transform, false);
            road.GetComponent<MeshFilter>().sharedMesh = TrackMeshBuilder.BuildRoad(_result.samples, settings.trackWidth);
            road.GetComponent<MeshRenderer>().sharedMaterials = new[] { roadMaterial, skirtMaterial ? skirtMaterial : roadMaterial };
            _roadCollider = road.AddComponent<MeshCollider>();
            _roadCollider.sharedMesh = TrackMeshBuilder.BuildRoadCollider(_result.samples, settings.trackWidth);

            var kerbs = new GameObject("Kerbs", typeof(MeshFilter), typeof(MeshRenderer));
            kerbs.transform.SetParent(_trackRoot.transform, false);
            kerbs.GetComponent<MeshFilter>().sharedMesh = TrackMeshBuilder.BuildKerbs(_result.samples, settings.trackWidth);
            kerbs.GetComponent<MeshRenderer>().sharedMaterials = new[] { kerbRedMaterial, kerbWhiteMaterial };
            KerbMap.Current = new KerbMap(_result.samples, settings.trackWidth);

            // The original band, scaled to track size, for comparison.
            _bandLine = MakeLine("BandOverlay", bandOverlayColor, 3f);
            var band = _result.scaledBand;
            _bandLine.positionCount = band.Count;
            for (int i = 0; i < band.Count; i++) _bandLine.SetPosition(i, new Vector3(band[i].x, 0.5f, band[i].y));
            _bandLine.gameObject.SetActive(_showBand);

            // Issue markers.
            foreach (var issue in _result.report.issues)
            {
                if (issue.position == Vector3.zero) continue;
                var m = MakeLine("Issue " + issue.kind, Color.red, 4f);
                m.positionCount = 17;
                for (int i = 0; i <= 16; i++)
                {
                    float a = i / 16f * Mathf.PI * 2f;
                    m.SetPosition(i, issue.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 30f + Vector3.up * 1f);
                }
            }
        }

        LineRenderer MakeLine(string name, Color color, float width)
        {
            var go = new GameObject(name, typeof(LineRenderer));
            go.transform.SetParent(_trackRoot.transform, false);
            var lr = go.GetComponent<LineRenderer>();
            lr.sharedMaterial = overlayMaterial;
            lr.loop = true;
            lr.useWorldSpace = false;
            lr.widthMultiplier = width;
            lr.startColor = lr.endColor = color;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return lr;
        }

        void FrameTrack()
        {
            if (_result?.samples == null) return;
            var b = new Bounds(_result.samples.positions[0], Vector3.zero);
            foreach (var p in _result.samples.positions) b.Encapsulate(p);
            _center = new Vector3(b.center.x, 0f, b.center.z);
            float aspect = cam ? cam.aspect : 16f / 9f;
            _zoom = Mathf.Max(b.extents.z, b.extents.x / aspect) * 1.15f + 50f;
        }

        void StartDriving()
        {
            if (!timeTrial || _grid == null || !picker) return;
            if (!picker.HasPick) picker.ConfirmFallback();
            if (!picker.HasPick) { Debug.LogWarning("[TrackLab] No valid start on this track."); return; }
            picker.SetGhostVisible(false);
            SetOverlaysVisible(false);
            timeTrial.Begin(_result.samples, _grid, picker.PickedDistance, picker.PickedReversed, settings.trackWidth, _roadCollider);
        }

        void StopDriving()
        {
            timeTrial.End();
            if (picker) picker.SetGhostVisible(true);
            SetOverlaysVisible(true);
        }

        /// <summary>Band overlay and issue markers are lab-only; hide them while driving.</summary>
        void SetOverlaysVisible(bool visible)
        {
            if (!_trackRoot) return;
            foreach (var lr in _trackRoot.GetComponentsInChildren<LineRenderer>(true))
                lr.gameObject.SetActive(visible && (lr != _bandLine || _showBand));
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (timeTrial && timeTrial.Active)
            {
                if (kb != null && kb.escapeKey.wasPressedThisFrame) StopDriving();
                return;
            }
            if (kb != null)
            {
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { StartDriving(); return; }
                if (kb.rightArrowKey.wasPressedThisFrame || kb.nKey.wasPressedThisFrame) Load(_index + 1);
                if (kb.leftArrowKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame) Load(_index - 1);
                if (kb.gKey.wasPressedThisFrame) Load(_index);
                if (kb.bKey.wasPressedThisFrame) { _showBand = !_showBand; if (_bandLine) _bandLine.gameObject.SetActive(_showBand); }
                if (kb.cKey.wasPressedThisFrame && picker && _grid != null) picker.Begin(_grid, cam, settings.trackWidth);
                if (kb.fKey.wasPressedThisFrame && picker) picker.ConfirmFallback();
                if (kb.vKey.wasPressedThisFrame) _perspective = !_perspective;
                if (kb.qKey.isPressed) _yaw += 60f * Time.deltaTime;
                if (kb.eKey.isPressed) _yaw -= 60f * Time.deltaTime;
            }
            UpdateCamera();
        }

        void UpdateCamera()
        {
            if (!cam) return;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) _zoom = Mathf.Clamp(_zoom * Mathf.Pow(0.9f, Mathf.Sign(scroll)), 30f, 6000f);
                if (mouse.middleButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    float metresPerPixel = 2f * _zoom / Screen.height;
                    Quaternion yawRot = Quaternion.Euler(0f, _perspective ? _yaw : 0f, 0f);
                    _center -= yawRot * new Vector3(delta.x, 0f, delta.y) * metresPerPixel;
                }
            }

            cam.orthographic = !_perspective;
            if (_perspective)
            {
                cam.fieldOfView = 50f;
                var rot = Quaternion.Euler(50f, _yaw, 0f);
                float dist = _zoom / Mathf.Tan(25f * Mathf.Deg2Rad);
                cam.transform.SetPositionAndRotation(_center - rot * Vector3.forward * dist, rot);
                cam.nearClipPlane = Mathf.Max(0.5f, dist * 0.01f);
                cam.farClipPlane = dist * 4f;
            }
            else
            {
                cam.orthographicSize = _zoom;
                cam.transform.SetPositionAndRotation(_center + Vector3.up * 3000f, Quaternion.Euler(90f, 0f, 0f));
                cam.nearClipPlane = 1f;
                cam.farClipPlane = 6000f;
            }
        }

        void OnGUI()
        {
            if (timeTrial && timeTrial.Active) return;
            var style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, wordWrap = true, fontSize = 13, richText = true };
            string file = _files.Length > 0 ? Path.GetFileNameWithoutExtension(_files[_index]) : "(no shapes)";
            string text = $"<b>{file}</b>  [{_index + 1}/{_files.Length}]  generated in {_genMs:0} ms\n";
            if (_result != null) text += _result.report.ToString() + "\n";
            if (picker)
                text += picker.HasPick
                    ? $"\nStart: {picker.PickedDistance:0} m, {(picker.PickedReversed ? "reversed" : "native")} direction (C to pick again)"
                    : "\nPick start: hover the track, sweep along it to set direction, right-click flips, click confirms (F = longest straight)";
            text += "\n<b>Enter: drive (time trial)</b>, WASD/arrows or gamepad";
            text += "\n←/→ shape · G regenerate · B band overlay · V top/3D · Q/E rotate · wheel zoom · MMB pan";
            GUI.Box(new Rect(10, 10, 560, 220), text, style);
        }

        void OnDrawGizmos()
        {
            if (_result?.samples == null) return;
            var t = _result.samples;
            Gizmos.color = centrelineColor;
            for (int i = 0; i < t.Count; i++) Gizmos.DrawLine(t.positions[i], t.positions[(i + 1) % t.Count]);
            Gizmos.color = Color.cyan;
            foreach (var p in _result.layout.controlPoints) Gizmos.DrawWireSphere(p, 3f);
        }
    }
}
