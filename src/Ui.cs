using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RapidReload
{
    /// <summary>Small helpers that build UI in code, so the mod ships no asset files.</summary>
    internal static class Ui
    {
        internal static readonly Color Bone = new Color32(236, 234, 223, 255), Ice = new Color32(147, 207, 224, 255),
            White = new Color32(230, 230, 225, 255), Grey = new Color32(163, 165, 162, 255), Empty = new Color32(69, 73, 73, 255),
            Text = new Color32(197, 195, 178, 255), Faint = new Color32(126, 128, 121, 255),
            Window = new Color32(11, 12, 12, 250), Header = new Color32(29, 31, 31, 255), Cell = new Color32(18, 20, 20, 255),
            Hover = new Color32(44, 47, 47, 255), Line = new Color32(69, 72, 71, 255), Black = new Color32(0, 0, 0, 255);

        internal static Sprite Disc, Ring, Box, Triangle, Bullet, Mark;
        private static TMP_FontAsset _font;

        internal static void Prepare()
        {
            if (Disc == null) Disc = Make(Core.Ring(256, 0), 256, 256, 0);
            if (Ring == null) Ring = Make(Core.Ring(256, 2.2f), 256, 256, 0);
            if (Box == null) Box = Make(Core.RoundedBox(24, 6), 24, 24, 8);
            if (Triangle == null) Triangle = Make(Core.Triangle(32), 32, 32, 0);
            if (Mark == null) Mark = Make(Core.Mark(32), 32, 32, 0);
            if (Bullet == null) Bullet = Make(Core.Bullet(36, 108), 36, 108, 0);
        }

        private static Sprite Make(byte[] rgba, int w, int h, int border)
        {
            var px = new Color32[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply(true, false);
            var s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }

        private static TMP_FontAsset Font()
        {
            if (_font != null) return _font;
            try
            {
                foreach (var f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                    if (f != null && f.name.ToLowerInvariant().Contains("bender") && (_font == null || f.name.Length < _font.name.Length)) _font = f;
            }
            catch (Exception e) { Plugin.L.LogWarning("Font search failed, using the default font: " + e.Message); }
            return _font != null ? _font : _font = TMP_Settings.defaultFontAsset;
        }

        internal static RectTransform Canvas(string name, int order)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            var s = go.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920, 1080);
            s.matchWidthOrHeight = 1f;
            return go.GetComponent<RectTransform>();
        }

        internal static RectTransform Node(Transform parent, float x, float y, float w, float h)
        {
            var go = new GameObject("rr") { layer = parent.gameObject.layer };
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            Place(rt, x, y, w, h);
            return rt;
        }

        internal static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        internal static Image Picture(Transform parent, Sprite s, Color c, float x, float y, float w, float h)
        {
            var i = Node(parent, x, y, w, h).gameObject.AddComponent<Image>();
            i.sprite = s; i.color = c; i.raycastTarget = false;
            if (s == Box) { i.type = Image.Type.Sliced; }
            return i;
        }

        /// <summary>Flat box with a one-pixel outline. Returns the fill; its parent is the outline.</summary>
        internal static Image Frame(Transform parent, Color fill, float x, float y, float w, float h)
        {
            var line = Picture(parent, null, Line, x, y, w, h);
            return Picture(line.transform, null, fill, 0, 0, w - 2, h - 2);
        }

        internal static TextMeshProUGUI Label(Transform parent, string s, float size, Color c, TextAlignmentOptions align, float x, float y, float w, float h)
        {
            var t = Node(parent, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            var f = Font();
            if (f != null) t.font = f;
            t.fontSize = size; t.color = c; t.alignment = align; t.raycastTarget = false;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow; t.text = s;
            return t;
        }

        /// <summary>A label that shrinks when its words would not fit its box.</summary>
        internal static TextMeshProUGUI Fitted(Transform parent, string s, float size, Color c, TextAlignmentOptions align, float x, float y, float w, float h)
        {
            var t = Label(parent, s, size, c, align, x, y, w, h);
            t.fontSizeMin = 9f; t.fontSizeMax = size; t.enableAutoSizing = true;
            return t;
        }
    }

    /// <summary>The cartridge drum: one bullet for every round the magazine holds.</summary>
    internal sealed class Drum
    {
        internal readonly RectTransform Root;
        private readonly CanvasGroup _group;
        private readonly Image _pointer, _ring, _disc, _plate;
        private Image _mark;
        private readonly TextMeshProUGUI _top, _bottom;
        private readonly Transform _slotLayer, _bulletLayer;
        private readonly List<Image> _slots = new List<Image>(), _bullets = new List<Image>();
        private readonly float _u;   // one drum unit; the drum is 200 units wide
        private int _shown, _style;
        private int _painted, _laidOut, _textShown;
        private float _pixel;
        // What is on screen now, so that a frame only touches what changed
        private int _seated = -1, _moving = -1, _countShown = -1, _tenths = -1;
        private bool _stop, _unload;
        private float _turned;
        private Color _ink;

        internal Drum(Transform parent, float x, float y, float size)
        {
            _u = size / 200f;
            Root = Ui.Node(parent, x, y, size, size);
            _group = Root.gameObject.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false; _group.interactable = false;
            _plate = Ui.Picture(Root, Ui.Box, new Color32(12, 14, 14, 190), 0, 0, 1, 1);
            _disc = Ui.Picture(Root, Ui.Disc, new Color32(12, 18, 16, 165), 0, 0, 196 * _u, 196 * _u);
            _ring = Ui.Picture(Root, Ui.Ring, new Color32(236, 234, 223, 80), 0, 0, 196 * _u, 196 * _u);
            _slotLayer = Ui.Node(Root, 0, 0, size, size);
            _bulletLayer = Ui.Node(Root, 0, 0, size, size);
            _pointer = Ui.Picture(Root, Ui.Triangle, Ui.Bone, 0, 49.5f * _u, 10 * _u, 8 * _u);
            _top = Ui.Label(Root, "", 30 * _u, Ui.Bone, TextAlignmentOptions.Center, 0, 6 * _u, 120 * _u, 36 * _u);
            _bottom = Ui.Label(Root, "", 19 * _u, Ui.Bone, TextAlignmentOptions.Center, 0, -20 * _u, 120 * _u, 26 * _u);
        }

        internal void Fade(float a) => _group.alpha = a;

        /// <param name="text">0 none, 1 rounds, 2 rounds and time, 3 time</param>
        /// <param name="pixel">size of a screen pixel in drum units, to keep small blocks evenly spaced; 0 when drawn large</param>
        /// <param name="stop">the game is showing its stop button on top: turn red like the game's circle and clear the middle</param>
        internal void Draw(int capacity, int count, float f, bool unload, bool active, float secondsLeft, int text, float pixel = 0f, bool stop = false, int mark = -1)
        {
            if (stop) text = 0;
            var p = new Core.Pose(count, f, unload, active);
            float step = 360f / capacity, sy = Mathf.Clamp(30f / capacity + 0.2f, 0.56f, 1f), r = 70f + (1f - sy) * 20f;
            float sx = Mathf.Min(1f, step * Mathf.Deg2Rad * r * 0.8f / 9f);
            int style = Plugin.Style.Value;
            bool still = style == 1 || style == 3, fresh = false;
            const float squareR = 86f;
            float sqW = Mathf.Min(12f, step * Mathf.Deg2Rad * squareR * 0.72f), sqH = Mathf.Max(sqW, 10f);
            while (_slots.Count < capacity)
            {
                _slots.Add(Ui.Picture(_slotLayer, null, new Color32(236, 234, 223, 60), 0, 0, 1, 1));
                _bullets.Add(Ui.Picture(_bulletLayer, Ui.Bullet, Color.white, 0, 0, 1, 1));
            }
            for (int i = capacity; i < _shown; i++) { _slots[i].enabled = false; _bullets[i].enabled = false; }
            _shown = capacity;
            if (style != _style || _painted < _slots.Count)
            {
                _style = style; _painted = _slots.Count;
                foreach (var b in _bullets) b.sprite = style == 2 ? Ui.Bullet : Ui.Mark;
                foreach (var e in _slots) { e.sprite = style == 2 ? null : Ui.Mark; e.color = style == 2 ? new Color32(236, 234, 223, 60) : Ui.Empty; }
                _ring.enabled = style == 2;
                _disc.enabled = style != 1;
                _pointer.enabled = style == 0 || style == 2;
                _plate.enabled = style == 1;
                _laidOut = 0;
            }

            // Magazine blocks: rows of ten, filling from the bottom, with the text above
            int rows = (capacity + 9) / 10;
            float pitchX = Snap(19f, pixel), pitchY = Snap(Mathf.Min(16f, 130f / rows), pixel), gap = pixel > 0f ? pixel : 3f;
            float words = text == 0 ? 0f : text == 2 ? 66f : 42f, tall = rows * pitchY + words, blockY = -tall / 2f;
            if (_laidOut != capacity || _textShown != text || _pixel != pixel)
            {
                _laidOut = capacity; _textShown = text; _pixel = pixel; fresh = true;
                float mid = style == 1 ? (tall - words) / 2f : 0f;
                _top.fontSize = (text == 2 ? 32f : style == 2 ? 34f : 40f) * _u;
                _bottom.fontSize = 29f * _u;
                _top.rectTransform.anchoredPosition = new Vector2(0, (text == 2 ? mid + 15f : mid) * _u);
                _bottom.rectTransform.anchoredPosition = new Vector2(0, (mid - 15f) * _u);
                Ui.Place(_plate.rectTransform, 0, 0, (pitchX * 10f + 8f) * _u, (tall + 10f) * _u);
            }

            // The ring and the blocks switch the moment the round goes in or out, together with the game's sound.
            int seated = still ? count : p.Seated, moving = still ? -1 : p.Moving;
            if (fresh || seated != _seated || moving != _moving || stop != _stop || unload != _unload)
            {
                _seated = seated; _moving = moving; _stop = stop; _unload = unload;
                _ink = stop ? Color.red : Ui.White;
                for (int i = 0; i < capacity; i++) Slot(i, i < seated ? 1f : 0f);
                var c = style != 2 || stop ? _ink : unload ? Ui.Ice : Ui.Bone;
                _pointer.color = c; _top.color = c; _bottom.color = style != 2 ? Ui.Grey : c;
            }
            if (moving >= 0 && moving < capacity) Slot(moving, p.Amount);

            void Slot(int i, float v)
            {
                if (style == 1) Block(i, v > 0f, pitchX, pitchY, gap, blockY);
                else if (style != 2) Square(i, v, i * step, squareR, sqW, sqH);
                else
                {
                    _slots[i].enabled = v < 1f;
                    _bullets[i].enabled = v > 0f;
                    if (v < 1f) Put(_slots[i].rectTransform, i * step, r - 6.5f * sy, 8 * sx, 9 * sy);
                    if (v <= 0f) return;
                    Put(_bullets[i].rectTransform, i * step, r + 0.5f * sy + (1f - v) * 11f, 9 * sx, 27 * sy);
                    _bullets[i].color = stop ? Color.red : new Color(1, 1, 1, Mathf.Min(1f, v * 2.5f));
                }
            }

            // The drums turn as a whole
            float turn = still ? 0f : p.Turn;
            if (_turned != turn * step)
            {
                _turned = turn * step;
                _slotLayer.localEulerAngles = _bulletLayer.localEulerAngles = new Vector3(0, 0, _turned);
            }
            Mark(mark, capacity, step, turn, style == 1, pitchX, pitchY, blockY);

            int tenths = (int)(secondsLeft * 10f + 0.5f);
            if (!fresh && tenths == _tenths && count == _countShown) return;
            _tenths = tenths; _countShown = count;
            string time = (tenths / 10f).ToString("0.0") + "s";
            _top.text = text == 3 ? time : text > 0 ? count + "/" + capacity : "";
            _bottom.text = text == 2 ? time : "";
        }

        // A blue line where the speed changes: just before round "at", turning with the drum.
        private void Mark(int at, int capacity, float step, float turn, bool blocks, float pitchX, float pitchY, float bottom)
        {
            if (at <= 0 || at >= capacity)
            {
                if (_mark != null) _mark.enabled = false;
                return;
            }
            if (_mark == null) _mark = Ui.Picture(Root, null, Ui.Ice, 0, 0, 1, 1);
            _mark.enabled = true;
            if (blocks)
            {
                Ui.Place(_mark.rectTransform, ((at % 10 - 5f) * pitchX) * _u, (bottom + (at / 10 + 0.5f) * pitchY) * _u, 3f * _u, pitchY * _u);
                _mark.rectTransform.localEulerAngles = new Vector3(0, 0, 0);
            }
            else Put(_mark.rectTransform, (at - 0.5f - turn) * step, 88f, 3f, 24f);
        }

        private static float Snap(float v, float pixel) => pixel > 0f ? Mathf.Max(2f, Mathf.Round(v / pixel)) * pixel : v;

        private void Block(int i, bool full, float pitchX, float pitchY, float gap, float bottom)
        {
            _slots[i].enabled = !full;
            _bullets[i].enabled = full;
            var rt = full ? _bullets[i].rectTransform : _slots[i].rectTransform;
            Ui.Place(rt, (i % 10 - 4.5f) * pitchX * _u, (bottom + (i / 10 + 0.5f) * pitchY) * _u, (pitchX - gap) * Core.MarkPad * _u, (pitchY - gap) * Core.MarkPad * _u);
            rt.localEulerAngles = new Vector3(0, 0, 0);
            if (full) _bullets[i].color = _ink;
        }

        private void Square(int i, float v, float angle, float r, float w, float h)
        {
            w *= Core.MarkPad; h *= Core.MarkPad;
            _slots[i].enabled = v < 1f;
            _bullets[i].enabled = v > 0f;
            if (v < 1f) Put(_slots[i].rectTransform, angle, r, w, h);
            if (v <= 0f) return;
            Put(_bullets[i].rectTransform, angle, r + (1f - v) * 9f, w, h);
            var c = _ink;
            c.a = Mathf.Min(1f, v * 2.5f);
            _bullets[i].color = c;
        }

        private void Put(RectTransform rt, float angle, float radius, float w, float h)
        {
            float a = angle * Mathf.Deg2Rad;
            Ui.Place(rt, Mathf.Sin(a) * radius * _u, Mathf.Cos(a) * radius * _u, w * _u, h * _u);
            rt.localEulerAngles = new Vector3(0, 0, -angle);
        }
    }
}
