using System.IO;
using RubberbandRacing.Vehicle;
using UnityEditor;
using UnityEngine;

namespace RubberbandRacing.EditorTools
{
    /// <summary>
    /// Builds the car's art (plan M6j): the CarPaint material, the effect materials (sparks, flames, speed trails), the
    /// smoke flipbook, and rewires Car.prefab (NetworkCar.prefab is a variant of it): the placeholder primitives go,
    /// <see cref="CarModel"/> builds the generated car at runtime. Safe to run again.
    /// </summary>
    public static class CarArtBuilder
    {
        const string CarDir = "Assets/_Game/Art/Car", VfxDir = "Assets/_Game/Art/VFX";
        const string PrefabPath = "Assets/_Game/Prefabs/Car.prefab";

        [MenuItem("Rubberband Racing/Build car art")]
        public static void Build()
        {
            Directory.CreateDirectory(CarDir);
            Directory.CreateDirectory(VfxDir + "/Textures");
            AssetDatabase.Refresh();

            var paint = LoadOrCreate(CarDir + "/Car.mat", Shader.Find("RubberbandRacing/CarPaint"));
            var fx = Shader.Find("RubberbandRacing/Fx");
            var dot = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Materials/Textures/SoftDot.png");
            var spark = Fx(VfxDir + "/Spark.mat", fx, dot, Color.white, true);
            var flame = Fx(VfxDir + "/Flame.mat", fx, dot, Color.white, true);
            var trail = Fx(VfxDir + "/SpeedTrail.mat", fx, null, Color.white, false);

            var puffs = SaveTexture(VfxDir + "/Textures/SmokePuffs.png", 512, SmokePuff);
            var smoke = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Smoke.mat");
            if (smoke && puffs)
            {
                smoke.SetTexture("_BaseMap", puffs);
                EditorUtility.SetDirty(smoke);
            }

            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var old = root.transform.Find("Visual");
                if (old) Object.DestroyImmediate(old.gameObject);
                var car = root.GetComponent<CarController>();
                foreach (var pivot in car.wheelVisuals)
                    if (pivot)
                        for (int i = pivot.childCount - 1; i >= 0; i--) Object.DestroyImmediate(pivot.GetChild(i).gameObject);
                var model = root.GetComponent<CarModel>();
                if (!model) model = root.AddComponent<CarModel>();
                model.paint = paint;
                var effects = root.GetComponent<CarEffects>();
                if (effects)
                {
                    effects.sparkMaterial = spark;
                    effects.flameMaterial = flame;
                    effects.trailMaterial = trail;
                    effects.smokeTiles = 4;
                }
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Car art built.");
        }

        static Material LoadOrCreate(string path, Shader shader)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            return m;
        }

        static Material Fx(string path, Shader shader, Texture2D tex, Color tint, bool additive)
        {
            var m = LoadOrCreate(path, shader);
            m.SetTexture("_MainTex", tex);
            m.SetColor("_Tint", tint);
            m.SetFloat("_SrcBlend", additive ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.renderQueue = 3000;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A 4 × 4 flipbook of soft, lumpy smoke puffs (white, shape in alpha).</summary>
        static Color SmokePuff(int x, int y, int size)
        {
            const int tiles = 4;
            int tile = size / tiles;
            int tx = x / tile, ty = y / tile, k = ty * tiles + tx;
            float u = (x % tile + 0.5f) / tile * 2f - 1f, v = (y % tile + 0.5f) / tile * 2f - 1f;
            var rng = new System.Random(1000 + k);
            float a = 0f;
            // A few overlapping soft blobs make a billowy outline.
            for (int b = 0; b < 6; b++)
            {
                float bx = (float)(rng.NextDouble() * 0.7 - 0.35), by = (float)(rng.NextDouble() * 0.7 - 0.35);
                float r = 0.32f + (float)rng.NextDouble() * 0.22f;
                float d2 = ((u - bx) * (u - bx) + (v - by) * (v - by)) / (r * r);
                a = Mathf.Max(a, Mathf.Exp(-d2 * 2.2f));
            }
            // Fine noise for texture, a soft fade to the tile's edge.
            float n = Mathf.PerlinNoise(x * 0.045f + k * 7.1f, y * 0.045f + k * 3.3f);
            a *= Mathf.Lerp(0.65f, 1.1f, n);
            a *= Mathf.Clamp01((1f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) * 6f);
            float shade = Mathf.Lerp(0.82f, 1f, Mathf.Clamp01(0.5f + v * 0.4f + (n - 0.5f) * 0.6f));
            return new Color(shade, shade, shade, Mathf.Clamp01(a));
        }

        static Texture2D SaveTexture(string path, int size, System.Func<int, int, int, Color> sample)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    px[y * size + x] = sample(x, y, size);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
