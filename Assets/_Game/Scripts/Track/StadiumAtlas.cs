using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Layout of the trackside dressing's texture atlas (plan M6i), shared by the meshes (UVs) and the art builder that
    /// paints it. 1024² in eight rows of 128 px: row 0 holds square tiles (plain white, a chevron, a checker, a lamp
    /// grid, a round lens), rows 1–2 the sector arch labels, rows 3–7 banners of made-up brands (8:1). Everything else in the
    /// dressing samples the white tile and takes its colour from the vertex colours.
    /// </summary>
    public static class StadiumAtlas
    {
        public const int Size = 1024, Row = 128;
        public const int BrandCount = 5;

        /// <summary>Made-up sponsors (no real brands, plan 13), all about stretching, snapping and flinging.</summary>
        public static readonly string[] Brands = { "SNAPFIZZ", "LOOPWAY TYRES", "RUBBERBAND", "RUBBO OIL", "FLINGO" };

        /// <summary>Banner background and text colours of each brand (gamma).</summary>
        public static readonly Color[] BrandBack =
        {
            new Color(0.035f, 0.165f, 0.204f), new Color(0.08f, 0.09f, 0.12f), new Color(0.99f, 0.80f, 0.10f),
            new Color(0.048f, 0.074f, 0.12f), new Color(0.98f, 0.97f, 0.94f),
        };
        public static readonly Color[] BrandText =
        {
            new Color(0.99f, 0.97f, 0.92f), new Color(0.99f, 0.80f, 0.10f), new Color(0.10f, 0.10f, 0.12f),
            new Color(0.99f, 0.97f, 0.92f), new Color(0.90f, 0.28f, 0.10f),
        };

        /// <summary>Pixel rect (x, y from the bottom, w, h) of a square tile in row 0: 0 white, 1 chevron, 2 checker, 3 lamp grid, 4 round lens.</summary>
        public static RectInt TilePx(int k) => new RectInt(k * Row, Size - Row, Row, Row);
        public static RectInt RowPx(int row) => new RectInt(0, Size - (row + 1) * Row, Size, Row);
        public static RectInt SectorPx(int sector) => RowPx(sector);                 // sector 1 or 2
        public static RectInt BrandPx(int brand) => RowPx(3 + ((brand % BrandCount) + BrandCount) % BrandCount);

        /// <summary>UV rect of a pixel rect, inset by a few pixels so mipmaps don't bleed in from the neighbours.</summary>
        public static Rect Uv(RectInt px, float inset = 3f) => new Rect(
            (px.x + inset) / Size, (px.y + inset) / Size, (px.width - 2f * inset) / Size, (px.height - 2f * inset) / Size);

        public static Rect White => Uv(TilePx(0), 24f);
        public static Rect Chevron => Uv(TilePx(1));
        public static Rect Checker => Uv(TilePx(2));
        public static Rect Lamps => Uv(TilePx(3));
        public static Rect Lens => Uv(TilePx(4));
        public static Rect Sector(int sector) => Uv(SectorPx(sector));
        public static Rect Brand(int brand) => Uv(BrandPx(brand));

        /// <summary>The point every untextured part samples (inside the white tile).</summary>
        public static Vector2 WhiteUv => White.center;
    }
}
