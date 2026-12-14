using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RubberbandRacing.Core
{
    /// <summary>
    /// One place for mouse/keyboard vs gamepad, so the whole game can be played with either.
    /// The pad drives a virtual pointer (left stick, A/RT = press) that stands in for the mouse on the rug.
    /// While a menu has the pad (<see cref="PadInMenu"/>, set by the UI's pad navigation) gameplay ignores the pad.
    /// The device used last wins: touching the mouse or keyboard hands control back to them.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class GameInput : MonoBehaviour
    {
        /// <summary>Pointer speed at full stick (screen heights per second).</summary>
        public const float CursorSpeed = 0.85f;
        public const float StickDeadzone = 0.15f;

        static GameInput s_instance;
        static Vector2 s_cursor;
        static bool s_cursorPlaced;
        static bool s_menuLatch;
        static bool s_inMenu;

        /// <summary>True when the gamepad was used last (hints, cursor and controllers switch on this).</summary>
        public static bool UsingPad { get; private set; }
        public static Gamepad Pad => Gamepad.current;

        /// <summary>A menu owns the pad: its sticks and buttons don't reach gameplay this frame.</summary>
        public static bool PadInMenu
        {
            get => s_inMenu;
            set { s_inMenu = value; if (value) s_menuLatch = true; }
        }

        /// <summary>A text field has the keyboard: game hotkeys are off.</summary>
        public static bool Typing { get; set; }

        /// <summary>The pad is free for gameplay this frame.</summary>
        public static bool PadPlay => UsingPad && Pad != null && !s_menuLatch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (s_instance) return;
            var go = new GameObject("GameInput") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<GameInput>();
        }

        void Update()
        {
            s_menuLatch = s_inMenu;
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            var pad = Pad;

            if (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 36f || mouse.leftButton.wasPressedThisFrame
                    || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame || Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f))
                UsingPad = false;
            else if (kb != null && kb.anyKey.wasPressedThisFrame)
                UsingPad = false;

            if (pad != null && PadActive(pad) && !UsingPad)
            {
                UsingPad = true;
                if (!s_cursorPlaced || mouse == null) s_cursor = new Vector2(Screen.width, Screen.height) * 0.5f;
                else s_cursor = mouse.position.ReadValue();
            }

            if (UsingPad && pad != null && !s_menuLatch)
            {
                Vector2 v = Stick(pad.leftStick.ReadValue());
                s_cursor += v * v.magnitude * (CursorSpeed * Screen.height * Time.unscaledDeltaTime);
            }
            if (!UsingPad && mouse != null) s_cursor = mouse.position.ReadValue();
            s_cursor = new Vector2(Mathf.Clamp(s_cursor.x, 0f, Screen.width), Mathf.Clamp(s_cursor.y, 0f, Screen.height));
            s_cursorPlaced = true;
        }

        static bool PadActive(Gamepad pad)
        {
            if (pad.leftStick.ReadValue().sqrMagnitude > 0.16f || pad.rightStick.ReadValue().sqrMagnitude > 0.16f) return true;
            if (pad.leftTrigger.ReadValue() > 0.3f || pad.rightTrigger.ReadValue() > 0.3f) return true;
            foreach (var b in AllButtons)
                if (pad[b].wasPressedThisFrame) return true;
            return false;
        }

        static readonly GamepadButton[] AllButtons =
        {
            GamepadButton.South, GamepadButton.East, GamepadButton.West, GamepadButton.North,
            GamepadButton.LeftShoulder, GamepadButton.RightShoulder, GamepadButton.Start, GamepadButton.Select,
            GamepadButton.DpadUp, GamepadButton.DpadDown, GamepadButton.DpadLeft, GamepadButton.DpadRight,
            GamepadButton.LeftStick, GamepadButton.RightStick,
        };

        /// <summary>Stick with a radial deadzone, rescaled to 0..1.</summary>
        public static Vector2 Stick(Vector2 v)
        {
            float m = v.magnitude;
            if (m <= StickDeadzone) return Vector2.zero;
            return v / m * Mathf.Min(1f, (m - StickDeadzone) / (1f - StickDeadzone));
        }

        // ── Pointer: the mouse, or the pad's virtual cursor ────────────────────────────────
        /// <summary>Screen position (origin bottom-left) of the mouse or the pad's virtual cursor.</summary>
        public static Vector2 PointerPosition
        {
            get
            {
                if (UsingPad) return s_cursor;
                var mouse = Mouse.current;
                return mouse != null ? mouse.position.ReadValue() : s_cursor;
            }
        }

        public static bool PointerPressed => UsingPad
            ? PadPlay && (Pad.buttonSouth.wasPressedThisFrame || Pad.rightTrigger.wasPressedThisFrame)
            : Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        public static bool PointerHeld => UsingPad
            ? PadPlay && (Pad.buttonSouth.isPressed || Pad.rightTrigger.isPressed)
            : Mouse.current != null && Mouse.current.leftButton.isPressed;

        /// <summary>Puts the pad's cursor at a screen point (e.g. onto the band when tugging starts).</summary>
        public static void PlaceCursor(Vector2 screen) => s_cursor = screen;

        // ── Buttons ────────────────────────────────────────────────────────────────────────
        /// <summary>A pad button pressed this frame, when the pad is free for gameplay.</summary>
        public static bool PadPressed(GamepadButton b) => Pad != null && !s_menuLatch && Pad[b].wasPressedThisFrame;

        /// <summary>A keyboard key pressed this frame, unless a text field has the keyboard.</summary>
        public static bool KeyPressed(Key k) => !Typing && Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame;

        public static bool KeyHeld(Key k) => !Typing && Keyboard.current != null && Keyboard.current[k].isPressed;

        /// <summary>Back out: Esc, or B on the pad.</summary>
        public static bool BackPressed => KeyPressed(Key.Escape) || PadPressed(GamepadButton.East);

        /// <summary>Right stick with deadzone, when the pad is free for gameplay.</summary>
        public static Vector2 RightStick => PadPlay ? Stick(Pad.rightStick.ReadValue()) : Vector2.zero;

        /// <summary>Left stick with deadzone, when the pad is free for gameplay.</summary>
        public static Vector2 LeftStick => PadPlay ? Stick(Pad.leftStick.ReadValue()) : Vector2.zero;
    }
}
