using System.IO;
using RubberbandRacing.Track;
using UnityEditor;
using UnityEngine;

namespace RubberbandRacing.EditorTools
{
    /// <summary>
    /// Builds the race world's textures and materials (plan M6f) and the <see cref="TrackArt"/> asset that holds them:
    /// tileable asphalt, gravel and concrete (albedo + normal map, generated from noise, so no third-party assets),
    /// glossy kerbs, road paint and the racing-line multiply material. Safe to run again; it overwrites its own files.
    /// Menu: Rubberband Racing ▸ Build track art.
    /// </summary>
    public static class TrackArtBuilder
    {
        const string Folder = "Assets/_Game/Art/Track";
        const string Materials = "Assets/_Game/Materials";
        const string TerrainFolder = "Assets/_Game/Art/Terrain";

        [MenuItem("Rubberband Racing/Build track art")]
        public static string Build()
        {
            Directory.CreateDirectory(Folder);
            Directory.CreateDirectory(Folder + "/Textures");

            var asphaltA = SaveTexture("AsphaltAlbedo", 512, (x, y, s) => Asphalt(x, y, s, false), false);
            var asphaltN = SaveTexture("AsphaltNormal", 512, (x, y, s) => Asphalt(x, y, s, true), true, 1.4f);
            var gravelA = SaveTexture("GravelAlbedo", 512, (x, y, s) => Gravel(x, y, s, false), false);
            var gravelN = SaveTexture("GravelNormal", 512, (x, y, s) => Gravel(x, y, s, true), true, 3f);
            var concreteA = SaveTexture("ConcreteAlbedo", 256, (x, y, s) => Concrete(x, y, s), false);
            Directory.CreateDirectory(TerrainFolder + "/Textures");
            var grassA = SaveTexture("GrassAlbedo", 512, (x, y, s) => Grass(x, y, s, false), false, 1f, TerrainFolder);
            var grassN = SaveTexture("GrassNormal", 512, (x, y, s) => Grass(x, y, s, true), true, 2.5f, TerrainFolder);
            var noise = SaveTexture("GroundNoise", 256, (x, y, s) => { float n = Fbm((float)x / s, (float)y / s, 4, 5, 91); return new Color(n, n, n, 1f); }, false, 1f, TerrainFolder, linear: true);

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            // Road: existing material (the dive ribbon reads its colour), textured. M6m: a light grey stadium surface
            // (the reference look) instead of dark asphalt; the texture averages ~0.85.
            var road = Lit(Materials + "/Road.mat", lit, new Color(0.64f, 0.64f, 0.66f), 0.38f, asphaltA, asphaltN, 0.6f, new Vector2(3f, 3f));
            ApplySurface(road);
            var skirt = Lit(Materials + "/RoadSkirt.mat", lit, new Color(0.78f, 0.78f, 0.76f), 0.15f, concreteA, null, 0f, new Vector2(0.25f, 0.25f));
            var kerbRed = Lit(Materials + "/KerbRed.mat", lit, new Color(0.86f, 0.07f, 0.05f), 0.72f, null, null, 0f, Vector2.one);
            var kerbWhite = Lit(Materials + "/KerbWhite.mat", lit, new Color(0.93f, 0.93f, 0.93f), 0.72f, null, null, 0f, Vector2.one);
            var white = Lit(Folder + "/PaintWhite.mat", lit, new Color(0.92f, 0.92f, 0.9f), 0.5f, null, null, 0f, Vector2.one);
            var black = Lit(Folder + "/PaintBlack.mat", lit, new Color(0.04f, 0.04f, 0.045f), 0.5f, null, null, 0f, Vector2.one);
            var accent = Lit(Folder + "/PaintAccent.mat", lit, new Color(0.1f, 0.45f, 0.95f), 0.55f, null, null, 0f, Vector2.one);
            var gravel = Lit(Folder + "/Gravel.mat", lit, new Color(0.93f, 0.86f, 0.72f), 0.08f, gravelA, gravelN, 1f, Vector2.one);
            var concrete = Lit(Folder + "/Concrete.mat", lit, new Color(0.86f, 0.86f, 0.84f), 0.25f, concreteA, null, 0f, new Vector2(0.25f, 0.25f));

            var mulShader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "/RoadMultiply.shader");
            var line = LoadOrCreate(Folder + "/RacingLine.mat", mulShader);
            line.shader = mulShader;
            line.SetFloat("_Strength", 1f);
            EditorUtility.SetDirty(line);

