using RubberbandRacing.Band;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>
    /// Top-down live drawing of one band, auto-fitted to the element, drawn with Painter2D from the
    /// node positions (no extra cameras). In M4 the positions come from the network stream.
    /// </summary>
    public class BandShapeGraphic : VisualElement
    {
        public BandController Band { get; set; }
        public float LineWidth { get; set; } = 2.5f;
        public float Padding { get; set; } = 8f;

        public BandShapeGraphic()
        {
            generateVisualContent += Draw;
            pickingMode = PickingMode.Ignore;
        }

        void Draw(MeshGenerationContext mgc)
        {
            if (Band == null || Band.Sim == null) return;
            var pts = Band.Sim.Positions;
            int n = pts.Length;
            Rect r = contentRect;
            if (n < 2 || r.width < 4f || r.height < 4f) return;

            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var p in pts)
            {
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }
            float w = Mathf.Max(maxX - minX, 1e-4f), h = Mathf.Max(maxZ - minZ, 1e-4f);
            float avail = Mathf.Min(r.width, r.height) - Padding * 2f;
            float scale = avail / Mathf.Max(w, h);
            Vector2 center = r.center;
            float cx = (minX + maxX) * 0.5f, cz = (minZ + maxZ) * 0.5f;
            Vector2 Map(Vector3 p) => new Vector2(center.x + (p.x - cx) * scale, center.y - (p.z - cz) * scale);

            var painter = mgc.painter2D;
            painter.lineJoin = LineJoin.Round;
            painter.lineCap = LineCap.Round;

            // Thin dark outline under the coloured line so it reads on any background.
            for (int pass = 0; pass < 2; pass++)
            {
                painter.strokeColor = pass == 0 ? new Color(0f, 0f, 0f, 0.6f) : Band.color;
                painter.lineWidth = pass == 0 ? LineWidth + 2f : LineWidth;
                painter.BeginPath();
                painter.MoveTo(Map(pts[0]));
                for (int i = 1; i < n; i++) painter.LineTo(Map(pts[i]));
                painter.ClosePath();
                painter.Stroke();
            }
        }
    }

    /// <summary>A live tile: band shape, player name, tugs left and status. Click to spectate.</summary>
    public class BandTileElement : VisualElement
    {
        public BandController Band { get; }
        readonly BandShapeGraphic _graphic;
        readonly Label _name, _status;
        readonly VisualElement[] _dots;

        public BandTileElement(BandController band)
        {
            Band = band;
            AddToClassList("tile");

            _graphic = new BandShapeGraphic { Band = band };
            _graphic.AddToClassList("tile-graphic");
            Add(_graphic);

            var row = new VisualElement();
            row.AddToClassList("tile-row");
            Add(row);

            _name = new Label(band.displayName);
            _name.AddToClassList("tile-name");
            _name.style.color = band.color;
            row.Add(_name);

            var dots = new VisualElement();
            dots.AddToClassList("dots");
            row.Add(dots);
            _dots = new VisualElement[band.maxTugs];
            for (int i = 0; i < _dots.Length; i++)
            {
                _dots[i] = new VisualElement();
                _dots[i].AddToClassList("dot");
                _dots[i].AddToClassList("dot-small");
                dots.Add(_dots[i]);
            }

            _status = new Label();
            _status.AddToClassList("tile-status");
            Add(_status);
        }

        public void Refresh(bool viewed)
        {
            _graphic.MarkDirtyRepaint();
            EnableInClassList("tile-viewed", viewed);
            for (int i = 0; i < _dots.Length; i++) _dots[i].EnableInClassList("dot-used", i >= Band.TugsLeft);
            _status.text = StatusText(Band.State);
            _status.EnableInClassList("status-done", Band.State == BandState.Done);
        }

        public static string StatusText(BandState s) => s switch
        {
            BandState.InHand => "aiming",
            BandState.InAir => "in the air",
            BandState.Ready or BandState.Pinching or BandState.Recovering => "tugging",
            BandState.OffFloor => "off the mat!",
            BandState.Done => "done",
            _ => "",
        };
    }
}
