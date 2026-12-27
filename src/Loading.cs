using System;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;
using LoadProcess = EFT.Player.PlayerInventoryController.LoadMagazineProcess;
using UnloadProcess = EFT.Player.PlayerInventoryController.UnloadMagazineProcess;
#if SPT41
using ResultTask = System.Threading.Tasks.Task<Comfort.Common.IResult>;
#else
using ResultTask = Il2CppSystem.Threading.Tasks.Task<Comfort.Common.IResult>;
#endif

namespace RapidReload
{
    /// <summary>The magazine being worked on now.</summary>
    internal sealed class Session
    {
        internal static Session Current;

        internal Magazine Mag;
        internal ResultTask Task;
        internal Action<float> SetSpeed;
        internal bool Unload;
        internal int Capacity, Start, Target, Count;
        internal float PerRound, LastTick, StartedAt, EndedAt = -1f;
        private bool _byClock;
        private float _slowest;
        /// <summary>Extra wait before the first round, while another mod's hands draw the magazine.</summary>
        internal float Lead;

        internal bool Active => EndedAt < 0f && (Unload ? Count > Target : Count < Target);
        private float LeadNow => Count == Start ? Lead : 0f;   // only the first round waits
        internal float Fraction => Active ? Mathf.Clamp01((Time.realtimeSinceStartup - LastTick - LeadNow) / PerRound) : 0f;
        internal float SecondsLeft => Active ? Mathf.Max(0f, (Math.Abs(Target - Count) - Fraction) * PerRound
            + Mathf.Max(0f, LeadNow - (Time.realtimeSinceStartup - LastTick))) : 0f;

        internal void Poll()
        {
            if (EndedAt >= 0f) return;
            float per = Plugin.PerRound(Capacity, Unload);
            if (per != PerRound && !_byClock) { _slowest = Math.Max(_slowest, PerRound); PerRound = per; SetSpeed(per); }   // menu changed while loading
            _slowest = Math.Max(_slowest, PerRound);
            float time = Time.realtimeSinceStartup;
            bool over = Task != null && Task.IsCompleted;
            int now = Mag.Count;
            if (now == Start && !over && time - StartedAt > _slowest * 2.5f + 0.5f + Lead)
            {
                // The magazine's own count is not moving, so follow the clock until loading ends.
                if (!_byClock) { _byClock = true; Plugin.L.LogWarning("Magazine count did not change after one round. Drum is following the clock."); }
                int n = Math.Min((int)(Math.Max(0f, time - StartedAt - Lead) / PerRound), Math.Abs(Target - Start) - 1);
                now = Start + (Unload ? -n : n);
                if (now != Count) { Count = now; LastTick = StartedAt + (n > 0 ? Lead + n * PerRound : 0f); }
            }
            else if (now != Count) { Count = now; LastTick = time; }
            if (over)
            {
                EndedAt = time;
                Plugin.L.LogInfo($"{(Unload ? "Unloaded" : "Loaded")} {Math.Abs(Count - Start)} of {Math.Abs(Target - Start)}, now {Count}/{Capacity}");
            }
        }

        internal static bool IsMine(InventoryController c)
        {
            var world = Singleton<GameWorld>.Instance;
            var me = world != null ? world.MainPlayer : null;
#if SPT41
            return me != null && c != null && ReferenceEquals(me.InventoryController, c);
#else
            return me != null && c != null && me.InventoryController != null && me.InventoryController.Pointer == c.Pointer;
#endif
        }

        internal static void Begin(Magazine mag, int rounds, bool unload, Action<float> setSpeed)
        {
            int cap = Math.Max(1, mag.MaxCount), have = mag.Count;
            float per = Plugin.PerRound(cap, unload);
            Current = new Session
            {
                SetSpeed = setSpeed, Mag = mag, Unload = unload, Capacity = cap, Start = have, Count = have, PerRound = per,
                Target = unload ? Math.Max(0, have - rounds) : Math.Min(cap, have + rounds),
                LastTick = Time.realtimeSinceStartup, StartedAt = Time.realtimeSinceStartup
            };
            Plugin.L.LogInfo($"{(unload ? "Unloading" : "Loading")} {rounds} rounds, {have}/{cap}, {per:0.000}s each");
            setSpeed(per);
        }
    }

    // The game waits "_cooldown" seconds before every round. It normally starts at "_loadOneAmmoSpeed",
    // and with the elite skill it shrinks as you go. Setting all three keeps every round on our timing,
    // and the game's own loading spinner reads the same number.
    [HarmonyPatch(typeof(LoadProcess), nameof(LoadProcess.Start))]
    internal static class LoadStart
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(LoadProcess __instance, out bool __state)
        {
            __state = false;
            try
            {
                if (!Plugin.Enabled.Value || !Session.IsMine(__instance._inventoryController)) return;
                AnimSync.Prepare();
                Session.Begin(__instance._magazine, __instance._count, false, per =>
                {
                    __instance._elite = false;
                    __instance._loadOneAmmoSpeed = per;
                    __instance._cooldown = per;
                });
                __state = true;
            }
            catch (Exception e) { Plugin.L.LogError("Load start: " + e); }
        }

        private static void Postfix(ResultTask __result, bool __state)
        {
            if (__state && Session.Current != null) Session.Current.Task = __result;
        }
    }

    [HarmonyPatch(typeof(UnloadProcess), nameof(UnloadProcess.Start))]
    internal static class UnloadStart
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(UnloadProcess __instance, out bool __state)
        {
            __state = false;
            try
            {
                if (!Plugin.Enabled.Value || !Session.IsMine(__instance._inventoryController)) return;
                Session.Begin(__instance._magazine, __instance._count, true, per =>
                {
                    __instance._elite = false;
                    __instance._loadOneAmmoSpeed = per;
                    __instance._cooldown = per;
                });
                __state = true;
            }
            catch (Exception e) { Plugin.L.LogError("Unload start: " + e); }
        }

        private static void Postfix(ResultTask __result, bool __state)
        {
            if (__state && Session.Current != null) Session.Current.Task = __result;
        }
    }
}
