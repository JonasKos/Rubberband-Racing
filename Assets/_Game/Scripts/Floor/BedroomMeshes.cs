using UnityEngine;

namespace RubberbandRacing.Floor
{
    /// <summary>
    /// Builds the child's bedroom from a <see cref="BedroomPlan"/> (plan M6k): the plank floor, the play rug, the
    /// wallpapered walls with a window, a shadow-only ceiling, and one mesh of furniture and toys (vertex-coloured,
    /// using the props atlas for letters and drawings). Simple rounded forms, soft colours, a little gloss: toys, not
    /// realism. Pure (no scene objects), so it is EditMode-tested. Coordinates are relative to the rug's centre.
    /// </summary>
    public static partial class BedroomMeshes
    {
        public const float FloorY = -0.004f;     // planks sit under the rug, which has a little thickness
        public const float WallThickness = 0.12f;

        /// <summary>An sRGB colour as linear vertex albedo, with its smoothness.</summary>
        static Color S(float r, float g, float b, float smooth = 0.3f)
        {
            var c = new Color(r, g, b).linear;
            c.a = smooth;
            return c;
        }

        static readonly Color White = S(0.95f, 0.94f, 0.91f, 0.45f);
        static readonly Color Wood = S(0.80f, 0.62f, 0.42f, 0.35f);

        // ── Floor, rug, walls ─────────────────────────────────────────────────────────────────
        public static Mesh Floor(BedroomPlan p)
        {
            var k = new MeshKit();
            var r = p.room;
            float t = RoomTextures.PlankTile;
            k.Quad(new Vector3(r.xMin, FloorY, r.yMin), new Vector3(r.xMax, FloorY, r.yMin), new Vector3(r.xMax, FloorY, r.yMax), new Vector3(r.xMin, FloorY, r.yMax),
                new Rect(r.xMin / t, r.yMin / t, r.width / t, r.height / t), Color.white.linear.WithA(0.42f));
            return k.ToMesh("BedroomFloor");
        }

        /// <summary>The rug's top at y = 0 (the floor the band lies on), uv 0..1 over it, and its edges down to the planks.</summary>
        public static Mesh Rug(BedroomPlan p)
        {
            var k = new MeshKit();
            var r = p.Rug;
            var c = Color.white.WithA(0.08f);
            k.Quad(new Vector3(r.xMin, 0f, r.yMin), new Vector3(r.xMax, 0f, r.yMin), new Vector3(r.xMax, 0f, r.yMax), new Vector3(r.xMin, 0f, r.yMax), new Rect(0, 0, 1, 1), c);
            // Edges: the border's colour (sampled from the texture's edge).
            var e = new Rect(0.001f, 0.5f, 0.0005f, 0.0005f);
            Vector3 a0 = new Vector3(r.xMin, 0f, r.yMin), a1 = new Vector3(r.xMax, 0f, r.yMin), a2 = new Vector3(r.xMax, 0f, r.yMax), a3 = new Vector3(r.xMin, 0f, r.yMax);
            Vector3 d = Vector3.up * FloorY;
            k.Quad(a0 + d, a1 + d, a1, a0, e, c);
            k.Quad(a1 + d, a2 + d, a2, a1, e, c);
            k.Quad(a2 + d, a3 + d, a3, a2, e, c);
            k.Quad(a3 + d, a0 + d, a0, a3, e, c);
            return k.ToMesh("Rug");
        }

        /// <summary>Wallpapered walls facing into the room, with the window opening in the left wall and its reveal.</summary>
        public static Mesh Walls(BedroomPlan p)
        {
            var k = new MeshKit();
            var r = p.room;
            float h = p.wallHeight, t = RoomTextures.WallpaperTile;
            var c = Color.white.WithA(0.15f);
            // Back (+z), right (+x), front (−z): plain.
            WallRect(k, new Vector3(r.xMin, 0f, r.yMax), new Vector3(r.xMax, 0f, r.yMax), 0f, h, t, c);
            WallRect(k, new Vector3(r.xMax, 0f, r.yMax), new Vector3(r.xMax, 0f, r.yMin), 0f, h, t, c);
            WallRect(k, new Vector3(r.xMax, 0f, r.yMin), new Vector3(r.xMin, 0f, r.yMin), 0f, h, t, c);
            // Left (−x) with the window: below, above, and either side.
            Vector3 w0 = new Vector3(r.xMin, 0f, r.yMin), w1 = new Vector3(r.xMin, 0f, r.yMax);
            Vector3 z0 = new Vector3(r.xMin, 0f, p.windowZ.x), z1 = new Vector3(r.xMin, 0f, p.windowZ.y);
            WallRect(k, w0, z0, 0f, h, t, c);
            WallRect(k, z1, w1, 0f, h, t, c);
            WallRect(k, z0, z1, 0f, p.windowY.x, t, c);
            WallRect(k, z0, z1, p.windowY.y, h, t, c);
            return k.ToMesh("Walls");
        }

        // A wall from a to b (seen from the room, a on the left), between heights y0 and y1, wallpaper uv in metres.
        static void WallRect(MeshKit k, Vector3 a, Vector3 b, float y0, float y1, float tile, Color c)
        {
            float u0 = Along(a) / tile, u1 = u0 + (b - a).magnitude / tile;
            k.Quad(a + Vector3.up * y0, b + Vector3.up * y0, b + Vector3.up * y1, a + Vector3.up * y1, new Rect(u0, y0 / tile, u1 - u0, (y1 - y0) / tile), c);
        }

