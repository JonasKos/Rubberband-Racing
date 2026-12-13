using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>A two-line toy-box label with a slanted checkered ribbon behind the type.</summary>
    sealed class RacingTitle : VisualElement
    {
        public RacingTitle()
        {
            AddToClassList("racing-title");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += DrawRibbon;
            Word("Rubberband", "brand");
            Word("RACING", "racing");
        }

        void Word(string word, string style)
        {
            var label = new Label(word) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(style);
            Add(label);
        }

        void DrawRibbon(MeshGenerationContext context)
        {
            var r = contentRect;
            if (r.width < 1f || r.height < 1f) return;
            var p = context.painter2D;
            Vector2 Map(float x, float y) => new(r.x + (x - y * 0.22f) * r.width / 440f, r.y + y * r.height / 144f);
            void Stripe(float x, float y, float w, float h, Color color)
            {
                p.fillColor = color;
                p.BeginPath();
                p.MoveTo(Map(x, y));
                p.LineTo(Map(x + w, y));
                p.LineTo(Map(x + w, y + h));
                p.LineTo(Map(x, y + h));
                p.ClosePath();
                p.Fill();
            }
            Color orange = new Color32(255, 95, 50, 255);
            Color honey = new Color32(255, 198, 63, 255);
            Color paper = new Color32(255, 248, 234, 255);
            Stripe(44, 77, 84, 9, orange);
            Stripe(22, 94, 105, 9, honey);
            Stripe(55, 111, 67, 9, paper);
            for (int col = 0; col < 5; col++)
                for (int row = 0; row < 3; row++)
                    if ((col + row) % 2 == 0)
                        Stripe(363 + 15 * col, 76 + 15 * row, 15, 15, paper);
        }
    }
}
