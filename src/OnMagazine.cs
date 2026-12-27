using System;
using System.Collections.Generic;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace RapidReload
{
    /// <summary>
    /// Draws the chosen style exactly where the game puts its own loading circle on a magazine, and hides that circle.
    /// The game's circle keeps running underneath, so its stop button and clean-up work as usual.
    /// </summary>
    internal static class Hud
    {
        private sealed class Spot
        {
            internal ItemViewLoadAmmoComponent Circle;
            internal RectTransform Centre, Cell;
            internal Canvas Canvas;
            internal GameObject Stop;
            internal Drum Drum;
            internal readonly List<CanvasRenderer> Hidden = new List<CanvasRenderer>();
        }

        private const float Hold = 0.6f, FadeOut = 0.35f;
        private static readonly List<Spot> Spots = new List<Spot>();
        private static Session _logged;

        /// <summary>The game has just put its loading circle on an item.</summary>
        internal static void Attach(ItemViewLoadAmmoComponent circle)
        {
            var s = Session.Current;
            if (s == null || s.EndedAt >= 0f || !Plugin.ShowDrum.Value) return;
            foreach (var old in Spots) if (old.Circle != null && old.Circle == circle) return;
            Ui.Prepare();
            var spot = new Spot { Circle = circle, Stop = circle._loadStopImage, Canvas = circle.GetComponentInParent<Canvas>() };
            var loader = circle._loadMagazineLoader;
            var spinner = circle._loadProgressSpinner;
            spot.Centre = loader != null ? loader.rectTransform : circle.GetComponent<RectTransform>();
            // Only an inventory cell sets the size. A circle another mod puts elsewhere keeps its own scale.
            spot.Cell = circle.GetComponentInParent<ItemView>() != null && circle.transform.parent != null ? circle.transform.parent.GetComponent<RectTransform>() : null;
            Remember(spot, loader);
            if (spinner != null) { Remember(spot, spinner._fillImage); Remember(spot, spinner._backgroundImage); }

            spot.Drum = new Drum(circle.transform, 0, 0, 400);
            spot.Drum.Root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            spot.Drum.Root.SetAsFirstSibling();   // the game's stop button stays on top
            Spots.Add(spot);
            Draw(spot, s, 0f);
            if (_logged != s)
            {
                _logged = s;
                Plugin.L.LogInfo($"Drawing on the game's loading circle, {Across(spot):0} wide in a {(spot.Cell != null ? spot.Cell.rect.width : 0f):0} x {(spot.Cell != null ? spot.Cell.rect.height : 0f):0} cell");
            }
        }

        private static void Remember(Spot spot, Graphic g) { if (g != null) spot.Hidden.Add(g.canvasRenderer); }

        /// <summary>Takes our drawing off and gives the game its circle back.</summary>
        internal static void Release()
        {
            foreach (var spot in Spots)
            {
                if (spot.Circle == null) continue;
                foreach (var r in spot.Hidden) if (r != null) r.SetAlpha(1f);
                if (spot.Drum.Root != null) UnityEngine.Object.Destroy(spot.Drum.Root.gameObject);
            }
            Spots.Clear();
        }

        internal static void Tick()
        {
            var s = Session.Current;
            if (s == null) { if (Spots.Count > 0) Release(); return; }
            s.Poll();
            float gone = s.EndedAt < 0f ? 0f : Time.realtimeSinceStartup - s.EndedAt - Hold;
            if (gone > FadeOut) { Session.Current = null; Release(); return; }
            if (!Plugin.ShowDrum.Value) { Release(); return; }
            for (int i = Spots.Count - 1; i >= 0; i--)
            {
                // The game destroys its circle when loading stops, and ours goes with it.
                if (Spots[i].Circle == null || Spots[i].Drum.Root == null || Spots[i].Centre == null) { Spots.RemoveAt(i); continue; }
                Draw(Spots[i], s, Mathf.Clamp01(gone / FadeOut));
            }
        }

        // Width in the game's UI units: the short side of the magazine's cell, so it fits slim and lying magazines alike.
        private static float Across(Spot spot)
        {
            float side = spot.Cell != null ? Mathf.Min(spot.Cell.rect.width, spot.Cell.rect.height) : 0f;
            return (side < 20f ? 62f : Mathf.Min(side, 90f) - 1f) * Plugin.DrumSize.Value / 100f;
        }

        private static void Draw(Spot spot, Session s, float faded)
        {
            foreach (var r in spot.Hidden) if (r != null) r.SetAlpha(0f);
            var root = spot.Drum.Root;
            float across = Across(spot), own = spot.Circle.transform.lossyScale.x;
            float k = across / 400f * (spot.Cell != null && own > 0f ? spot.Cell.lossyScale.x / own : 1f);
            root.localScale = new Vector3(k, k, 1f);
            var c = spot.Centre.rect.center;
            root.position = spot.Centre.TransformPoint(new Vector3(c.x, c.y, 0f));
            float perPoint = spot.Canvas != null ? spot.Canvas.scaleFactor : 1f;
            spot.Drum.Fade(1f - faded);
            spot.Drum.Draw(s.Capacity, Mathf.Clamp(s.Count, 0, s.Capacity), s.Fraction, s.Unload, s.Active, s.SecondsLeft, Plugin.CentreText.Value,
                200f / Mathf.Max(1f, across * perPoint), spot.Stop != null && spot.Stop.activeSelf);
        }
    }

    [HarmonyPatch(typeof(ItemViewLoadAmmoComponent), nameof(ItemViewLoadAmmoComponent.Show))]
    internal static class CircleShown
    {
        private static void Postfix(ItemViewLoadAmmoComponent __instance)
        {
            try { Hud.Attach(__instance); }
            catch (Exception e) { Hud.Release(); Plugin.L.LogError("Loading circle: " + e); }
        }
    }
}
