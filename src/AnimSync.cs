using System;
using System.Reflection;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using HarmonyLib;
using UnityEngine;
using LoadProcess = EFT.Player.PlayerInventoryController.LoadMagazineProcess;

namespace RapidReload
{
    /// <summary>
    /// Keeps the time left right beside Manimal's Ammo Loading Animations. That mod holds the first round back while
    /// the hands come up: it replaces the game's first delay with a longer one. Its hands already take their speed
    /// from "_cooldown", which we set. Nothing here is patched unless that mod is installed.
    /// </summary>
    internal static class AnimSync
    {
        private const float DrawSeconds = 0.867f;   // the draw clip, at one round per second
        private static bool _looked;
        private static MethodInfo _find;
        private static FieldInfo _pending, _speed;

        /// <summary>Called before each load. Looks once, late enough that every plugin has loaded.</summary>
        internal static void Prepare()
        {
            if (_looked) return;
            _looked = true;
            try
            {
                var state = AccessTools.TypeByName("Manimal.LoadAmmoAnim.Patches.LoadAmmoAnimState");
                var session = AccessTools.TypeByName("Manimal.LoadAmmoAnim.Patches.PlayerSession");
                if (state == null || session == null) return;
                _find = AccessTools.Method(state, "TryGet");
                _pending = AccessTools.Field(session, "DrawPhasePending");
                var plugin = AccessTools.TypeByName("Manimal.LoadAmmoAnim.Plugin");
                _speed = plugin != null ? plugin.GetField("AnimationSpeed") : null;   // only some versions have it
                var wait = Wait();
                if (_find == null || _pending == null || wait == null) return;
                new Harmony("com.merkabanine.rapidreload.animsync").Patch(wait,
                    prefix: new HarmonyMethod(typeof(AnimSync), nameof(Prefix)) { priority = Priority.First });   // before it clears its flag
                Plugin.L.LogInfo("Ammo Loading Animations found: the first round's draw is counted in the time left.");
            }
            catch (Exception e) { Plugin.L.LogWarning("Loading animation timing not adjusted: " + e.Message); }
        }

        // The game's wait before each round.
        private static MethodInfo Wait()
        {
#if SPT41
            return AccessTools.Method(typeof(LoadProcess), "method_5");
#else
            // The name can differ between game builds, so go by shape: no parameters, returns a plain Task.
            foreach (var m in typeof(LoadProcess).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (m.ReturnType == typeof(Il2CppSystem.Threading.Tasks.Task) && m.GetParameters().Length == 0) return m;
            return null;
#endif
        }

        private static void Prefix(LoadProcess __instance)
        {
            try
            {
                var s = Session.Current;
                var world = Singleton<GameWorld>.Instance;
                if (s == null || s.Unload || s.Mag != __instance._magazine || s.Count != s.Start || world == null) return;
                var theirs = _find.Invoke(null, new object[] { world.MainPlayer });
                if (theirs == null || !(bool)_pending.GetValue(theirs)) return;
                var setting = _speed?.GetValue(null) as ConfigEntry<float>;
                float speed = setting != null && setting.Value > 0f ? setting.Value : 1f;
                s.Lead = Mathf.RoundToInt(DrawSeconds * __instance._cooldown / speed * 1000f) / 1000f;
                Plugin.L.LogInfo($"Loading animation draws first, adding {s.Lead:0.000}s to the first round");
            }
            catch (Exception e) { Plugin.L.LogError("Loading animation timing: " + e); }
        }
    }
}
