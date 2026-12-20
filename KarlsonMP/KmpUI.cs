using System.Collections.Generic;
using UnityEngine;

namespace KarlsonMP
{
    /// <summary>
    /// One look for every KarlsonMP screen: near-black panels, white bold text, one orange accent, sharp edges.
    /// Colors live here, so a retheme is a change in one place.
    /// Sizes go through U() so the UI grows on 1440p/4K screens instead of shrinking (1080p = 1x).
    /// </summary>
    public static class KmpUI
    {
        // ---- palette ----
        public static readonly Color Bg = Hex("0d0d0f");
        public static readonly Color Panel = new Color(0.055f, 0.055f, 0.063f, 0.92f);
        public static readonly Color PanelSoft = new Color(0.055f, 0.055f, 0.063f, 0.72f);
        public static readonly Color Row = Hex("16161a");
        public static readonly Color RowAlt = Hex("121215");
        public static readonly Color RowHover = Hex("202026");
        public static readonly Color RowSelected = Hex("2a2a31");
        public static readonly Color Line = Hex("2c2c33");
        public static readonly Color Text = Color.white;
        public static readonly Color TextDim = Hex("a0a0aa");
        public static readonly Color TextFaint = Hex("5c5c66");
        public static readonly Color Accent = Hex("ff7a1a");
        public static readonly Color AccentDark = Hex("b3520c");
        public static readonly Color Good = Hex("4ade80");
        public static readonly Color Bad = Hex("f25555");
        public static readonly Color Warn = Hex("facc15");
        public static readonly Color Tagger = Hex("ff3333");
        public static readonly Color Runner = Hex("3399ff");

