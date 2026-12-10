using RubberbandRacing.Vehicle;
using UnityEngine;

namespace RubberbandRacing.Dev
{
    /// <summary>
    /// Dev check for network proxies (M6j): makes this car a kinematic proxy (no CarController running) that copies a
    /// source car's pose with a sideways offset, the way NetworkCar shows remote cars. Its wheels should still steer,
    /// spin and follow the ground (CarModel), and its brakes glow (CarFeel's estimate).
    /// </summary>
    public class ProxyMirror : MonoBehaviour
    {
        public Transform source;
        public Vector3 offset = new Vector3(-6f, 0.02f, 0f);
        Rigidbody _rb;

        public static ProxyMirror Spawn(CarController prefab, Transform source)
        {
            var car = Instantiate(prefab);
            car.name = "Car (proxy mirror)";
            car.enabled = false;
            var rb = car.GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            foreach (var c in car.GetComponentsInChildren<Collider>()) c.enabled = false;
            if (car.TryGetComponent<CarPlayerInput>(out var input)) input.enabled = false;
            var m = car.gameObject.AddComponent<ProxyMirror>();
            m.source = source;
            m._rb = rb;
            return m;
        }

        void FixedUpdate()
        {
            if (!source) return;
            _rb.MovePosition(source.TransformPoint(offset));
            _rb.MoveRotation(source.rotation);
        }
    }
}
