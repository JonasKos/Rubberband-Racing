using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>
    /// Builds the boxy placeholder F1 car (body collider, CarController, wheel pivots, primitive visuals).
    /// Used once from the Editor to make the Car prefab; the art pass replaces the visuals in M6.
    /// </summary>
    public static class PlaceholderCarBuilder
    {
        public const int CarLayer = 2; // Ignore Raycast: wheels of all cars skip car bodies

        public static GameObject Build(CarSpec spec, Material body, Material dark, PhysicsMaterial bodyPhysics = null)
        {
            var root = new GameObject("Car") { layer = CarLayer };
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = spec.mass;
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.5f, 0.05f);
            box.size = new Vector3(1.95f, 0.55f, 5.5f);
            if (bodyPhysics) box.sharedMaterial = bodyPhysics;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            Part(visual, PrimitiveType.Cube, "Monocoque", new Vector3(0f, 0.4f, 0.2f), new Vector3(0.9f, 0.35f, 3.2f), body);
            Part(visual, PrimitiveType.Cube, "Nose", new Vector3(0f, 0.33f, 2.4f), new Vector3(0.5f, 0.22f, 1.4f), body);
            Part(visual, PrimitiveType.Cube, "Sidepods", new Vector3(0f, 0.38f, -0.3f), new Vector3(1.5f, 0.35f, 1.6f), body);
            Part(visual, PrimitiveType.Cube, "EngineCover", new Vector3(0f, 0.65f, -0.8f), new Vector3(0.6f, 0.5f, 1.6f), body);
            Part(visual, PrimitiveType.Cube, "FrontWing", new Vector3(0f, 0.12f, 2.85f), new Vector3(1.9f, 0.05f, 0.5f), dark);
            Part(visual, PrimitiveType.Cube, "RearWing", new Vector3(0f, 0.95f, -2.35f), new Vector3(1.0f, 0.05f, 0.4f), dark);
            Part(visual, PrimitiveType.Cube, "EndplateL", new Vector3(-0.5f, 0.8f, -2.35f), new Vector3(0.04f, 0.35f, 0.5f), dark);
            Part(visual, PrimitiveType.Cube, "EndplateR", new Vector3(0.5f, 0.8f, -2.35f), new Vector3(0.04f, 0.35f, 0.5f), dark);
            Part(visual, PrimitiveType.Sphere, "Helmet", new Vector3(0f, 0.72f, 0.3f), Vector3.one * 0.3f, dark);

            var car = root.AddComponent<CarController>();
            car.spec = spec;
            string[] names = { "Wheel FL", "Wheel FR", "Wheel RL", "Wheel RR" };
            for (int i = 0; i < 4; i++)
            {
                var pivot = new GameObject(names[i]).transform;
                pivot.SetParent(root.transform, false);
                pivot.localPosition = new Vector3((i % 2 == 0 ? -0.5f : 0.5f) * spec.trackWidth, spec.wheelRadius, (i < 2 ? 0.5f : -0.5f) * spec.wheelbase);
                var tyre = Part(pivot, PrimitiveType.Cylinder, "Tyre", Vector3.zero, new Vector3(spec.wheelRadius * 2f, 0.19f, spec.wheelRadius * 2f), dark);
                tyre.localRotation = Quaternion.Euler(0f, 0f, 90f);
                car.wheelVisuals[i] = pivot;
            }
            root.AddComponent<CarPlayerInput>();
            return root;
        }

        static Transform Part(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.layer = CarLayer;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (mat) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go.transform;
        }
    }
}