        static float Along(Vector3 a) => a.x + a.z; // keeps the pattern continuous enough around corners

        /// <summary>A lid over the room that only casts shadows: the sun gets in through the window, not over the walls.</summary>
        public static Mesh Ceiling(BedroomPlan p)
        {
            var k = new MeshKit();
            var r = p.room;
            float y = p.wallHeight, m = 0.5f;
            k.Quad(new Vector3(r.xMin - m, y, r.yMin - m), new Vector3(r.xMin - m, y, r.yMax + m), new Vector3(r.xMax + m, y, r.yMax + m), new Vector3(r.xMax + m, y, r.yMin - m), new Rect(0, 0, 0, 0), Color.white);
            // The walls' outsides, for the shadow (the visible walls are single quads facing in).
            float d = WallThickness;
            k.RoundedBox(new Vector3(r.xMin - d * 0.5f, y * 0.5f, (r.yMin + p.windowZ.x) * 0.5f), new Vector3(d, y, p.windowZ.x - r.yMin + 2f * d), 0f, Color.white, 1);
            k.RoundedBox(new Vector3(r.xMin - d * 0.5f, y * 0.5f, (p.windowZ.y + r.yMax) * 0.5f), new Vector3(d, y, r.yMax - p.windowZ.y + 2f * d), 0f, Color.white, 1);
            k.RoundedBox(new Vector3(r.xMin - d * 0.5f, p.windowY.x * 0.5f, p.windowZ.x * 0.5f + p.windowZ.y * 0.5f), new Vector3(d, p.windowY.x, p.windowZ.y - p.windowZ.x), 0f, Color.white, 1);
            k.RoundedBox(new Vector3(r.xMin - d * 0.5f, (p.windowY.y + y) * 0.5f, p.windowZ.x * 0.5f + p.windowZ.y * 0.5f), new Vector3(d, y - p.windowY.y, p.windowZ.y - p.windowZ.x), 0f, Color.white, 1);
            k.RoundedBox(new Vector3(r.xMax + d * 0.5f, y * 0.5f, r.center.y), new Vector3(d, y, r.height + 2f * d), 0f, Color.white, 1);
            k.RoundedBox(new Vector3(r.center.x, y * 0.5f, r.yMax + d * 0.5f), new Vector3(r.width, y, d), 0f, Color.white, 1);
            k.RoundedBox(new Vector3(r.center.x, y * 0.5f, r.yMin - d * 0.5f), new Vector3(r.width, y, d), 0f, Color.white, 1);
            return k.ToMesh("RoomShadow");
        }

        // ── Furniture and toys ────────────────────────────────────────────────────────────────
        public static Mesh Props(BedroomPlan p)
        {
            var k = new MeshKit();
            RoomTrim(k, p);
            WallDecor(k, p);
            foreach (var prop in p.props)
            {
                k.Push(new Vector3(prop.position.x, 0f, prop.position.y), Quaternion.Euler(0f, prop.yaw, 0f));
                switch (prop.kind)
                {
                    case BedroomPlan.Kind.Bed: Bed(k); break;
                    case BedroomPlan.Kind.Shelf: Shelf(k); break;
                    case BedroomPlan.Kind.ToyBox: ToyBox(k); break;
                    case BedroomPlan.Kind.Beanbag: Beanbag(k); break;
                    case BedroomPlan.Kind.BlockTower: BlockTower(k); break;
                    case BedroomPlan.Kind.Blocks: Blocks(k); break;
                    case BedroomPlan.Kind.Bear: Bear(k); break;
                    case BedroomPlan.Kind.Marshal: Marshal(k); break;
                    case BedroomPlan.Kind.Ball: Ball(k); break;
                    case BedroomPlan.Kind.ToyCar: ToyCar(k, prop.variant); break;
                    case BedroomPlan.Kind.Crayons: Crayons(k); break;
                    case BedroomPlan.Kind.TrainSet: TrainSet(k); break;
                }
                k.Pop();
            }
            return k.ToMesh("BedroomProps");
        }