            string artPath = Folder + "/TrackArt.asset";
            var art = AssetDatabase.LoadAssetAtPath<TrackArt>(artPath);
            if (!art) { art = ScriptableObject.CreateInstance<TrackArt>(); AssetDatabase.CreateAsset(art, artPath); }
            art.road = road;
            art.skirt = skirt;
            art.grass = AssetDatabase.LoadAssetAtPath<Material>(Materials + "/Grass.mat");
            art.ground = Ground(grassA, grassN, noise, art.grass);
            art.kerbRed = kerbRed;
            art.kerbWhite = kerbWhite;
            art.paintWhite = white;
            art.paintBlack = black;
            art.paintAccent = accent;
            art.gravel = gravel;
            art.concrete = concrete;
            art.racingLine = line;
            art.foliage = Foliage();
            art.water = Water(noise);
            art.dressing = Dressing();
            ConfigureVerge(art);
            // What the details fade in from at the dive's swap (M6f): colour maths in linear space, tint × texture mean.
            Color roadMean = Mean(asphaltA), gravelMean = Mean(gravelA);
            Color roadLin = road.GetColor("_BaseColor").linear, grassLin = art.grass ? art.grass.GetColor("_BaseColor").linear : new Color(0.05f, 0.15f, 0.03f);
            art.roadAverage = new Color(roadLin.r * roadMean.r, roadLin.g * roadMean.g, roadLin.b * roadMean.b).gamma;
            art.gravelAsGrass = new Color(grassLin.r / gravelMean.r, grassLin.g / gravelMean.g, grassLin.b / gravelMean.b).gamma;
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();
            return artPath;
        }

