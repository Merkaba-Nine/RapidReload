using System;
using System.Reflection;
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
        internal Core.Pace Pace;
        internal float LastTick, StartedAt, EndedAt = -1f;
        private bool _byClock;
        private float _slowest;
        private int _paced = -1;   // the count whose following round already has its delay set
        private int _waits;        // how many waits the game has started
        /// <summary>Extra wait before the first round, while another mod's hands draw the magazine.</summary>
        internal float Lead;

        internal bool Active => EndedAt < 0f && (Unload ? Count > Target : Count < Target);
        /// <summary>Seconds for the round being moved now.</summary>
        internal float PerRound => Pace.Round(Under(Unload ? Start - Count : Count - Start));
        // Rounds beneath the one moved n-th in this session (0 = the first).
        private int Under(int n) => Math.Max(0, Unload ? Start - 1 - n : Start + n);
        private float LeadNow => Count == Start ? Lead : 0f;   // only the first round waits
        internal float Fraction => Active ? Mathf.Clamp01((Time.realtimeSinceStartup - LastTick - LeadNow) / PerRound) : 0f;
        internal float SecondsLeft => Active ? Mathf.Max(0f, Pace.Between(Count, Target) - Fraction * PerRound
            + Mathf.Max(0f, LeadNow - (Time.realtimeSinceStartup - LastTick))) : 0f;

        internal void Poll()
        {
            if (EndedAt >= 0f) return;
            _slowest = Math.Max(_slowest, PerRound);
            var pace = Plugin.Pace(Capacity, Unload);
            if (!pace.Same(Pace) && !_byClock)   // menu changed while loading
            {
                Pace = pace; _paced = -1; SetSpeed(PerRound);
                _slowest = Math.Max(_slowest, PerRound);
            }
            float time = Time.realtimeSinceStartup;
            bool over = Task != null && Task.IsCompleted;
            int now = Mag.Count;
            if (now == Start && !over && time - StartedAt > _slowest * 2.5f + 0.5f + Lead)
            {
                // The magazine's own count is not moving, so follow the clock until loading ends.
                if (!_byClock) { _byClock = true; Plugin.L.LogWarning("Magazine count did not change after one round. Drum is following the clock."); }
                int n = 0, last = Math.Abs(Target - Start) - 1;
                float began = StartedAt, next;
                while (n < last && time >= (next = began + Pace.Round(Under(n)) + (n == 0 ? Lead : 0f))) { began = next; n++; }
                now = Start + (Unload ? -n : n);
                if (now != Count) { Count = now; LastTick = began; }
            }
            else if (now != Count) { Count = now; LastTick = time; }
            // If the game's wait could not be hooked, set the next round's delay while this one is running.
            if (_waits == 0 && _paced != Count && Fraction >= 0.5f) { _paced = Count; SetSpeed(Pace.Round(Under(Math.Abs(Count - Start) + 1))); }
            if (over)
            {
                EndedAt = time;
                Plugin.L.LogInfo($"{(Unload ? "Unloaded" : "Loaded")} {Math.Abs(Count - Start)} of {Math.Abs(Target - Start)}, now {Count}/{Capacity}");
            }
        }

        /// <summary>
        /// The game is about to start a wait, so give that round its own delay. It starts each wait before it has
        /// moved the round before, so the magazine's count is one behind here: count the waits instead.
        /// </summary>
        internal void RoundBegins()
        {
            if (EndedAt >= 0f) return;
            SetSpeed(Pace.Round(Under(_waits++)));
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
            var pace = Plugin.Pace(cap, unload);
            int target = unload ? Math.Max(0, have - rounds) : Math.Min(cap, have + rounds);
            float per = pace.Round(Math.Max(0, unload ? have - 1 : have));
            Current = new Session
            {
                SetSpeed = setSpeed, Mag = mag, Unload = unload, Capacity = cap, Start = have, Count = have, Pace = pace, Target = target,
                LastTick = Time.realtimeSinceStartup, StartedAt = Time.realtimeSinceStartup
            };
            Plugin.L.LogInfo($"{(unload ? "Unloading" : "Loading")} {rounds} rounds, {have}/{cap}, {per:0.000}s each{(pace.Change != 0f ? $", {Math.Abs(pace.Change):0}% {(pace.Change > 0f ? "faster" : "slower")} above {pace.Kick} rounds" : "")}");
            setSpeed(per);
        }
    }

    /// <summary>The game's wait before each round, hooked to give every round its own delay.</summary>
    internal static class RoundWait
    {
        internal static void Hook()
        {
            var h = new Harmony("com.merkabanine.rapidreload.pace");
            Add(h, Find(typeof(LoadProcess), "method_5"), nameof(Loading));
            Add(h, Find(typeof(UnloadProcess), "method_4"), nameof(Unloading));
        }

        private static void Add(Harmony h, MethodInfo wait, string prefix)
        {
            try
            {
                if (wait == null) { Plugin.L.LogWarning($"The {prefix} wait was not found. Each round's delay is set during the round before it."); return; }
                // Ahead of anything else that reads the delay, this mod's loading animation sync included.
                h.Patch(wait, prefix: new HarmonyMethod(typeof(RoundWait), prefix) { priority = Priority.First + 100 });
            }
            catch (Exception e) { Plugin.L.LogWarning("Each round's delay is set during the round before it: " + e.Message); }
        }

        internal static MethodInfo Find(Type process, string name)
        {
#if SPT41
            return AccessTools.Method(process, name);
#else
            // The name can differ between game builds, so go by shape: no parameters, returns a plain Task.
            foreach (var m in process.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (m.ReturnType == typeof(Il2CppSystem.Threading.Tasks.Task) && m.GetParameters().Length == 0) return m;
            return null;
#endif
        }

        private static void Loading(LoadProcess __instance)
        {
            try
            {
                var s = Session.Current;
                if (s != null && !s.Unload && s.Mag == __instance._magazine) s.RoundBegins();
            }
            catch (Exception e) { Plugin.L.LogError("Round delay: " + e); }
        }

        private static void Unloading(UnloadProcess __instance)
        {
            try
            {
                var s = Session.Current;
                if (s != null && s.Unload && s.Mag == __instance._magazine) s.RoundBegins();
            }
            catch (Exception e) { Plugin.L.LogError("Round delay: " + e); }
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