        /// <summary>Skirting boards, the window frame and sill, curtains, and the drawings taped to the walls.</summary>
        static void RoomTrim(MeshKit k, BedroomPlan p)
        {
            var r = p.room;
            const float sh = 0.08f, sd = 0.016f;
            k.RoundedBox(new Vector3(r.center.x, sh * 0.5f, r.yMax - sd * 0.5f), new Vector3(r.width, sh, sd), 0.004f, White, 1);
            k.RoundedBox(new Vector3(r.center.x, sh * 0.5f, r.yMin + sd * 0.5f), new Vector3(r.width, sh, sd), 0.004f, White, 1);
            k.RoundedBox(new Vector3(r.xMax - sd * 0.5f, sh * 0.5f, r.center.y), new Vector3(sd, sh, r.height), 0.004f, White, 1);
            k.RoundedBox(new Vector3(r.xMin + sd * 0.5f, sh * 0.5f, r.center.y), new Vector3(sd, sh, r.height), 0.004f, White, 1);

            // Window: reveal, frame, mullions, sill.
            float wz0 = p.windowZ.x, wz1 = p.windowZ.y, wy0 = p.windowY.x, wy1 = p.windowY.y, d = WallThickness, x = r.xMin;
            float cz = (wz0 + wz1) * 0.5f, cy = (wy0 + wy1) * 0.5f, ww = wz1 - wz0, wh = wy1 - wy0;
            k.RoundedBox(new Vector3(x - d * 0.5f, wy0 - 0.01f, cz), new Vector3(d, 0.02f, ww), 0f, White, 1);
            k.RoundedBox(new Vector3(x - d * 0.5f, wy1 + 0.01f, cz), new Vector3(d, 0.02f, ww), 0f, White, 1);
            k.RoundedBox(new Vector3(x - d * 0.5f, cy, wz0 - 0.01f), new Vector3(d, wh, 0.02f), 0f, White, 1);
            k.RoundedBox(new Vector3(x - d * 0.5f, cy, wz1 + 0.01f), new Vector3(d, wh, 0.02f), 0f, White, 1);
            const float f = 0.05f;
            k.RoundedBox(new Vector3(x - 0.06f, wy0 + f * 0.5f, cz), new Vector3(0.05f, f, ww), 0.008f, White, 2);
            k.RoundedBox(new Vector3(x - 0.06f, wy1 - f * 0.5f, cz), new Vector3(0.05f, f, ww), 0.008f, White, 2);
            k.RoundedBox(new Vector3(x - 0.06f, cy, wz0 + f * 0.5f), new Vector3(0.05f, wh, f), 0.008f, White, 2);
            k.RoundedBox(new Vector3(x - 0.06f, cy, wz1 - f * 0.5f), new Vector3(0.05f, wh, f), 0.008f, White, 2);
            k.RoundedBox(new Vector3(x - 0.06f, cy, cz), new Vector3(0.04f, wh, 0.035f), 0.006f, White, 2);
            k.RoundedBox(new Vector3(x - 0.06f, wy0 + wh * 0.62f, cz), new Vector3(0.04f, 0.035f, ww), 0.006f, White, 2);
            k.RoundedBox(new Vector3(x + 0.05f, wy0 - 0.02f, cz), new Vector3(0.14f, 0.035f, ww + 0.16f), 0.008f, White, 2);

            // Curtains bunched at both sides, on a rod.
            var curtain = S(0.98f, 0.82f, 0.45f, 0.1f);
            k.Cylinder(new Vector3(x + 0.08f, wy1 + 0.12f, wz0 - 0.4f), new Vector3(x + 0.08f, wy1 + 0.12f, wz1 + 0.4f), 0.012f, 10, S(0.5f, 0.42f, 0.36f, 0.5f));
            for (int side = 0; side < 2; side++)
            for (int i = 0; i < 4; i++)
            {
                float z = side == 0 ? wz0 - 0.32f + i * 0.07f : wz1 + 0.11f + i * 0.07f;
                float rr = 0.045f + 0.01f * Mathf.Sin(i * 2.3f + side);
                k.Cylinder(new Vector3(x + 0.08f, 0.05f, z), new Vector3(x + 0.08f, wy1 + 0.12f, z), rr, 12, curtain);
            }

            // Drawings taped to the walls.
            foreach (var (wall, along, height, tile, tilt) in p.posters)
            {
                Vector3 n = wall == 0 ? Vector3.back : Vector3.left;
                Vector3 right = wall == 0 ? Vector3.right : Vector3.back;
                Vector3 c = wall == 0 ? new Vector3(along, height, r.yMax - 0.004f) : new Vector3(r.xMax - 0.004f, height, along);
                var rot = Quaternion.AngleAxis(tilt, n);
                k.Panel(c, n, rot * right, new Vector2(0.48f, 0.48f), RoomTextures.AtlasRect(tile), Color.white.WithA(0.1f));
                var tape = S(0.95f, 0.93f, 0.8f, 0.6f);
                Vector3 up = rot * Vector3.up;
                k.Panel(c + up * 0.24f + n * 0.001f, n, rot * right, new Vector2(0.08f, 0.03f), RoomTextures.AtlasRect(0), tape);
                k.Panel(c - up * 0.24f + n * 0.001f, n, rot * right, new Vector2(0.08f, 0.03f), RoomTextures.AtlasRect(0), tape);
            }
        }

        // Local space of a prop: +z is "away from the wall it stands against" unless said otherwise, y up from the floor.

        static void Bed(MeshKit k)
        {
            // A kid's bed: painted frame, mattress, a chunky duvet hanging over the side, a pillow and a star cushion.
            // Its head is against the back wall (+z), it is 1 m wide and 2 m long.
            var frame = S(0.97f, 0.95f, 0.9f, 0.5f);
            for (int i = 0; i < 4; i++)
                k.RoundedBox(new Vector3(i % 2 == 0 ? -0.46f : 0.46f, 0.12f, i < 2 ? -0.96f : 0.96f), new Vector3(0.07f, 0.24f, 0.07f), 0.01f, frame, 2);
            k.RoundedBox(new Vector3(0f, 0.27f, 0f), new Vector3(1.0f, 0.12f, 2.0f), 0.02f, frame, 3);
            k.RoundedBox(new Vector3(0f, 0.55f, 1.0f), new Vector3(1.04f, 1.1f, 0.06f), 0.03f, frame, 3);
            k.RoundedBox(new Vector3(0f, 0.38f, -1.0f), new Vector3(1.04f, 0.6f, 0.06f), 0.03f, frame, 3);
            k.RoundedBox(new Vector3(0f, 0.42f, 0f), new Vector3(0.94f, 0.18f, 1.92f), 0.05f, S(0.95f, 0.95f, 0.97f, 0.1f), 4);
            Quilt(k);
            k.RoundedBox(new Vector3(0f, 0.55f, 0.56f), new Vector3(1.0f, 0.06f, 0.18f), 0.03f, S(0.98f, 0.98f, 0.98f, 0.1f), 3); // sheet fold
            k.RoundedBox(new Vector3(0f, 0.6f, 0.78f), new Vector3(0.62f, 0.14f, 0.34f), 0.06f, S(0.98f, 0.86f, 0.9f, 0.1f), 5);
            StarPillow(k, new Vector3(.14f, .745f, .66f), -14f, 1f);
            BedTrim(k);
        }

