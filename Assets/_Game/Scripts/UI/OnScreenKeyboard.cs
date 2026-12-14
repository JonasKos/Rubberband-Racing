using System;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>
    /// A small on-screen keyboard so a gamepad can fill in the menu's text fields (driver name, join code, LAN
    /// address). Edits go straight into the field. Navigated by <see cref="PadNav"/> like any panel:
    /// A types, X deletes, B or DONE closes. Styled by LobbyUI.uss (paper panel).
    /// </summary>
    public sealed class OnScreenKeyboard : VisualElement
    {
        static readonly string[] Rows =
        {
            "1234567890",
            "QWERTYUIOP",
            "ASDFGHJKL-",
            "ZXCVBNM._",
        };

        public TextField Field { get; }
        public VisualElement FirstKey { get; private set; }
        readonly Label _text;
        readonly Action _close;
        bool _lower;
        readonly System.Collections.Generic.List<Button> _letters = new System.Collections.Generic.List<Button>();

        public OnScreenKeyboard(TextField field, Action close)
        {
            Field = field;
            _close = close;
            AddToClassList("panel");
            AddToClassList("keyboard");

            var title = new Label(string.IsNullOrEmpty(field.label) ? "Type" : field.label);
            title.AddToClassList("small-heading");
            Add(title);
            _text = new Label();
            _text.AddToClassList("keyboard-text");
            Add(_text);

            foreach (string row in Rows)
            {
                var r = Row();
                foreach (char c in row)
                {
                    char ch = c;
                    var key = Key(ch.ToString(), () => Type(_lower ? char.ToLowerInvariant(ch) : ch));
                    if (char.IsLetter(ch)) _letters.Add(key);
                    FirstKey ??= key;
                    r.Add(key);
                }
                Add(r);
            }
            var last = Row();
            var shift = Key("aA", ToggleCase);
            shift.AddToClassList("key-wide");
            last.Add(shift);
            var space = Key("SPACE", () => Type(' '));
            space.AddToClassList("key-space");
            last.Add(space);
            var del = Key("DEL", Backspace);
            del.AddToClassList("key-wide");
            last.Add(del);
            var done = Key("DONE", () => _close?.Invoke());
            done.AddToClassList("key-wide");
            done.AddToClassList("primary");
            last.Add(done);
            Add(last);

            var hint = new Label("A  type     ·     X  delete     ·     B  done");
            hint.AddToClassList("menu-note");
            Add(hint);
            Refresh();
        }

        static VisualElement Row()
        {
            var r = new VisualElement();
            r.AddToClassList("keyboard-row");
            return r;
        }

        static Button Key(string text, Action onClick)
        {
            var b = new Button(onClick) { text = text };
            b.AddToClassList("key");
            return b;
        }

        void Type(char c)
        {
            string v = Field.value ?? "";
            if (Field.maxLength > 0 && v.Length >= Field.maxLength) return;
            Field.value = v + c;
            Refresh();
        }

        public void Backspace()
        {
            string v = Field.value ?? "";
            if (v.Length == 0) return;
            Field.value = v.Substring(0, v.Length - 1);
            Refresh();
        }

        void ToggleCase()
        {
            _lower = !_lower;
            foreach (var b in _letters) b.text = _lower ? b.text.ToLowerInvariant() : b.text.ToUpperInvariant();
        }

        void Refresh() => _text.text = (Field.value ?? "") + "_";
    }
}
