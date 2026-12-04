using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>
    /// The inside of a racing helmet around the screen edges (Painter2D): dark padding around a wide visor opening
    /// with a curved brow and chin bar, a thin stripe in the driver's colour along the opening, a faint smoked tint
    /// and a reflection streak on the visor. Purely visual; <see cref="RaceHudView"/> animates it.
    /// </summary>
    public class HelmetVisorElement : VisualElement
    {
        Color _stripe = new Color(0.95f, 0.55f, 0.2f);

        public HelmetVisorElement()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = style.top = style.right = style.bottom = 0;
            generateVisualContent += Draw;
        }

        public void SetColor(Color c)
        {
            _stripe = c;
            MarkDirtyRepaint();
        }

        /// <summary>The visor opening, in the element's rect.</summary>
        static void Opening(Painter2D p, Rect r, float inset)
        {
            float w = r.width, h = r.height, x0 = r.x, y0 = r.y;
            Vector2 P(float fx, float fy) => new Vector2(x0 + fx * w, y0 + fy * h);
            float i = inset / w, j = inset / h;
            // Brow: a gentle arch across the top. Sides bulge out. Chin bar rises in the middle.
            p.MoveTo(P(0.06f + i, 0.2f + j));
            p.BezierCurveTo(P(0.25f, 0.05f + j), P(0.75f, 0.05f + j), P(0.94f - i, 0.2f + j));
            p.BezierCurveTo(P(1.0f - i, 0.38f), P(1.0f - i, 0.62f), P(0.95f - i, 0.8f - j));
            p.BezierCurveTo(P(0.78f, 0.9f - j), P(0.62f, 0.84f - j), P(0.5f, 0.84f - j));
            p.BezierCurveTo(P(0.38f, 0.84f - j), P(0.22f, 0.9f - j), P(0.05f + i, 0.8f - j));
            p.BezierCurveTo(P(0.0f + i, 0.62f), P(0.0f + i, 0.38f), P(0.06f + i, 0.2f + j));
            p.ClosePath();
        }

        void Draw(MeshGenerationContext mgc)
        {
            Rect r = contentRect;
            if (r.width < 16f || r.height < 16f) return;
            var p = mgc.painter2D;
            p.lineJoin = LineJoin.Round;

            // Visor tint + a soft reflection streak inside the opening.
            p.fillColor = new Color(0.08f, 0.1f, 0.16f, 0.1f);
            p.BeginPath();
            Opening(p, r, 0f);
            p.Fill();
            p.fillColor = new Color(1f, 1f, 1f, 0.05f);
            p.BeginPath();
            p.MoveTo(new Vector2(r.x + r.width * 0.58f, r.y + r.height * 0.1f));
            p.LineTo(new Vector2(r.x + r.width * 0.7f, r.y + r.height * 0.1f));
            p.LineTo(new Vector2(r.x + r.width * 0.5f, r.y + r.height * 0.86f));
            p.LineTo(new Vector2(r.x + r.width * 0.42f, r.y + r.height * 0.86f));
            p.ClosePath();
            p.Fill();

            // Padding: everything outside the opening (even-odd fill of the screen rect + the opening).
            p.fillColor = new Color(0.07f, 0.075f, 0.1f, 1f);
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin - 2f, r.yMin - 2f));
            p.LineTo(new Vector2(r.xMax + 2f, r.yMin - 2f));
            p.LineTo(new Vector2(r.xMax + 2f, r.yMax + 2f));
            p.LineTo(new Vector2(r.xMin - 2f, r.yMax + 2f));
            p.ClosePath();
            Opening(p, r, 0f);
            p.Fill(FillRule.OddEven);

            // Edge of the visor: a soft lighter rim, then the stripe in the driver's colour.
            p.strokeColor = new Color(0.25f, 0.27f, 0.33f, 1f);
            p.lineWidth = 14f;
            p.BeginPath();
            Opening(p, r, 0f);
            p.Stroke();
            p.strokeColor = _stripe;
            p.lineWidth = 5f;
            p.BeginPath();
            Opening(p, r, -9f);
            p.Stroke();
        }
    }
}
