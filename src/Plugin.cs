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
        internal static ConfigEntry<float> LoadSeconds, UnloadSeconds, DrumSize;
        internal static readonly ConfigEntry<float>[] Change = new ConfigEntry<float>[Core.Sizes.Length], StartsAt = new ConfigEntry<float>[Core.Sizes.Length];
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
            for (int i = 0; i < Core.Sizes.Length; i++)
            {
                int n = Core.Sizes[i];
                Change[i] = Float("Sizes", "Change" + n, Core.DefaultChange[i], -50f, 80f, $"{n}-round magazines: percent less time per round. Negative makes rounds slower. Other sizes use the nearest.");
                StartsAt[i] = Float("Sizes", "StartsAt" + n, 0f, 0f, 95f, $"{n}-round magazines: how full the magazine is, in percent, when that change starts.");
            }
            ShowDrum = Config.Bind("Drum", "ShowDrum", true, "Show the chosen style on the magazine in place of the game's own loading circle.");
            Style = Config.Bind("Drum", "DrumStyle", 0, new ConfigDescription("0 = square drum, 1 = magazine blocks, 2 = bullet drum, 3 = square ring.", new AcceptableValueRange<int>(0, 3)));
            DrumSize = Float("Drum", "SizeOnMagazine", 100f, 60f, 150f, "Size in percent. 100 fills the width of the magazine's inventory cell.");
            CentreText = Config.Bind("Drum", "Text", 3, new ConfigDescription("0 = none, 1 = rounds, 2 = rounds and seconds left, 3 = seconds left.", new AcceptableValueRange<int>(0, 3)));

            KeepOldSpeedUp();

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

        // 1.0.0 had one speed-up that faded in from 30 rounds to 100. Carry a changed one over to the sizes it affected.
        private void KeepOldSpeedUp()
        {
            var old = Config.Bind("Timing", "SpeedUpAt100", 50f, "");
            if (old.Value != 50f)
                for (int i = 0; i < Core.Sizes.Length; i++)
                    if (Core.Sizes[i] > 30) Change[i].Value = 5f * (float)Math.Round(Math.Clamp(old.Value, 0f, 80f) * (Core.Sizes[i] - 30) / 70f / 5f);
            Config.Remove(old.Definition);
            Config.Save();
        }

        internal static Core.Pace Pace(int capacity, bool unload)
        {
            int i = Core.SizeIndex(capacity);
            return new Core.Pace(capacity, unload ? UnloadSeconds.Value : LoadSeconds.Value, Change[i].Value, StartsAt[i].Value);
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
