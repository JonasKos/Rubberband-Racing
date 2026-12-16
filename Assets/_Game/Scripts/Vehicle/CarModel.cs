using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>
    /// The race car's look (plan M6j): builds the generated body, wheels and suspension (<see cref="CarModelMeshes"/>)
    /// under the car with two LODs, paints the livery (band colour, accent, number and name decals), heats the brake
    /// discs and lights the rear light when braking, and animates the wheels of network proxies (steer, spin, suspension),
    /// which have no <see cref="CarController"/> running.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    [DefaultExecutionOrder(50)]
    public class CarModel : MonoBehaviour
    {
        public Material paint;
        [Tooltip("Screen height share below which the far LOD is used, and below which the car is culled.")]
        public float lod0Height = 0.09f, lod1Height = 0.006f;
        [Tooltip("Brake heat gained per second at full braking from high speed; heat lost per second (share).")]
        public float heatUp = 2.4f, coolDown = 0.5f;
        public Color defaultColor = new Color(0.85f, 0.12f, 0.08f);

        public Color PrimaryColor { get; private set; }
        // Reflections alone use the far LOD. Full lighting needs the near mesh for self-shadowing.
        internal Renderer[] ReflectionParts { get; private set; }
        internal Renderer[] LightingParts { get; private set; }
        internal Color AccentColor => _accent;
        internal static int ReflectionVersion { get; private set; }
        void OnEnable() => ReflectionVersion++;
        void OnDisable() => ReflectionVersion++;
        /// <summary>0..1 brake disc heat (glow), for effects.</summary>
        public float BrakeHeat => _heat;

        CarController _car;
        CarFeel _feel;
        CarContactShade _shade;
        readonly List<Renderer> _renderers = new List<Renderer>();
        MaterialPropertyBlock _mpb;
        Texture2D _decals;
        Color _accent;
        float _heat, _light, _proxySteer;
        readonly float[] _proxySpin = new float[4];

        struct Rod { public Transform t; public int wheel; public Vector3 mount, hubOffset; public bool steers; }
        readonly List<Rod> _rods = new List<Rod>();

        static readonly int SpeedId = Shader.PropertyToID("_SpeedKph");
        static readonly int PrimaryId = Shader.PropertyToID("_PrimaryColor"), AccentId = Shader.PropertyToID("_AccentColor"),
            DecalId = Shader.PropertyToID("_DecalMap"), HeatId = Shader.PropertyToID("_BrakeHeat"), LightId = Shader.PropertyToID("_BrakeLight");

        void Awake()
        {
            _car = GetComponent<CarController>();
            _feel = GetComponent<CarFeel>();
            Build();
        }

        void Start()
        {
            // Nobody painted it (a dev scene): the default livery.
            if (!_decals) SetLivery(defaultColor, CarDecals.NumberFor(0), "");
        }

        void OnDestroy()
        {
            if (_decals) Destroy(_decals);
            _shade?.Dispose();
        }

        void Build()
        {
            int layer = gameObject.layer;
            var root = new GameObject("Model") { layer = layer }.transform;
            root.SetParent(transform, false);
            var lod0 = new List<Renderer>();
            var lod1 = new List<Renderer>();
            lod0.Add(Part(root, "Body LOD0", CarModelMeshes.Body(0), true));
            lod1.Add(Part(root, "Body LOD1", CarModelMeshes.Body(1), true));

            var spec = _car.spec;
            for (int i = 0; i < 4; i++)
            {
                var pivot = _car.wheelVisuals != null && i < _car.wheelVisuals.Length ? _car.wheelVisuals[i] : null;
                if (!pivot) continue;
                bool front = i < 2;
                float mirror = i % 2 == 0 ? -1f : 1f; // left wheels: outer face towards -x
                for (int l = 0; l < 2; l++)
                {
                    var r = Part(pivot, "Wheel LOD" + l, CarModelMeshes.Wheel(front, l), true);
                    r.transform.localScale = new Vector3(mirror, 1f, 1f);
                    (l == 0 ? lod0 : lod1).Add(r);
                }

                // Suspension: upper and lower wishbones (two legs each), and a track rod on the fronts.
                Vector3 up = front ? CarModelMeshes.FrontUpperMount : CarModelMeshes.RearUpperMount;
                Vector3 lo = front ? CarModelMeshes.FrontLowerMount : CarModelMeshes.RearLowerMount;
                up.x *= mirror; lo.x *= mirror;
                float inset = -mirror * 0.07f;
                for (int leg = -1; leg <= 1; leg += 2)
                {
                    AddRod(root, lod0, i, up + new Vector3(0f, 0f, 0.24f * leg), new Vector3(inset, 0.11f, 0f), false);
                    AddRod(root, lod0, i, lo + new Vector3(0f, 0f, 0.26f * leg), new Vector3(inset, -0.11f, 0f), false);
                }
                if (front) AddRod(root, lod0, i, new Vector3(0.17f * mirror, 0.3f, 1.8f + 0.24f), new Vector3(inset, 0.0f, 0.12f), true);
                // Pushrod from the bottom of the upright up to the chassis (rear: to the rocker on the gearbox; M6m round 9).
                Vector3 push = front ? CarModelMeshes.FrontPushrodMount : CarModelMeshes.RearPushrodMount;
                push.x *= mirror;
                AddRod(root, lod0, i, push, new Vector3(inset, -0.1f, 0f), false);
            }

            var group = GetComponent<LODGroup>();
            if (!group) group = gameObject.AddComponent<LODGroup>();
            ReflectionParts = lod1.ToArray();
            LightingParts = lod0.ToArray();
            group.SetLODs(new[] { new LOD(lod0Height, LightingParts), new LOD(lod1Height, ReflectionParts) });
            group.RecalculateBounds();
        }

        void AddRod(Transform root, List<Renderer> lod, int wheel, Vector3 mount, Vector3 hubOffset, bool steers)
        {
            var r = Part(root, "Rod", CarModelMeshes.Rod(), false);
            lod.Add(r);
            _rods.Add(new Rod { t = r.transform, wheel = wheel, mount = mount, hubOffset = hubOffset, steers = steers });
        }

        Renderer Part(Transform parent, string name, Mesh mesh, bool shadows)
        {
            var go = new GameObject(name) { layer = gameObject.layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = paint;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderers.Add(r);
            return r;
        }

        /// <summary>Paint the car: band colour, race number and driver name.</summary>
        public void SetLivery(Color primary, int number, string driver)
        {
            PrimaryColor = primary;
            ReflectionVersion++;
            float lum = 0.2126f * primary.r + 0.7152f * primary.g + 0.0722f * primary.b;
            _accent = lum > 0.62f ? new Color(0.1f, 0.1f, 0.12f) : new Color(0.96f, 0.96f, 0.95f);
            _decals = CarDecals.Create(number, driver, _decals);
            Apply();
        }

        void Apply()
        {
            _mpb ??= new MaterialPropertyBlock();
            _mpb.SetColor(PrimaryId, PrimaryColor);
            _mpb.SetColor(AccentId, _accent);
            if (_decals) _mpb.SetTexture(DecalId, _decals);
            _mpb.SetFloat(HeatId, _heat);
            _mpb.SetFloat(LightId, _light);
            _mpb.SetFloat(SpeedId, _feel ? Mathf.Round(_feel.Speed * 3.6f) : 0f);
            foreach (var r in _renderers) if (r) r.SetPropertyBlock(_mpb);
        }

        void LateUpdate()
        {
            if (!_car.spec) return;
            float dt = Time.deltaTime;
            bool proxy = !_car.enabled || _car.Body.isKinematic;
            if (proxy && _feel) AnimateProxyWheels(dt);

            // Brakes: discs heat with braking at speed and cool off slowly; the rear light follows the pedal.
            float braking = _feel ? _feel.Braking : 0f, speed = _feel ? _feel.Speed : 0f;
            _heat = Mathf.Clamp01(_heat + braking * Mathf.InverseLerp(8f, 60f, speed) * heatUp * dt - _heat * coolDown * dt);
            _light = Mathf.MoveTowards(_light, braking > 0.08f ? 1f : 0f, dt * 12f);
            Apply();

            UpdateRods(proxy ? _proxySteer : _car.SteerAngle);
            if (_feel && _feel.Visible && Track.TrackWorld.Current)
            {
                if (_shade == null && Track.TrackWorld.Current.RoadMultiply)
                    _shade = new CarContactShade(transform, Track.TrackWorld.Current.RoadMultiply);
                _shade?.Update(_feel);
            }
        }

        Vector3 MountLocal(int i) => new Vector3(
            (i % 2 == 0 ? -0.5f : 0.5f) * _car.spec.trackWidth,
            _car.spec.mountHeight,
            (i < 2 ? 0.5f : -0.5f) * _car.spec.wheelbase);

        /// <summary>Proxies: steer estimated from the yaw rate (bicycle model), spin from speed, suspension from the ground rays.</summary>
        void AnimateProxyWheels(float dt)
        {
            var s = _car.spec;
            float v = _feel.ForwardSpeed;
            float yawRate = Vector3.Dot(_feel.AngularVelocity, transform.up);
            float target = Mathf.Abs(v) > 2f ? Mathf.Atan(s.wheelbase * yawRate / v) * Mathf.Rad2Deg : _proxySteer;
            target = Mathf.Clamp(target, -s.maxSteerAngle, s.maxSteerAngle);
            _proxySteer = Mathf.Lerp(_proxySteer, target, 1f - Mathf.Exp(-dt * 12f));
            for (int i = 0; i < 4; i++)
            {
                var vis = _car.wheelVisuals[i];
                if (!vis) continue;
                var w = _feel.Wheels[i];
                float drop = w.grounded ? Mathf.Clamp(w.hitDistance - s.wheelRadius, 0f, s.restLength) : s.restLength;
                _proxySpin[i] = Mathf.Repeat(_proxySpin[i] + v / s.wheelRadius * dt * Mathf.Rad2Deg, 360f);
                vis.localPosition = MountLocal(i) - Vector3.up * drop;
                float steer = i < 2 ? _proxySteer : 0f;
                vis.localRotation = Quaternion.Euler(0f, steer, 0f) * Quaternion.Euler(_proxySpin[i], 0f, 0f);
            }
        }

        void UpdateRods(float steer)
        {
            var steerRot = Quaternion.Euler(0f, steer, 0f);
            foreach (var rod in _rods)
            {
                var vis = _car.wheelVisuals[rod.wheel];
                if (!vis) continue;
                Vector3 off = rod.steers ? steerRot * rod.hubOffset : rod.hubOffset;
                Vector3 hub = vis.localPosition + off;
                Vector3 d = hub - rod.mount;
                float len = d.magnitude;
                if (len < 1e-4f) continue;
                rod.t.localPosition = rod.mount;
                rod.t.localRotation = Quaternion.LookRotation(d / len, Vector3.up);
                rod.t.localScale = new Vector3(1f, 1f, len);
            }
        }
    }
}