        static void Shelf(MeshKit k)
        {
            // A low bookcase against the back wall (its back at +z), with books, a few toys and a globe on top.
            var paint = S(0.98f, 0.72f, 0.62f, 0.45f);
            const float w = 1.2f, h = 1.15f, d = 0.32f, t = 0.025f;
            k.RoundedBox(new Vector3(-w * 0.5f + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d), 0.006f, paint, 2);
            k.RoundedBox(new Vector3(w * 0.5f - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d), 0.006f, paint, 2);
            k.RoundedBox(new Vector3(0f, h * 0.5f, d * 0.5f - 0.005f), new Vector3(w, h, 0.01f), 0f, S(0.95f, 0.88f, 0.8f, 0.3f), 1);
            float[] shelves = { 0.04f, 0.4f, 0.77f, h - t * 0.5f };
            foreach (float y in shelves) k.RoundedBox(new Vector3(0f, y, 0f), new Vector3(w, t, d), 0.006f, paint, 2);

            var rng = new System.Random(11);
            Color[] spines = { S(0.85f, 0.3f, 0.3f), S(0.3f, 0.5f, 0.85f), S(0.95f, 0.8f, 0.3f), S(0.4f, 0.7f, 0.45f), S(0.6f, 0.45f, 0.8f), S(0.95f, 0.6f, 0.3f), S(0.3f, 0.75f, 0.8f) };
            for (int s = 0; s < 2; s++)
            {
                float x = -w * 0.5f + t + 0.01f, y = shelves[s] + t * 0.5f;
                float end = s == 0 ? 0.25f : -0.05f;
                while (x < end)
                {
                    float bw = 0.025f + 0.03f * (float)rng.NextDouble(), bh = 0.2f + 0.1f * (float)rng.NextDouble();
                    var spine = spines[rng.Next(spines.Length)];
                    k.RoundedBox(new Vector3(x + bw * 0.5f, y + bh * 0.5f, -0.02f), new Vector3(bw, bh, 0.2f), 0.003f, spine, 2);
                    BookDetails(k, x + bw * .5f, y, bw, bh);
                    x += bw + 0.002f;
                }
                // A leaning book at the end of the row.
                k.Push(new Vector3(x + 0.07f, y, -0.02f), Quaternion.Euler(0f, 0f, 25f));
                k.RoundedBox(new Vector3(0f, 0.12f, 0f), new Vector3(0.03f, 0.24f, 0.2f), 0.003f, spines[rng.Next(spines.Length)], 1);
                k.Pop();
            }
            // Toys on the shelves.
            k.Push(new Vector3(0.38f, shelves[0] + t * 0.5f, -0.03f), Quaternion.Euler(0f, 40f, 0f));
            ToyCar(k, 2);
            k.Pop();
            k.Push(new Vector3(0.32f, shelves[1] + t * 0.5f, -0.02f), Quaternion.Euler(0f, -20f, 0f));
            BlockStack(k, 3, 7);
            k.Pop();
            PrizeShelf(k, shelves[2] + t * .5f, h);
            // A globe on top.
            float top = h;
            k.Cylinder(new Vector3(-0.3f, top, -0.02f), new Vector3(-0.3f, top + 0.02f, -0.02f), 0.07f, 16, S(0.3f, 0.3f, 0.35f, 0.5f));
            k.Cylinder(new Vector3(-0.3f, top + 0.02f, -0.02f), new Vector3(-0.3f, top + 0.1f, -0.02f), 0.008f, 8, S(0.3f, 0.3f, 0.35f, 0.5f));
            k.BandedSphere(new Vector3(-0.3f, top + 0.21f, -0.02f), 0.13f, dir =>
            {
                float land = Mathf.PerlinNoise(dir.x * 2.2f + 5f, dir.z * 2.2f + dir.y * 1.7f);
                return land > 0.55f ? S(0.45f, 0.72f, 0.4f, 0.6f) : S(0.35f, 0.6f, 0.9f, 0.6f);
            }, 24, 12);
        }

