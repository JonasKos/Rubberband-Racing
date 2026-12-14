using RubberbandRacing.Band;
using RubberbandRacing.Look;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RubberbandRacing.Floor
{
    /// <summary>
    /// The child's bedroom around the play rug (plan M6k). On the <see cref="PlayArea"/> object: builds the room from
    /// <see cref="BedroomPlan"/> / <see cref="BedroomMeshes"/> with generated textures (<see cref="RoomTextures"/>),
    /// sets the floor's light (low warm sun through the window, a soft warm room ambient) and its own post-processing
    /// (soft bloom, warm white balance, a gentle vignette, and a tilt-shift depth of field focused on what the camera
    /// looks at). The circuit's look (<see cref="CircuitLook"/>) blends over it in the dive: this volume's weight is
    /// 1 − that blend, and the depth of field closes down to nothing before the swap.
    /// <para>The dive's material morph (<see cref="SetMorph"/>): the rug and floor turn into the stadium lawn from the
    /// start point outward, and furniture and toys flatten into it as the front passes (all in the Room shader).</para>
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class Bedroom : MonoBehaviour
    {
        [Header("Materials")]
        [Tooltip("RubberbandRacing/Room: copied per surface with its generated texture.")]
        public Material room;
        [Tooltip("Illustrated throw surface. Leave empty for a procedurally drawn town.")]
        public Texture2D playmat;
        [Tooltip("RubberbandRacing/ContactShadow: the soft shadow under the bands.")]
        public Material contactShadow;

        [Header("Light")]
        [Tooltip("The sun comes in through the window in the left wall: elevation and compass direction it shines towards (°).")]
        public float sunElevation = 34f;
        public float sunYaw = 72f;
        public Color sunColor = new Color(1f, 0.86f, 0.68f);
        public float sunIntensity = 1.7f;
        public Color ambientSky = new Color(0.78f, 0.74f, 0.7f);
        public Color ambientEquator = new Color(0.7f, 0.6f, 0.5f);
        public Color ambientGround = new Color(0.42f, 0.32f, 0.24f);
        public float ambientIntensity = 0.8f;
        [Tooltip("A soft warm fill from the room (no shadows), so the corners away from the window aren't dull.")]
        public float fillIntensity = 0.35f;

        [Header("Post")]
        public float bloom = 0.35f;
        public float warmth = 14f;
        public float vignette = 0.22f;
        public float saturation = 6f;
        [Tooltip("Depth of field: lens focal length (mm) and the most blur in the distance (fraction of the screen height).")]
        public float focalLength = 50f;
        public float maxBlur = 0.012f;

        public static Bedroom Instance { get; private set; }
        public BedroomPlan Plan { get; private set; }

        static readonly int MorphId = Shader.PropertyToID("_RbrMorph");
        static readonly int MorphGrassId = Shader.PropertyToID("_RbrMorphGrass");

        Volume _volume, _dofVolume;
        VolumeProfile _profile, _dofProfile;
        DepthOfField _dof;
        float _aimFocus = 1f;
        Light _fill, _sun;
        ParticleSystem _dust;
        [Tooltip("Shadow strength of the sun in the room; it fades to none over the dive (sunlight floods in as the room melts away).")]
        public float shadowStrength = 0.9f;
        Camera _cam;
        readonly System.Collections.Generic.List<Object> _owned = new System.Collections.Generic.List<Object>();

        void Awake()
        {
            Instance = this;
            SetMorph(Vector3.zero, 0f, Color.black);
            var area = GetComponent<PlayArea>();
            Plan = BedroomPlan.Make(area ? area.matSize : new Vector2(2.4f, 3f));
            if (contactShadow) BandRenderer.ContactShadowMaterial = contactShadow;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Build();
            Debug.Log($"[Bedroom] Built in {sw.ElapsedMilliseconds} ms");
            SetupLight();
            SetupPost();
        }

        void Start()
        {
            // The player's hand: a cartoon hand cursor (hidden while the race hides the floor).
            if (!HandCursor.Instance && BandToyManager.Instance) BandToyManager.Instance.gameObject.AddComponent<HandCursor>();
            var look = CircuitLook.Instance;
            if (look && look.speedLineMaterial) WindowDust(look.speedLineMaterial);
        }

        // Fine specks picked out by the shaft of sunlight. Stay behind the hand and
        // close to the floor, with no emission in the overhead transition.
        void WindowDust(Material material)
        {
            var go = new GameObject("Window dust");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(-.65f, .43f, .19f);
            _dust = go.AddComponent<ParticleSystem>();
            _dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _dust.main;
            main.startSize = new ParticleSystem.MinMaxCurve(.003f, .012f);
            main.startSpeed = 0;
            main.startLifetime = 4f;
            main.startColor = new Color(1f, .91f, .66f, .62f);
            main.prewarm = true;
            main.maxParticles = 64;
            var em = _dust.emission;
            em.rateOverTime = 16;
            var shape = _dust.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.68f, .75f, 1.49f);
            var vel = _dust.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(.02f, .106f);
            vel.y = new ParticleSystem.MinMaxCurve(-.027f, .043f);
            vel.z = new ParticleSystem.MinMaxCurve(-.054f, .033f);
            var size = _dust.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(
                new Keyframe(0, 0), new Keyframe(.48f, 1), new Keyframe(1, 0)));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            _dust.Play();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            SetMorph(Vector3.zero, 0f, Color.black);
            foreach (var o in _owned) if (o) Destroy(o);
        }

        // ── Build ────────────────────────────────────────────────────────────────────────────
        Material _props;
        /// <summary>The material for vertex-coloured props (the props atlas), shared with the hand.</summary>
        public Material PropsMaterial
        {
            get
            {
                if (!_props && room) _props = Owned(new Material(room) { name = "BedroomProps", mainTexture = Owned(RoomTextures.PropsAtlas()) });
                return _props;
            }
        }

        T Owned<T>(T o) where T : Object { _owned.Add(o); return o; }

        void Build()
        {
            if (!room) { Debug.LogWarning("[Bedroom] No room material"); return; }
            var p = Plan;
            var weave = Owned(RoomTextures.Weave());

            var floorMat = Owned(new Material(room) { name = "BedroomFloor", mainTexture = Owned(RoomTextures.Planks()) });
            floorMat.SetFloat("_MorphSurface", 1f);
            floorMat.SetTexture("_DetailMap", weave);
            floorMat.SetFloat("_DetailScale", 40f);
            floorMat.SetFloat("_DetailStrength", 0.12f);
            floorMat.SetTexture("_FloorShade", Owned(RoomTextures.FloorShade(p)));
            floorMat.SetVector("_RoomRect", new Vector4(p.room.xMin, p.room.yMin, 1 / p.room.width, 1 / p.room.height));

            var rugMat = Owned(new Material(room) { name = "Rug", mainTexture = playmat ? playmat : Owned(RoomTextures.Rug(p.rugSize)) });
            rugMat.SetFloat("_MorphSurface", 1f);
            rugMat.SetTexture("_DetailMap", weave);
            rugMat.SetFloat("_DetailScale", 160f);
            rugMat.SetFloat("_DetailStrength", 0.28f);

            var wallMat = Owned(new Material(room) { name = "Wallpaper", mainTexture = Owned(RoomTextures.Wallpaper()) });

            Part("Floor", BedroomMeshes.Floor(p), floorMat, ShadowCastingMode.Off);
            Part("Rug", BedroomMeshes.Rug(p), rugMat, ShadowCastingMode.Off);
            Part("Walls", BedroomMeshes.Walls(p), wallMat, ShadowCastingMode.TwoSided);
            Part("Props", BedroomMeshes.Props(p), PropsMaterial, ShadowCastingMode.On);
            Part("RoomShadow", BedroomMeshes.Ceiling(p), PropsMaterial, ShadowCastingMode.ShadowsOnly);
        }

        void Part(string name, Mesh mesh, Material mat, ShadowCastingMode shadows)
        {
            Owned(mesh);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows;
        }

        // ── Light and post ───────────────────────────────────────────────────────────────────
        void SetupLight()
        {
            var sun = RenderSettings.sun;
            if (!sun)
                foreach (var l in FindObjectsByType<Light>())
                    if (l.type == LightType.Directional) { sun = l; break; }
            _sun = sun;
            if (sun)
            {
                sun.transform.rotation = Quaternion.Euler(sunElevation, sunYaw, 0f);
                sun.color = sunColor;
                sun.intensity = sunIntensity;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = shadowStrength;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambientSky * ambientIntensity;
            RenderSettings.ambientEquatorColor = ambientEquator * ambientIntensity;
            RenderSettings.ambientGroundColor = ambientGround * ambientIntensity;

            // A soft warm light from the room's middle, a little above head height.
            var go = new GameObject("RoomFill");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(Plan.room.center.x + 0.6f, 2.2f, Plan.room.center.y - 0.4f);
            _fill = go.AddComponent<Light>();
            _fill.type = LightType.Point;
            _fill.range = 7f;
            _fill.color = new Color(0.86f, 0.91f, 1f);
            _fill.intensity = fillIntensity;
            _fill.shadows = LightShadows.None;
        }

        void SetupPost()
        {
            _profile = Owned(ScriptableObject.CreateInstance<VolumeProfile>());
            _profile.name = "FloorLook (runtime)";
            var b = _profile.Add<Bloom>(true);
            b.intensity.value = bloom;
            b.threshold.value = 0.95f;
            b.scatter.value = 0.75f;
            var wb = _profile.Add<WhiteBalance>(true);
            wb.temperature.value = warmth;
            var v = _profile.Add<Vignette>(true);
            v.intensity.value = vignette;
            v.smoothness.value = 0.5f;
            var ca = _profile.Add<ColorAdjustments>(false);
            ca.saturation.overrideState = true;
            ca.saturation.value = saturation;
            _volume = MakeVolume("FloorVolume", _profile, 5f);

            // Depth of field on its own volume: it is closed down by its parameters, not by blending (a blend towards
            // the defaults would mean a 10 m focus at toy scale: everything blurred).
            _dofProfile = Owned(ScriptableObject.CreateInstance<VolumeProfile>());
            _dofProfile.name = "FloorDof (runtime)";
            _dof = _dofProfile.Add<DepthOfField>(true);
            _dof.mode.value = DepthOfFieldMode.Bokeh;
            _dof.focalLength.value = focalLength;
            _dofVolume = MakeVolume("FloorDofVolume", _dofProfile, 6f);
        }

        Volume MakeVolume(string name, VolumeProfile profile, float priority)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = priority;
            vol.sharedProfile = profile;
            vol.weight = 1f;
            return vol;
        }

        void LateUpdate()
        {
            if (!_cam) _cam = Camera.main;
            var look = CircuitLook.Instance;
            float circuit = look ? (look.Active ? 1f : look.BlendAmount) : 0f;
            if (_volume) _volume.weight = 1f - circuit;
            if (_dust)
            {
                var size = _dust.sizeOverLifetime;
                size.sizeMultiplier = 1 - circuit;
            }
            if (_fill) { _fill.enabled = circuit < 1f; _fill.intensity = fillIntensity * (1f - circuit); }
            // Before the swap the lawn would sit in the room's shadow (walls, ceiling) and pop into sun at the swap: the
            // room's shadow fades out with the circuit's light coming in. (The circuit sets its own strength at the swap,
            // when its world is still flat; CircuitLook restores this one on the way back.)
            if (_sun && look && !look.Active) _sun.shadowStrength = shadowStrength * (1f - circuit);
            UpdateDof(1f - circuit);
        }

        /// <summary>
        /// Focus on where the camera looks at the floor; the aperture is chosen so the far blur is about
        /// <see cref="maxBlur"/> of the screen at any distance (tilt-shift, not a smear when close up). It fades by
        /// shortening the lens, so it is gone before the swap.
        /// </summary>
        void UpdateDof(float strength)
        {
            if (!_dof || !_cam) return;
            bool on = strength > 0.001f && _cam.isActiveAndEnabled && Look.GraphicsQuality.Current.floorDepthOfField; // off on Low (M6l)
            _dof.active = on;
            if (!on) return;
            var t = _cam.transform;
            float focus = PlayArea.RaycastFloor(new Ray(t.position, t.forward), out var hit) ? Vector3.Distance(t.position, hit) : 1f;
            // Focus on the band being looked at when it is on screen (in the hand, flying, being tugged).
            var mgr = BandToyManager.Instance;
            var band = mgr ? mgr.ViewedBand : null;
            if (band && band.isActiveAndEnabled)
            {
                Vector3 subject = band.State == BandState.InHand ? band.HandPoint : band.GetBounds().center;
                Vector3 local = t.InverseTransformPoint(subject);
                if (local.z > 0.02f && Mathf.Abs(local.x) < local.z && Mathf.Abs(local.y) < local.z) focus = local.z;
            }
            focus = Mathf.Max(0.1f, focus);
            float f = Mathf.Lerp(1f, focalLength, strength * strength) / 1000f;
            // Keep the toy cars and the rug's roads legible behind the band while lining up a throw.
            _aimFocus = Mathf.MoveTowards(_aimFocus, band && band.State == BandState.InHand ? 1f : 0f, Time.deltaTime * 4f);
            float blur = maxBlur * Mathf.Lerp(1f, 0.32f, _aimFocus);
            float n = f * f / (Mathf.Max(blur, 1e-4f) * 0.024f * Mathf.Max(focus - f, 1e-3f));
            _dof.focusDistance.value = focus;
            _dof.focalLength.value = f * 1000f;
            _dof.aperture.value = Mathf.Clamp(n, 1f, 32f);
        }

        // ── Dive morph ───────────────────────────────────────────────────────────────────────
        /// <summary>
        /// The dive's material morph: inside <paramref name="radius"/> of <paramref name="center"/> (floor space) the
        /// rug and floor are lawn of <paramref name="grass"/> colour and the props lie flat. Radius 0 = off.
        /// </summary>
        public static void SetMorph(Vector3 center, float radius, Color grass)
        {
            Shader.SetGlobalVector(MorphId, new Vector4(center.x, 0f, center.z, radius));
            // A global colour isn't converted from sRGB like a material's colour property: convert it here, so the lawn
            // matches the stadium grass material it stands for.
            Shader.SetGlobalVector(MorphGrassId, QualitySettings.activeColorSpace == ColorSpace.Linear ? (Vector4)grass.linear : (Vector4)grass);
        }
    }
}
