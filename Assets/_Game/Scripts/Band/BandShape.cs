using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RubberbandRacing.Band
{
    /// <summary>
    /// A settled band shape: closed XZ polyline in metres (tabletop scale). This is the input to
    /// the track generator and the format of the saved-throws library (JSON).
    /// </summary>
    [Serializable]
    public class BandShape
    {
        public int version = 1;
        public string name;
        public string createdUtc;
        public int seed;
        public float restCircumference;
        public List<Vector2> points = new List<Vector2>();

        public static BandShape FromSimulation(BandSimulation sim, string name, int seed)
        {
            return new BandShape
            {
                name = name,
                createdUtc = DateTime.UtcNow.ToString("o"),
                seed = seed,
                restCircumference = sim.Settings.restCircumference,
                points = new List<Vector2>(sim.GetFlatShape()),
            };
        }

        public float Perimeter => PerimeterOf(points);

        /// <summary>Length of a closed polyline.</summary>
        public static float PerimeterOf(IReadOnlyList<Vector2> pts)
        {
            if (pts == null) return 0f;
            float l = 0f;
            for (int i = 0; i < pts.Count; i++) l += Vector2.Distance(pts[i], pts[(i + 1) % pts.Count]);
            return l;
        }

        public Vector2 Centroid
        {
            get
            {
                Vector2 c = Vector2.zero;
                foreach (var p in points) c += p;
                return points.Count > 0 ? c / points.Count : c;
            }
        }

        /// <summary>Number of places the closed polyline crosses itself in the XZ plane.</summary>
        public int CountSelfIntersections() => CountSelfIntersections(points);

        public static int CountSelfIntersections(IReadOnlyList<Vector2> pts)
        {
            int n = pts.Count, count = 0;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % n];
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue; // adjacent through the wrap
                    if (SegmentsIntersect(a, b, pts[j], pts[(j + 1) % n])) count++;
                }
            }
            return count;
        }

        public static bool SegmentsIntersect(Vector2 p1, Vector2 p2, Vector2 q1, Vector2 q2)
        {
            float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
            float d1 = Cross(q1, q2, p1), d2 = Cross(q1, q2, p2);
            float d3 = Cross(p1, p2, q1), d4 = Cross(p1, p2, q2);
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) &&
                   ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
        }

        public string ToJson(bool pretty = true) => JsonUtility.ToJson(this, pretty);

        public static BandShape FromJson(string json) => JsonUtility.FromJson<BandShape>(json);

        /// <summary>
        /// Folder for saved shapes. In the Editor this is inside the project so saved throws become
        /// test inputs for the track generator; in builds it is the persistent data path.
        /// </summary>
        public static string DefaultFolder
        {
            get
            {
#if UNITY_EDITOR
                return Path.Combine(Application.dataPath, "_Game", "Data", "BandShapes");
#else
                return Path.Combine(Application.persistentDataPath, "BandShapes");
#endif
            }
        }

        public string Save(string folder = null)
        {
            folder ??= DefaultFolder;
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, $"{name}_{DateTime.Now:yyyyMMdd_HHmmss_fff}.json");
            File.WriteAllText(file, ToJson());
            return file;
        }

        public static BandShape Load(string path) => FromJson(File.ReadAllText(path));
    }
}