        static void ToyBox(MeshKit k)
        {
            // A wooden toy box with its lid propped open and toys peeking out.
            var paint = S(0.45f, 0.72f, 0.62f, 0.45f);
            k.RoundedBox(new Vector3(0f, 0.22f, 0f), new Vector3(0.7f, 0.42f, 0.44f), 0.025f, paint, 3);
            k.RoundedBox(new Vector3(0f, 0.43f, 0f), new Vector3(0.64f, 0.02f, 0.38f), 0f, S(0.2f, 0.3f, 0.28f, 0.1f), 1);
            ChestTrim(k);
            k.Push(new Vector3(0f, 0.44f, 0.22f), Quaternion.Euler(94f, 0f, 0f));
            k.RoundedBox(new Vector3(0f, 0.015f, -0.23f), new Vector3(0.72f, 0.03f, 0.46f), 0.012f, paint, 3);
            k.RoundedBox(new Vector3(0, -.002f, -.23f), new Vector3(.64f, .01f, .38f), .003f, Wood, 2);
            k.Pop();
            k.Sphere(new Vector3(-0.15f, 0.44f, 0.02f), Vector3.one * 0.14f, S(0.98f, 0.82f, 0.3f, 0.5f), 5);
            k.Push(new Vector3(0.12f, 0.42f, -0.03f), Quaternion.Euler(30f, 20f, 10f));
            BlockStack(k, 1, 4);
            k.Pop();
            k.Push(new Vector3(0.2f, 0.44f, 0.08f), Quaternion.Euler(-35f, 0f, 15f));
            k.Cylinder(Vector3.zero, new Vector3(0f, 0.2f, 0f), 0.012f, 8, S(0.85f, 0.3f, 0.3f, 0.5f)); // a toy sword's handle
            k.Pop();
        }

        // ── Toys ──────────────────────────────────────────────────────────────────────────────
        const float BlockSize = 0.05f;
        static readonly Color[] BlockPaint =
        {
            new Color(0.92f, 0.35f, 0.32f), new Color(0.35f, 0.58f, 0.92f), new Color(0.98f, 0.8f, 0.3f),
            new Color(0.42f, 0.75f, 0.45f), new Color(0.98f, 0.6f, 0.3f), new Color(0.98f, 0.94f, 0.85f),
        };

        internal static void Block(MeshKit k, Vector3 bottomCentre, float yaw, int seed)
        {
            var paint = BlockPaint[seed % BlockPaint.Length];
            k.Push(bottomCentre, Quaternion.Euler(0f, yaw, 0f));
            k.RoundedBox(new Vector3(0f, BlockSize * 0.5f, 0f), Vector3.one * BlockSize, 0.004f, S(paint.r, paint.g, paint.b, 0.45f), 3,
                face => face == 2 || face == 3 ? (Rect?)null : RoomTextures.AtlasRect(RoomTextures.LetterTile(seed + face)));
            k.Pop();
        }

        internal static void BlockStack(MeshKit k, int count, int seed)
        {
            for (int i = 0; i < count; i++) Block(k, new Vector3(0f, i * BlockSize, 0f), (i * 37 + seed * 11) % 30 - 15, seed + i);
        }

        internal static void BlockTower(MeshKit k)
        {
            BlockStack(k, 4, 1);
            Block(k, new Vector3(0.065f, 0f, 0.01f), 20f, 5);
        }

