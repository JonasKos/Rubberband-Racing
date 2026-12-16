using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RubberbandRacing.Look
{
    /// <summary>
    /// The circuit's look (plan M6e): stylised sky, a strong warm sun with crisp shadows out to ~600 m, trilight ambient
    /// from the sky colours, a light horizon haze (fog whose colour is also the sky's horizon, so the far ground melts
    /// into it), a reflection probe rendered once the world stands, and a post-processing Volume (tonemapping, contrast,
    /// bloom, vignette) with speed effects (motion blur and speed lines that grow with speed).
    /// <para>The floor scene and the circuit share one camera and one scene, so this switches the environment:
    /// <see cref="Enter"/> at the dive's swap or when the chase cam starts, <see cref="Exit"/> when going back to the
    /// floor. Everything it changes is saved and restored, including the shared URP asset's shadow settings (an asset,
    /// so it would otherwise stay changed after Play mode).</para>
    /// <para>Shadow range and cascades, anti-aliasing, motion blur and the probe's resolution come from the graphics
    /// preset (<see cref="GraphicsQuality"/>, M6l) and follow it when the quality level changes.</para>
    /// </summary>
    public class CircuitLook : MonoBehaviour
    {
        [Header("Sky and haze")]
        public Material skyMaterial;
        [Tooltip("Haze colour: the fog and the sky's horizon.")]
        public Color hazeColor = new Color(0.78f, 0.86f, 0.94f);
        [Tooltip("Exponential-squared fog: clear up close, the horizon fully hazed by the far clip (8 km).")]
        public float fogDensity = 0.00026f;

        [Header("Sun")]
        public Light sun;
        [Tooltip("Sun elevation above the horizon (°).")]
        public float sunElevation = 23f;
        [Tooltip("Sun compass direction (°).")]
        public float sunYaw = 22f;
        public Color sunColor = new Color(1f, 0.9f, 0.775f);
        public float sunIntensity = 3.05f;

        [Header("Ambient (trilight)")]
        public Color ambientSky = new Color(0.52f, 0.66f, 0.91f);
        public Color ambientEquator = new Color(0.58f, 0.66f, 0.78f);
        public Color ambientGround = new Color(0.27f, 0.29f, 0.25f);
        public float ambientIntensity = 1f;

        [Header("Post-processing")]
        public VolumeProfile profile;
        [Tooltip("Exposure under the shared ACES tonemapping on the floor, chosen so the floor keeps about the brightness it had without post.")]
        public float floorExposure = 0.8f;

        [Header("Speed effects")]
        [Tooltip("Speed (m/s) where the effects start, and where they are full.")]
        public Vector2 speedRange = new Vector2(45f, 90f);
        public float maxMotionBlur = 0.18f;
        public Material speedLineMaterial;
        public float maxSpeedLines = 70f;

        public static CircuitLook Instance { get; private set; }
        public bool Active { get; private set; }
        internal float Haze => _haze;
        internal GraphicsQuality.Preset Preset { get; private set; }
        internal readonly CircuitRayTracing Rays = new CircuitRayTracing();
        internal Vector3 CloudField { get; private set; }
        /// <summary>How far the lighting and post have blended from the floor's towards the circuit's (0..1).</summary>
        public float BlendAmount { get; private set; }

        Volume _volume, _baseVolume;
        VolumeProfile _profileInstance, _baseProfile;
        MotionBlur _blur;
        Material _sky;
        ReflectionProbe _probe;
        ParticleSystem _lines;
        float _speed, _haze = 1f;
        bool _saved;

        // Saved floor state
        Camera _cam;
        Material _savedSky;
        Texture _savedReflection;
        bool _savedFog;
        FogMode _savedFogMode;
        Color _savedFogColor, _savedAmbSky, _savedAmbEq, _savedAmbGround, _savedSunColor;
        float _savedFogDensity, _savedAmbIntensity, _savedSunIntensity, _savedShadowDistance;
        AmbientMode _savedAmbMode;
        DefaultReflectionMode _savedReflMode;
        Quaternion _savedSunRot;
        LightShadows _savedSunShadows;
        float _savedSunShadowStrength;
        int _savedCascades;
        float _savedSplit2;
        Vector2 _savedSplits3;
        Vector3 _savedSplits;
        CameraClearFlags _savedClear;
        bool _savedPost;
        AntialiasingMode _savedAa;
        UniversalRenderPipelineAsset _urp;

        void Awake()
        {
            Instance = this;
            QualitySettings.activeQualityLevelChanged += OnQualityChanged;
            if (!sun) sun = RenderSettings.sun;
            if (!sun)
                foreach (var l in FindObjectsByType<Light>())
                    if (l.type == LightType.Directional) { sun = l; break; }

            if (skyMaterial)
            {
                _sky = new Material(skyMaterial) { name = skyMaterial.name + " (runtime)" };
                Track.ParkToys.ConfigureSky(_sky);
                CloudField = new Vector3(_sky.GetFloat("_CloudScale"), _sky.GetFloat("_CloudSpeed"), _sky.GetFloat("_CloudCover"));
            }
            if (profile)
            {
                // A copy, so the speed effects can change it without touching the asset.
                _profileInstance = Instantiate(profile);
                _profileInstance.TryGet(out _blur);
                var go = new GameObject("CircuitVolume");
                go.transform.SetParent(transform, false);
                _volume = go.AddComponent<Volume>();
                _volume.isGlobal = true;
                _volume.priority = 10f;
                _volume.sharedProfile = _profileInstance;
                _volume.weight = 0f;
            }

            // Both worlds share one tonemapper. Volume blending can't interpolate an enum (the tonemapping mode switches
            // as soon as a volume's weight is above 0), so a circuit-only ACES would snap on at the start of the dive.
            // This base volume gives the floor the same ACES, with its own exposure; the circuit profile then only
            // blends floats over it (exposure, contrast, saturation, bloom, vignette).
            _baseProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _baseProfile.name = "LookBase (runtime)";
            _baseProfile.Add<Tonemapping>(true).mode.value = TonemappingMode.ACES;
            _baseProfile.Add<ColorAdjustments>(true).postExposure.value = floorExposure;
            var baseGo = new GameObject("LookBaseVolume");
            baseGo.transform.SetParent(transform, false);
            _baseVolume = baseGo.AddComponent<Volume>();
            _baseVolume.isGlobal = true;
            _baseVolume.priority = 0f;
            _baseVolume.sharedProfile = _baseProfile;
            var cam = Camera.main;
            if (cam) cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }

        /// <summary>
        /// Blends the lighting (sun, ambient) and the post-processing from the floor's towards the circuit's, while the
        /// floor is still on screen (the dive before the swap). Without it the swap changes the grass colour in one
        /// frame: the floor has no post and a weaker sun. Sky, fog and shadow range switch at <see cref="Enter"/>; they
        /// don't show while the camera looks down at the floor.
        /// </summary>
        public void Blend(Camera cam, float amount)
        {
            if (Active) return;
            float k = Mathf.Clamp01(amount);
            if (k <= 0f && !_saved) return;
            if (!_saved) { _cam = cam; Save(); }
            BlendAmount = k;
            if (_cam)
            {
                var data = _cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                ApplyAntialiasing(data);
            }
            if (_volume) _volume.weight = k;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(SavedAmbient(_savedAmbSky), ambientSky * ambientIntensity, k);
            RenderSettings.ambientEquatorColor = Color.Lerp(SavedAmbient(_savedAmbEq), ambientEquator * ambientIntensity, k);
            RenderSettings.ambientGroundColor = Color.Lerp(SavedAmbient(_savedAmbGround), ambientGround * ambientIntensity, k);
            if (sun)
            {
                sun.transform.rotation = Quaternion.Slerp(_savedSunRot, SunRotation(), k);
                sun.color = Color.Lerp(_savedSunColor, sunColor, k);
                sun.intensity = Mathf.Lerp(_savedSunIntensity, sunIntensity, k);
            }
        }

        // The floor's ambient as trilight colours (it is trilight already; a flat or skybox floor falls back to its sky colour).
        Color SavedAmbient(Color c) => (_savedAmbMode == AmbientMode.Trilight ? c : _savedAmbSky) * _savedAmbIntensity;

        /// <summary>
        /// Scales the haze (0..1). The dive fades it in after the swap: at the swap the camera is still kilometres up,
        /// and full haze there would grey the ground in one frame (the floor before it has none).
        /// </summary>
        public void SetHaze(float amount)
        {
            _haze = Mathf.Clamp01(amount);
            if (Active) RenderSettings.fogDensity = HazeDensity;
        }

        // Leave a little more contrast in the wooded slopes, especially during the aerial reveal.
        float HazeDensity => fogDensity * _haze * 0.94f;

        /// <summary>Switch to the circuit look for <paramref name="cam"/> (idempotent).</summary>
        public void Enter(Camera cam)
        {
            if (Active) return;
            Active = true;
            if (!_saved) { _cam = cam; Save(); }
            BlendAmount = 1f;

            if (_sky)
            {
                RenderSettings.skybox = _sky;
                _sky.SetVector("_SunDirection", -(SunRotation() * Vector3.forward));
                _sky.SetColor("_SunColor", sunColor);
            }
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = HazeDensity;
            RenderSettings.fogColor = hazeColor;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambientSky * ambientIntensity;
            RenderSettings.ambientEquatorColor = ambientEquator * ambientIntensity;
            RenderSettings.ambientGroundColor = ambientGround * ambientIntensity;
            // The bare sky already matches the flat lawn at the swap. Keep it as the
            // fallback while the full-height track's probe renders one face at a time.
            if (_skyCube && _skyCube.IsCreated())
            {
                RenderSettings.customReflectionTexture = _skyCube;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            }
            else RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            if (sun)
            {
                sun.transform.rotation = SunRotation();
                sun.color = sunColor;
                sun.intensity = sunIntensity;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.78f;
            }
            ApplyShadows();
            if (_cam)
            {
                _cam.clearFlags = CameraClearFlags.Skybox;
                var data = _cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                ApplyAntialiasing(data);
            }
            if (_volume) _volume.weight = 1f;
            if (!_skyCube) DynamicGI.UpdateEnvironment();
            EnsureSpeedLines();
            SetSpeed(0f);
        }

        /// <summary>Back to the floor's environment (idempotent).</summary>
        public void Exit()
        {
            Rays.Release();
            _haze = 1f;
            if (!Active && !_saved) return;
            Active = false;
            BlendAmount = 0f;
            if (_volume) _volume.weight = 0f;
            if (_lines) { _lines.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); _lines.transform.SetParent(transform, false); }
            if (_probe) _probe.gameObject.SetActive(false);
            Restore();
            DynamicGI.UpdateEnvironment();
        }

        /// <summary>
        /// Renders the reflection probe once (call when the world stands at full height around the start). Normally one
        /// face per frame; <paramref name="immediate"/> renders all six at once (the dive's swap, M6i: until the probe
        /// is ready, glossy surfaces show the stale default reflection as a cyan cast, which on the stand roofs, caps
        /// and arches popped ~40 frames after the swap).
        /// </summary>
        /// <param name="forward">The driving direction there: the probe goes <see cref="ProbeSetBack"/> behind, over the
        /// grid, so the start arch isn't overhead (right under it, the arch's accent paint filled the top of every
        /// reflection: car roofs and lakes looked tinted all lap).</param>
        public void RefreshReflections(Vector3 around, Vector3 forward, bool immediate = false)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude > 1e-4f) around -= forward.normalized * ProbeSetBack;
            if (!Active) return;
            if (!_probe)
            {
                var go = new GameObject("CircuitReflections");
                go.transform.SetParent(transform, false);
                _probe = go.AddComponent<ReflectionProbe>();
                _probe.mode = ReflectionProbeMode.Realtime;
                _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                _probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
                _probe.resolution = GraphicsQuality.Current.reflectionResolution;
                _probe.size = new Vector3(20000f, 6000f, 20000f);
                _probe.clearFlags = ReflectionProbeClearFlags.Skybox;
                _probe.hdr = true;
                _probe.nearClipPlane = 1f;
                _probe.farClipPlane = 8000f;
                _probe.shadowDistance = 300f;
                _probe.importance = 0;
            }
            _probe.timeSlicingMode = immediate ? ReflectionProbeTimeSlicingMode.NoTimeSlicing : ReflectionProbeTimeSlicingMode.IndividualFaces;
            _probe.gameObject.SetActive(true);
            _probe.transform.position = around + Vector3.up * 3f;
            _probe.RenderProbe();
            RenderSkyCube();
        }

        // Prime only the selected high-end path, before the first round. A separate
        // untagged camera never participates in the player's DLAA history.
        internal void PrimeCircuit(Track.TrackArt art, Material paint)
        {
            if (Active || _saved || !art || !art.road) return;
            var root = new GameObject("Circuit shader warm-up");
            var camera = root.AddComponent<Camera>();
            camera.enabled = false;
            var target = RenderTexture.GetTemporary(128, 128, 24, RenderTextureFormat.ARGBHalf);
            camera.targetTexture = target;
            camera.farClipPlane = 32f;
            camera.transform.position = Vector3.up * 2000f;
            try
            {
                var mesh = Vehicle.CarModelMeshes.Body(0);
                Renderer Sample(Material material, float x)
                {
                    var go = new GameObject("Sample", typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(root.transform, false);
                    go.transform.localPosition = new Vector3(x, -.5f, 10f);
                    go.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var part = go.GetComponent<MeshRenderer>();
                    part.sharedMaterial = material;
                    return part;
                }
                var road = Sample(art.road, -3f);
                if (paint) Sample(paint, 0f);
                if (art.dressing) Sample(art.dressing, 3f);
                Enter(camera);
                RenderSkyCube();
                if (art.foliage && art.foliage.enableInstancing && SystemInfo.supportsInstancing)
                {
                    // Warm the instanced depth, shadow and colour variants too. Otherwise
                    // the first growing tree can trigger driver compilation during the dive.
                    var tree = Track.FoliageMeshes.Get(Track.FoliageKind.Broadleaf, 0);
                    var matrix = Matrix4x4.TRS(camera.transform.position + new Vector3(0f, -3f, 15f),
                        Quaternion.identity, Vector3.one * .35f);
                    var rp = new RenderParams(art.foliage) { camera = camera,
                        shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
                    Graphics.RenderMeshInstanced(rp, tree, 0, new[] { matrix });
                }
                Rays.Prime(camera, road);
                camera.Render();
            }
            finally
            {
                Exit();
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                root.SetActive(false);
                Destroy(root);
            }
        }

        internal bool HasSky => _skyCube && _skyCube.IsCreated();
        RenderTexture _skyCube;
        static readonly int SkyCubeId = Shader.PropertyToID("_RbrSkyCube");

        /// <summary>
        /// The bare sky as a small cubemap (<c>_RbrSkyCube</c>) for the lakes (M6m): the probe at the start sees stands,
        /// arches and tree lines all round, which a lake out in the park would never reflect.
        /// </summary>
        void RenderSkyCube()
        {
            if (!_skyCube)
            {
                _skyCube = new RenderTexture(128, 128, 16, RenderTextureFormat.ARGBHalf)
                {
                    name = "RbrSkyCube", dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = true,
                };
                _skyCube.Create();
            }
            var go = new GameObject("SkyCubeCamera");
            go.transform.SetParent(transform, false);
            var c = go.AddComponent<Camera>();
            c.enabled = false;
            c.cullingMask = 0;
            c.clearFlags = CameraClearFlags.Skybox;
            c.nearClipPlane = 0.1f;
            c.farClipPlane = 10f;
            c.RenderToCubemap(_skyCube, 63);
            Destroy(go);
            Shader.SetGlobalTexture(SkyCubeId, _skyCube);
        }

        /// <summary>How far behind the start the reflection probe is rendered (m).</summary>
        public const float ProbeSetBack = 40f;

        /// <summary>The followed car's speed (m/s) drives motion blur and speed lines.</summary>
        public void SetSpeed(float metresPerSecond)
        {
            _speed = metresPerSecond;
            float k = Mathf.Clamp01(Mathf.InverseLerp(speedRange.x, speedRange.y, metresPerSecond));
            k *= k;
            if (_blur) _blur.intensity.value = GraphicsQuality.Current.motionBlur ? maxMotionBlur * k : 0f;
            if (_lines)
            {
                var em = _lines.emission;
                em.rateOverTime = Active ? maxSpeedLines * k : 0f;
            }
        }

        Quaternion SunRotation() => Quaternion.Euler(sunElevation, sunYaw, 0f);

        // ── Graphics preset (M6l) ──
        // Each quality level has its own URP asset; the circuit's shadow range is written into the active one (and
        // restored): URP has no per-camera shadow distance, and the floor needs its own 14 m.
        void SaveShadows()
        {
            _urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (!_urp) return;
            _savedShadowDistance = _urp.shadowDistance;
            _savedCascades = _urp.shadowCascadeCount;
            _savedSplit2 = _urp.cascade2Split;
            _savedSplits3 = _urp.cascade3Split;
            _savedSplits = _urp.cascade4Split;
        }

        void RestoreShadows()
        {
            if (!_urp) return;
            _urp.shadowDistance = _savedShadowDistance;
            _urp.shadowCascadeCount = _savedCascades;
            _urp.cascade2Split = _savedSplit2;
            _urp.cascade3Split = _savedSplits3;
            _urp.cascade4Split = _savedSplits;
            _urp = null;
        }

        void ApplyShadows()
        {
            Preset = GraphicsQuality.Current;
            if (!_urp) return;
            var q = Preset;
            float d = q.shadowDistance;
            Vector3 ends = GraphicsQuality.CascadeEnds(d, q.shadowCascades) / d;
            _urp.shadowDistance = d;
            _urp.shadowCascadeCount = Mathf.Clamp(q.shadowCascades, 1, 4);
            _urp.cascade2Split = ends.x;
            _urp.cascade3Split = new Vector2(ends.x, ends.y);
            _urp.cascade4Split = ends;
        }

        static void ApplyAntialiasing(UniversalAdditionalCameraData data)
        {
            var q = GraphicsQuality.Current;
            data.antialiasing = q.antialiasing;
            data.antialiasingQuality = q.antialiasingQuality;
        }

        /// <summary>The quality level changed: move the circuit's shadow settings to the new level's URP asset.</summary>
        void OnQualityChanged(int from, int to)
        {
            if (!_saved) return;
            RestoreShadows();
            SaveShadows();
            if (!Active && BlendAmount <= 0f) return;
            if (Active) ApplyShadows();
            if (_cam) ApplyAntialiasing(_cam.GetUniversalAdditionalCameraData());
            if (_probe) _probe.resolution = GraphicsQuality.Current.reflectionResolution;
            SetSpeed(_speed);
        }

        void EnsureSpeedLines()
        {
            if (!speedLineMaterial || !_cam) return;
            if (!_lines)
            {
                var go = new GameObject("SpeedLines");
                _lines = go.AddComponent<ParticleSystem>();
                _lines.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _lines.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startLifetime = 0.4f;
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.05f);
                main.startColor = new Color(1f, 1f, 1f, 0.15f);
                main.maxParticles = 200;
                main.playOnAwake = false;
                var shape = _lines.shape;
                // A ring ahead of the camera; the particles fly past it, spreading outward on screen.
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = 14.5f;
                shape.radiusThickness = 0.17f;
                shape.position = new Vector3(0f, 0f, 42f);
                shape.rotation = Vector3.zero;
                var vel = _lines.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = vel.y = new ParticleSystem.MinMaxCurve(0f);
                vel.z = new ParticleSystem.MinMaxCurve(-120f);
                var col = _lines.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var r = _lines.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.045f;
                r.lengthScale = 1f;
                r.sharedMaterial = speedLineMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            // The shape's circle lies in XY of the system; forward (Z) is the camera's view axis.
            _lines.transform.SetParent(_cam.transform, false);
            _lines.transform.localPosition = Vector3.zero;
            _lines.transform.localRotation = Quaternion.identity;
            _lines.Play();
        }

        void Save()
        {
            _saved = true;
            _savedSky = RenderSettings.skybox;
            _savedFog = RenderSettings.fog;
            _savedFogMode = RenderSettings.fogMode;
            _savedFogColor = RenderSettings.fogColor;
            _savedFogDensity = RenderSettings.fogDensity;
            _savedAmbMode = RenderSettings.ambientMode;
            _savedAmbSky = RenderSettings.ambientSkyColor;
            _savedAmbEq = RenderSettings.ambientEquatorColor;
            _savedAmbGround = RenderSettings.ambientGroundColor;
            _savedAmbIntensity = RenderSettings.ambientIntensity;
            _savedReflMode = RenderSettings.defaultReflectionMode;
            _savedReflection = RenderSettings.customReflectionTexture;
            if (sun)
            {
                _savedSunRot = sun.transform.rotation;
                _savedSunColor = sun.color;
                _savedSunIntensity = sun.intensity;
                _savedSunShadows = sun.shadows;
                _savedSunShadowStrength = sun.shadowStrength;
            }
            SaveShadows();
            if (_cam)
            {
                _savedClear = _cam.clearFlags;
                var data = _cam.GetUniversalAdditionalCameraData();
                _savedPost = data.renderPostProcessing;
                _savedAa = data.antialiasing;
            }
        }

        void Restore()
        {
            if (!_saved) return;
            _saved = false;
            RenderSettings.skybox = _savedSky;
            RenderSettings.fog = _savedFog;
            RenderSettings.fogMode = _savedFogMode;
            RenderSettings.fogColor = _savedFogColor;
            RenderSettings.fogDensity = _savedFogDensity;
            RenderSettings.ambientMode = _savedAmbMode;
            RenderSettings.ambientSkyColor = _savedAmbSky;
            RenderSettings.ambientEquatorColor = _savedAmbEq;
            RenderSettings.ambientGroundColor = _savedAmbGround;
            RenderSettings.ambientIntensity = _savedAmbIntensity;
            RenderSettings.defaultReflectionMode = _savedReflMode;
            RenderSettings.customReflectionTexture = _savedReflection;
            if (sun)
            {
                sun.transform.rotation = _savedSunRot;
                sun.color = _savedSunColor;
                sun.intensity = _savedSunIntensity;
                sun.shadows = _savedSunShadows;
                sun.shadowStrength = _savedSunShadowStrength;
            }
            RestoreShadows();
            if (_cam)
            {
                _cam.clearFlags = _savedClear;
                var data = _cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = _savedPost;
                data.antialiasing = _savedAa;
            }
        }

        // The URP asset is shared and persistent: never leave it changed (Play mode exit, scene unload, quit).
        void OnDisable() => Exit();
        void OnApplicationQuit() => Exit();

        void OnDestroy()
        {
            QualitySettings.activeQualityLevelChanged -= OnQualityChanged;
            Exit();
            if (Instance == this) Instance = null;
            if (_profileInstance) Destroy(_profileInstance);
            if (_baseProfile) Destroy(_baseProfile);
            if (_sky) Destroy(_sky);
            if (_lines) Destroy(_lines.gameObject);
            if (_skyCube) { _skyCube.Release(); Destroy(_skyCube); }
        }
    }
}
