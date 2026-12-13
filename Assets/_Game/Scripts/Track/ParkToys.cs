using UnityEngine;
using RubberbandRacing.Floor;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Bearings of the bedroom reliefs in the far ridge of StylisedSky. Positions are in
    /// sky space so the nearer mountains, forests and horizon fog all pass in front.
    /// </summary>
    public static class ParkToys
    {
        public enum Toy { Bear, Tower, Engine, Car, Ball }

        // The bearings follow crests of the sky's fixed noise field. Atlas order follows Toy.
        static readonly float[] Headings = { 342f, 310.5f, 64f, 182f, 240f };
        public const float Span = .32f;
        public const float Centre = .071f;
        public const int Resolution = 384;
        public static int Count => Headings.Length;

        public static Vector3 Direction(Toy toy)
        {
            float angle = Headings[(int)toy] * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
        }

        public static void ConfigureSky(Material sky)
        {
            var peaks = new Vector4[Count];
            for (int j = 0; j < peaks.Length; j++)
            {
                var f = Direction((Toy)j);
                peaks[j] = new Vector4(f.x, f.z, 1f / Span, Centre);
            }
            sky.SetVectorArray("_RbrPeaks", peaks);
        }

#if UNITY_EDITOR
        // Render a relief from the real 3D toy. It is built at authoring time. No toy
        // meshes, terrain sites, runtime texture generation or draw calls are needed.
        // Units in the projection are direction cosines, just like the two ridgelines.
        static MeshKit Sculpt(Toy toy)
        {
            var mesh = new MeshKit();
            void Pose(Vector3 pivot, float side, float height, float scale, float view, float pitch, float lean)
            {
                var q = Quaternion.AngleAxis(lean, Vector3.forward) * Quaternion.Euler(pitch, view, 0);
                mesh.Push(new Vector3(side, height, 0) - q * (pivot * scale), q, Vector3.one * scale);
            }

            switch (toy)
            {
                case Toy.Bear:
                    // A three-quarter profile, tilted back against the eastern shoulder.
                    // The far arm and chest are largely lost in the pass below the chin.
                    Pose(new Vector3(0, .25f, .01f), .01f, .094f, .704f, -38, -8, -23);
                    BedroomMeshes.Bear(mesh);
                    // The shoulder protrudes from the talus at the left foot of the peak.
                    mesh.Sphere(new Vector3(-.09f, .15f, .032f), new Vector3(.114f, .115f, .119f), Color.gray, 8);
                    break;
                case Toy.Tower:
                    Pose(Vector3.zero, .018f, .014f, .709f, -26, 14, 16);
                    BedroomMeshes.BlockStack(mesh, 4, 1);
                    mesh.Push(new Vector3(-.072f, .032f, .015f), Quaternion.Euler(0, 26, -18));
                    BedroomMeshes.BlockStack(mesh, 2, 2);
                    mesh.Pop();
                    break;
                case Toy.Engine:
                    Pose(Vector3.zero, 0, .028f, 1.5f, -58, -3, -5);
                    BedroomMeshes.TrainCar(mesh, 0);
                    // Fill the air under the projecting toy roofs with a continuous rock shelf.
                    mesh.RoundedBox(new Vector3(0, .073f, -.025f), new Vector3(.047f, .014f, .037f), .002f, Color.gray, 3);
                    break;
                case Toy.Car:
                    Pose(Vector3.zero, 0, .032f, 1.70f, 52, 9, -7);
                    BedroomMeshes.ToyCar(mesh, 1);
                    mesh.RoundedBox(new Vector3(0, .058f, -.012f), new Vector3(.047f, .015f, .048f), .003f, Color.gray, 3);
                    break;
                case Toy.Ball:
                    Pose(new Vector3(0, .09f, 0), 0, .051f, 1.09f, -8, 14, 9);
                    BedroomMeshes.Ball(mesh);
                    break;
            }
            mesh.Pop();
            return mesh;
        }

        // Orthographic depth and normals. Take the nearest surface at each texel,
        // including the back of partly hidden features such as an ear or a wheel.
        public static Color32[] Bake(Toy toy, int size)
        {
            var m = Sculpt(toy);
            var depth = new float[size * size];
            var normal = new Vector3[depth.Length];
            var pigment = new float[depth.Length];
            System.Array.Fill(depth, float.NegativeInfinity);
            float scale = size / Span;
            var offset = new Vector3((size - 1) * .5f, (size - 1) * .5f - Centre * scale, 0);
            for (int i = 0; i < m.VertexCount; i++) m.verts[i] = m.verts[i] * scale + offset;
            for (int t = 0; t < m.tris.Count; t += 3)
            {
                int a = m.tris[t], b = m.tris[t + 1], c = m.tris[t + 2];
                Vector3 p = m.verts[a], q = m.verts[b], r = m.verts[c];
                Vector3 u = q - p, v = r - p;
                float det = u.x * v.y - u.y * v.x;
                if (Mathf.Abs(det) < 1e-5f) continue;
                var lo = Vector3.Max(Vector3.zero, Vector3.Min(p, Vector3.Min(q, r)));
                var hi = Vector3.Min(Vector3.one * (size - 1), Vector3.Max(p, Vector3.Max(q, r)));
                for (int y = Mathf.CeilToInt(lo.y); y <= hi.y; y++)
                for (int x = Mathf.CeilToInt(lo.x); x <= hi.x; x++)
                {
                    float s = ((x - p.x) * v.y - (y - p.y) * v.x) / det;
                    float h = ((y - p.y) * u.x - (x - p.x) * u.y) / det;
                    if (s < -.0001f || h < -.0001f || s + h > 1.0001f) continue;
                    int j = y * size + x;
                    float z = p.z + s * u.z + h * v.z;
                    if (z <= depth[j]) continue;
                    depth[j] = z;
                    normal[j] = (m.normals[a] * (1 - s - h) + m.normals[b] * s + m.normals[c] * h).normalized;
                    pigment[j] = m.colors[a].grayscale;
                }
            }

            // A short horizon search catches shadows under overhangs and around the
            // muzzle. Keep a trace of dark inset details, never the original paint.
            var pixels = new Color32[depth.Length];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int j = y * size + x;
                if (float.IsNegativeInfinity(depth[j])) continue;
                float shade = 0;
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;
                    float high = 0;
                    for (int step = 2; step < size / 8; step *= 2)
                    {
                        int i = x + step * dx, k = y + step * dy;
                        if (i < 0 || i >= size || k < 0 || k >= size) break;
                        high = Mathf.Max(high, (depth[k * size + i] - depth[j]) / step);
                    }
                    shade += Mathf.Clamp01(high * .52f) * (dy > 0 ? .182f : .086f);
                }
                float relief = (.98f - .78f * shade) * Mathf.Lerp(.33f, 1, Mathf.SmoothStep(0, 1, pigment[j] * 6f));
                if (toy == Toy.Ball) relief *= Mathf.Lerp(.69f, 1, pigment[j]);
                var n = normal[j];
                pixels[j] = new Color(.5f + n.x * .5f, .5f + n.y * .5f, relief, 1);
            }
            return pixels;
        }
#endif
    }
}