        static void Blocks(MeshKit k)
        {
            var rng = new System.Random(5);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.9f, d = 0.04f + 0.13f * (float)rng.NextDouble();
                Block(k, new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d), rng.Next(90), i + 2);
            }
            // One block knocked over onto its edge, resting on another.
            k.Push(new Vector3(0.12f, 0f, -0.1f), Quaternion.identity);
            Block(k, Vector3.zero, 10f, 9);
            k.Push(new Vector3(0.035f, BlockSize, 0f), Quaternion.Euler(0f, 0f, -28f));
            Block(k, Vector3.zero, 0f, 3);
            k.Pop();
            k.Pop();
        }

        // A second, larger teddy starts the race from behind the mountains on the mat.
        static void Marshal(MeshKit k)
        {
            k.Push(Vector3.zero, Quaternion.identity, Vector3.one * 1.38f);
            Bear(k);
            k.Pop();
            var navy = S(.12f, .12f, .25f);
            var yellow = S(1f, .67f, .12f);
            var foot = new Vector3(.128f, .015f, .087f);
            var top = foot + new Vector3(.076f, .47f, 0);
            k.Cylinder(foot, top, .006f, 8, Wood);
            k.Sphere(top, Vector3.one * .025f, yellow);
            Vector3 Flag(int u, int v) => top + new Vector3(.024f * u - .004f * v, -.024f * v - .015f + .009f * Mathf.Sin(u), .014f * Mathf.Sin(u * 1.24f));
            for (int i = 0; i < 6; i++)
            for (int j = 0; j < 4; j++)
            {
                var c = (i + j) % 2 == 0 ? navy : White;
                var uv = new Rect(MeshKit.WhiteUv, Vector2.zero);
                var a = Flag(i, j);
                var b = Flag(i + 1, j);
                var d = Flag(i, j + 1);
                var e = Flag(i + 1, j + 1);
                k.Quad(a, b, e, d, uv, c);
                k.Quad(d, e, b, a, uv, c);
            }
        }

        internal static void Bear(MeshKit k)
        {
            // A sitting teddy facing +z, about 30 cm tall.
            var fur = S(0.72f, 0.5f, 0.32f, 0.05f);
            var light = S(0.9f, 0.76f, 0.58f, 0.05f);
            var dark = S(0.1f, 0.08f, 0.07f, 0.8f);
            k.Sphere(new Vector3(0f, 0.1f, 0f), new Vector3(0.17f, 0.19f, 0.14f), fur, 6);                   // body
            k.Sphere(new Vector3(0f, 0.1f, 0.045f), new Vector3(0.11f, 0.12f, 0.06f), light, 5);              // belly
            k.Sphere(new Vector3(0f, 0.25f, 0.01f), new Vector3(0.15f, 0.14f, 0.13f), fur, 6);                // head
            k.Sphere(new Vector3(0f, 0.235f, 0.07f), new Vector3(0.065f, 0.05f, 0.05f), light, 5);           // muzzle
            k.Sphere(new Vector3(0f, 0.25f, 0.093f), new Vector3(0.022f, 0.016f, 0.014f), dark, 4);          // nose
            k.Sphere(new Vector3(-0.032f, 0.275f, 0.064f), Vector3.one * 0.016f, dark, 4);                  // eyes
            k.Sphere(new Vector3(0.032f, 0.275f, 0.064f), Vector3.one * 0.016f, dark, 4);
            for (int s = -1; s <= 1; s += 2)
            {
                k.Sphere(new Vector3(s * 0.058f, 0.31f, 0f), new Vector3(0.05f, 0.05f, 0.03f), fur, 4);     // ears
                k.Sphere(new Vector3(s * 0.058f, 0.31f, 0.008f), new Vector3(0.03f, 0.03f, 0.02f), light, 4);
                k.Push(new Vector3(s * 0.085f, 0.14f, 0.02f), Quaternion.Euler(30f, 0f, s * 25f));
                k.Sphere(new Vector3(0f, -0.04f, 0f), new Vector3(0.05f, 0.11f, 0.05f), fur, 5);           // arms
                k.Pop();
                k.Sphere(new Vector3(s * 0.05f, 0.03f, 0.07f), new Vector3(0.06f, 0.055f, 0.12f), fur, 5); // legs
                k.Sphere(new Vector3(s * 0.05f, 0.035f, 0.13f), new Vector3(0.05f, 0.05f, 0.015f), light, 4); // paw pads
            }
            k.Sphere(new Vector3(-0.025f, 0.195f, 0.055f), new Vector3(0.045f, 0.03f, 0.02f), S(0.9f, 0.25f, 0.3f, 0.4f), 4); // bow
            k.Sphere(new Vector3(0.025f, 0.195f, 0.055f), new Vector3(0.045f, 0.03f, 0.02f), S(0.9f, 0.25f, 0.3f, 0.4f), 4);
            k.Sphere(new Vector3(0, .195f, .066f), new Vector3(.022f, .023f, .019f), S(.75f, .105f, .16f), 5);
            var thread = S(.255f, .133f, .079f, .1f);
            k.Cylinder(new Vector3(0, .245f, .094f), new Vector3(0, .232f, .095f), .0013f, 6, thread);
            for (int side = -1; side <= 1; side += 2)
            {
                // Embroidered smile and three felt pads per paw.
                k.Cylinder(new Vector3(0, .232f, .095f), new Vector3(.009f * side, .226f, .093f), .0014f, 6, thread);
                k.Cylinder(new Vector3(.009f * side, .226f, .093f), new Vector3(.017f * side, .231f, .091f), .0014f, 6, thread);
                k.Sphere(new Vector3(.032f * side - .0024f, .277f, .071f), Vector3.one * .004f, S(1, .99f, .91f), 3);
                for (int j = -1; j <= 1; j++)
                    k.Sphere(new Vector3(.05f * side + .011f * j, .047f - j*j*.002f, .136f), new Vector3(.008f, .009f, .005f), fur, 3);
            }
        }

        internal static void Ball(MeshKit k)
        {
            // A beach ball: six coloured gores and white caps.
            Color[] gores = { S(0.92f, 0.3f, 0.3f, 0.7f), S(0.98f, 0.95f, 0.92f, 0.7f), S(0.3f, 0.55f, 0.92f, 0.7f), S(0.98f, 0.95f, 0.92f, 0.7f), S(0.98f, 0.8f, 0.25f, 0.7f), S(0.98f, 0.95f, 0.92f, 0.7f) };
            k.Push(new Vector3(0f, 0.09f, 0f), Quaternion.Euler(25f, 30f, 10f));
            k.BandedSphere(Vector3.zero, 0.09f, d =>
            {
                if (Mathf.Abs(d.y) > 0.93f) return S(0.98f, 0.95f, 0.92f, 0.7f);
                float a = Mathf.Atan2(d.z, d.x) / (Mathf.PI * 2f) + 0.5f;
                return gores[Mathf.Min(5, (int)(a * 6f))];
            }, 36, 18);
            k.Pop();
        }

        static readonly Color[] CarPaint = { new Color(0.2f, 0.5f, 0.9f), new Color(0.95f, 0.75f, 0.2f), new Color(0.4f, 0.75f, 0.4f) };

        internal static void ToyCar(MeshKit k, int variant)
        {
            // A chunky toy car, ~12 cm long, nose towards +z.
            var p = CarPaint[variant % CarPaint.Length];
            var paint = S(p.r, p.g, p.b, 0.75f);
            k.RoundedBox(new Vector3(0f, 0.026f, 0f), new Vector3(0.062f, 0.03f, 0.12f), 0.01f, paint, 4);
            k.RoundedBox(new Vector3(0f, 0.05f, -0.012f), new Vector3(0.052f, 0.026f, 0.058f), 0.012f, S(0.25f, 0.35f, 0.45f, 0.9f), 4);
            k.RoundedBox(new Vector3(0f, 0.064f, -0.012f), new Vector3(0.048f, 0.004f, 0.05f), 0.002f, paint, 2);
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -0.033f : 0.033f, z = i < 2 ? -0.038f : 0.038f;
                k.Cylinder(new Vector3(x - 0.007f, 0.015f, z), new Vector3(x + 0.007f, 0.015f, z), 0.015f, 14, S(0.12f, 0.12f, 0.13f, 0.3f));
                float o = x < 0f ? -0.0075f : 0.0075f;
                k.Cylinder(new Vector3(x + o * 1.11f, .015f, z), new Vector3(x + o * 1.32f, .015f, z), .0039f, 14, paint);
                k.Cylinder(new Vector3(x + o, 0.015f, z), new Vector3(x + o * 1.15f, 0.015f, z), 0.007f, 10, S(0.85f, 0.85f, 0.88f, 0.8f));
            }
            // Painted window posts, rub rails and the twin stripes on the little racer's bonnet.
            var trim = S(.105f, .132f, .18f, .39f);
            var chrome = S(.85f, .87f, .9f, .78f);
            k.RoundedBox(new Vector3(0, .0195f, .059f), new Vector3(.052f, .005f, .006f), .002f, chrome, 3);
            k.RoundedBox(new Vector3(0, .03f, .0603f), new Vector3(.019f, .008f, .002f), .001f, trim, 2);
            for (int side = -1; side <= 1; side += 2)
            {
                k.RoundedBox(new Vector3(side * .0255f, .051f, -.014f), new Vector3(.003f, .025f, .004f), .001f, paint, 2);
                k.RoundedBox(new Vector3(side * .031f, .028f, 0), new Vector3(.001f, .004f, .097f), .0004f, trim, 2);
                k.RoundedBox(new Vector3(side * .021f, .03f, -.059f), new Vector3(.011f, .008f, .004f), .001f, S(.9f,.09f,.05f,.65f), 3);
                k.RoundedBox(new Vector3(side * .005f, .041f, .033f), new Vector3(.007f, .0007f, .036f), .0003f, trim, 2);
                k.RoundedBox(new Vector3(side * .005f, .066f, -.012f), new Vector3(.007f, .0007f, .045f), .0003f, trim, 2);
            }
            k.Sphere(new Vector3(-0.02f, 0.03f, 0.06f), new Vector3(0.014f, 0.01f, 0.004f), S(1f, 0.95f, 0.7f, 0.9f), 3);
            k.Sphere(new Vector3(0.02f, 0.03f, 0.06f), new Vector3(0.014f, 0.01f, 0.004f), S(1f, 0.95f, 0.7f, 0.9f), 3);
        }

        static void Crayons(MeshKit k)
        {
            // A crayon box, crayons scattered next to a drawing in progress.
            k.Panel(new Vector3(0.02f, 0.0015f, 0f), Vector3.up, new Vector3(1f, 0f, 0.15f), new Vector2(0.3f, 0.3f), RoomTextures.AtlasRect(RoomTextures.PosterCar), Color.white.WithA(0.1f));
            k.RoundedBox(new Vector3(-0.17f, 0.012f, 0.1f), new Vector3(0.1f, 0.024f, 0.07f), 0.004f, S(0.98f, 0.82f, 0.25f, 0.4f), 2);
            Color[] cols = { new Color(0.9f, 0.25f, 0.25f), new Color(0.3f, 0.5f, 0.9f), new Color(0.35f, 0.75f, 0.35f), new Color(0.98f, 0.6f, 0.2f), new Color(0.65f, 0.35f, 0.85f), new Color(0.98f, 0.85f, 0.25f) };
            var rng = new System.Random(9);
            for (int i = 0; i < cols.Length; i++)
            {
                bool inBox = i < 2;
                Vector3 pos = inBox ? new Vector3(-0.19f + i * 0.02f, 0.03f, 0.1f) : new Vector3(-0.1f + i * 0.06f + 0.03f * (float)rng.NextDouble(), 0.0045f, -0.18f + 0.06f * (float)rng.NextDouble());
                var rot = inBox ? Quaternion.Euler(0f, 90f, 20f) : Quaternion.Euler(0f, rng.Next(180), 0f);
                k.Push(pos, rot);
                var c = cols[i];
                k.Cylinder(new Vector3(0f, 0f, -0.04f), new Vector3(0f, 0f, 0.035f), 0.0045f, 6, S(c.r, c.g, c.b, 0.35f));
                k.Cylinder(new Vector3(0f, 0f, -0.03f), new Vector3(0f, 0f, 0.02f), 0.0048f, 6, S(c.r * 0.8f, c.g * 0.8f, c.b * 0.8f, 0.2f), false); // paper wrap
                k.Cylinder(new Vector3(0f, 0f, 0.035f), new Vector3(0f, 0f, 0.047f), 0.0045f, 6, S(c.r, c.g, c.b, 0.35f), true, 0.0012f);
                k.Pop();
            }
        }

        static void TrainSet(MeshKit k)
        {
            MountainStation(k);
            // An oval of wooden track with a little train on it.
            var wood = S(0.88f, 0.72f, 0.5f, 0.3f);
            var groove = S(0.62f, 0.48f, 0.32f, 0.2f);
            const float ax = 0.42f, az = 0.3f, tw = 0.04f, th = 0.011f;
            const int n = 48;
            for (int i = 0; i < n; i++)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * ax, 0f, Mathf.Sin(a0) * az), p1 = new Vector3(Mathf.Cos(a1) * ax, 0f, Mathf.Sin(a1) * az);
                Vector3 mid = (p0 + p1) * 0.5f, dir = p1 - p0;
                k.Push(mid, Quaternion.LookRotation(dir, Vector3.up));
                k.RoundedBox(new Vector3(0f, th * 0.5f, 0f), new Vector3(tw, th, dir.magnitude + 0.002f), 0.001f, i % 6 == 0 ? wood * 0.92f : wood, 1);
                k.RoundedBox(new Vector3(-0.011f, th + 0.0005f, 0f), new Vector3(0.006f, 0.001f, dir.magnitude + 0.002f), 0f, groove, 1);
                k.RoundedBox(new Vector3(0.011f, th + 0.0005f, 0f), new Vector3(0.006f, 0.001f, dir.magnitude + 0.002f), 0f, groove, 1);
                k.Pop();
            }
            // Engine and two wagons along the front straight-ish part.
            float[] at = { -1.2f, -1.55f, -1.88f };
            for (int c = 0; c < 3; c++)
            {
                float a = at[c];
                Vector3 pos = new Vector3(Mathf.Cos(a) * ax, th, Mathf.Sin(a) * az);
                Vector3 tan = new Vector3(-Mathf.Sin(a) * ax, 0f, Mathf.Cos(a) * az);
                k.Push(pos, Quaternion.LookRotation(-tan, Vector3.up));
                TrainCar(k, c);
                k.Pop();
            }
        }

        internal static void TrainCar(MeshKit k, int index)
        {
            Color[] paint = { S(0.9f, 0.28f, 0.25f, 0.6f), S(0.3f, 0.55f, 0.9f, 0.6f), S(0.4f, 0.75f, 0.42f, 0.6f) };
            var black = S(0.15f, 0.15f, 0.17f, 0.4f);
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -0.02f : 0.02f, z = i < 2 ? -0.025f : 0.025f;
                k.Cylinder(new Vector3(x - 0.004f, 0.011f, z), new Vector3(x + 0.004f, 0.011f, z), 0.011f, 12, black);
            }
            k.RoundedBox(new Vector3(0f, 0.022f, 0f), new Vector3(0.042f, 0.014f, 0.085f), 0.004f, paint[index], 2);
            if (index == 0)
            {
                k.Cylinder(new Vector3(0f, 0.045f, 0.04f), new Vector3(0f, 0.045f, -0.005f), 0.019f, 16, paint[0]);  // boiler
                k.RoundedBox(new Vector3(0f, 0.052f, -0.025f), new Vector3(0.042f, 0.05f, 0.032f), 0.005f, S(0.98f, 0.8f, 0.3f, 0.6f), 2); // cab
                k.RoundedBox(new Vector3(0f, 0.08f, -0.025f), new Vector3(0.05f, 0.006f, 0.04f), 0.002f, black, 1);
                k.Cylinder(new Vector3(0f, 0.06f, 0.028f), new Vector3(0f, 0.078f, 0.028f), 0.006f, 10, black, true, 0.009f); // chimney
                // Painted window surrounds, brass hub caps and coupling rods.
                var brass = S(.995f, .715f, .25f, .58f);
                var glass = S(.135f, .265f, .32f, .74f);
                for (int side = -1; side <= 1; side += 2)
                {
                    k.RoundedBox(new Vector3(.021f * side, .058f, -.025f), new Vector3(.002f, .02f, .019f), .001f, glass, 3);
                    k.Cylinder(new Vector3(.024f * side, .011f, -.025f), new Vector3(.027f * side, .011f, -.025f), .006f, 16, brass);
                    k.Cylinder(new Vector3(.024f * side, .011f, .025f), new Vector3(.027f * side, .011f, .025f), .006f, 16, brass);
                    k.RoundedBox(new Vector3(.027f * side, .011f, 0), new Vector3(.0018f, .003f, .053f), .0008f, S(.61f, .66f, .66f), 2);
                }
                k.Cylinder(new Vector3(0, .045f, .039f), new Vector3(0, .045f, .043f), .0165f, 24, black);
                k.Cylinder(new Vector3(0, .045f, .043f), new Vector3(0, .045f, .045f), .0075f, 20, brass);
                k.Cylinder(new Vector3(0, .073f, .028f), new Vector3(0, .076f, .028f), .0095f, 16, brass);
            }
            else if (index == 1)
            {
                // Half-size blocks as cargo.
                k.Push(new Vector3(0f, 0.029f, 0f), Quaternion.identity, Vector3.one * 0.5f);
                for (int b = 0; b < 3; b++) Block(k, new Vector3(0f, 0f, -0.056f + b * 0.056f), b * 13f, b + 4);
                k.Pop();
            }
            else
            {
                k.RoundedBox(new Vector3(0f, 0.042f, 0f), new Vector3(0.036f, 0.028f, 0.07f), 0.006f, S(0.98f, 0.94f, 0.85f, 0.4f), 2);
            }
        }

        static Color WithA(this Color c, float a) { c.a = a; return c; }
    }
}
