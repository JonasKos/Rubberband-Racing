using UnityEngine;

namespace RubberbandRacing.Band
{
    /// <summary>
    /// The shared floor the bands are thrown onto: a ground plane with a play mat. A band that settles
    /// with any part outside the mat is "off the floor" (free rethrow). Builds its own visuals.
    /// </summary>
    public class PlayArea : MonoBehaviour
    {
        [Tooltip("Mat size in metres (X × Z).")]
        public Vector2 matSize = new Vector2(2.4f, 3f);
        [Tooltip("Where throws start: above the near edge of the mat.")]
        public Vector3 launchPoint = new Vector3(0f, 0.32f, -1.75f);
        public Material groundMaterial;
        public Material matMaterial;

        public static PlayArea Instance { get; private set; }

        public Vector3 MatCenter => transform.position;
        public Rect MatRect => new Rect(MatCenter.x - matSize.x * 0.5f, MatCenter.z - matSize.y * 0.5f, matSize.x, matSize.y);

        void Awake()
        {
            Instance = this;
            // The bedroom (M6k) builds the floor and rug itself; these are the placeholder visuals without it.
            if (!GetComponent<Floor.Bedroom>()) BuildVisuals();
        }

        public bool Contains(Vector2 xz) => MatRect.Contains(xz);

        public bool ContainsAll(Vector2[] pts)
        {
            var r = MatRect;
            foreach (var p in pts) if (!r.Contains(p)) return false;
            return true;
        }

        /// <summary>Intersects a ray with the floor plane (y = 0).</summary>
        public static bool RaycastFloor(Ray ray, out Vector3 point, float height = 0f)
        {
            point = default;
            if (Mathf.Abs(ray.direction.y) < 1e-5f) return false;
            float t = (height - ray.origin.y) / ray.direction.y;
            if (t < 0f) return false;
            point = ray.origin + ray.direction * t;
            return true;
        }

        void BuildVisuals()
        {
            // Ground (wooden floor), slightly below the mat to avoid z-fighting.
            var ground = GameObject.CreatePrimitive(PrimitiveType.Quad);
            ground.name = "Ground";
            ground.transform.SetParent(transform, false);
            ground.transform.localPosition = new Vector3(0f, -0.0005f, 0f);
            ground.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ground.transform.localScale = new Vector3(14f, 14f, 1f);
            Destroy(ground.GetComponent<Collider>());
            var gr = ground.GetComponent<MeshRenderer>();
            if (groundMaterial)
            {
                gr.sharedMaterial = new Material(groundMaterial) { mainTexture = FloorTextures.Planks() };
                gr.sharedMaterial.mainTextureScale = new Vector2(7f, 7f);
            }

            // Play mat with a printed border and a cm grid for scale.
            var mat = GameObject.CreatePrimitive(PrimitiveType.Quad);
            mat.name = "Mat";
            mat.transform.SetParent(transform, false);
            mat.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            mat.transform.localScale = new Vector3(matSize.x, matSize.y, 1f);
            Destroy(mat.GetComponent<Collider>());
            var mr = mat.GetComponent<MeshRenderer>();
            if (matMaterial) mr.sharedMaterial = new Material(matMaterial) { mainTexture = FloorTextures.Mat(matSize) };
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(transform.position, new Vector3(matSize.x, 0.001f, matSize.y));
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(launchPoint, 0.03f);
        }
    }

    /// <summary>Cheap procedural textures so the floor has a sense of scale before the art pass.</summary>
    static class FloorTextures
    {
        public static Texture2D Planks()
        {
            const int w = 256, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, name = "Planks" };
            var px = new Color32[w * h];
            var baseCol = new Color(0.55f, 0.38f, 0.24f);
            const int planks = 4;
            for (int y = 0; y < h; y++)
            {
                int plank = y * planks / h;
                float plankTint = 0.85f + 0.15f * Mathf.PerlinNoise(plank * 3.1f, 0.5f);
                for (int x = 0; x < w; x++)
                {
                    float grain = Mathf.PerlinNoise(x * 0.02f + plank * 10f, y * 0.4f) * 0.25f;
                    float c = plankTint * (0.85f + grain);
                    bool seam = y % (h / planks) == 0 || ((x + plank * 97) % w) == 0;
                    var col = baseCol * (seam ? 0.45f : c);
                    col.a = 1f;
                    px[y * w + x] = col;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        public static Texture2D Mat(Vector2 size)
        {
            const int ppm = 400; // pixels per metre
            int w = Mathf.RoundToInt(size.x * ppm), h = Mathf.RoundToInt(size.y * ppm);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Mat", anisoLevel = 8 };
            var px = new Color32[w * h];
            var felt = new Color(0.14f, 0.32f, 0.22f);
            var line = new Color(0.85f, 0.88f, 0.82f);
            int border = Mathf.RoundToInt(0.03f * ppm);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float n = 0.92f + 0.08f * Mathf.PerlinNoise(x * 0.15f, y * 0.15f);
                Color c = felt * n;
                bool edge = x < border || y < border || x >= w - border || y >= h - border;
                bool grid10 = x % (ppm / 10) == 0 || y % (ppm / 10) == 0; // 10 cm grid
                bool grid1 = x % (ppm / 100) == 0 || y % (ppm / 100) == 0; // 1 cm grid
                if (edge) c = line;
                else if (grid10) c = Color.Lerp(c, line, 0.3f);
                else if (grid1) c = Color.Lerp(c, line, 0.05f);
                c.a = 1f;
                px[y * w + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }
    }
}
