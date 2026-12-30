using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RapidReload
{
    /// <summary>
    /// Settings menu with live drums. It only opens while the cursor is showing (main menu, stash, inventory),
    /// so a click can never fire a weapon. It reads the mouse itself; the backdrop stops clicks reaching the game's UI.
    /// </summary>
    internal static class Menu
    {
        // Positions are pixels on the design this was laid out from: the window spans x 31..1271 and y 122..1168.
        private const float W = 1240, H = 1046;
        private static float X(float x) => x - 31 - W / 2;
        private static float Y(float y) => H / 2 - (y - 122);

        private static readonly string[] StyleNames = { "SQUARE DRUM", "MAGAZINE BLOCKS", "BULLET DRUM", "SQUARE RING" };

        private static readonly string[] StyleHints = { "A turning ring of squares, one per round.", "Rows of ten squares.", "A turning ring of tiny cartridges.", "A still ring of squares that fills clockwise." };

        private static readonly string[] TextNames = { "NONE", "ROUNDS", "ROUNDS AND TIME", "TIME LEFT" };

        private sealed class Slider
        {
            internal RectTransform Hit, Fill, Knob; internal Image KnobImage; internal TextMeshProUGUI Name, Value;
            internal Func<float> Get; internal Action<float> Set; internal Func<float, string> Show; internal Func<string> Title;
            internal Func<bool> Live; internal string Hint;
            internal float Min, Max, Step, Left, Y, Width;
        }
        private enum Kind { Push, Check, Cell }
        private sealed class Button
        {
            internal Kind Kind; internal RectTransform Hit; internal Image Fill, Line, Tick; internal TextMeshProUGUI Label;
            internal Action Click; internal Func<bool> On, Live; internal Func<string> Text; internal string Hint;
        }
        private sealed class Tile { internal Drum Drum; internal int Size; internal float T; internal TextMeshProUGUI Total, Info; }

        private static RectTransform _canvas;
        private static readonly List<Slider> Sliders = new List<Slider>();
        private static readonly List<Button> Buttons = new List<Button>();
        private static readonly List<Tile> Tiles = new List<Tile>();
        private static CanvasGroup _timing, _one, _changeLayer;
        private static Slider _amount;
        private static Image _plain, _changed;
        private static TextMeshProUGUI _heading, _say, _plainText, _changedText;
        private static RectTransform _tip;
        private static TextMeshProUGUI _tipText;
        private static object _over;
        private static float _overFor;
        private static Drum _big;
        private static TextMeshProUGUI _bigInfo;
        private static Slider _drag;
        private static RectTransform _window, _titleBar;
        private static bool _moving;
        private static Vector2 _grab, _mouse;
        private static bool _open, _unload;
        private static int _size = 30;
        private static float _t, _hold, _rest, _wordsIn;

        private static int Pick => Core.SizeIndex(_size);

        internal static void Hide()
        {
            if (_drag != null) EndDrag();
            _open = _moving = false;
            _over = null;
            if (_tip != null) _tip.gameObject.SetActive(false);
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        internal static void Tick()
        {
            bool cursor = Cursor.visible && Cursor.lockState != CursorLockMode.Locked;
            if (Input.GetKeyDown(Plugin.MenuKey.Value))
            {
                if (_open) { Hide(); return; }
                if (cursor) Open();
                else Plugin.L.LogInfo("Open your inventory first: the menu needs the mouse cursor.");
            }
            if (!_open) return;
            if (!cursor || Input.GetKeyDown(KeyCode.Escape)) { Hide(); return; }
            Mouse();
            if (_open) Paint(Mathf.Min(0.1f, Time.unscaledDeltaTime));
        }

        private static void Open()
        {
            if (_canvas == null) Build();
            _open = true;
            _canvas.gameObject.SetActive(true);
            Restart();
        }

        private static void Restart()
        {
            _t = _hold = _rest = _wordsIn = 0f;
            foreach (var x in Tiles) x.T = 0f;
        }

        // ---- layout ----

        private static TextMeshProUGUI Words(Transform root, string text, float size, Color c, float left, float y, float w) =>
            Ui.Fitted(root, text, size, c, TextAlignmentOptions.Left, X(left + w / 2), Y(y), w, size + 10);

        private static void Heading(Transform root, string text, float left, float y, float w)
        {
            Words(root, text, 19, Ui.White, left, y, w);
            Rule(root, left, y + 24, w);
        }

        private static void Rule(Transform root, float left, float y, float w) => Ui.Picture(root, null, Ui.Line, X(left + w / 2), Y(y), w, 1);

        // A layer over the whole window, so that a section can be greyed out as one.
        private static CanvasGroup Layer(Transform parent)
        {
            var g = Ui.Node(parent, 0, 0, W, H).gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false; g.interactable = false;
            return g;
        }

        private static void Build()
        {
            Ui.Prepare();
            Buttons.Clear(); Sliders.Clear(); Tiles.Clear();
            _canvas = Ui.Canvas("RapidReload menu", 30001);
            _canvas.gameObject.AddComponent<GraphicRaycaster>();
            var shade = Ui.Picture(_canvas, null, new Color(0, 0, 0, 0.55f), 0, 0, 0, 0);
            shade.rectTransform.anchorMin = Vector2.zero; shade.rectTransform.anchorMax = Vector2.one;
            shade.raycastTarget = true;

            // Window with a title bar you can drag, like the game's own pop-ups
            var fill = Ui.Frame(_canvas, Ui.Window, 0, 0, W, H);
            var root = fill.transform;
            _window = root.parent.GetComponent<RectTransform>();
            _titleBar = Ui.Picture(root, null, Ui.Header, 0, Y(144), W - 2, 42).rectTransform;
            Ui.Picture(root, null, Ui.Line, 0, Y(166), W - 2, 1);
            Words(root, "RAPIDRELOAD", 20, Ui.Text, 47, 144, 400);
            AddButton(root, 1249, 144, 42, 42, () => "X", Hide);

            // Magazine sizes: each tab runs at its own speed and picks the settings below
            Heading(root, "Magazine size", 55, 190, 1190);
            Words(root, "Presets", 16, Ui.Faint, 770, 190, 80);
            for (int i = 0; i < Core.Presets.Length; i++)
            {
                var preset = Core.Presets[i];
                AddButton(root, 912 + i * 134, 190, 130, 36, () => preset.Name, () => Apply(preset), () => Is(preset), 15);
                Hint(preset.Hint);
            }
            for (int i = 0; i < Core.Sizes.Length; i++)
            {
                float x = 152.5f + i * 199f; int n = Core.Sizes[i];
                var cell = Ui.Frame(root, Ui.Cell, X(x), Y(305), 195, 161);
                Words(root, n.ToString(), 26, Ui.White, x - 87, 245, 80);
                var total = Ui.Fitted(root, "", 16, Ui.Text, TextAlignmentOptions.Right, X(x + 37), Y(245), 100, 24);
                var drum = new Drum(root, X(x), Y(307), 100);
                var info = Ui.Fitted(root, "", 14, Ui.Faint, TextAlignmentOptions.Center, X(x), Y(371), 185, 22);
                Tiles.Add(new Tile { Size = n, Drum = drum, Total = total, Info = info });
                Buttons.Add(new Button { Kind = Kind.Cell, Hit = cell.rectTransform, Fill = cell, Line = Outline(cell), Click = () => { _size = n; _t = _hold = 0; }, On = () => _size == n });
                Hint("Set the speed for " + n + "-round magazines and sizes close to it.");
            }

            // Left: the large preview
            Ui.Frame(root, Ui.Cell, X(255), Y(745), 400, 681);
            Words(root, "Preview", 16, Ui.Faint, 71, 430, 200);
            _big = new Drum(root, X(255), Y(694), 340);
            _bigInfo = Ui.Fitted(root, "", 19, Ui.Text, TextAlignmentOptions.Center, X(255), Y(924), 390, 30);
            AddButton(root, 162, 980, 180, 44, () => "LOAD", () => { _unload = false; Restart(); }, () => !_unload);
            Hint("Preview loading.");
            AddButton(root, 347, 980, 180, 44, () => "UNLOAD", () => { _unload = true; Restart(); }, () => _unload);
            Hint("Preview unloading.");

            // Right: timing for every magazine
            Func<bool> custom = () => Plugin.Enabled.Value;
            Heading(root, "Time for one round, all magazines", 483, 424, 762);
            AddCheck(root, 1029, 424, 216, "Use custom timings", Plugin.Enabled);
            Hint("Off: the game's own loading speeds and loading circle are used.");
            _timing = Layer(root);
            AddSlider(_timing.transform, 483, 498, 277, 811, 78, Titled("Loading", Plugin.LoadSeconds, Seconds), 0.1f, 2, 0.05f,
                () => Plugin.LoadSeconds.Value, v => Plugin.LoadSeconds.Value = v, Seconds, custom);
            HintSlider("Seconds to put one round into a magazine. Lower is faster.");
            AddSlider(_timing.transform, 878, 498, 277, 1206, 78, Titled("Unloading", Plugin.UnloadSeconds, Seconds), 0.1f, 2, 0.05f,
                () => Plugin.UnloadSeconds.Value, v => Plugin.UnloadSeconds.Value = v, Seconds, custom);
            HintSlider("Seconds to take one round out. Lower is faster.");

            // Speed up or slow down: loading and unloading each have their own, per magazine size
            _one = Layer(root);
            var one = _one.transform;
            _heading = Words(one, "", 19, Ui.White, 483, 543, 762);
            Rule(one, 483, 567, 762);
            for (int m = 0; m < 2; m++)
            {
                bool unload = m == 1;
                AddButton(one, 672.5f + m * 383, 592, 379, 38, () => (unload ? "WHEN UNLOADING: " : "WHEN LOADING: ") + State(unload),
                    () => { _unload = unload; Restart(); }, () => _unload == unload, 17);
                Hint((unload ? "Unloading" : "Loading") + " has its own speed-up or slow-down. Click to see and change it.");
            }
            string[] picks = { "NO CHANGE", "SPEED UP", "SLOW DOWN" };
            int[] signs = { 0, 1, -1 };
            string[] pickHints = { "Every round takes the time set above.", "Rounds get quicker.", "Rounds get slower." };
            for (int i = 0; i < 3; i++)
            {
                int sign = signs[i]; string name = picks[i];
                AddButton(one, 608 + i * 256, 636, 250, 38, () => name, () => Choose(sign), () => Math.Sign(Changing.Value) == sign, 16, custom);
                Hint(pickHints[i]);
            }
            _changeLayer = Layer(one);
            AddSlider(_changeLayer.transform, 483, 700, 626, 1187, 116, () => Changing.Value < 0f ? "How much slower" : "How much faster", 5, 80, 5,
                () => Mathf.Abs(Changing.Value), v => Changing.Value = Changing.Value < 0f ? -v : v, v => v < 0.5f ? "off" : v.ToString("0") + "%",
                () => custom() && Changing.Value != 0f);
            _amount = Sliders[Sliders.Count - 1];
            HintSlider("How big the change is. 40% faster means those rounds take 40% less time.");
            AddSlider(_changeLayer.transform, 483, 751, 626, 1187, 116, () => _unload ? "Stops when the mag is down to" : "Starts when the mag is", 0, 95, 5,
                () => Starting.Value, v => Starting.Value = v, v => v < 0.5f ? "empty" : v.ToString("0") + "% full",
                () => custom() && Changing.Value != 0f);
            HintSlider("Only rounds above this fill level change. Empty means all of them.");
            _plain = Ui.Picture(one, null, Ui.Empty, 0, Y(BarY), 1, 32);
            _changed = Ui.Picture(one, null, Ui.Ice, 0, Y(BarY), 1, 32);
            _plainText = Ui.Fitted(one, "", 16, Ui.White, TextAlignmentOptions.Center, 0, Y(BarY), 200, 32);
            _changedText = Ui.Fitted(one, "", 16, Ui.Black, TextAlignmentOptions.Center, 0, Y(BarY), 200, 32);
            _say = Ui.Fitted(one, "", 17, Ui.Text, TextAlignmentOptions.Left, X(864), Y(820), 762, 28);
            Words(one, "Pick a size at the top. Other sizes use the nearest.", 16, Ui.Faint, 483, 857, 520);
            AddButton(one, 1124, 857, 242, 40, () => "USE ON ALL SIZES", ApplyToAll, null, 17, custom);
            Hint("Copy what is set here, for loading or unloading, to all six magazine sizes.");

            // Look
            Heading(root, "Look", 483, 905, 762);
            for (int i = 0; i < StyleNames.Length; i++)
            {
                int style = i;
                AddButton(root, 577 + i * 191.33f, 957, 188, 44, () => StyleNames[style], () => Plugin.Style.Value = style, () => Plugin.Style.Value == style, 16);
                Hint(StyleHints[i]);
            }
            AddSlider(root, 483, 1026, 626, 1187, 116, Titled("Size on the magazine", Plugin.DrumSize, Size), 60, 150, 5,
                () => Plugin.DrumSize.Value, v => Plugin.DrumSize.Value = v, Size, null);
            HintSlider("How big the display is on the magazine in your inventory.");
            AddCheck(root, 483, 1064, 216, "Show on magazine", Plugin.ShowDrum);
            Hint("Off: the game's own loading circle is shown. Your timings still apply.");
            AddButton(root, 1100, 1064, 290, 40, () => "CENTRE TEXT: " + TextNames[Plugin.CentreText.Value],
                () => Plugin.CentreText.Value = (Plugin.CentreText.Value + 1) % 4, null, 16);
            Hint("What the middle of the display shows. Click to change.");

            AddButton(root, 527, 1126, 240, 44, () => "RESET TO DEFAULTS", Reset);
            Hint("Put every setting, the look included, back to how the mod starts.");
            AddButton(root, 773, 1126, 240, 44, () => "CLOSE", Hide);

            // The hover hint, drawn after the window so that it sits on top
            var tip = Ui.Frame(_canvas, Ui.Black, 0, 0, TipW, TipH);
            _tip = tip.transform.parent.GetComponent<RectTransform>();
            _tipText = Ui.Fitted(tip.transform, "", 16, Ui.Text, TextAlignmentOptions.Center, 0, 0, TipW - 20, TipH - 8);
            _tipText.enableWordWrapping = true;
            _tip.gameObject.SetActive(false);
        }

        private const float TipW = 340, TipH = 56;
        private const float BarY = 791;

        // The settings shown now: the picked size, loading or unloading.
        private static ConfigEntry<float> Changing => Plugin.Change[Plugin.Mode(_unload)][Pick];
        private static ConfigEntry<float> Starting => Plugin.StartsAt[Plugin.Mode(_unload)][Pick];

        private static string State(bool unload)
        {
            float v = Plugin.Change[Plugin.Mode(unload)][Pick].Value;
            return v > 0.5f ? "FASTER" : v < -0.5f ? "SLOWER" : "NO CHANGE";
        }

        // Speed up or slow down keeps the amount already set, or starts at 20%.
        private static void Choose(int sign)
        {
            float amount = Mathf.Abs(Changing.Value);
            if (amount < 0.5f) amount = 20f;
            Changing.Value = sign * Mathf.Min(amount, sign < 0 ? 50f : 80f);
        }

        // These give the control added last its hint.
        private static void Hint(string text) => Buttons[Buttons.Count - 1].Hint = text;
        private static void HintSlider(string text) => Sliders[Sliders.Count - 1].Hint = text;

        private static string Seconds(float v) => v.ToString("0.00") + " s";
        private static string Size(float v) => v.ToString("0") + "%";
        private static string Percent(float v) => v > 0.5f ? v.ToString("0") + "% faster" : v < -0.5f ? (-v).ToString("0") + "% slower" : "no change";

        private static Func<string> Titled(string name, ConfigEntry<float> e, Func<float, string> show)
        {
            string title = name + " <color=#7E8079>(default " + show((float)e.DefaultValue) + ")</color>";
            return () => title;
        }

        private static Image Outline(Image fill) => fill.transform.parent.GetComponent<Image>();

        private static void AddButton(Transform root, float cx, float cy, float w, float h, Func<string> text, Action click, Func<bool> on = null, float size = 18, Func<bool> live = null)
        {
            var fill = Ui.Frame(root, Ui.Header, X(cx), Y(cy), w, h);
            Buttons.Add(new Button { Kind = Kind.Push, Hit = fill.rectTransform, Fill = fill, Line = Outline(fill), Click = click, On = on, Text = text, Live = live,
                Label = Ui.Fitted(root, text(), size, Ui.Text, TextAlignmentOptions.Center, X(cx), Y(cy), w, h) });
        }

        private static void AddCheck(Transform root, float left, float cy, float w, string name, ConfigEntry<bool> e)
        {
            var box = Ui.Frame(root, Ui.Black, X(left + 12), Y(cy), 24, 24);
            Buttons.Add(new Button { Kind = Kind.Check, Hit = Ui.Node(root, X(left + w / 2), Y(cy), w, 40), Fill = box, Line = Outline(box),
                Tick = Ui.Picture(box.transform, null, Ui.Text, 0, 0, 14, 14), Click = () => e.Value = !e.Value, On = () => e.Value,
                Label = Words(root, name, 18, Ui.Text, left + 34, cy, w - 34) });
        }

        /// <param name="y">height of the track; the name sits above it and the value box to the right</param>
        private static void AddSlider(Transform root, float left, float y, float w, float boxX, float boxW, Func<string> title,
            float min, float max, float step, Func<float> get, Action<float> set, Func<float, string> show, Func<bool> live)
        {
            var s = new Slider { Min = min, Max = max, Step = step, Left = X(left), Y = Y(y), Width = w, Get = get, Set = set, Show = show, Title = title, Live = live };
            s.Name = Words(root, title(), 18, Ui.Text, left, y - 28, w);
            Ui.Frame(root, Ui.Black, X(boxX), Y(y - 12), boxW, 36);
            s.Value = Ui.Fitted(root, "", 18, Ui.Text, TextAlignmentOptions.Center, X(boxX), Y(y - 12), boxW, 36);
            Ui.Picture(root, null, Ui.Line, X(left + w / 2), Y(y), w, 4);
            s.Fill = Ui.Picture(root, null, Ui.Text, X(left), Y(y), 0, 4).rectTransform;
            s.Fill.pivot = new Vector2(0, 0.5f);
            s.KnobImage = Ui.Picture(root, null, Ui.Text, X(left), Y(y), 12, 24);
            s.Knob = s.KnobImage.rectTransform;
            s.Hit = Ui.Node(root, X(left + w / 2), Y(y), w + 20, 34);
            Sliders.Add(s);
        }

        private static void Apply(Core.Preset p)
        {
            Plugin.LoadSeconds.Value = p.Load; Plugin.UnloadSeconds.Value = p.Unload;
            for (int i = 0; i < Core.Sizes.Length; i++)
            {
                Plugin.Change[0][i].Value = p.LoadChange; Plugin.StartsAt[0][i].Value = p.LoadStarts;
                Plugin.Change[1][i].Value = 0f; Plugin.StartsAt[1][i].Value = 0f;
            }
            Plugin.Enabled.Value = true;
            Restart();
        }

        // Whether the timings in use are exactly this preset's, so its button can stay lit.
        private static bool Is(Core.Preset p)
        {
            bool Near(float a, float b) => Mathf.Abs(a - b) < 0.001f;
            if (!Plugin.Enabled.Value || !Near(Plugin.LoadSeconds.Value, p.Load) || !Near(Plugin.UnloadSeconds.Value, p.Unload)) return false;
            for (int i = 0; i < Core.Sizes.Length; i++)
                if (!Near(Plugin.Change[0][i].Value, p.LoadChange) || !Near(Plugin.Change[1][i].Value, 0f)
                    || p.LoadChange != 0f && !Near(Plugin.StartsAt[0][i].Value, p.LoadStarts)) return false;
            return true;
        }

        private static void ApplyToAll()
        {
            int m = Plugin.Mode(_unload);
            float change = Changing.Value, starts = Starting.Value;
            for (int i = 0; i < Core.Sizes.Length; i++) { Plugin.Change[m][i].Value = change; Plugin.StartsAt[m][i].Value = starts; }
        }

        private static void Reset()
        {
            foreach (var e in new[] { Plugin.LoadSeconds, Plugin.UnloadSeconds, Plugin.DrumSize }) e.Value = (float)e.DefaultValue;
            foreach (var mode in Plugin.Change) foreach (var e in mode) e.Value = (float)e.DefaultValue;
            foreach (var mode in Plugin.StartsAt) foreach (var e in mode) e.Value = (float)e.DefaultValue;
            Plugin.Enabled.Value = true; Plugin.ShowDrum.Value = true; Plugin.CentreText.Value = (int)Plugin.CentreText.DefaultValue; Plugin.Style.Value = (int)Plugin.Style.DefaultValue;
            Restart();
        }

        // ---- input ----

        private static void Mouse()
        {
            var m = Input.mousePosition;
            var at = _mouse = new Vector2(m.x, m.y);
            if (Input.GetMouseButtonDown(0))
            {
                foreach (var s in Sliders)
                    if ((s.Live == null || s.Live()) && RectTransformUtility.RectangleContainsScreenPoint(s.Hit, at, null))
                    {
                        _drag = s;
                        Plugin.File.SaveOnConfigSet = false;   // write the file once, when the slider is released
                        break;
                    }
                if (_drag == null)
                    foreach (var b in Buttons)
                        if ((b.Live == null || b.Live()) && RectTransformUtility.RectangleContainsScreenPoint(b.Hit, at, null)) { b.Click(); _wordsIn = 0f; return; }
                if (_drag == null && RectTransformUtility.RectangleContainsScreenPoint(_titleBar, at, null) &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, at, null, out var from))
                {
                    _moving = true;
                    _grab = new Vector2(_window.anchoredPosition.x - from.x, _window.anchoredPosition.y - from.y);
                }
            }
            if (_moving)
            {
                if (!Input.GetMouseButton(0)) _moving = false;
                else if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, at, null, out var to))
                    _window.anchoredPosition = new Vector2(Mathf.Clamp(to.x + _grab.x, -900f, 900f), Mathf.Clamp(to.y + _grab.y, -700f, 50f));
                return;
            }
            if (_drag == null) return;
            if (!Input.GetMouseButton(0)) { EndDrag(); return; }
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_drag.Hit, at, null, out var p)) return;
            float v = Mathf.Lerp(_drag.Min, _drag.Max, p.x / _drag.Width + 0.5f);   // Hit is centred on the track
            v = Mathf.Clamp(_drag.Min + Mathf.Round((v - _drag.Min) / _drag.Step) * _drag.Step, _drag.Min, _drag.Max);
            if (Mathf.Abs(v - _drag.Get()) > 0.0001f) { _drag.Set(v); _wordsIn = 0f; }
        }

        private static void EndDrag()
        {
            _drag = null;
            Plugin.File.SaveOnConfigSet = true;
            Plugin.File.Save();
        }

        // ---- drawing ----

        private static void Paint(float dt)
        {
            bool custom = Plugin.Enabled.Value;
            var pace = Plugin.Pace(_size, _unload);
            _timing.alpha = _one.alpha = custom ? 1f : 0.38f;
            _changeLayer.alpha = pace.Change != 0f ? 1f : 0.38f;
            // Words are only rebuilt after a click or a drag, and now and then in case the settings file changed
            bool words = (_wordsIn -= dt) <= 0f;
            if (words) _wordsIn = 0.5f;
            _amount.Max = Changing.Value < 0f ? 50f : 80f;

            foreach (var s in Sliders)
            {
                float v = s.Get(), x = Mathf.InverseLerp(s.Min, s.Max, v) * s.Width;
                s.Fill.sizeDelta = new Vector2(x, 4);
                s.Knob.anchoredPosition = new Vector2(s.Left + x, s.Y);
                bool live = s.Live == null || s.Live();
                s.KnobImage.color = _drag == s || _drag == null && live && Over(s.Hit) ? Ui.White : Ui.Text;
                if (!words) continue;
                SetText(s.Name, s.Title());
                SetText(s.Value, s.Show(v));
            }
            foreach (var b in Buttons)
            {
                bool on = b.On != null && b.On();
                bool over = _drag == null && !_moving && (b.Live == null || b.Live()) && Over(b.Hit);
                b.Line.color = on || over ? Ui.Text : Ui.Line;
                switch (b.Kind)
                {
                    case Kind.Cell: b.Fill.color = on ? Ui.Hover : Ui.Cell; if (on) b.Line.color = Ui.White; break;
                    case Kind.Check: b.Tick.enabled = on; b.Line.color = over ? Ui.White : Ui.Text; break;
                    default:
                        b.Fill.color = on ? Ui.Text : over ? Ui.Hover : Ui.Header;
                        b.Label.color = on ? Ui.Black : Ui.Text;
                        if (words) SetText(b.Label, b.Text());
                        break;
                }
            }
            if (words) Explain(pace);
            Tooltip(dt);

            if (_t >= _size) { if ((_hold += dt) > 1.4f) _t = _hold = 0f; }
            else _t = Step(pace, _t, dt);
            Show(_big, _t, pace);
            if (words) SetText(_bigInfo, _size + "-round magazine, " + pace.Between(0, _size).ToString("0.0") + " s in total");

            bool all = true;
            float across = Mathf.Min(1.15f, Plugin.DrumSize.Value / 100f);
            for (int i = 0; i < Tiles.Count; i++)
            {
                var x = Tiles[i];
                var p = Plugin.Pace(x.Size, _unload);
                x.T = Step(p, x.T, dt);
                all &= x.T >= x.Size;
                x.Drum.Root.localScale = new Vector3(across, across, 1f);
                Show(x.Drum, x.T, p);
                if (!words) continue;
                SetText(x.Total, p.Between(0, x.Size).ToString("0.0") + " s");
                SetText(x.Info, Percent(p.Change) + (p.Change != 0f && p.Kick > 0 ? (_unload ? " until " : " from ") + Plugin.StartsAt[Plugin.Mode(_unload)][i].Value.ToString("0") + "% full" : ""));
            }
            if (all && (_rest += dt) > 2.5f) { _rest = 0f; foreach (var x in Tiles) x.T = 0f; }
        }

        // Shows a control's hint once the mouse has rested on it.
        private static void Tooltip(float dt)
        {
            object over = null;
            string hint = null;
            if (_drag == null && !_moving && !Input.GetMouseButton(0))
            {
                foreach (var s in Sliders) if (s.Hint != null && Over(s.Hit)) { over = s; hint = s.Hint; }
                foreach (var b in Buttons) if (b.Hint != null && Over(b.Hit)) { over = b; hint = b.Hint; }
            }
            if (over != _over) { _over = over; _overFor = 0f; }
            else _overFor += dt;
            bool show = hint != null && _overFor > 0.35f &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, _mouse, null, out var at);
            if (_tip.gameObject.activeSelf != show) _tip.gameObject.SetActive(show);
            if (!show) return;
            SetText(_tipText, hint);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, _mouse, null, out at);
            // Below and right of the pointer, flipped where that would leave the screen
            var screen = _canvas.rect;
            float x = at.x + 16f + TipW / 2f, y = at.y - 24f - TipH / 2f;
            if (x + TipW / 2f > screen.width / 2f) x = at.x - 16f - TipW / 2f;
            if (y - TipH / 2f < -screen.height / 2f) y = at.y + 16f + TipH / 2f;
            _tip.anchoredPosition = new Vector2(x, y);
        }

        // The bar and the sentence that spell out what the picked size does, in the order it happens.
        private static void Explain(Core.Pace p)
        {
            int n = _size, k = p.Change == 0f ? n : p.Kick;       // rounds 1..k of the magazine are unchanged
            float plain = p.Seconds, other = p.Round(n - 1);
            SetText(_heading, "Speed up or slow down, " + n + "-round magazines <color=#7E8079>(optional)</color>");
            int first = _unload ? n - k : k;                      // loading starts unchanged, unloading starts changed
            float a = 762f * first / n, b = 762f - a, gap = first > 0 && first < n ? 2f : 0f;
            if (_unload) { Segment(_changed, _changedText, 483, a - gap, 762f, Seconds(other) + " each"); Segment(_plain, _plainText, 483 + a, b, 762f, Seconds(plain) + " each"); }
            else { Segment(_plain, _plainText, 483, a - gap, 762f, Seconds(plain) + " each"); Segment(_changed, _changedText, 483 + a, b, 762f, Seconds(other) + " each"); }

            string word = _unload ? "Unloading" : "Loading", fast = "<color=#93CFE0>" + Seconds(other) + "</color>";
            SetText(_say, p.Change == 0f ? word + ": every round takes " + Seconds(plain) + "."
                : k == 0 ? word + ": every round takes " + fast + " instead of " + Seconds(plain) + "."
                : _unload ? "Unloading a full mag: the first " + (n - k) + " rounds take " + fast + ", the last " + k + " take " + Seconds(plain) + "."
                : "Loading an empty mag: the first " + k + " rounds take " + Seconds(plain) + ", the other " + (n - k) + " take " + fast + ".");
        }

        private static void Segment(Image box, TextMeshProUGUI label, float left, float w, float whole, string text)
        {
            bool shown = w > 0.5f;
            box.enabled = shown;
            label.enabled = shown && w > whole * 0.18f;
            if (!shown) return;
            Ui.Place(box.rectTransform, X(left + w / 2f), Y(BarY), w, 32);
            label.rectTransform.anchoredPosition = new Vector2(X(left + w / 2f), Y(BarY));
            SetText(label, text);
        }

        // Moves a preview on by dt seconds, one round at a time so that each round keeps its own speed.
        private static float Step(Core.Pace p, float t, float dt)
        {
            int n = p.Capacity, done = (int)(t + 0.0001f);
            return done >= n ? n : Mathf.Min(n, t + dt / p.Round(_unload ? n - 1 - done : done));
        }

        private static void Show(Drum d, float t, Core.Pace p)
        {
            int n = p.Capacity, done = Mathf.Min(n, Mathf.FloorToInt(t + 0.0001f)), count = _unload ? n - done : done;
            float left = done < n ? p.Between(count, _unload ? 0 : n) - (t - done) * p.Round(_unload ? count - 1 : count) : 0f;
            d.Draw(n, count, t - done, _unload, done < n, left, Plugin.CentreText.Value, mark: p.Change != 0f ? p.Kick : -1);
        }

        private static bool Over(RectTransform rt) => RectTransformUtility.RectangleContainsScreenPoint(rt, _mouse, null);

        private static void SetText(TextMeshProUGUI t, string s) { if (t.text != s) t.text = s; }
    }
}
