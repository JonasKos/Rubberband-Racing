using UnityEngine;
using UnityEngine.InputSystem;

namespace RubberbandRacing.Vehicle
{
    /// <summary>Local driver: keyboard (WASD / arrows) or gamepad (triggers + left stick) → <see cref="CarController.input"/>.</summary>
    [RequireComponent(typeof(CarController))]
    public class CarPlayerInput : MonoBehaviour
    {
        [Range(0f, 0.5f)] public float stickDeadzone = 0.08f;
        CarController _car;

        void Awake() => _car = GetComponent<CarController>();

        void Update()
        {
            float throttle = 0f, brake = 0f, steer = 0f;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle = 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) brake = 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;
            }
            var pad = Gamepad.current;
            if (pad != null)
            {
                throttle = Mathf.Max(throttle, pad.rightTrigger.ReadValue());
                brake = Mathf.Max(brake, pad.leftTrigger.ReadValue());
                float x = pad.leftStick.x.ReadValue();
                if (Mathf.Abs(x) > stickDeadzone) steer = Mathf.Clamp(steer + Mathf.Sign(x) * (Mathf.Abs(x) - stickDeadzone) / (1f - stickDeadzone), -1f, 1f);
            }
            _car.input = new CarInput { throttle = throttle, brake = brake, steer = steer };
        }

        void OnDisable()
        {
            if (_car) _car.input = default;
        }
    }
}
