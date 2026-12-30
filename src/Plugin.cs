using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
#if !SPT41
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
#endif
using HarmonyLib;
using UnityEngine;

namespace RapidReload
{
    [BepInPlugin("com.merkabanine.rapidreload", "MerkabaNine-RapidReload", "1.2.0")]
#if SPT41
    public class Plugin : BaseUnityPlugin
#else
    public class Plugin : BasePlugin
#endif
    {
        internal static ManualLogSource L;
        internal static ConfigFile File;
        internal static ConfigEntry<bool> Enabled, ShowDrum;
        internal static ConfigEntry<float> LoadSeconds, UnloadSeconds, DrumSize;
        // Speed up or slow down, by magazine size. The first index is Mode(unload): 0 loading, 1 unloading.
        internal static readonly ConfigEntry<float>[][] Change = PerSize(), StartsAt = PerSize();
        internal static int Mode(bool unload) => unload ? 1 : 0;
        private static ConfigEntry<float>[][] PerSize() => new[] { new ConfigEntry<float>[Core.Sizes.Length], new ConfigEntry<float>[Core.Sizes.Length] };
        internal static ConfigEntry<int> CentreText, Style;
        internal static ConfigEntry<KeyCode> MenuKey;

#if SPT41
        private void Awake()
        {
            L = Logger;
#else
        public override void Load()
        {
            L = Log;
#endif
            File = Config;
            Enabled = Config.Bind("General", "Enabled", true, "Use this mod's timings when loading and unloading magazines.");
            MenuKey = Config.Bind("General", "MenuKey", KeyCode.F7, "Opens the settings menu while the mouse cursor is showing.");
            LoadSeconds = Float("Timing", "LoadSeconds", 0.85f, 0.1f, 2f, "Seconds to load one round.");
            UnloadSeconds = Float("Timing", "UnloadSeconds", 0.5f, 0.1f, 2f, "Seconds to unload one round.");
            for (int m = 0; m < 2; m++)
            {
                string section = m == 0 ? "Loading" : "Unloading";
                for (int i = 0; i < Core.Sizes.Length; i++)
                {
                    int n = Core.Sizes[i];
                    Change[m][i] = Float(section, "SpeedChange" + n, 0f, -50f, 80f, $"{section}, {n}-round magazines: percent less time per round. 0 is no change, negative is slower. Other sizes use the nearest.");
                    StartsAt[m][i] = Float(section, "StartsAt" + n, 0f, 0f, 95f, $"{section}, {n}-round magazines: the change covers the rounds above this fill level, in percent.");
                }
            }
            ShowDrum = Config.Bind("Drum", "ShowDrum", true, "Show the chosen style on the magazine in place of the game's own loading circle.");
            Style = Config.Bind("Drum", "DrumStyle", 0, new ConfigDescription("0 = square drum, 1 = magazine blocks, 2 = bullet drum, 3 = square ring.", new AcceptableValueRange<int>(0, 3)));
            DrumSize = Float("Drum", "SizeOnMagazine", 100f, 60f, 150f, "Size in percent. 100 fills the width of the magazine's inventory cell.");
            CentreText = Config.Bind("Drum", "Text", 3, new ConfigDescription("0 = none, 1 = rounds, 2 = rounds and seconds left, 3 = seconds left.", new AcceptableValueRange<int>(0, 3)));

            KeepOldSpeedUp();
            KeepOldSizes();

            try
            {
#if SPT41
                gameObject.AddComponent<Runner>();
#else
                ClassInjector.RegisterTypeInIl2Cpp<Runner>();
                AddComponent<Runner>();
#endif
                var h = new Harmony("com.merkabanine.rapidreload");
                h.PatchAll(typeof(LoadStart));
                h.PatchAll(typeof(UnloadStart));
                h.PatchAll(typeof(CircleShown));
                RoundWait.Hook();
                L.LogInfo("Ready. Menu key: " + MenuKey.Value);
            }
            catch (Exception e) { L.LogError("Could not start: " + e); }
        }

        private ConfigEntry<float> Float(string section, string key, float value, float min, float max, string text) =>
            Config.Bind(section, key, value, new ConfigDescription(text, new AcceptableValueRange<float>(min, max)));

        // 1.0.0 had one speed-up that faded in from 30 rounds to 100. Carry a changed one over to loading.
        private void KeepOldSpeedUp()
        {
            var old = Config.Bind("Timing", "SpeedUpAt100", 50f, "");
            if (old.Value != 50f)
                for (int i = 0; i < Core.Sizes.Length; i++)
                    if (Core.Sizes[i] > 30) Change[0][i].Value = 5f * (float)Math.Round(Math.Clamp(old.Value, 0f, 80f) * (Core.Sizes[i] - 30) / 70f / 5f);
            Config.Remove(old.Definition);
            Config.Save();
        }

        // 1.1.0 had one setting per size for both directions, with a speed-up already on for big magazines.
        // Sizes the player changed carry over to loading; untouched ones now start with no change.
        private void KeepOldSizes()
        {
            float[] shipped = { 0f, 0f, 0f, 10f, 20f, 50f };
            for (int i = 0; i < Core.Sizes.Length; i++)
            {
                var change = Config.Bind("Sizes", "Change" + Core.Sizes[i], shipped[i], "");
                var starts = Config.Bind("Sizes", "StartsAt" + Core.Sizes[i], 0f, "");
                if (change.Value != shipped[i] || starts.Value != 0f) { Change[0][i].Value = change.Value; StartsAt[0][i].Value = starts.Value; }
                Config.Remove(change.Definition);
                Config.Remove(starts.Definition);
            }
            Config.Save();
        }

        internal static Core.Pace Pace(int capacity, bool unload)
        {
            int i = Core.SizeIndex(capacity), m = Mode(unload);
            return new Core.Pace(capacity, unload ? UnloadSeconds.Value : LoadSeconds.Value, Change[m][i].Value, StartsAt[m][i].Value);
        }
    }

    public sealed class Runner : MonoBehaviour
    {
#if !SPT41
        public Runner(IntPtr p) : base(p) { }
#endif
        private static int _errors;

        private void Update()
        {
            if (_errors >= 5) return;
            try { Hud.Tick(); Menu.Tick(); }
            catch (Exception e)
            {
                Plugin.L.LogError(e);
                if (++_errors == 5) { Plugin.L.LogError("Too many errors, loading display and menu turned off. Timings still apply."); Hud.Release(); Menu.Hide(); }
            }
        }
    }
}
