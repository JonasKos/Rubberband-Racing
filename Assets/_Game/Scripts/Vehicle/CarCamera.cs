using UnityEngine;

namespace RubberbandRacing.Vehicle
{
    /// <summary>
    /// Chase camera: trails the car's heading with a little lag, follows height changes (bridges) smoothly
    /// and widens the FOV with speed. Placeholder until the Cinemachine rig of M5/M6.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CarCamera : MonoBehaviour
    {
        public CarController target;
        public float distance = 7.5f;
        public float height = 2.4f;
        public float lookAhead = 6f;
        public float lookHeight = 1.0f;
        [Tooltip("Seconds for the camera's yaw to catch up with the car.")]
        public float yawLag = 0.15f;
        public float heightLag = 0.25f;
        public float baseFov = 62f;
        public float fastFov = 76f;
        public float fastSpeed = 90f;
        public Color skyColor = new Color(0.56f, 0.71f, 0.88f);

        Camera _cam;
        float _yaw, _yawVel, _y, _yVel;
        Color _savedBackground;
        CameraClearFlags _savedClear;

        void Awake() => _cam = GetComponent<Camera>();

        void OnEnable()
        {
            if (!_cam) _cam = GetComponent<Camera>();
            _savedBackground = _cam.backgroundColor;
            _savedClear = _cam.clearFlags;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = skyColor;
            Snap();
        }

        void OnDisable()
        {
            if (!_cam) return;
            _cam.backgroundColor = _savedBackground;
            _cam.clearFlags = _savedClear;
        }

        /// <summary>Jump straight behind the car (spawn, reset).</summary>
        public void Snap()
        {
            if (!target) return;
            _yaw = target.transform.eulerAngles.y;
            _y = target.transform.position.y;
            _yawVel = _yVel = 0f;
            if (!_cam) _cam = GetComponent<Camera>();
            _cam.orthographic = false;
            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 8000f;
            LateUpdate();
        }

        void LateUpdate()
        {
            if (!target) return;
            Transform t = target.transform;
            Vector3 flatFwd = Vector3.ProjectOnPlane(t.forward, Vector3.up);
            float carYaw = flatFwd.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(flatFwd).eulerAngles.y : _yaw;
            // Reversing: look the other way so you can see where you go.
            if (target.ForwardSpeed < -3f) carYaw += 180f;
            _yaw = Mathf.SmoothDampAngle(_yaw, carYaw, ref _yawVel, yawLag);
            _y = Mathf.SmoothDamp(_y, t.position.y, ref _yVel, heightLag);

            Quaternion yawRot = Quaternion.Euler(0f, _yaw, 0f);
            Vector3 pivot = new Vector3(t.position.x, _y, t.position.z);
            Vector3 camPos = pivot + yawRot * new Vector3(0f, height, -distance);
            Vector3 look = pivot + yawRot * new Vector3(0f, lookHeight, lookAhead);
            transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(look - camPos, Vector3.up));

            float speed = target.Body ? target.Body.linearVelocity.magnitude : 0f;
            _cam.fieldOfView = Mathf.Lerp(baseFov, fastFov, Mathf.Clamp01(speed / fastSpeed));
        }
    }
}