        public static void ConfigureVerge(TrackArt art)
        {
            Material Bind(string path)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path + ".shader");
                var material = LoadOrCreate(path + ".mat", shader);
                material.shader = shader;
                EditorUtility.SetDirty(material);
                return material;
            }
            art.verge = Bind(TerrainFolder + "/Verge");
            art.verge.enableInstancing = true;
            art.vergeContact = Bind(TerrainFolder + "/VergeContact");
            art.vergeContact.enableInstancing = true;
            art.catchNet = Bind(TracksideFolder + "/CatchNet");
            art.gravel.shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "/Runoff.shader");
            art.gravel.SetTexture("_NoiseTex", art.ground.GetTexture("_NoiseTex"));
            EditorUtility.SetDirty(art.gravel);
            EditorUtility.SetDirty(art);
        }

        /// <summary>Average linear colour of a texture (read from its PNG, so it needn't be readable).</summary>
        static Color Mean(Texture2D tex)
        {
            var t = new Texture2D(2, 2);
            t.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(tex)));
            var px = t.GetPixels();
            Color sum = Color.clear;
            foreach (var c in px) sum += c.linear;
            Object.DestroyImmediate(t);
            return sum / px.Length;
        }

        // ── materials ───────────────────────────────────────────────────────────────────────
        static readonly Color LawnColor = new Color(0.33f, 0.49f, 0.38f), OuterColor = new Color(0.38f, 0.49f, 0.37f);

        /// <summary>
        /// The terrain material (M6g) and the plain lawn material that matches it with its detail faded out (the
        /// dive's grass disc): lawn colour × the grass texture's mean.
        /// </summary>
        static Material Ground(Texture2D albedo, Texture2D normal, Texture2D noise, Material plainLawn)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(TerrainFolder + "/Ground.shader");
            var m = LoadOrCreate(TerrainFolder + "/Ground.mat", shader);
            m.shader = shader;
            Color mean = Mean(albedo);
            m.SetColor("_LawnColor", LawnColor);
            m.SetColor("_OuterColor", OuterColor);
            m.SetTexture("_GrassTex", albedo);
            m.SetTexture("_GrassNormal", normal);
            m.SetTexture("_NoiseTex", noise);
            m.SetVector("_GrassTexMean", new Vector4(mean.r, mean.g, mean.b, 1f));
            EditorUtility.SetDirty(m);
            if (plainLawn)
            {
                Color l = LawnColor.linear;
                var c = new Color(l.r * mean.r, l.g * mean.g, l.b * mean.b).gamma;
                plainLawn.SetColor("_BaseColor", c);
                plainLawn.SetColor("_Color", c);
                plainLawn.SetFloat("_Smoothness", m.GetFloat("_Smoothness"));
                EditorUtility.SetDirty(plainLawn);
            }
            return m;
        }

        const string FoliageFolder = "Assets/_Game/Art/Foliage";

        /// <summary>The instanced tree/bush material (M6h); the meshes are generated at runtime (FoliageMeshes).</summary>
        static Material Foliage()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(FoliageFolder + "/Foliage.shader");
            var m = LoadOrCreate(FoliageFolder + "/Foliage.mat", shader);
            m.shader = shader;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ── trackside dressing (M6i) ────────────────────────────────────────────────────────
        const string TracksideFolder = "Assets/_Game/Art/Trackside";

        /// <summary>The dressing material with its atlas (<see cref="StadiumAtlas"/>): tiles, sector labels, brand banners.</summary>
        /// <summary>The lakes' water (M6m).</summary>
        static Material Water(Texture2D noise)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(TerrainFolder + "/Water.shader");
            var m = LoadOrCreate(TerrainFolder + "/Water.mat", shader);
            m.shader = shader;
            m.SetTexture("_NoiseTex", noise);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Adds just the water material to the track art (without rebuilding the rest).</summary>
        public static void BuildWaterOnly()
        {
            var art = AssetDatabase.LoadAssetAtPath<TrackArt>(Folder + "/TrackArt.asset");
            art.water = Water(AssetDatabase.LoadAssetAtPath<Texture2D>(TerrainFolder + "/Textures/GroundNoise.png"));
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();
        }

        static Material Dressing()
        {
            Directory.CreateDirectory(TracksideFolder + "/Textures");
            var atlas = SaveAtlas();
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(TracksideFolder + "/Dressing.shader");
            var m = LoadOrCreate(TracksideFolder + "/Dressing.mat", shader);
            m.shader = shader;
            m.SetTexture("_BaseMap", atlas);
            m.SetColor("_BaseColor", Color.white);
            m.SetColor("_GlowColor", Color.white);
            m.SetFloat("_FadeToRoad", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void ApplySurface(Material road)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "/CircuitSurface.shader");
            if (!shader || ShaderUtil.ShaderHasError(shader)) throw new System.InvalidOperationException("Circuit surface shader is unavailable.");
            road.shader = shader;
            EditorUtility.SetDirty(road);
        }

        [MenuItem("Rubberband Racing/Art/Refresh circuit finishes")]
        public static void RefreshCircuitFinishes()
        {
            var road = AssetDatabase.LoadAssetAtPath<Material>(Materials + "/Road.mat");
            ApplySurface(road);
            AssetDatabase.SaveAssetIfDirty(road);
            SaveAtlas();
        }

        static Texture2D SaveAtlas()
        {
            int size = StadiumAtlas.Size;
            var px = new Color[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            void Fill(RectInt r, System.Func<float, float, Color> f)
            {
                // 4×4 supersampling for clean edges.
                for (int y = 0; y < r.height; y++)
                    for (int x = 0; x < r.width; x++)
                    {
                        Color sum = Color.clear;
                        for (int sy = 0; sy < 4; sy++)
                            for (int sx = 0; sx < 4; sx++)
                                sum += f((x + (sx + 0.5f) / 4f) / r.width, (y + (sy + 0.5f) / 4f) / r.height);
                        px[(r.y + y) * size + r.x + x] = sum / 16f;
                    }
            }
            Fill(StadiumAtlas.TilePx(0), (u, v) => Color.white);
            Fill(StadiumAtlas.TilePx(1), Chevrons);
            Fill(StadiumAtlas.TilePx(2), (u, v) => ((Mathf.FloorToInt(u * 4f) + Mathf.FloorToInt(v * 4f)) % 2 == 0) ? new Color(0.05f, 0.05f, 0.06f) : new Color(0.95f, 0.95f, 0.93f));
            Fill(StadiumAtlas.TilePx(3), (u, v) =>
            {
                // A 4 × 3 grid of round lamps on a dark panel.
                float gx = u * 4f, gy = v * 3f;
                float dx = gx - Mathf.Floor(gx) - 0.5f, dy = (gy - Mathf.Floor(gy) - 0.5f) * 0.75f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                return d < 0.3f ? Color.Lerp(Color.white, new Color(1f, 0.93f, 0.8f), d / 0.3f) : new Color(0.12f, 0.12f, 0.13f);
            });
            Fill(StadiumAtlas.TilePx(4), (u, v) =>
            {
                float d = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
                if (d < 0.40f) return Color.Lerp(Color.white, new Color(0.8f, 0.8f, 0.8f), d / 0.4f);
                return d < 0.46f ? new Color(0.35f, 0.35f, 0.36f) : new Color(0.06f, 0.06f, 0.07f);
            });
            DrawBanners(px, size);

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.SetPixels(px);
            tex.Apply();
            string path = TracksideFolder + "/Textures/DressingAtlas.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 8;
            imp.filterMode = FilterMode.Trilinear;
            imp.maxTextureSize = size;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Three black chevrons pointing right on white, drawn for a board 2.4 times wider than tall.</summary>
        static Color Chevrons(float u, float v)
        {
            const float Aspect = 2.4f;
            float x = u * Aspect, y = v;
            var black = new Color(0.04f, 0.04f, 0.05f);
            if (y < 0.06f || y > 0.94f || x < 0.06f || x > Aspect - 0.06f) return black;
            for (int k = 0; k < 3; k++)
            {
                float cx = 0.55f + k * 0.65f;
                float off = Mathf.Abs(y - 0.5f);
                if (off > 0.33f) continue;
                float line = cx + 0.2f - off * (0.4f / 0.33f);
                if (x <= line && x >= line - 0.2f) return black;
            }
            return Color.white;
        }

        // Bake the game's existing display face into the shared atlas. This also handles
        // rotated glyphs in Unity's dynamic font texture. No font dependency in the race.
        static void DrawBanners(Color[] px, int size)
        {
            const int em = 118;
            var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Game/Art/UI/Fonts/TitilliumWeb-Black.ttf");
            font.RequestCharactersInTexture(" ABCDEFGHIJKLMNOPQRSTUVWXYZ12", em);
            var source = font.material.mainTexture;
            var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            var atlas = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                atlas.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                for (int k = 1; k <= 2; k++)
                    Banner(StadiumAtlas.SectorPx(k), $"SECTOR {k}", new Color(0.045f, 0.059f, 0.088f), Color.white);
                for (int k = 0; k < StadiumAtlas.BrandCount; k++)
                    Banner(StadiumAtlas.BrandPx(k), StadiumAtlas.Brands[k], StadiumAtlas.BrandBack[k], StadiumAtlas.BrandText[k]);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(atlas);
            }

            void Banner(RectInt r, string text, Color back, Color fore)
            {
                var glyphs = new CharacterInfo[text.Length];
                int width = 0, lo = em, hi = -em;
                for (int i = 0; i < text.Length; i++)
                {
                    if (!font.GetCharacterInfo(text[i], out var ch, em)) throw new System.InvalidOperationException("Missing glyph " + text[i]);
                    glyphs[i] = ch;
                    width += ch.advance;
                    if (text[i] == ' ') continue;
                    lo = Mathf.Min(ch.minY, lo);
                    hi = Mathf.Max(ch.maxY, hi);
                }
                // The paired stripes repeat the sweep of the livery at both ends.
                float scale = Mathf.Min(r.height * 0.66f / (hi - lo), r.width * 0.72f / width);
                float start = (r.width - width * scale) * 0.5f;
                for (int y = 0; y < r.height; y++)
                    for (int x = 0; x < r.width; x++)
                    {
                        float edge = Mathf.Abs(x - r.width * 0.5f - (y - r.height * 0.5f) * 0.32f);
                        float d = r.width * 0.5f - edge;
                        float mark = d > 42f && d < 58f || d > 68f && d < 76f ? 0.94f : d < 27f ? 0.2f : 0f;
                        px[(r.y + y) * size + r.x + x] = Color.Lerp(back, fore, mark);
                    }
                foreach (var ch in glyphs)
                {
                    for (int y = 0; y < r.height; y++)
                    {
                        float dy = y + 0.5f - r.height * 0.5f;
                        float py = dy / scale + (hi + lo) * 0.5f;
                        if (py < ch.minY || py >= ch.maxY) continue;
                        float v = (py - ch.minY) / (ch.maxY - ch.minY);
                        Vector2 a = Vector2.Lerp(ch.uvBottomLeft, ch.uvTopLeft, v);
                        Vector2 b = Vector2.Lerp(ch.uvBottomRight, ch.uvTopRight, v);
                        float left = start + dy * 0.19f + ch.minX * scale;
                        float w = (ch.maxX - ch.minX) * scale;
                        for (int x = Mathf.CeilToInt(left - 0.5f); x + 0.5f < left + w; x++)
                        {
                            Vector2 uv = Vector2.Lerp(a, b, (x + 0.5f - left) / w);
                            int idx = (r.y + y) * size + r.x + x;
                            px[idx] = Color.Lerp(px[idx], fore, atlas.GetPixelBilinear(uv.x, uv.y).a);
                        }
                    }
                    start += ch.advance * scale;
                }
            }
        }

        static Material LoadOrCreate(string path, Shader shader)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            return m;
        }

        static Material Lit(string path, Shader lit, Color color, float smoothness, Texture2D albedo, Texture2D normal, float bump, Vector2 tiling)
        {
            var m = LoadOrCreate(path, lit);
            m.shader = lit;
            m.SetColor("_BaseColor", color);
            m.SetColor("_Color", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_BaseMap", albedo);
            m.SetTexture("_MainTex", albedo);
            m.SetTextureScale("_BaseMap", tiling);
            m.SetTextureScale("_MainTex", tiling);
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", bump);
            if (normal) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ── textures ────────────────────────────────────────────────────────────────────────
        /// <summary>Writes a PNG made from a sampler (returns a 0..1 colour, or a height for normal maps) and imports it.</summary>
        static Texture2D SaveTexture(string name, int size, System.Func<int, int, int, Color> sample, bool normal, float strength = 1f,
            string folder = Folder, bool linear = false)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, normal);
            var px = new Color[size * size];
            if (!normal)
            {
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++) px[y * size + x] = sample(x, y, size);
            }
            else
            {
                var hgt = new float[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++) hgt[y * size + x] = sample(x, y, size).r;
                float H(int x, int y) => hgt[((y + size) % size) * size + (x + size) % size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (H(x + 1, y) - H(x - 1, y)) * strength, dy = (H(x, y + 1) - H(x, y - 1)) * strength;
                        var n = new Vector3(-dx, -dy, 1f).normalized;
                        px[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                    }
            }
            tex.SetPixels(px);
            tex.Apply();
            string path = $"{folder}/Textures/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !normal && !linear;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 8;
            imp.filterMode = FilterMode.Trilinear;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // Tileable value noise: a lattice of `period` cells over the texture, wrapped.
        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
            }
        }

        static float Value(float u, float v, int period, int seed)
        {
            float x = u * period, y = v * period;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            int W(int a) => ((a % period) + period) % period;
            float a00 = Hash(W(x0), W(y0), seed), a10 = Hash(W(x0 + 1), W(y0), seed);
            float a01 = Hash(W(x0), W(y0 + 1), seed), a11 = Hash(W(x0 + 1), W(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a00, a10, fx), Mathf.Lerp(a01, a11, fx), fy);
        }

        static float Fbm(float u, float v, int period, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Value(u, v, period << o, seed + o * 17);
                norm += amp;
                amp *= 0.5f;
            }
            return sum / norm;
        }

        /// <summary>Fine, clean asphalt: mottling, a fine grain and scattered light/dark aggregate.</summary>
        static Color Asphalt(int x, int y, int size, bool height)
        {
            float u = (float)x / size, v = (float)y / size;
            float mottle = Fbm(u, v, 4, 3, 11) - 0.5f;
            float grain = Hash(x, y, 7) - 0.5f;
            float light = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.80f, 0.90f, Value(u, v, 160, 21)));
            float dark = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.80f, 0.92f, Value(u, v, 200, 33)));
            // M6m: the stadium surface is laid in slabs (the reference look): a thin sawn joint along two tile
            // edges (the road texture tiles 3 × 3 across the road's width, so slabs are ~4 m), slightly darker.
            int ex = Mathf.Min(x, size - 1 - x), ey = Mathf.Min(y, size - 1 - y);
            float joint = Mathf.Max(ex < 2 ? 1f - ex * 0.4f : 0f, ey < 2 ? 1f - ey * 0.4f : 0f);
            if (height)
            {
                float h = 0.5f + 0.16f * light + 0.12f * dark + 0.12f * grain - 0.35f * joint; // finer, calmer surface
                return new Color(h, h, h, 1f);
            }
            float g = (0.85f + 0.08f * mottle + 0.06f * grain + 0.06f * light - 0.08f * dark) * (1f - 0.32f * joint);
            return new Color(g, g, g * 1.01f, 1f);
        }

        /// <summary>Bright pea gravel: round stones (cellular) in warm beige tones with dark gaps.</summary>
        static Color Gravel(int x, int y, int size, bool height)
        {
            const int Cells = 48;
            float u = (float)x / size * Cells, v = (float)y / size * Cells;
            int cx = Mathf.FloorToInt(u), cy = Mathf.FloorToInt(v);
            float best = 9f, second = 9f;
            int bx = 0, by = 0;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int gx = cx + dx, gy = cy + dy;
                    int wx = ((gx % Cells) + Cells) % Cells, wy = ((gy % Cells) + Cells) % Cells;
                    float px = gx + 0.15f + 0.7f * Hash(wx, wy, 41), py = gy + 0.15f + 0.7f * Hash(wx, wy, 43);
                    float d = (px - u) * (px - u) + (py - v) * (py - v);
                    if (d < best) { second = best; best = d; bx = wx; by = wy; }
                    else if (d < second) second = d;
                }
            float edge = Mathf.Sqrt(second) - Mathf.Sqrt(best);
            float stone = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.22f, edge));
            if (height) { float h = stone * (0.6f + 0.4f * Mathf.Sqrt(Mathf.Max(0f, 1f - best * 2.5f))); return new Color(h, h, h, 1f); }
            float tone = Hash(bx, by, 47);
            var c = Color.Lerp(new Color(0.80f, 0.72f, 0.58f), new Color(0.98f, 0.94f, 0.86f), tone);
            if (Hash(bx, by, 53) > 0.85f) c = new Color(0.62f, 0.58f, 0.54f);
            c *= 0.85f + 0.15f * Hash(x, y, 59);
            return Color.Lerp(new Color(0.35f, 0.30f, 0.24f), c, stone);
        }

        /// <summary>
        /// Close-mown grass seen from above, mostly brightness (the shader sets the hue): clumps, fine blades as short
        /// streaks in random directions, a little yellow/blue-green variation and dark gaps between blades.
        /// </summary>
        static Color Grass(int x, int y, int size, bool height)
        {
            float u = (float)x / size, v = (float)y / size;
            float clump = Fbm(u, v, 24, 3, 101);
            float fine = Value(u, v, 180, 103);
            // Blades: value noise stretched along one axis or the other, mixed by a slow mask (integer stretches keep
            // it tileable).
            float mask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.65f, Fbm(u, v, 6, 2, 107)));
            float blade = Mathf.Lerp(Value(u * 4f, v, 64, 109), Value(u, v * 4f, 64, 111), mask);
            float lum = 0.55f + 0.35f * blade + 0.15f * (clump - 0.5f) + 0.1f * (fine - 0.5f);
            if (height) { float h = 0.5f * blade + 0.3f * clump + 0.2f * fine; return new Color(h, h, h, 1f); }
            lum *= 0.9f + 0.2f * Hash(x, y, 113);
            float hue = Fbm(u, v, 8, 2, 127);
            var tint = Color.Lerp(new Color(0.86f, 1f, 0.92f), new Color(1.12f, 1.02f, 0.72f), hue);
            float g = Mathf.Clamp(lum, 0.25f, 1.15f);
            return new Color(Mathf.Clamp01(g * tint.r), Mathf.Clamp01(g * tint.g), Mathf.Clamp01(g * tint.b), 1f);
        }

        /// <summary>Smooth light concrete with a faint cloudy variation.</summary>
        static Color Concrete(int x, int y, int size)
        {
            float u = (float)x / size, v = (float)y / size;
            float g = 0.9f + 0.08f * (Fbm(u, v, 4, 4, 71) - 0.5f) + 0.04f * (Hash(x, y, 73) - 0.5f);
            return new Color(g, g, g * 0.99f, 1f);
        }
    }
}
