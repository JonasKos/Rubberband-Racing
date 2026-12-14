using System;
using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>
    /// The race car's meshes (plan M6j), generated in code: an original, chunky arcade open-wheeler. Pure (no scene
    /// access), so it is EditMode-tested. Car space matches <see cref="CarController"/>: the root at ground level halfway
    /// along the wheelbase, +z forward, wheels at x = ±trackWidth / 2 and z = ±wheelbase / 2.
    /// Vertex data follows <c>RubberbandRacing/CarPaint</c>: colour = albedo + smoothness, uv0 = decal texture,
    /// uv1 = primary weight, accent weight, metallic and surface kind. The kind IDs match CarPaint.shader.
    /// Two detail levels: 0 (close) and 1 (far: fewer segments, no spokes or suspension).
    /// </summary>
    public static class CarModelMeshes
    {
        // ---------------------------------------------------------------- dimensions shared with CarModel / effects
        public const float WheelRadius = 0.33f, FrontTyreWidth = 0.30f, RearTyreWidth = 0.38f, RimRadius = 0.21f;
        /// <summary>Exhaust exit (flame pops) in car space.</summary>
        public static readonly Vector3 ExhaustExit = new Vector3(0f, 0.47f, -2.53f);
        /// <summary>Rear wing tips (speed trails) in car space; mirror x for the other side.</summary>
        public static readonly Vector3 RearWingTip = new Vector3(0.54f, 0.99f, -2.68f);
        /// <summary>Front and rear suspension mounts on the body (upper, lower) for the right side; mirror for the left.</summary>
        public static readonly Vector3 FrontUpperMount = new Vector3(0.20f, 0.40f, 1.8f), FrontLowerMount = new Vector3(0.19f, 0.19f, 1.8f);
        public static readonly Vector3 RearUpperMount = new Vector3(0.16f, 0.44f, -1.8f), RearLowerMount = new Vector3(0.16f, 0.17f, -1.8f);
        /// <summary>The bottom of the floor plank, where it sparks on kerbs and in compressions.</summary>
        public const float PlankY = 0.05f;

        // ---------------------------------------------------------------- decal texture layout (CarDecals draws it)
        /// <summary>Number in a white roundel (nose).</summary>
        public static readonly Rect RoundelUv = new Rect(0f, 0.5f, 0.5f, 0.5f);
        /// <summary>Plain number with an outline (sidepods, engine fin).</summary>
        public static readonly Rect NumberUv = new Rect(0.5f, 0.5f, 0.5f, 0.5f);
        /// <summary>Driver name with an outline, 8:1 (rear wing).</summary>
        public static readonly Rect NameUv = new Rect(0f, 0.25f, 1f, 0.125f);
        /// <summary>Plain parts sample this transparent corner of the decal texture.</summary>
        public static readonly Vector2 NoDecalUv = new Vector2(1f / 512f, 1f / 512f);

        /// <summary>How a surface is painted (see the class summary).</summary>
        public struct Finish
        {
            public Color albedo;        // gamma
            public float smoothness, primary, accent, metallic, kind;

            public Finish(Color albedo, float smoothness, float primary = 0f, float accent = 0f, float metallic = 0f, float kind = 0f)
            {
                this.albedo = albedo; this.smoothness = smoothness; this.primary = primary; this.accent = accent;
                this.metallic = metallic; this.kind = kind;
            }
        }

        public static readonly Finish Paint = new Finish(Color.white, 0.9f, primary: 1f);
        public static readonly Finish Accent = new Finish(Color.white, 0.9f, accent: 1f);
        public static readonly Finish Carbon = new Finish(new Color(0.13f, 0.13f, 0.145f), 0.66f, kind: 8f);
        public static readonly Finish Black = new Finish(new Color(0.02f, 0.02f, 0.025f), 0.3f);
        public static readonly Finish Rubber = new Finish(new Color(0.16f, 0.16f, 0.165f), 0.37f, kind: 7f);
        static readonly Finish TailDisplay = new Finish(new Color(0.02f, 0.03f, 0.04f), 0.18f, kind: 6f);
        public static readonly Finish RimMetal = new Finish(new Color(0.72f, 0.72f, 0.74f), 0.78f, metallic: 1f);
        public static readonly Finish Chrome = new Finish(new Color(0.75f, 0.72f, 0.68f), 0.85f, metallic: 1f);
        public static readonly Finish Disc = new Finish(new Color(0.28f, 0.27f, 0.27f), 0.45f, metallic: 0.6f, kind: 1f);
        public static readonly Finish RearLight = new Finish(new Color(0.35f, 0.03f, 0.03f), 0.9f, kind: 2f);
        /// <summary>Coil springs (M6m round 9): bright yellow, so the rear suspension reads from the chase cam.</summary>
        public static readonly Finish Spring = new Finish(new Color(0.95f, 0.74f, 0.1f), 0.6f, metallic: 0.3f);
        /// <summary>Where the rear pushrods meet the rockers on the gearbox (right side; mirror x).</summary>
        public static readonly Vector3 RearPushrodMount = new Vector3(0.14f, 0.44f, -2.15f);
        /// <summary>Where the front pushrods enter the chassis (right side; mirror x).</summary>
        public static readonly Vector3 FrontPushrodMount = new Vector3(0.14f, 0.47f, 1.62f);
        /// <summary>Painted per pixel by the shader (two-tone, stripe, cockpit; see CarPaint's BodyLivery).</summary>
        public static readonly Finish BodyLivery = new Finish(Color.white, 0.9f, kind: 4f);
        public static readonly Finish HelmetLivery = new Finish(Color.white, 0.92f, kind: 5f);
        static readonly Finish DecalFinish = new Finish(Color.white, 0.9f, kind: 3f);

        static readonly Dictionary<int, Mesh> Cache = new Dictionary<int, Mesh>();

        static Mesh Cached(int key, Func<Mesh> make)
        {
            if (Cache.TryGetValue(key, out var m) && m) return m;
            return Cache[key] = make();
        }

        /// <summary>Body, wings, floor, driver, halo and decals.</summary>
        public static Mesh Body(int lod) => Cached(10 + lod, () => BuildBody(lod));
        /// <summary>A wheel around the X axis with its outer face towards +x (mirror it for the left side).</summary>
        public static Mesh Wheel(bool front, int lod) => Cached(20 + lod * 2 + (front ? 0 : 1), () => BuildWheel(front, lod));
        /// <summary>A unit suspension rod from z = 0 to z = 1 (scale z to its length).</summary>
        public static Mesh Rod() => Cached(30, BuildRod);

        // ================================================================ body
        struct Section
        {
            public float z, cx, hw, yb, yt, n;
            public Section(float z, float cx, float hw, float yb, float yt, float n) { this.z = z; this.cx = cx; this.hw = hw; this.yb = yb; this.yt = yt; this.n = n; }
        }

        static Mesh BuildBody(int lod)
        {
            var b = new Builder();
            int seg = lod == 0 ? 28 : 12;

            // ---- tub: nose, cockpit, airbox and engine cover in one loft
            var tub = new[]
            {
                new Section(3.02f, 0f, 0.06f, 0.17f, 0.27f, 2.5f),
                new Section(2.85f, 0f, 0.12f, 0.15f, 0.33f, 3f),
                new Section(2.55f, 0f, 0.17f, 0.14f, 0.39f, 3.2f),
                new Section(2.15f, 0f, 0.22f, 0.13f, 0.46f, 3.5f),
                new Section(1.70f, 0f, 0.27f, 0.12f, 0.52f, 3.5f),
                new Section(1.25f, 0f, 0.31f, 0.10f, 0.57f, 3.5f),
                new Section(0.95f, 0f, 0.35f, 0.09f, 0.60f, 3.5f),
                new Section(0.70f, 0f, 0.37f, 0.09f, 0.57f, 3.5f),
                new Section(0.40f, 0f, 0.38f, 0.09f, 0.53f, 3.5f),
                new Section(0.15f, 0f, 0.37f, 0.09f, 0.56f, 3.5f),
                new Section(0.02f, 0f, 0.33f, 0.09f, 0.86f, 3f),
                new Section(-0.20f, 0f, 0.30f, 0.09f, 0.95f, 3f),
                new Section(-0.55f, 0f, 0.325f, 0.09f, 0.92f, 3f),
                new Section(-1.00f, 0f, 0.31f, 0.10f, 0.80f, 3f),
                new Section(-1.50f, 0f, 0.263f, 0.11f, 0.66f, 3f),
                // M6m round 9: the cover ends ahead of the gearbox, so the rear suspension on it is exposed.
                new Section(-1.85f, 0f, 0.18f, 0.13f, 0.56f, 3f),
                new Section(-2.02f, 0f, 0.15f, 0.15f, 0.50f, 3f),
                new Section(-2.08f, 0f, 0.12f, 0.18f, 0.45f, 3f),
            };
            b.Loft(tub, seg, (p, n) => BodyLivery, Accent, Carbon);

            // ---- sidepods (coke-bottle taper towards the rear), intakes dark
            for (int side = -1; side <= 1; side += 2)
            {
                float s = side;
                var pod = new[]
                {
                    new Section(1.05f, 0.52f * s, 0.20f, 0.12f, 0.44f, 4f),
                    new Section(0.90f, 0.53f * s, 0.22f, 0.10f, 0.48f, 4f),
                    new Section(0.40f, 0.52f * s, 0.22f, 0.10f, 0.46f, 4f),
                    new Section(-0.30f, 0.47f * s, 0.19f, 0.10f, 0.40f, 4f),
                    new Section(-0.90f, 0.38f * s, 0.13f, 0.10f, 0.32f, 4f),
                    new Section(-1.35f, 0.28f * s, 0.07f, 0.11f, 0.24f, 4f),
                };
                b.Loft(pod, seg, (p, n) => BodyLivery, Black, Carbon);
                if (lod == 0)
                {
                    // Turning vanes on the floor ahead of each sidepod.
                    for (int j = 0; j < 2; j++)
                    {
                        float x = s * (0.555f + j * 0.14f);
                        float z = 1.32f - j * 0.09f;
                        b.ExtrudeX(new[] { new Vector2(z, 0.08f), new Vector2(z - 0.035f, 0.28f),
                            new Vector2(z - 0.22f, 0.35f), new Vector2(z - 0.32f, 0.08f) }, x - 0.01f, x + 0.01f, Carbon, false);
                    }
                }
                // Mirror on a stalk.
                b.Tube(new[] { new Vector3(0.34f * s, 0.58f, 0.80f), new Vector3(0.42f * s, 0.64f, 0.80f) }, 0.012f, lod == 0 ? 6 : 4, Carbon);
                b.Loft(new[] {
                    new Section(.83f,.46f*s,.033f,.643f,.67f,3),
                    new Section(.795f,.46f*s,.068f,.626f,.685f,3),
                    new Section(.776f,.46f*s,.066f,.628f,.683f,3)
                }, lod == 0 ? 12 : 6, (p,n) => n.y < -.28f ? Carbon : Paint, Paint, Chrome);
            }

            // ---- floor, diffuser
            b.Box(new Vector3(0f, 0.07f, -0.075f), new Vector3(1.30f, 0.035f, 2.75f), Carbon);
            b.ExtrudeX(new[] { new Vector2(-1.40f, 0.055f), new Vector2(-1.40f, 0.09f), new Vector2(-2.52f, 0.30f), new Vector2(-2.52f, 0.265f) },
                -0.55f, 0.55f, Carbon, false);
            // Raked vanes and a narrow tail lip break the diffuser into channels in chase view.
            for (int k = -3; k <= 3; k++)
            {
                float x = k * 0.176f;
                b.ExtrudeX(new[] { new Vector2(-1.65f, 0.12f), new Vector2(-2.43f, 0.365f),
                    new Vector2(-2.59f, 0.343f), new Vector2(-2.53f, 0.162f), new Vector2(-1.9f, 0.08f) },
                    x - 0.011f, x + 0.011f, Carbon, false);
            }
            b.Box(new Vector3(0f, 0.347f, -2.514f), new Vector3(1.08f, 0.022f, 0.072f), Paint);

            // ---- front wing: main plane, two flaps per side, endplates
            int foil = lod == 0 ? 9 : 5;
            b.ExtrudeX(Airfoil(3.10f, 2.60f, 0.10f, 0.035f, 4f, foil), -0.95f, 0.95f, Carbon, true);
            for (int side = -1; side <= 1; side += 2)
            {
                float x0 = 0.22f * side, x1 = 0.94f * side;
                b.ExtrudeX(Airfoil(2.72f, 2.44f, 0.19f, 0.025f, 18f, foil), Mathf.Min(x0, x1), Mathf.Max(x0, x1), Paint, true);
                b.ExtrudeX(Airfoil(2.52f, 2.32f, 0.265f, 0.02f, 28f, foil), Mathf.Min(x0, x1), Mathf.Max(x0, x1), Accent, true);
                float ex = 0.955f * side;
                if (lod == 0)
                {
                    // Vertical fences and a contrasting leading edge across the front splitter.
                    foreach (float offset in new[] { 0.26f, 0.74f })
                    {
                        float x = offset * side;
                        b.ExtrudeX(new[] { new Vector2(2.99f, 0.1f), new Vector2(2.8f, 0.19f),
                            new Vector2(2.41f, 0.30f), new Vector2(2.59f, 0.11f) }, x - 0.008f, x + 0.008f, Carbon, false);
                    }
                    b.ExtrudeX(Airfoil(3.115f, 3.02f, 0.102f, 0.016f, 11f, foil),
                        Mathf.Min(x0, x1), Mathf.Max(x0, x1), Paint, true);
                }
                b.ExtrudeX(new[] { new Vector2(3.12f, 0.05f), new Vector2(3.12f, 0.17f), new Vector2(2.85f, 0.25f), new Vector2(2.45f, 0.29f), new Vector2(2.45f, 0.05f) },
                    ex - 0.012f, ex + 0.012f, Paint, false);
            }

            // ---- rear wing: endplates, main plane, flap, pylon, beam wing
            for (int side = -1; side <= 1; side += 2)
            {
                float ex = 0.535f * side;
                b.ExtrudeX(new[] { new Vector2(-2.12f, 0.73f), new Vector2(-2.12f, 0.98f), new Vector2(-2.72f, 1.01f),
                    new Vector2(-2.72f, 0.64f), new Vector2(-2.62f, 0.52f), new Vector2(-2.33f, 0.54f) },
                    ex - 0.012f, ex + 0.012f, Carbon, false);
                // M6m: carbon endplates with a painted top edge, so the rear reads as a wing, not two coloured slabs.
                b.ExtrudeX(new[] { new Vector2(-2.115f, 0.925f), new Vector2(-2.115f, 0.985f), new Vector2(-2.725f, 1.015f), new Vector2(-2.725f, 0.955f) },
                    ex - 0.0145f, ex + 0.0145f, Paint, false);
                b.Decal(new Vector3(0.55f * side, 0.76f, -2.43f), Vector3.right * side, Vector3.up, 0.32f, 0.32f, NumberUv);
            }
            b.ExtrudeX(Airfoil(RearMain.lead, RearMain.trail, RearMain.y, RearMain.t, RearMain.angle, foil), -0.525f, 0.525f, Carbon, true);
            b.ExtrudeX(Airfoil(-2.47f, -2.70f, 0.94f, 0.025f, 26f, foil), -0.525f, 0.525f, Paint, true);
            b.ExtrudeX(new[] { new Vector2(-2.18f, 0.38f), new Vector2(-2.22f, 0.82f), new Vector2(-2.42f, 0.82f), new Vector2(-2.46f, 0.38f) },
                -0.015f, 0.015f, Carbon, false);
            b.ExtrudeX(Airfoil(-2.24f, -2.50f, 0.47f, 0.03f, 8f, foil), -0.5f, 0.5f, Carbon, true);

            // A recessed speed board and paired brake lights sit inside the wing endplates.
            b.Box(new Vector3(0f, 0.728f, -2.63f), new Vector3(1.05f, 0.224f, 0.12f), Carbon);
            b.Box(new Vector3(0f, 0.728f, -2.696f), new Vector3(0.54f, 0.206f, 0.016f), TailDisplay);
            for (int side = -1; side <= 1; side += 2)
            {
                b.Box(new Vector3(0.4f * side, 0.718f, -2.695f), new Vector3(0.235f, 0.071f, 0.021f), RearLight);
                if (lod != 0) continue;
                var slash = Quaternion.AngleAxis(-side * 22f, Vector3.forward);
                for (int j = 0; j < 3; j++)
                    b.OrientedBox(new((.34f + j * .06f) * side,.718f,-2.709f),slash * Vector3.right,slash * Vector3.up,
                        Vector3.forward,new(.015f,.085f,.01f),Carbon);
                b.Box(new(.4f * side,.804f,-2.692f),new(.234f,.018f,.017f),Paint);
                b.Box(new(.278f * side,.728f,-2.697f),new(.012f,.203f,.019f),RimMetal);
                for (int j = 0; j < 2; j++)
                    b.Box(new((.426f + j * .042f) * side,.806f,-2.703f),new(.022f,.018f,.006f),Accent);
                b.Box(new Vector3(0.397f * side, 0.629f, -2.694f), new Vector3(0.24f, 0.023f, 0.019f), Paint);
            }

            // ---- gearbox crash structure with the rain light on its tail, exhaust
            b.Box(new Vector3(0f, 0.32f, -2.30f), new Vector3(0.17f, 0.15f, 0.52f), Carbon);
            // The exhaust's bracket down to the gearbox.
            b.Box(new Vector3(0f, 0.42f, -2.40f), new Vector3(0.03f, 0.06f, 0.03f), Carbon);
            b.Box(new Vector3(0f, 0.335f, -2.562f), new Vector3(0.13f, 0.055f, 0.012f), RearLight);
            b.Tube(new[] { new Vector3(0f, 0.47f, -2.20f), new Vector3(0f, 0.47f, ExhaustExit.z + 0.01f) }, 0.045f, lod == 0 ? 12 : 6, Chrome, true);
            if (lod == 0)
            {
                b.Tube(new[] { ExhaustExit + Vector3.forward * .022f, ExhaustExit }, .055f, 20, RimMetal, true);
                b.Tube(new[] { ExhaustExit, ExhaustExit + Vector3.back * .002f }, .04f, 20, Black, true);
            }

            // ---- M6m round 9: exposed rear suspension on the gearbox (seen from the chase cam under the rear wing): a rocker
            // per side where the pushrod arrives, and a coil-over (chrome damper in a yellow spring) lying across the
            // gearbox from the rocker to a centre mount, above the beam wing's line so it shows from behind.
            if (lod == 0)
                for (int side = -1; side <= 1; side += 2)
                {
                    float s = side;
                    var rocker = new Vector3(RearPushrodMount.x * s, RearPushrodMount.y, RearPushrodMount.z);
                    b.OrientedBox(rocker + new Vector3(0f, 0.03f, 0f), Vector3.right, Vector3.up, Vector3.forward, new Vector3(0.05f, 0.06f, 0.08f), Carbon);
                    Vector3 a = rocker + new Vector3(-0.01f * s, 0.06f, 0f), e = new Vector3(0.012f * s, 0.5f, -2.15f);
                    b.Tube(new[] { a, Vector3.Lerp(a, e, 0.6f) }, 0.016f, 8, Chrome, true);
                    b.Tube(new[] { Vector3.Lerp(a, e, 0.55f), e }, 0.011f, 6, Chrome, true);
                    if (side == 1) b.Box(new Vector3(0f, 0.45f, -2.15f), new Vector3(0.05f, 0.11f, 0.06f), Carbon);
                    b.Tube(Helix(Vector3.Lerp(a, e, 0.06f), Vector3.Lerp(a, e, 0.7f), 0.04f, 5.5f), 0.008f, 5, Spring);
                }

            // ---- driver: helmet with a visor and a stripe, in the cockpit
            var helmet = new[]
            {
                new Section(0.465f, 0f, 0.03f, 0.785f, 0.815f, 2f),
                new Section(0.44f, 0f, 0.095f, 0.72f, 0.88f, 2f),
                new Section(0.38f, 0f, 0.135f, 0.685f, 0.92f, 2f),
                new Section(0.30f, 0f, 0.148f, 0.67f, 0.935f, 2f),
                new Section(0.22f, 0f, 0.142f, 0.68f, 0.93f, 2f),
                new Section(0.15f, 0f, 0.11f, 0.70f, 0.90f, 2f),
                new Section(0.115f, 0f, 0.04f, 0.75f, 0.84f, 2f),
            };
            b.Loft(helmet, lod == 0 ? 20 : 10, (p, n) => HelmetLivery, HelmetLivery, HelmetLivery);
            if (lod == 0) Driver(b);

            // ---- halo
            var halo = Smooth(new[]
            {
                new Vector3(-0.29f, 0.56f, 0.04f), new Vector3(-0.28f, 0.74f, 0.18f), new Vector3(-0.22f, 0.815f, 0.42f),
                new Vector3(0f, 0.83f, 0.62f), new Vector3(0.22f, 0.815f, 0.42f), new Vector3(0.28f, 0.74f, 0.18f),
                new Vector3(0.29f, 0.56f, 0.04f),
            }, lod == 0 ? 5 : 2);
            b.Tube(halo, 0.026f, lod == 0 ? 8 : 5, Carbon);
            b.Tube(Smooth(new[] { new Vector3(0f, 0.83f, 0.62f), new Vector3(0f, 0.75f, 0.74f), new Vector3(0f, 0.59f, 0.84f) }, lod == 0 ? 4 : 1),
                0.024f, lod == 0 ? 8 : 5, Carbon);

            // ---- decals: number roundel on the nose, numbers on the sidepods and a big one on the engine cover (it faces the
            // chase camera), the name on the rear wing
            const float lift = 0.006f;
            Vector3 noseN = new Vector3(0f, 1f, 0.135f).normalized;
            // Text tops point forward on the nose and wing, so they read from behind (the chase cam).
            b.Decal(new Vector3(0f, 0.488f + lift, 1.95f), noseN, Vector3.forward, 0.21f, 0.21f, RoundelUv);
            for (int side = -1; side <= 1; side += 2)
            {
                var n = new Vector3(side, 0f, 0f);
                b.Decal(new Vector3(0.74f * side + lift * side, 0.29f, 0.48f), n, Vector3.up, 0.22f, 0.22f, NumberUv);
            }
            b.ConformingDecal(tub, -1.08f, 0.49f, 0.74f, 0.009f, RoundelUv);
            RearWingNameFrame(out var wc, out var wn, out var wup);
            b.Decal(wc, wn, wup, 0.96f, 0.12f, NameUv);

            return b.ToMesh(lod == 0 ? "CarBody LOD0" : "CarBody LOD1");
        }

        // The near model has a seated driver, padded cockpit edge, yoke and gloved hands.
        // All pieces live in the same opaque body mesh as the helmet.
        static void Driver(Builder b)
        {
            var suit = new Finish(Color.white, .38f, primary: 1);
            var glove = new Finish(Color.white, .33f, accent: 1);
            b.Loft(new[] {
                new Section(.56f,0,.11f,.48f,.565f,3),
                new Section(.39f,0,.177f,.48f,.638f,3),
                new Section(.26f,0,.206f,.49f,.681f,3),
                new Section(.18f,0,.19f,.5f,.675f,3),
                new Section(.13f,0,.16f,.56f,.657f,3)
            }, 16, (p,n) => Mathf.Abs(p.x) < .069f ? Carbon : suit, Carbon, Carbon);
            b.Box(new(0,.624f,.62f),new(.237f,.098f,.045f),Carbon);
            b.Box(new(0,.653f,.621f),new(.155f,.057f,.052f),Black);
            b.Tube(new[] { new Vector3(0,.621f,.622f), new Vector3(0,.534f,.78f) }, .03f,10,Carbon);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 P(float x,float y,float z) => new(side*x,y,z);
                b.Tube(Smooth(new[] { P(.237f,.62f,.125f),P(.285f,.569f,.26f),P(.299f,.535f,.48f),
                    P(.27f,.566f,.71f),P(.19f,.59f,.826f),P(0,.602f,.86f) },3),.023f,8,Carbon,true);
                b.Tube(Smooth(new[] { P(.139f,.625f,.213f),P(.196f,.62f,.276f),P(.217f,.56f,.41f),
                    P(.199f,.564f,.476f),P(.15f,.605f,.562f) },3),.055f,10,suit,true);
                b.Tube(new[] {P(.175f,.584f,.521f),P(.156f,.603f,.552f)},.061f,10,glove,true);
                b.Tube(new[] {P(.119f,.574f,.617f),P(.128f,.681f,.61f)},.019f,10,Carbon,true);
                b.Loft(new[] {
                    new Section(.661f,side*.131f,.018f,.603f,.646f,2),
                    new Section(.635f,side*.134f,.048f,.579f,.675f,3),
                    new Section(.592f,side*.142f,.049f,.575f,.669f,3),
                    new Section(.54f,side*.163f,.036f,.56f,.646f,2)
                },12,(p,n) => n.y < -.25f ? Carbon : glove,Carbon,glove);
                b.Tube(new[] { P(.133f,.645f,.575f),P(.088f,.637f,.595f) },.019f,8,glove,true);
                b.Tube(new[] {P(.133f,.79f,.291f),P(.151f,.79f,.291f)},.024f,12,Carbon,true);
                b.Tube(new[] {P(.15f,.79f,.291f),P(.153f,.79f,.291f)},.014f,10,Chrome,true);
            }
        }

        /// <summary>A helix (a coil spring's centreline) from a to b around their axis.</summary>
        static Vector3[] Helix(Vector3 a, Vector3 b, float radius, float turns)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized, v = Vector3.Cross(axis, u);
            int n = Mathf.CeilToInt(turns * 10f);
            var p = new Vector3[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, ang = t * turns * Mathf.PI * 2f;
                p[i] = Vector3.Lerp(a, b, t) + (u * Mathf.Cos(ang) + v * Mathf.Sin(ang)) * radius;
            }
            return p;
        }

        /// <summary>Catmull-Rom subdivision of a path (sub points per span), ends kept.</summary>
        static Vector3[] Smooth(Vector3[] p, int sub)
        {
            var o = new List<Vector3>();
            for (int i = 0; i < p.Length - 1; i++)
            {
                Vector3 p0 = p[Mathf.Max(i - 1, 0)], p1 = p[i], p2 = p[i + 1], p3 = p[Mathf.Min(i + 2, p.Length - 1)];
                for (int k = 0; k < sub; k++)
                {
                    float t = k / (float)sub, t2 = t * t, t3 = t2 * t;
                    o.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
                }
            }
            o.Add(p[p.Length - 1]);
            return o.ToArray();
        }

        struct Foil { public float lead, trail, y, t, angle; }
        static readonly Foil RearMain = new Foil { lead = -2.16f, trail = -2.52f, y = 0.83f, t = 0.045f, angle = 12f };

        /// <summary>A flat frame just above the rear wing's main plane for the name decal (centre, normal, text up).</summary>
        static void RearWingNameFrame(out Vector3 centre, out Vector3 normal, out Vector3 up)
        {
            float a = RearMain.angle * Mathf.Deg2Rad;
            // Chord from the leading edge backwards (-z), rising by the angle; the upper surface peaks ~t above it.
            Vector3 lead = new Vector3(0f, RearMain.y, RearMain.lead);
            Vector3 chordDir = new Vector3(0f, Mathf.Sin(a), -Mathf.Cos(a));
            float chord = RearMain.lead - RearMain.trail;
            normal = Vector3.Cross(chordDir, Vector3.right).normalized;
            if (normal.y < 0f) normal = -normal;
            centre = lead + chordDir * (chord * 0.42f) + normal * (RearMain.t * 0.97f + 0.006f);
            up = -chordDir; // text reads from behind the car
        }

        /// <summary>A cambered aerofoil in the (z, y) plane, leading edge forward (+z); angle lifts the trailing edge.</summary>
        static Vector2[] Airfoil(float lead, float trail, float y, float t, float angleDeg, int n)
        {
            var pts = new List<Vector2>();
            float chord = lead - trail, a = angleDeg * Mathf.Deg2Rad;
            Vector2 Rot(float u, float off) // u from the leading edge, off above the chord
            {
                float dz = -u * chord, dy = off;
                return new Vector2(lead + dz * Mathf.Cos(a) + dy * Mathf.Sin(a), y - dz * Mathf.Sin(a) + dy * Mathf.Cos(a));
            }
            float F(float u) => Mathf.Sqrt(u) * (1f - u) * 2.6f;
            for (int i = 0; i <= n; i++) { float u = i / (float)n; u = u * u; pts.Add(Rot(u, t * F(u) + t * 0.08f)); }
            for (int i = n - 1; i >= 1; i--) { float u = i / (float)n; u = u * u; pts.Add(Rot(u, -t * 0.45f * F(u) - t * 0.08f)); }
            return pts.ToArray();
        }

        // ================================================================ wheels
        static Mesh BuildWheel(bool front, int lod)
        {
            var b = new Builder();
            float R = WheelRadius, w = front ? FrontTyreWidth : RearTyreWidth, h = w * 0.5f, rr = RimRadius;
            int seg = lod == 0 ? 36 : 14;
            // Tyre, traversed so the normals face out: inner sidewall up, tread across, outer sidewall down.
            var tyre = new List<Vector2>
            {
                new Vector2(-h + 0.012f, rr), new Vector2(-h, rr + 0.03f), new Vector2(-h - 0.004f, R - 0.07f), new Vector2(-h, R - 0.035f),
                new Vector2(-h + 0.012f, R - 0.012f), new Vector2(-h + 0.035f, R), new Vector2(h - 0.035f, R),
                new Vector2(h - 0.012f, R - 0.012f), new Vector2(h, R - 0.035f), new Vector2(h + 0.004f, R - 0.07f), new Vector2(h, rr + 0.03f), new Vector2(h - 0.012f, rr),
            };
            b.Lathe(tyre, seg, (p, n) => Rubber, true);
            // Rim barrel (seen through the spokes), normals in.
            b.Lathe(new List<Vector2> { new Vector2(h - 0.012f, rr), new Vector2(-h + 0.012f, rr) }, seg, (p, n) => RimMetal, false);
            // Brake disc inside the rim.
            float dx = -0.01f;
            b.Lathe(new List<Vector2> { new Vector2(dx - 0.015f, 0.06f), new Vector2(dx - 0.015f, 0.17f), new Vector2(dx + 0.015f, 0.17f), new Vector2(dx + 0.015f, 0.06f), new Vector2(dx - 0.015f, 0.06f) },
                lod == 0 ? 24 : 10, (p, n) => Disc, false);
            float face = h - 0.045f;
            // The rim's outer lip, so the wheel face reads as metal, not a hole.
            b.Lathe(new List<Vector2> { new Vector2(h - 0.012f, rr), new Vector2(h - 0.02f, rr - 0.03f), new Vector2(face, rr - 0.035f) }, seg, (p, n) => RimMetal, false);
            if (lod == 0)
            {
                // Split spokes sit proud of a recessed barrel, with a machined lip and centre lock.
                var alloy = new Finish(new Color(.84f,.87f,.91f), .72f, metallic: .62f);
                var graphite = new Finish(new Color(.27f,.31f,.39f), .55f, metallic: .63f);
                b.Lathe(new List<Vector2> { new(h-.015f,rr), new(h-.009f,rr-.005f),
                    new(h-.009f,rr-.012f),new(h-.021f,rr-.019f) },seg,(p,n) => alloy,false);
                for (int k = 0; k < 5; k++)
                {
                    float ang = k * Mathf.PI * 2f / 5f;
                    var dir = new Vector3(0f, Mathf.Cos(ang), Mathf.Sin(ang));
                    var side = new Vector3(0f, -Mathf.Sin(ang), Mathf.Cos(ang));
                    Vector3 hub = Vector3.right * face;
                    b.OrientedBox(hub + dir * .071f, Vector3.right, dir, side, new(.037f,.082f,.041f),graphite);
                    for (int split = -1; split <= 1; split += 2)
                    {
                        var radial = (dir + side * (.44f * split)).normalized;
                        var tangent = Vector3.Cross(Vector3.right,radial);
                        var centre = hub + dir * .136f + side * (.027f * split);
                        b.OrientedBox(centre,Vector3.right,radial,tangent,new(.034f,.119f,.022f),graphite);
                        b.OrientedBox(centre + Vector3.right * .018f,Vector3.right,radial,tangent,new(.004f,.119f,.014f),alloy);
                    }
                }
                b.Lathe(new List<Vector2> { new(-.032f,.012f),new(-.032f,.052f),new(face+.02f,.052f),
                    new(face+.026f,.044f),new(face+.026f,0) },20,(p,n) => graphite,false);
                b.Lathe(new List<Vector2> { new(face+.026f,.033f),new(face+.038f,.033f),new(face+.04f,.027f),
                    new(face+.04f,.017f),new(face+.026f,.017f) },8,(p,n) => Spring,false);
            }
            else
            {
                // Far away: a solid dark wheel face.
                b.Lathe(new List<Vector2> { new Vector2(face, rr + 0.005f), new Vector2(face, 0f) }, seg, (p, n) => RimMetal, false);
            }
            return b.ToMesh((front ? "Wheel front" : "Wheel rear") + " LOD" + lod);
        }

        static Mesh BuildRod()
        {
            var b = new Builder();
            // Round tubes (M6m round 9: flat boxes read as slats).
            b.Tube(new[] { Vector3.zero, Vector3.forward }, 0.014f, 8, Carbon, true);
            return b.ToMesh("Suspension rod");
        }

        // ================================================================ mesh builder
        /// <summary>Collects vertices; every triangle is wound to face along its vertices' normals.</summary>
        class Builder
        {
            readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
            readonly List<Color> _c = new List<Color>();
            readonly List<Vector2> _uv = new List<Vector2>();
            readonly List<Vector4> _paint = new List<Vector4>();
            readonly List<int> _t = new List<int>();

            public int Vert(Vector3 p, Vector3 n, Finish f, Vector2 uv)
            {
                _v.Add(p);
                _n.Add(n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up);
                var lin = f.albedo.linear;
                lin.a = f.smoothness;
                _c.Add(lin);
                _uv.Add(uv);
                _paint.Add(new Vector4(f.primary, f.accent, f.metallic, f.kind));
                return _v.Count - 1;
            }

            public int Vert(Vector3 p, Vector3 n, Finish f) => Vert(p, n, f, NoDecalUv);

            public void Tri(int a, int b, int c)
            {
                Vector3 g = Vector3.Cross(_v[b] - _v[a], _v[c] - _v[a]);
                if (g.sqrMagnitude < 1e-14f) return;
                if (Vector3.Dot(g, _n[a] + _n[b] + _n[c]) < 0f) { int s = b; b = c; c = s; }
                _t.Add(a); _t.Add(b); _t.Add(c);
            }

            public void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

            static Vector3 Ring(Section s, float th)
            {
                float c = Mathf.Cos(th), sn = Mathf.Sin(th), e = 2f / s.n;
                float x = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), e), y = Mathf.Sign(sn) * Mathf.Pow(Mathf.Abs(sn), e);
                return new Vector3(s.cx + Mathf.Max(s.hw, 0.005f) * x, (s.yb + s.yt) * 0.5f + (s.yt - s.yb) * 0.5f * y, s.z);
            }

            /// <summary>Superellipse cross-sections joined into a smooth hull, capped at both ends.</summary>
            public void Loft(Section[] s, int seg, Func<Vector3, Vector3, Finish> finish, Finish startCap, Finish endCap)
            {
                int ns = s.Length;
                var p = new Vector3[ns, seg];
                for (int i = 0; i < ns; i++)
                    for (int k = 0; k < seg; k++)
                        p[i, k] = Ring(s[i], k * Mathf.PI * 2f / seg);
                var idx = new int[ns, seg];
                for (int i = 0; i < ns; i++)
                {
                    var centre = new Vector3(s[i].cx, (s[i].yb + s[i].yt) * 0.5f, s[i].z);
                    for (int k = 0; k < seg; k++)
                    {
                        Vector3 dRing = p[i, (k + 1) % seg] - p[i, (k + seg - 1) % seg];
                        Vector3 dLoft = p[Mathf.Min(i + 1, ns - 1), k] - p[Mathf.Max(i - 1, 0), k];
                        Vector3 n = Vector3.Cross(dLoft, dRing).normalized;
                        Vector3 outward = p[i, k] - centre;
                        if (Vector3.Dot(n, outward) < 0f) n = -n;
                        idx[i, k] = Vert(p[i, k], n, finish(p[i, k], n));
                    }
                }
                for (int i = 0; i < ns - 1; i++)
                    for (int k = 0; k < seg; k++)
                    {
                        int k1 = (k + 1) % seg;
                        Quad(idx[i, k], idx[i, k1], idx[i + 1, k1], idx[i + 1, k]);
                    }
                Cap(s[0], seg, p, 0, Mathf.Sign(s[0].z - s[1].z), startCap);
                Cap(s[ns - 1], seg, p, ns - 1, Mathf.Sign(s[ns - 1].z - s[ns - 2].z), endCap);
            }

            void Cap(Section s, int seg, Vector3[,] p, int i, float dir, Finish f)
            {
                var n = new Vector3(0f, 0f, dir);
                int c = Vert(new Vector3(s.cx, (s.yb + s.yt) * 0.5f, s.z), n, f);
                int first = _v.Count;
                for (int k = 0; k < seg; k++) Vert(p[i, k], n, f);
                for (int k = 0; k < seg; k++) Tri(c, first + k, first + (k + 1) % seg);
            }

            /// <summary>A polygon in the (z, y) plane extruded across x, with end caps. Smooth = rounded edges (aerofoils).</summary>
            public void ExtrudeX(Vector2[] poly, float x0, float x1, Finish f, bool smooth)
            {
                int m = poly.Length;
                // Polygon orientation, so edge normals point out of it.
                float area = 0f;
                for (int i = 0; i < m; i++) { var a = poly[i]; var b = poly[(i + 1) % m]; area += a.x * b.y - b.x * a.y; }
                float o = area > 0f ? 1f : -1f;
                Vector2 EdgeN(int i)
                {
                    Vector2 d = poly[(i + 1) % m] - poly[i];
                    return new Vector2(d.y, -d.x).normalized * o;
                }
                Vector3 To3(Vector2 q, float x) => new Vector3(x, q.y, q.x);
                Vector3 N3(Vector2 nn) => new Vector3(0f, nn.y, nn.x);
                if (smooth)
                {
                    int first = _v.Count;
                    for (int i = 0; i < m; i++)
                    {
                        Vector2 nn = (EdgeN(i) + EdgeN((i + m - 1) % m)).normalized;
                        Vert(To3(poly[i], x0), N3(nn), f);
                        Vert(To3(poly[i], x1), N3(nn), f);
                    }
                    for (int i = 0; i < m; i++)
                    {
                        int j = (i + 1) % m;
                        Quad(first + i * 2, first + j * 2, first + j * 2 + 1, first + i * 2 + 1);
                    }
                }
                else
                {
                    for (int i = 0; i < m; i++)
                    {
                        int j = (i + 1) % m;
                        Vector3 nn = N3(EdgeN(i));
                        Quad(Vert(To3(poly[i], x0), nn, f), Vert(To3(poly[j], x0), nn, f), Vert(To3(poly[j], x1), nn, f), Vert(To3(poly[i], x1), nn, f));
                    }
                }
                foreach (float x in new[] { x0, x1 })
                {
                    var n = new Vector3(x == x0 ? -1f : 1f, 0f, 0f);
                    Vector2 cen = Vector2.zero;
                    foreach (var q in poly) cen += q;
                    cen /= m;
                    int c = Vert(To3(cen, x), n, f);
                    int first = _v.Count;
                    for (int i = 0; i < m; i++) Vert(To3(poly[i], x), n, f);
                    for (int i = 0; i < m; i++) Tri(c, first + i, first + (i + 1) % m);
                }
            }

            public void Box(Vector3 c, Vector3 size, Finish f) => OrientedBox(c, Vector3.right, Vector3.up, Vector3.forward, size, f);

            /// <summary>A box with flat faces along axes ax, ay, az (unit, orthogonal) and full sizes along them.</summary>
            public void OrientedBox(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, Vector3 size, Finish f)
            {
                Vector3[] axes = { ax, ay, az };
                for (int a = 0; a < 3; a++)
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                    {
                        Vector3 n = axes[a] * sgn, u = axes[(a + 1) % 3], v = axes[(a + 2) % 3];
                        float hu = size[(a + 1) % 3] * 0.5f, hv = size[(a + 2) % 3] * 0.5f;
                        Vector3 fc = c + n * (size[a] * 0.5f);
                        Quad(Vert(fc - u * hu - v * hv, n, f), Vert(fc + u * hu - v * hv, n, f), Vert(fc + u * hu + v * hv, n, f), Vert(fc - u * hu + v * hv, n, f));
                    }
            }

            /// <summary>A circle swept along a polyline (smooth), optionally with flat end caps.</summary>
            public void Tube(Vector3[] path, float r, int seg, Finish f, bool caps = false)
            {
                int m = path.Length;
                var rings = new int[m];
                Vector3 prevSide = Vector3.zero;
                var frames = new (Vector3 t, Vector3 s, Vector3 u)[m];
                for (int i = 0; i < m; i++)
                {
                    Vector3 t = (path[Mathf.Min(i + 1, m - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                    Vector3 side = i == 0 ? Vector3.Cross(t, Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right).normalized
                        : Vector3.ProjectOnPlane(prevSide, t).normalized;
                    Vector3 up = Vector3.Cross(side, t);
                    prevSide = side;
                    frames[i] = (t, side, up);
                    rings[i] = _v.Count;
                    for (int k = 0; k < seg; k++)
                    {
                        float a = k * Mathf.PI * 2f / seg;
                        Vector3 n = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                        Vert(path[i] + n * r, n, f);
                    }
                }
                for (int i = 0; i < m - 1; i++)
                    for (int k = 0; k < seg; k++)
                    {
                        int k1 = (k + 1) % seg;
                        Quad(rings[i] + k, rings[i] + k1, rings[i + 1] + k1, rings[i + 1] + k);
                    }
                if (!caps) return;
                for (int e = 0; e < 2; e++)
                {
                    int i = e == 0 ? 0 : m - 1;
                    Vector3 n = frames[i].t * (e == 0 ? -1f : 1f);
                    int c = Vert(path[i], n, e == 1 ? Black : f);
                    int first = _v.Count;
                    for (int k = 0; k < seg; k++)
                    {
                        float a = k * Mathf.PI * 2f / seg;
                        Vert(path[i] + (frames[i].s * Mathf.Cos(a) + frames[i].u * Mathf.Sin(a)) * r * (e == 1 ? 0.8f : 1f), n, e == 1 ? Black : f);
                    }
                    for (int k = 0; k < seg; k++) Tri(c, first + k, first + (k + 1) % seg);
                }
            }

            /// <summary>
            /// A profile in (x, r) turned around the X axis. Normals face left of the direction of travel along the profile
            /// (outwards when the profile runs up the inner side, across and down the outer side). Smooth = shared normals.
            /// </summary>
            public void Lathe(List<Vector2> prof, int seg, Func<Vector3, Vector3, Finish> finish, bool smooth)
            {
                int m = prof.Count;
                Vector2 SegN(int i)
                {
                    Vector2 d = prof[i + 1] - prof[i];
                    return new Vector2(-d.y, d.x).normalized; // (x, r)
                }
                Vector3 P(Vector2 q, float a) => new Vector3(q.x, q.y * Mathf.Cos(a), q.y * Mathf.Sin(a));
                Vector3 N(Vector2 nn, float a) => new Vector3(nn.x, nn.y * Mathf.Cos(a), nn.y * Mathf.Sin(a));
                for (int i = 0; i < m - 1; i++)
                {
                    Vector2 n0, n1;
                    if (smooth)
                    {
                        n0 = i > 0 ? (SegN(i - 1) + SegN(i)).normalized : SegN(i);
                        n1 = i + 1 < m - 1 ? (SegN(i) + SegN(i + 1)).normalized : SegN(i);
                    }
                    else n0 = n1 = SegN(i);
                    int first = _v.Count;
                    for (int k = 0; k < seg; k++)
                    {
                        float a = k * Mathf.PI * 2f / seg;
                        Vector3 pa = P(prof[i], a), pb = P(prof[i + 1], a), na = N(n0, a), nb = N(n1, a);
                        var fm = finish((pa + pb) * 0.5f, (na + nb).normalized);
                        Vert(pa, na, fm);
                        Vert(pb, nb, fm);
                    }
                    for (int k = 0; k < seg; k++)
                    {
                        int k1 = (k + 1) % seg;
                        Quad(first + k * 2, first + k1 * 2, first + k1 * 2 + 1, first + k * 2 + 1);
                    }
                }
            }

            /// <summary>Height of a loft's top surface at (x, z): sections interpolated along z, then the superellipse.</summary>
            static float LoftTop(Section[] s, float x, float z)
            {
                int i = 0;
                while (i < s.Length - 2 && s[i + 1].z > z) i++;
                float t = Mathf.Clamp01((z - s[i].z) / (s[i + 1].z - s[i].z));
                float hw = Mathf.Lerp(s[i].hw, s[i + 1].hw, t), yb = Mathf.Lerp(s[i].yb, s[i + 1].yb, t), yt = Mathf.Lerp(s[i].yt, s[i + 1].yt, t);
                float n = Mathf.Lerp(s[i].n, s[i + 1].n, t);
                float f = Mathf.Clamp01(Mathf.Abs(x) / hw);
                return (yb + yt) * 0.5f + (yt - yb) * 0.5f * Mathf.Pow(1f - Mathf.Pow(f, n), 1f / n);
            }

            /// <summary>
            /// A decal draped over the top of a loft (a grid that follows its curvature, lifted a little), centred at z, the top
            /// of its texture forward (+z) so it reads from behind.
            /// </summary>
            public void ConformingDecal(Section[] s, float zc, float w, float h, float lift, Rect uv)
            {
                const int nx = 6, nz = 4;
                Vector3 Pos(float x, float z) => new Vector3(x, LoftTop(s, x, z) + lift, z);
                int first = _v.Count;
                for (int j = 0; j <= nz; j++)
                    for (int i = 0; i <= nx; i++)
                    {
                        float u = i / (float)nx, v = j / (float)nz;
                        float x = (u - 0.5f) * w, z = zc + (v - 0.5f) * h;
                        Vector3 n = Vector3.Cross(Pos(x, z + 0.01f) - Pos(x, z - 0.01f), Pos(x + 0.01f, z) - Pos(x - 0.01f, z));
                        if (n.y < 0f) n = -n;
                        Vert(Pos(x, z), n, DecalFinish, new Vector2(Mathf.Lerp(uv.xMin, uv.xMax, u), Mathf.Lerp(uv.yMin, uv.yMax, v)));
                    }
                for (int j = 0; j < nz; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        int a = first + j * (nx + 1) + i;
                        Quad(a, a + 1, a + nx + 2, a + nx + 1);
                    }
            }

            /// <summary>A decal quad facing n, the top of its texture towards up; reads the right way round from the front.</summary>
            public void Decal(Vector3 c, Vector3 n, Vector3 up, float w, float h, Rect uv)
            {
                n = n.normalized;
                up = Vector3.ProjectOnPlane(up, n).normalized;
                Vector3 right = Vector3.Cross(n, up).normalized;
                Vector3 hr = right * (w * 0.5f), hu = up * (h * 0.5f);
                Quad(Vert(c - hr - hu, n, DecalFinish, new Vector2(uv.xMin, uv.yMin)), Vert(c + hr - hu, n, DecalFinish, new Vector2(uv.xMax, uv.yMin)),
                    Vert(c + hr + hu, n, DecalFinish, new Vector2(uv.xMax, uv.yMax)), Vert(c - hr + hu, n, DecalFinish, new Vector2(uv.xMin, uv.yMax)));
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (_v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(_v);
                mesh.SetNormals(_n);
                mesh.SetColors(_c);
                mesh.SetUVs(0, _uv);
                mesh.SetUVs(1, _paint);
                mesh.SetTriangles(_t, 0);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(false);
                return mesh;
            }
        }
    }
}