        public const string AccentHex = "#ff7a1a", DimHex = "#a0a0aa", FaintHex = "#5c5c66", GoodHex = "#4ade80", BadHex = "#f25555", WarnHex = "#facc15";

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color c);
            return c;
        }

        // ---- scale ----
        public static float S { get; private set; } = 1f;
        public static float U(float v) => v * S;
        public static int F(int size) => Mathf.RoundToInt(size * S);

        // ---- textures ----
        private static readonly Dictionary<Color, Texture2D> solids = new Dictionary<Color, Texture2D>();
        public static Texture2D Solid(Color c)
        {
            if (solids.TryGetValue(c, out var t) && t != null) return t;
            t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            solids[c] = t;
            return t;
        }

        /// <summary>3x3 texture for a 9-sliced style: 1px border around a flat fill.</summary>
        static Texture2D Framed(Color fill, Color border)
        {
            var t = new Texture2D(3, 3) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int x = 0; x < 3; x++)
                for (int y = 0; y < 3; y++)
                    t.SetPixel(x, y, x == 1 && y == 1 ? fill : border);
            t.Apply();
            return t;
        }

        /// <summary>A w x h texture with a filled square inset by 1px, for toggles and slider thumbs (keeps the built-in slicing).</summary>
        static Texture2D CheckTex(int w, int h, Color fill, Color border)
        {
            var t = new Texture2D(w, h) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    bool inside = x >= 1 && y >= 1 && x <= w - 2 && y <= h - 2;
                    bool edge = inside && (x == 1 || y == 1 || x == w - 2 || y == h - 2);
                    t.SetPixel(x, y, !inside ? Color.clear : edge ? border : fill);
                }
            t.Apply();
            return t;
        }

        /// <summary>Slider track: a 2px line through the middle of a transparent strip.</summary>
        static Texture2D SliderTex(int h)
        {
            var t = new Texture2D(3, h) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            int mid = h / 2;
            for (int x = 0; x < 3; x++)
                for (int y = 0; y < h; y++)
                    t.SetPixel(x, y, (y == mid || y == mid - 1) ? Hex("55555f") : Color.clear);
            t.Apply();
            return t;
        }

        /// <summary>Window background: 20px title bar, a 2px accent line under it, then the panel.</summary>
        static Texture2D WindowTex()
        {
            const int h = 26;
            var t = new Texture2D(3, h) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int row = 0; row < h; row++) // row 0 = top
            {
                Color c;
                if (row < 20) c = Hex("050506");
                else if (row < 22) c = Accent;
                else if (row == h - 1) c = Line;
                else c = new Color(0.07f, 0.07f, 0.08f, 0.97f);
                for (int x = 0; x < 3; x++)
                    t.SetPixel(x, h - 1 - row, (x != 1 && row >= 22) ? Line : c);
            }
            t.Apply();
            return t;
        }

        // ---- drawing helpers ----
        public static void Rect(Rect r, Color c) => GUI.DrawTexture(r, Solid(c));

        public static void Box(Rect r, Color fill, Color border)
        {
            Rect(r, fill);
            Outline(r, border);
        }

        public static void Outline(Rect r, Color c, float px = 1f)
        {
            var t = Solid(c);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, px), t);
            GUI.DrawTexture(new Rect(r.x, r.yMax - px, r.width, px), t);
            GUI.DrawTexture(new Rect(r.x, r.y, px, r.height), t);
            GUI.DrawTexture(new Rect(r.xMax - px, r.y, px, r.height), t);
        }

        /// <summary>A panel with an accent strip on the left edge.</summary>
        public static void AccentPanel(Rect r, Color fill, Color accent, float strip = 4f)
        {
            Rect(r, fill);
            Rect(new Rect(r.x, r.y, U(strip), r.height), accent);
        }

        /// <summary>Text with a hard drop shadow, readable over any part of the map.</summary>
        public static void Shadowed(Rect r, string text, GUIStyle style, float offset = 2f)
        {
            string plain = StripColor(text);
            var old = style.normal.textColor;
            style.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
            GUI.Label(new Rect(r.x + offset, r.y + offset, r.width, r.height), "<color=#000000d9>" + plain + "</color>", style);
            style.normal.textColor = old;
            GUI.Label(r, text, style);
        }

        public static string StripColor(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var sb = new System.Text.StringBuilder(s.Length);
            int i = 0;
            while (i < s.Length)
            {
                if (s[i] == '<')
                {
                    if (string.CompareOrdinal(s, i, "<color", 0, 6) == 0)
                    {
                        int close = s.IndexOf('>', i);
                        if (close < 0) break;
                        i = close + 1;
                        continue;
                    }
                    if (string.CompareOrdinal(s, i, "</color>", 0, 8) == 0) { i += 8; continue; }
                }
                sb.Append(s[i]);
                i++;
            }
            return sb.ToString();
        }

        public static bool Hover(Rect r) => r.Contains(Event.current.mousePosition);

        /// <summary>Flat button. primary = orange fill, otherwise dark with a border. Returns true when clicked.</summary>
        public static bool Button(Rect r, string text, bool primary = false, bool enabled = true)
        {
            bool hover = enabled && GUI.enabled && Hover(r);
            Color fill, border, fg;
            if (!enabled) { fill = Row; border = Line; fg = TextFaint; }
            else if (primary) { fill = hover ? Hex("ff9442") : Accent; border = fill; fg = Color.black; }
            else { fill = hover ? RowHover : Row; border = hover ? Accent : Line; fg = Text; }
            Box(r, fill, border);
            ButtonText.normal.textColor = fg;
            GUI.Label(r, text, ButtonText);
            if (!enabled) return false;
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        /// <summary>Tab strip: plain text, the active one white with an accent underline.</summary>
        public static int Tabs(Rect r, int selected, string[] tabs)
        {
            float w = r.width / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
            {
                Rect t = new Rect(r.x + i * w, r.y, w, r.height);
                bool on = i == selected;
                bool hover = Hover(t);
                TabText.normal.textColor = on ? Text : hover ? Hex("d0d0d8") : TextDim;
                GUI.Label(t, tabs[i].ToUpperInvariant(), TabText);
                if (on) Rect(new Rect(t.x + U(8), t.yMax - U(3), t.width - U(16), U(3)), Accent);
                if (GUI.Button(t, GUIContent.none, GUIStyle.none)) selected = i;
            }
            return selected;
        }

        /// <summary>Small colored tag like "OFFLINE" or "OLD SERVER".</summary>
        public static void Pill(Rect r, string text, Color c)
        {
            Rect(r, new Color(c.r, c.g, c.b, 0.18f));
            Outline(r, new Color(c.r, c.g, c.b, 0.7f));
            PillText.normal.textColor = c;
            GUI.Label(r, text, PillText);
        }

        public static float PillWidth(string text) => PillText.CalcSize(new GUIContent(text)).x + U(14);

        public static void Bar(Rect r, float t, Color fill, Color back)
        {
            Rect(r, back);
            Rect(new Rect(r.x, r.y, r.width * Mathf.Clamp01(t), r.height), fill);
        }

        /// <summary>Darkens everything behind a popup.</summary>
        public static void Dim() => Rect(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.6f));

        // ---- styles (rebuilt when the scale changes) ----
        public static GUIStyle Title, Heading, Body, BodyBold, Small, Hint, ButtonText, TabText, PillText, Big, Huge, Center, CenterBold, Right, RightBold, Field;

        static GUIStyle L(int size, FontStyle fs = FontStyle.Normal, TextAnchor a = TextAnchor.MiddleLeft, Color? c = null)
        {
            var s = new GUIStyle
            {
                fontSize = F(size),
                fontStyle = fs,
                alignment = a,
                richText = true,
                wordWrap = false,
                clipping = TextClipping.Clip,
            };
            s.normal.textColor = c ?? Text;
            return s;
        }

        static void BuildStyles()
        {
            Title = L(30, FontStyle.Bold);
            Heading = L(18, FontStyle.Bold);
            Body = L(15);
            BodyBold = L(15, FontStyle.Bold);
            Small = L(12, FontStyle.Normal, TextAnchor.MiddleLeft, TextDim);
            Hint = L(12, FontStyle.Normal, TextAnchor.MiddleLeft, TextFaint);
            ButtonText = L(14, FontStyle.Bold, TextAnchor.MiddleCenter);
            TabText = L(15, FontStyle.Bold, TextAnchor.MiddleCenter);
            PillText = L(11, FontStyle.Bold, TextAnchor.MiddleCenter);
            Big = L(44, FontStyle.Bold);
            Huge = L(64, FontStyle.Bold, TextAnchor.MiddleCenter);
            Center = L(15, FontStyle.Normal, TextAnchor.MiddleCenter);
            CenterBold = L(15, FontStyle.Bold, TextAnchor.MiddleCenter);
            Right = L(15, FontStyle.Normal, TextAnchor.MiddleRight);
            RightBold = L(15, FontStyle.Bold, TextAnchor.MiddleRight);

            Field = new GUIStyle(GUI.skin.textField)
            {
                fontSize = F(15),
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(F(8), F(8), 0, 0),
                border = new RectOffset(1, 1, 1, 1),
            };
            var ft = Framed(Hex("0a0a0c"), Line);
            var ftOn = Framed(Hex("0a0a0c"), Accent);
            Field.normal.background = ft; Field.hover.background = ft;
            Field.focused.background = ftOn; Field.onFocused.background = ftOn; Field.active.background = ftOn;
            Field.normal.textColor = Field.hover.textColor = Field.focused.textColor = Field.active.textColor = Text;
        }

        // ---- skin for the old-style windows (settings, console, dialogs) ----
        static GUISkin skin;

        static GUIStyle Restyle(GUIStyle src, Texture2D normal, Texture2D hover, Texture2D active, Color text)
        {
            var s = new GUIStyle(src) { border = new RectOffset(1, 1, 1, 1) };
            s.normal.background = normal; s.hover.background = hover; s.active.background = active; s.focused.background = hover;
            s.onNormal.background = active; s.onHover.background = active; s.onActive.background = active; s.onFocused.background = active;
            s.normal.textColor = s.hover.textColor = s.focused.textColor = text;
            s.active.textColor = s.onNormal.textColor = s.onHover.textColor = s.onActive.textColor = s.onFocused.textColor = Color.white;
            return s;
        }

        static void BuildSkin()
        {
            skin = Object.Instantiate(GUI.skin);
            skin.hideFlags = HideFlags.HideAndDontSave;

            var btn = Framed(Row, Line);
            var btnHover = Framed(RowHover, Accent);
            var btnOn = Framed(AccentDark, Accent);
            skin.button = Restyle(skin.button, btn, btnHover, btnOn, Text);
            skin.button.fontStyle = FontStyle.Bold;

            var field = Framed(Hex("0a0a0c"), Line);
            var fieldOn = Framed(Hex("0a0a0c"), Accent);
            skin.textField = Restyle(skin.textField, field, field, fieldOn, Text);
            skin.textField.focused.background = fieldOn;
            skin.textArea = Restyle(skin.textArea, field, field, fieldOn, Text);
            skin.textArea.focused.background = fieldOn;

            // toggle: same texture size and slicing as the built-in one, so the box stays a small square at the left
            var tog = new GUIStyle(skin.toggle);
            Texture2D orig = skin.toggle.normal.background;
            int tw = orig != null ? orig.width : 14, th = orig != null ? orig.height : 14;
            var boxOff = CheckTex(tw, th, Hex("0a0a0c"), Hex("6a6a74"));
            var boxOn = CheckTex(tw, th, Accent, Accent);
            tog.normal.background = tog.hover.background = tog.active.background = tog.focused.background = boxOff;
            tog.onNormal.background = tog.onHover.background = tog.onActive.background = tog.onFocused.background = boxOn;
            tog.normal.textColor = tog.hover.textColor = tog.onNormal.textColor = tog.onHover.textColor = tog.active.textColor = tog.onActive.textColor = Text;
            skin.toggle = tog;

            skin.box = Restyle(skin.box, Framed(Panel, Line), Framed(Panel, Line), Framed(Panel, Line), Text);

            var win = new GUIStyle(skin.window);
            var wt = WindowTex();
            win.normal.background = win.onNormal.background = win.focused.background = win.onFocused.background = win.hover.background = win.onHover.background = win.active.background = win.onActive.background = wt;
            win.border = new RectOffset(1, 1, 22, 1);
            win.normal.textColor = win.onNormal.textColor = win.focused.textColor = win.onFocused.textColor = Text;
            win.fontStyle = FontStyle.Bold;
            win.alignment = TextAnchor.UpperLeft;
            win.padding = new RectOffset(8, 8, 3, 4);
            skin.window = win;

            // slider + thumb keep the built-in sizes, only the textures change
            var slider = new GUIStyle(skin.horizontalSlider);
            int sh = Mathf.Max(4, (int)(slider.fixedHeight > 0 ? slider.fixedHeight : 12));
            slider.normal.background = SliderTex(sh);
            slider.border = new RectOffset(1, 1, 0, 0);
            skin.horizontalSlider = slider;
            var thumb = new GUIStyle(skin.horizontalSliderThumb);
            Texture2D ot = thumb.normal.background;
            var thumbTex = CheckTex(ot != null ? ot.width : 10, ot != null ? ot.height : 12, Accent, Accent);
            thumb.normal.background = thumb.hover.background = thumb.active.background = thumb.focused.background = thumbTex;
            skin.horizontalSliderThumb = thumb;

            var vbar = new GUIStyle(skin.verticalScrollbar);
            vbar.normal.background = Solid(Hex("0a0a0c"));
            vbar.border = new RectOffset(0, 0, 0, 0);
            skin.verticalScrollbar = vbar;
            var vthumb = new GUIStyle(skin.verticalScrollbarThumb);
            vthumb.normal.background = vthumb.hover.background = vthumb.active.background = Solid(Hex("3a3a44"));
            vthumb.border = new RectOffset(0, 0, 0, 0);
            skin.verticalScrollbarThumb = vthumb;
            var hbar = new GUIStyle(skin.horizontalScrollbar);
            hbar.normal.background = Solid(Hex("0a0a0c"));
            hbar.border = new RectOffset(0, 0, 0, 0);
            skin.horizontalScrollbar = hbar;
            var hthumb = new GUIStyle(skin.horizontalScrollbarThumb);
            hthumb.normal.background = hthumb.hover.background = hthumb.active.background = Solid(Hex("3a3a44"));
            hthumb.border = new RectOffset(0, 0, 0, 0);
            skin.horizontalScrollbarThumb = hthumb;

            // GUI.Toolbar draws with ButtonLeft/ButtonMid/ButtonRight when the skin has them
            var custom = skin.customStyles;
            if (custom != null)
                for (int i = 0; i < custom.Length; i++)
                {
                    string n = custom[i] != null ? custom[i].name.ToLowerInvariant() : "";
                    if (n == "buttonleft" || n == "buttonmid" || n == "buttonright")
                        custom[i] = new GUIStyle(skin.button) { name = custom[i].name };
                }
            skin.customStyles = custom;

            skin.label = new GUIStyle(skin.label) { richText = true };
            skin.label.normal.textColor = Text;
            skin.settings.selectionColor = new Color(Accent.r, Accent.g, Accent.b, 0.45f);
            skin.settings.cursorColor = Accent;
        }

        /// <summary>
        /// Call at the start of every OnGUI that draws KarlsonMP UI. Unity puts the default skin back before each OnGUI,
        /// so this has to run every time; the work only happens once (and again if the screen size changes).
        /// </summary>
        public static void Begin()
        {
            float s = Mathf.Clamp(Screen.height / 1080f, 1f, 2.5f);
            if (Title == null || Mathf.Abs(s - S) > 0.001f)
            {
                S = s;
                BuildStyles();
            }
            if (skin == null) BuildSkin();
            GUI.skin = skin;
        }
    }
}
