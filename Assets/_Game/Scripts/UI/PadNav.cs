using System;
using System.Collections.Generic;
using RubberbandRacing.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>
    /// Gamepad navigation for the code-built UI Toolkit screens. UI Toolkit's own pad navigation is switched off
    /// (the project-wide UI actions only bind the keyboard and mouse), because it grabs focus on any stick push
    /// and would fight the hand cursor on the rug. Instead the screen that is up names a scope each frame and
    /// this moves a highlight (the <c>pad-focus</c> class) between its controls: D-pad / left stick to move
    /// (spatially), A to press, B to back out, left/right to change sliders and dropdowns.
    /// While it has the pad, <see cref="GameInput.PadInMenu"/> keeps the pad away from gameplay.
    /// </summary>
    public sealed class PadNav
    {
        public const string FocusClass = "pad-focus";
        /// <summary>Marks a custom element (e.g. a vote card) as a pad stop; it gets a ClickEvent on A.</summary>
        public const string ItemClass = "pad-item";

        const float RepeatDelay = 0.35f, RepeatRate = 0.11f;

        VisualElement _sel;
        VisualElement _pending; // preferred element still waiting for its first layout
        int _pendingFrames;
        VisualElement[] _scope;
        object _scopeKey;
        bool _active, _dismissed, _wasPad;
        Vector2Int _heldDir;
        float _repeatAt;
        readonly List<VisualElement> _candidates = new List<VisualElement>();

        /// <summary>The pad is driving the UI.</summary>
        public bool Active => _active;
        public VisualElement Selected => _active ? _sel : null;

        /// <summary>Opens the on-screen keyboard for a text field (set by the owner).</summary>
        public Action<TextField> EditText;

        /// <summary>
        /// Run once per frame. <paramref name="key"/> identifies the screen (a change re-enters the menu);
        /// <paramref name="scope"/> are the containers the pad may move through; <paramref name="preferred"/> is
        /// selected on entry. A modal screen always takes the pad. <paramref name="back"/> handles B and returns
        /// true if it closed something; otherwise B hands the pad back to the game until D-pad up.
        /// </summary>
        public void Update(object key, VisualElement[] scope, VisualElement preferred, bool modal, Func<bool> back)
        {
            var pad = GameInput.Pad;
            bool usingPad = GameInput.UsingPad && pad != null;
            bool padJustUsed = usingPad && !_wasPad;
            _wasPad = usingPad;
            if (!usingPad || scope == null || scope.Length == 0)
            {
                Exit();
                _scopeKey = key;
                return;
            }

            _scope = scope;
            if (!Equals(key, _scopeKey))
            {
                _scopeKey = key;
                _dismissed = false;
                Enter(preferred);
            }
            else if (!_active && (modal || (padJustUsed && !_dismissed) || pad.dpad.up.wasPressedThisFrame))
            {
                Enter(preferred);
                return; // the press that brought the menu up doesn't also move in it
            }
            if (!_active) return;
            GameInput.PadInMenu = true;

            // A screen that was just shown has no layout yet: take the preferred element once it has one.
            if (_pending != null && _pendingFrames-- > 0 && Selectable(_pending) && InScope(_pending)) { Select(_pending); _pending = null; }
            if (_sel == null || !Selectable(_sel) || !InScope(_sel)) Select(First(preferred));
            if (_sel == null) return;

            // Directions, with key repeat.
            Vector2 v = pad.dpad.ReadValue();
            if (v == Vector2.zero) v = pad.leftStick.ReadValue();
            Vector2Int dir = Vector2Int.zero;
            if (Mathf.Abs(v.x) > 0.5f && Mathf.Abs(v.x) >= Mathf.Abs(v.y)) dir.x = v.x > 0f ? 1 : -1;
            else if (Mathf.Abs(v.y) > 0.5f) dir.y = v.y > 0f ? 1 : -1;
            bool fire = false;
            if (dir != _heldDir) { _heldDir = dir; fire = dir != Vector2Int.zero; _repeatAt = Time.unscaledTime + RepeatDelay; }
            else if (dir != Vector2Int.zero && Time.unscaledTime >= _repeatAt) { fire = true; _repeatAt = Time.unscaledTime + RepeatRate; }
            if (fire) Move(dir);

            if (pad.buttonSouth.wasPressedThisFrame) Activate(_sel);
            if (pad.buttonEast.wasPressedThisFrame && !(back?.Invoke() ?? false))
            {
                // Hand the pad back to the game (e.g. to warm up on the rug in the lobby).
                _dismissed = !modal;
                if (!modal) Exit();
            }
        }

        /// <summary>Selects an element (e.g. a text field again after the keyboard closes).</summary>
        public void Select(VisualElement e)
        {
            if (_sel == e) return;
            _sel?.RemoveFromClassList(FocusClass);
            _sel = e;
            if (_active) _sel?.AddToClassList(FocusClass);
        }

        void Enter(VisualElement preferred)
        {
            _active = true;
            _heldDir = Vector2Int.zero;
            _sel?.RemoveFromClassList(FocusClass);
            _sel = null;
            Select(First(preferred));
            _pending = preferred != null && _sel != preferred ? preferred : null;
            _pendingFrames = 10;
            if (_sel == null && _pending == null) { _active = false; return; }
            GameInput.PadInMenu = true;
        }

        public void Exit()
        {
            if (_active) GameInput.PadInMenu = false;
            _active = false;
            _sel?.RemoveFromClassList(FocusClass);
            _sel = null;
        }

        VisualElement First(VisualElement preferred)
        {
            if (preferred != null && Selectable(preferred) && InScope(preferred)) return preferred;
            Collect();
            return _candidates.Count > 0 ? _candidates[0] : null;
        }

        void Move(Vector2Int dir)
        {
            // Left/right changes the value of sliders and dropdowns.
            if (dir.x != 0)
            {
                if (_sel is Slider s)
                {
                    s.value = Mathf.Clamp(s.value + dir.x * 0.05f * (s.highValue - s.lowValue), s.lowValue, s.highValue);
                    return;
                }
                if (_sel is DropdownField d && d.choices != null && d.choices.Count > 0)
                {
                    int i = Mathf.Max(0, d.index);
                    d.index = Mathf.Clamp(i + dir.x, 0, d.choices.Count - 1);
                    return;
                }
            }

            // Spatial: the nearest control in that direction, preferring ones in line.
            Collect();
            Vector2 d2 = new Vector2(dir.x, -dir.y); // panel space is y-down
            Rect from = _sel.worldBound;
            VisualElement best = null;
            float bestScore = float.MaxValue;
            foreach (var c in _candidates)
            {
                if (c == _sel) continue;
                Rect r = c.worldBound;
                // Distance between the rects' facing edges along the direction, and the offset across it.
                float along, across;
                if (dir.x != 0)
                {
                    along = dir.x > 0 ? r.xMin - from.xMax : from.xMin - r.xMax;
                    across = Overlap(from.yMin, from.yMax, r.yMin, r.yMax);
                }
                else
                {
                    along = d2.y > 0 ? r.yMin - from.yMax : from.yMin - r.yMax;
                    across = Overlap(from.xMin, from.xMax, r.xMin, r.xMax);
                }
                // Allow slight overlaps in the moving direction (rows of uneven height).
                if (along < -Mathf.Min(from.height, from.width) * 0.25f) continue;
                // Ties (several controls in reach) go to the one most in line with the current one's centre.
                float centre = dir.x != 0 ? Mathf.Abs(r.center.y - from.center.y) : Mathf.Abs(r.center.x - from.center.x);
                float score = Mathf.Max(0f, along) + across * 2.5f + centre * 0.1f;
                if (score < bestScore) { bestScore = score; best = c; }
            }
            if (best != null)
            {
                Select(best);
                Audio.Mix.Play2D(Audio.Sfx.Hover, Audio.Bus.UI, 0.5f);
            }
        }

        /// <summary>Gap between two 1-D ranges (0 when they overlap).</summary>
        static float Overlap(float a0, float a1, float b0, float b1) => Mathf.Max(0f, Mathf.Max(b0 - a1, a0 - b1));

        void Activate(VisualElement e)
        {
            if (e == null) return;
            switch (e)
            {
                case TextField tf:
                    EditText?.Invoke(tf);
                    Sound(e);
                    return;
                case Toggle t:
                    t.value = !t.value;
                    Sound(e);
                    return;
                case DropdownField d when d.choices != null && d.choices.Count > 0:
                    d.index = (Mathf.Max(0, d.index) + 1) % d.choices.Count;
                    Sound(e);
                    return;
                case Slider:
                    return;
                case Button b:
                    Sound(b);
                    using (var submit = NavigationSubmitEvent.GetPooled())
                    {
                        submit.target = b;
                        b.SendEvent(submit);
                    }
                    return;
                default:
                    Sound(e); // custom items act on the click
                    return;
            }
        }

        /// <summary>A synthetic click: plays the UI click (AudioDirector) and drives custom pad items.</summary>
        static void Sound(VisualElement e)
        {
            using var click = ClickEvent.GetPooled();
            click.target = e;
            e.SendEvent(click);
        }

        void Collect()
        {
            _candidates.Clear();
            if (_scope == null) return;
            foreach (var root in _scope)
            {
                if (root == null) continue;
                root.Query<VisualElement>().Where(IsControl).ForEach(e => { if (Selectable(e)) _candidates.Add(e); });
            }
        }

        static bool IsControl(VisualElement e) =>
            e is Button || e is Toggle || e is Slider || e is DropdownField || e is TextField || e.ClassListContains(ItemClass);

        bool InScope(VisualElement e)
        {
            if (_scope == null) return false;
            foreach (var root in _scope)
                if (root != null && (root == e || root.Contains(e))) return true;
            return false;
        }

        static bool Selectable(VisualElement e)
        {
            if (e == null || e.panel == null || !e.enabledInHierarchy) return false;
            for (var p = e; p != null; p = p.parent)
                if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.visibility == Visibility.Hidden) return false;
            return e.worldBound.width > 0f && e.worldBound.height > 0f;
        }
    }
}
