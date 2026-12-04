using System.Collections.Generic;
using RubberbandRacing.Track;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>Fits a set of XZ points into a rectangle, north up (pure).</summary>
    public struct MinimapFit
    {
        public Vector2 center;
        public float scale;
        public Vector2 worldCenter;

        public static MinimapFit Of(IReadOnlyList<Vector3> pts, Rect r, float padding)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.z < minZ) minZ = p.z;
                if (p.z > maxZ) maxZ = p.z;
            }
            if (pts.Count == 0) { minX = maxX = minZ = maxZ = 0f; }
            float w = Mathf.Max(maxX - minX, 1e-3f), h = Mathf.Max(maxZ - minZ, 1e-3f);
            float s = Mathf.Max(0f, Mathf.Min((r.width - 2f * padding) / w, (r.height - 2f * padding) / h));
            return new MinimapFit { center = r.center, scale = s, worldCenter = new Vector2((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f) };
        }

        public Vector2 Map(Vector3 p) => new Vector2(center.x + (p.x - worldCenter.x) * scale, center.y - (p.z - worldCenter.y) * scale);
    }

    /// <summary>
    /// Minimap: the track drawn like the rubber band it came from (thick rubber-coloured loop with a dark outline),
    /// the start line, and a dot per car in its band colour (the followed car bigger, with a white ring).
    /// The track is redrawn only when it changes; the dots sit on their own layer and repaint every frame.
    /// </summary>
    public class MinimapElement : VisualElement
    {
        public struct Dot
        {
            public Vector3 position;
            public Color color;
            public bool focus;
        }

        readonly VisualElement _dotLayer;
        readonly List<Vector3> _pts = new List<Vector3>();
        readonly List<Dot> _dots = new List<Dot>();
        Vector3 _startPos, _startRight;
        bool _hasStart;
        Color _trackColor = new Color(0.95f, 0.55f, 0.2f);
        MinimapFit _fit;
        Rect _fitRect;

        public float Padding { get; set; } = 14f;

        public MinimapElement()
        {
            AddToClassList("minimap");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += DrawTrack;
            _dotLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            _dotLayer.style.position = Position.Absolute;
            _dotLayer.style.left = _dotLayer.style.top = _dotLayer.style.right = _dotLayer.style.bottom = 0;
            _dotLayer.generateVisualContent += DrawDots;
            Add(_dotLayer);
            RegisterCallback<GeometryChangedEvent>(_ => MarkDirtyRepaint());
        }

        public void SetTrack(TrackSamples samples, Color color)
        {
            _pts.Clear();
            _trackColor = color;
            if (samples != null)
            {
                int step = Mathf.Max(1, Mathf.RoundToInt(8f / Mathf.Max(samples.spacing, 0.1f)));
                for (int i = 0; i < samples.Count; i += step) _pts.Add(samples.positions[i]);
            }
            _fitRect = default;
            MarkDirtyRepaint();
        }

        public void SetStart(Vector3 position, Vector3 right)
        {
            _startPos = position;
            _startRight = right;
            _hasStart = true;
            MarkDirtyRepaint();
        }

        public void SetDots(List<Dot> dots)
        {
            _dots.Clear();
            _dots.AddRange(dots);
            _dotLayer.MarkDirtyRepaint();
        }

        MinimapFit Fit()
        {
            Rect r = contentRect;
            if (r != _fitRect) { _fit = MinimapFit.Of(_pts, r, Padding); _fitRect = r; }
            return _fit;
        }

        void DrawTrack(MeshGenerationContext mgc)
        {
            if (_pts.Count < 3 || contentRect.width < 8f) return;
            var fit = Fit();
            var p = mgc.painter2D;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Round;
            Color dark = Color.Lerp(_trackColor, Color.black, 0.55f);
            float[] widths = { 9f, 5.5f, 1.4f };
            Color[] colors = { new Color(0f, 0f, 0f, 0.55f), _trackColor, new Color(1f, 1f, 1f, 0.35f) };
            for (int pass = 0; pass < 3; pass++)
            {
                p.strokeColor = colors[pass];
                p.lineWidth = widths[pass];
                p.BeginPath();
                p.MoveTo(fit.Map(_pts[0]));
                for (int i = 1; i < _pts.Count; i++) p.LineTo(fit.Map(_pts[i]));
                p.ClosePath();
                p.Stroke();
            }
            if (_hasStart)
            {
                Vector2 a = fit.Map(_startPos - _startRight * 30f), b = fit.Map(_startPos + _startRight * 30f);
                Vector2 dir = (b - a).normalized;
                if (dir.sqrMagnitude < 0.5f) dir = Vector2.right;
                Vector2 c = fit.Map(_startPos);
                p.lineCap = LineCap.Butt;
                p.strokeColor = dark;
                p.lineWidth = 5f;
                p.BeginPath(); p.MoveTo(c - dir * 8f); p.LineTo(c + dir * 8f); p.Stroke();
                p.strokeColor = Color.white;
                p.lineWidth = 3f;
                p.BeginPath(); p.MoveTo(c - dir * 7f); p.LineTo(c + dir * 7f); p.Stroke();
            }
        }

        void DrawDots(MeshGenerationContext mgc)
        {
            if (_pts.Count < 3 || contentRect.width < 8f) return;
            var fit = Fit();
            var p = mgc.painter2D;
            // Others first, the followed car on top.
            for (int pass = 0; pass < 2; pass++)
                foreach (var d in _dots)
                {
                    if (d.focus != (pass == 1)) continue;
                    Vector2 c = fit.Map(d.position);
                    float r = d.focus ? 6.5f : 4.5f;
                    p.fillColor = d.focus ? Color.white : new Color(0f, 0f, 0f, 0.8f);
                    p.BeginPath(); p.Arc(c, r + (d.focus ? 2f : 1.3f), 0f, 360f); p.Fill();
                    p.fillColor = d.color;
                    p.BeginPath(); p.Arc(c, r, 0f, 360f); p.Fill();
                }
        }
    }

    /// <summary>Rev counter: an arc of segments (green → amber → red near the redline) drawn with Painter2D.</summary>
    public class RpmArcElement : VisualElement
    {
        float _rpm01;
        public int Segments { get; set; } = 28;
        public float StartAngle { get; set; } = 140f;
        public float Sweep { get; set; } = 260f;

        public RpmArcElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public void SetRpm(float rpm01)
        {
            rpm01 = Mathf.Clamp01(rpm01);
            if (Mathf.Abs(rpm01 - _rpm01) < 0.002f) return;
            _rpm01 = rpm01;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext mgc)
        {
            Rect r = contentRect;
            if (r.width < 8f) return;
            var p = mgc.painter2D;
            Vector2 c = r.center;
            float radius = Mathf.Min(r.width, r.height) * 0.5f - 10f;
            float seg = Sweep / Segments, gap = 2.2f;
            p.lineCap = LineCap.Butt;
            p.lineWidth = 13f;
            int lit = Mathf.RoundToInt(_rpm01 * Segments);
            for (int i = 0; i < Segments; i++)
            {
                float f = (i + 0.5f) / Segments;
                Color on = f < 0.7f ? new Color(0.35f, 0.95f, 0.55f) : f < 0.88f ? new Color(1f, 0.78f, 0.15f) : new Color(1f, 0.22f, 0.22f);
                p.strokeColor = i < lit ? on : new Color(1f, 1f, 1f, 0.12f);
                float a0 = StartAngle + i * seg + gap * 0.5f, a1 = StartAngle + (i + 1) * seg - gap * 0.5f;
                p.BeginPath();
                p.Arc(c, radius, a0, a1);
                p.Stroke();
            }
        }
    }

    /// <summary>A start-light gantry: a dark housing with <c>count</c> pods of two red lamps each.</summary>
    public class StartLightsElement : VisualElement
    {
        readonly List<VisualElement> _lamps = new List<VisualElement>();
        int _count = -1, _lit = -1;
        bool _go;

        public StartLightsElement()
        {
            AddToClassList("lights");
            pickingMode = PickingMode.Ignore;
        }

        public void Set(int count, int lit, bool go)
        {
            if (count != _count) Build(count);
            if (lit == _lit && go == _go) return;
            _lit = lit;
            _go = go;
            for (int i = 0; i < _lamps.Count; i++)
            {
                int pod = i / 2;
                _lamps[i].EnableInClassList("lamp-on", !go && pod < lit);
                _lamps[i].EnableInClassList("lamp-go", go);
            }
        }

        void Build(int count)
        {
            Clear();
            _lamps.Clear();
            _count = count;
            _lit = -1;
            for (int i = 0; i < count; i++)
            {
                var pod = new VisualElement { pickingMode = PickingMode.Ignore };
                pod.AddToClassList("pod");
                for (int k = 0; k < 2; k++)
                {
                    var lamp = new VisualElement { pickingMode = PickingMode.Ignore };
                    lamp.AddToClassList("lamp");
                    pod.Add(lamp);
                    _lamps.Add(lamp);
                }
                Add(pod);
            }
        }
    }
}
