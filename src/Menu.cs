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
        private const float W = 1240, H = 900;
        private static readonly int[] Sizes = { 10, 20, 30, 45, 60, 100 };

        private static readonly string[] StyleNames = { "SQUARE DRUM", "MAGAZINE BLOCKS", "BULLET DRUM", "SQUARE RING" };

        private static readonly string[] TextNames = { "NO TEXT", "SHOW ROUNDS", "SHOW ROUNDS AND TIME", "SHOW TIME LEFT" };

        private sealed class Slider
        {
            internal RectTransform Hit, Fill, Knob; internal Image KnobImage; internal TextMeshProUGUI Value;
            internal Func<float> Get; internal Action<float> Set; internal Func<float, string> Show;
            internal float Min, Max, Step, Width;
        }
        private enum Kind { Push, Check, Cell }
        private sealed class Button
        {
            internal Kind Kind; internal RectTransform Hit; internal Image Fill, Line, Tick; internal TextMeshProUGUI Label;
            internal Action Click; internal Func<bool> On; internal Func<string> Text;
        }
        private sealed class Tile { internal Drum Drum; internal int Size; internal float T; internal TextMeshProUGUI Info; }

        private static RectTransform _canvas;
        private static readonly List<Slider> Sliders = new List<Slider>();
        private static readonly List<Button> Buttons = new List<Button>();
        private static readonly List<Tile> Tiles = new List<Tile>();
        private static Drum _big;
        private static TextMeshProUGUI _bigInfo;
        private static Slider _drag;
        private static RectTransform _window, _titleBar;
        private static bool _moving;
        private static Vector2 _grab, _mouse;
        private static bool _open, _unload;
        private static int _size = 30;
        private static float _t, _hold, _rest;

        internal static void Hide()
        {
            if (_drag != null) EndDrag();
            _open = _moving = false;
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
            _t = _hold = _rest = 0f;
            foreach (var x in Tiles) x.T = 0f;
        }

        // ---- layout ----

        private static void Build()
        {
            Ui.Prepare();
            _canvas = Ui.Canvas("RapidReload menu", 30001);
            _canvas.gameObject.AddComponent<GraphicRaycaster>();
            var shade = Ui.Picture(_canvas, null, new Color(0, 0, 0, 0.55f), 0, 0, 0, 0);
            shade.rectTransform.anchorMin = Vector2.zero; shade.rectTransform.anchorMax = Vector2.one;
            shade.raycastTarget = true;

            // Window with a title bar you can drag, like the game's own pop-ups
            var fill = Ui.Frame(_canvas, Ui.Window, 0, 0, W, H);
            var root = fill.transform;
            _window = root.parent.GetComponent<RectTransform>();
            Ui.Picture(root, null, Ui.Line, 0, H / 2 - 40, W - 2, 1);
            _titleBar = Ui.Picture(root, null, Ui.Header, 0, H / 2 - 20, W - 2, 38).rectTransform;
            Ui.Label(root, "RAPIDRELOAD", 20, Ui.Text, TextAlignmentOptions.Left, -W / 2 + 216, H / 2 - 20, 400, 38);
            AddButton(root, W / 2 - 21, H / 2 - 20, 38, 38, () => "X", Hide, null);

            // Left: the large preview
            Ui.Frame(root, Ui.Cell, -350, 106, 480, 570);
            _big = new Drum(root, -350, 154, 390);
            _bigInfo = Ui.Label(root, "", 20, Ui.Faint, TextAlignmentOptions.Center, -350, -74, 460, 30);
            AddButton(root, -433, -134, 162, 40, () => "LOAD", () => { _unload = false; Restart(); }, () => !_unload);
            AddButton(root, -267, -134, 162, 40, () => "UNLOAD", () => { _unload = true; Restart(); }, () => _unload);

            // Right: style tabs, then settings
            for (int i = 0; i < StyleNames.Length; i++)
            {
                int style = i;
                AddButton(root, -5 + i * 168, 371, 166, 40, () => StyleNames[style], () => Plugin.Style.Value = style, () => Plugin.Style.Value == style, 15);
            }
            float y = 310;
            AddSlider(root, ref y, "Preview magazine", 5, 100, 1, () => _size, v => { _size = (int)v; _t = _hold = 0; }, v => ((int)v).ToString());
            AddSlider(root, ref y, "Load one round", 0.1f, 2, 0.05f, Plugin.LoadSeconds, v => v.ToString("0.00") + " s");
            AddSlider(root, ref y, "Unload one round", 0.1f, 2, 0.05f, Plugin.UnloadSeconds, v => v.ToString("0.00") + " s");
            AddSlider(root, ref y, "Speed-up per round at 100 rounds", 0, 80, 5, Plugin.SpeedUp, v => v.ToString("0") + "%");
            AddSlider(root, ref y, "Faster when empty, slower when full", 0, 50, 5, Plugin.Tilt, v => v < 0.5f ? "off" : v.ToString("0") + "%");
            AddSlider(root, ref y, "Size on the magazine", 60, 150, 5, Plugin.DrumSize, v => v.ToString("0") + "%");
            AddCheck(root, -88, -134, 200, "Use these timings", Plugin.Enabled);
            AddCheck(root, 122, -134, 190, "Show on magazine", Plugin.ShowDrum);
            AddButton(root, 457, -134, 250, 40, () => TextNames[Plugin.CentreText.Value],
                () => Plugin.CentreText.Value = (Plugin.CentreText.Value + 1) % 4, null, 18);

            // Bottom: every size at its own speed, laid out like inventory cells
            for (int i = 0; i < Sizes.Length; i++)
            {
                float x = (i - 2.5f) * 197.4f; int n = Sizes[i];
                var cell = Ui.Frame(root, Ui.Cell, x, -286, 193, 200);
                Tiles.Add(new Tile { Size = n, Drum = new Drum(root, x, -288, 140), Info = Ui.Label(root, "", 16, Ui.Faint, TextAlignmentOptions.Center, x, -372, 184, 22) });
                Ui.Label(root, n.ToString(), 18, Ui.Text, TextAlignmentOptions.Left, x - 42, -200, 92, 22);
                Buttons.Add(new Button { Kind = Kind.Cell, Hit = cell.rectTransform, Fill = cell, Line = Outline(cell), Click = () => { _size = n; _t = _hold = 0; }, On = () => _size == n });
            }

            AddButton(root, -128, -419, 250, 40, () => "RESET TO DEFAULTS", Reset, null);
            AddButton(root, 128, -419, 250, 40, () => "CLOSE", Hide, null);
        }

        private static Image Outline(Image fill) => fill.transform.parent.GetComponent<Image>();

        private static void AddButton(Transform root, float x, float y, float w, float h, Func<string> text, Action click, Func<bool> on, float size = 19)
        {
            var fill = Ui.Frame(root, Ui.Header, x, y, w, h);
            Buttons.Add(new Button { Kind = Kind.Push, Hit = fill.rectTransform, Fill = fill, Line = Outline(fill), Click = click, On = on, Text = text,
                Label = Ui.Label(root, text(), size, Ui.Text, TextAlignmentOptions.Center, x, y, w, h) });
        }

        private static void AddCheck(Transform root, float left, float y, float w, string name, ConfigEntry<bool> e)
        {
            var box = Ui.Frame(root, Ui.Black, left + 12, y, 24, 24);
            Buttons.Add(new Button { Kind = Kind.Check, Hit = Ui.Node(root, left + w / 2, y, w, 40), Fill = box, Line = Outline(box),
                Tick = Ui.Picture(box.transform, null, Ui.Text, 0, 0, 14, 14), Click = () => e.Value = !e.Value, On = () => e.Value,
                Label = Ui.Label(root, name, 19, Ui.Text, TextAlignmentOptions.Left, left + w / 2 + 34, y, w, 30) });
        }

        private static void AddSlider(Transform root, ref float y, string name, float min, float max, float step, ConfigEntry<float> e, Func<float, string> show) =>
            AddSlider(root, ref y, name + " <color=#7E8079>(default " + show((float)e.DefaultValue) + ")</color>", min, max, step, () => e.Value, v => e.Value = v, show);

        private static void AddSlider(Transform root, ref float y, string name, float min, float max, float step, Func<float> get, Action<float> set, Func<float, string> show)
        {
            const float left = -88, w = 560, x = left + w / 2;
            Ui.Label(root, name, 19, Ui.Text, TextAlignmentOptions.Left, x, y + 14, w, 26);
            var s = new Slider { Min = min, Max = max, Step = step, Width = w, Get = get, Set = set, Show = show };
            Ui.Frame(root, Ui.Black, 537, y + 1, 90, 34);
            s.Value = Ui.Label(root, "", 19, Ui.Text, TextAlignmentOptions.Center, 537, y + 1, 90, 34);
            Ui.Picture(root, null, Ui.Line, x, y - 12, w, 4);
            s.Fill = Ui.Picture(root, null, Ui.Text, left, y - 12, 0, 4).rectTransform;
            s.Fill.pivot = new Vector2(0, 0.5f);
            s.KnobImage = Ui.Picture(root, null, Ui.Text, x, y - 12, 10, 20);
            s.Knob = s.KnobImage.rectTransform;
            s.Hit = Ui.Node(root, x, y - 6, w + 20, 52);
            Sliders.Add(s);
            y -= 70;
        }

        private static void Reset()
        {
            foreach (var e in new[] { Plugin.LoadSeconds, Plugin.UnloadSeconds, Plugin.SpeedUp, Plugin.Tilt, Plugin.DrumSize })
                e.Value = (float)e.DefaultValue;
            Plugin.Enabled.Value = true; Plugin.ShowDrum.Value = true; Plugin.CentreText.Value = (int)Plugin.CentreText.DefaultValue; Plugin.Style.Value = (int)Plugin.Style.DefaultValue;
        }

        // ---- input ----

        private static void Mouse()
        {
            var m = Input.mousePosition;
            var at = _mouse = new Vector2(m.x, m.y);
            if (Input.GetMouseButtonDown(0))
            {
                foreach (var s in Sliders)
                    if (RectTransformUtility.RectangleContainsScreenPoint(s.Hit, at, null))
                    {
                        _drag = s;
                        Plugin.File.SaveOnConfigSet = false;   // write the file once, when the slider is released
                        break;
                    }
                if (_drag == null)
                    foreach (var b in Buttons)
                        if (RectTransformUtility.RectangleContainsScreenPoint(b.Hit, at, null)) { b.Click(); return; }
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
                    _window.anchoredPosition = new Vector2(Mathf.Clamp(to.x + _grab.x, -900f, 900f), Mathf.Clamp(to.y + _grab.y, -700f, 90f));
                return;
            }
            if (_drag == null) return;
            if (!Input.GetMouseButton(0)) { EndDrag(); return; }
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_drag.Hit, at, null, out var p)) return;
            float v = Mathf.Lerp(_drag.Min, _drag.Max, p.x / _drag.Width + 0.5f);
            v = Mathf.Clamp(_drag.Min + Mathf.Round((v - _drag.Min) / _drag.Step) * _drag.Step, _drag.Min, _drag.Max);
            if (Mathf.Abs(v - _drag.Get()) > 0.0001f) _drag.Set(v);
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
            foreach (var s in Sliders)
            {
                float v = s.Get(), x = Mathf.InverseLerp(s.Min, s.Max, v) * s.Width;
                s.Fill.sizeDelta = new Vector2(x, 4);
                s.Knob.anchoredPosition = new Vector2(s.Fill.anchoredPosition.x + x, s.Knob.anchoredPosition.y);
                s.KnobImage.color = _drag == s || _drag == null && Over(s.Hit) ? Ui.White : Ui.Text;
                SetText(s.Value, s.Show(v));
            }
            foreach (var b in Buttons)
            {
                bool on = b.On != null && b.On();
                bool over = _drag == null && !_moving && Over(b.Hit);
                b.Line.color = on || over ? Ui.Text : Ui.Line;
                switch (b.Kind)
                {
                    case Kind.Cell: b.Fill.color = on ? Ui.Hover : Ui.Cell; break;
                    case Kind.Check: b.Tick.enabled = on; b.Line.color = over ? Ui.White : Ui.Text; break;
                    default:
                        b.Fill.color = on ? Ui.Text : over ? Ui.Hover : Ui.Header;
                        b.Label.color = on ? Ui.Black : Ui.Text;
                        SetText(b.Label, b.Text());
                        break;
                }
            }

            var pace = Plugin.Pace(_size, _unload);
            if (_t >= _size) { if ((_hold += dt) > 1.4f) _t = _hold = 0f; }
            else _t = Mathf.Min(_size, _t + dt / pace.Round((int)_t));
            Show(_big, _t, pace);
            SetText(_bigInfo, _size + "-round magazine, " + pace.Between(0, _size).ToString("0.0") + " s in total");

            bool all = true;
            foreach (var x in Tiles)
            {
                var p = Plugin.Pace(x.Size, _unload);
                x.T = Mathf.Min(x.Size, x.T + dt / p.Round((int)x.T));
                all &= x.T >= x.Size;
                Show(x.Drum, x.T, p);
                SetText(x.Info, p.Round(0).ToString("0.00") + (p.Tilt != 0f ? " to " + p.Round(x.Size - 1).ToString("0.00") + " s, " : " s each, ") + p.Between(0, x.Size).ToString("0.0") + " s");
            }
            if (all && (_rest += dt) > 2.5f) { _rest = 0f; foreach (var x in Tiles) x.T = 0f; }
        }

        private static void Show(Drum d, float t, Core.Pace pace)
        {
            int n = pace.Capacity, done = Mathf.Min(n, Mathf.FloorToInt(t + 0.0001f));
            d.Draw(n, _unload ? n - done : done, t - done, _unload, done < n, pace.Between(done, n) - (t - done) * pace.Round(done), Plugin.CentreText.Value);
        }

        private static bool Over(RectTransform rt) => RectTransformUtility.RectangleContainsScreenPoint(rt, _mouse, null);

        private static void SetText(TextMeshProUGUI t, string s) { if (t.text != s) t.text = s; }
    }
}
