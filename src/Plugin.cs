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
    [BepInPlugin("com.merkabanine.rapidreload", "MerkabaNine-RapidReload", "1.1.0")]
#if SPT41
    public class Plugin : BaseUnityPlugin
#else
    public class Plugin : BasePlugin
#endif
    {
        internal static ManualLogSource L;
        internal static ConfigFile File;
        internal static ConfigEntry<bool> Enabled, ShowDrum;
        internal static ConfigEntry<float> LoadSeconds, UnloadSeconds, SpeedUp, Tilt, DrumSize;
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
            SpeedUp = Float("Timing", "SpeedUpAt100", 50f, 0f, 80f, "How much shorter the delay per round is at 100 rounds, in percent. Fades to nothing at 30 rounds.");
            Tilt = Float("Timing", "FasterWhenEmpty", 0f, 0f, 50f, "Loading only. How much quicker the first round into an empty magazine is, and how much slower the last round into a full one, in percent. A full load takes the same time. 0 = every round takes equally long.");
            ShowDrum = Config.Bind("Drum", "ShowDrum", true, "Show the chosen style on the magazine in place of the game's own loading circle.");
            Style = Config.Bind("Drum", "DrumStyle", 0, new ConfigDescription("0 = square drum, 1 = magazine blocks, 2 = bullet drum, 3 = square ring.", new AcceptableValueRange<int>(0, 3)));
            DrumSize = Float("Drum", "SizeOnMagazine", 100f, 60f, 150f, "Size in percent. 100 fills the width of the magazine's inventory cell.");
            CentreText = Config.Bind("Drum", "Text", 3, new ConfigDescription("0 = none, 1 = rounds, 2 = rounds and seconds left, 3 = seconds left.", new AcceptableValueRange<int>(0, 3)));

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
                L.LogInfo("Ready. Menu key: " + MenuKey.Value);
            }
            catch (Exception e) { L.LogError("Could not start: " + e); }
        }

        private ConfigEntry<float> Float(string section, string key, float value, float min, float max, string text) =>
            Config.Bind(section, key, value, new ConfigDescription(text, new AcceptableValueRange<float>(min, max)));

        internal static Core.Pace Pace(int capacity, bool unload) => new Core.Pace(capacity,
            Core.SecondsPerRound(capacity, unload ? UnloadSeconds.Value : LoadSeconds.Value, SpeedUp.Value), unload ? 0f : Tilt.Value);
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
