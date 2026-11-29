using System;
using UnityEngine;
using System.IO;
using System.Reflection;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace ValheimTrophyPercent
{
    [BepInPlugin(pluginGUID, pluginName, pluginVersion)]
    [BepInProcess("valheim.exe")]
    public class ValheimMod : BaseUnityPlugin
    {
        // Define your mod credentials as constants
        const string pluginGUID = "Combifightet.TrophyPercent";
        const string pluginName = "Valheim Trophy Percent";
        const string pluginVersion = "1.6.1";

        // Create the Harmony instance using your GUID
        private readonly Harmony HarmonyInstance = new Harmony(pluginGUID);

        // Create a logger so you can print to the BepInEx console
        public static ManualLogSource logger = BepInEx.Logging.Logger.CreateLogSource(pluginName);

        // Singleton so our Manager can access the config
        public static ValheimMod Instance;
        public ConfigEntry<string> PinnedTrophiesConfig;
        public ConfigEntry<bool> ShowUndiscoveredNamesConfig;
        public ConfigEntry<bool> FollowStatusEffects;
        public ConfigEntry<float> EffectGap;
        public ConfigEntry<Vector2> HudPosition;

        // True while the mod itself writes the config, so our own saves don't trigger a UI rebuild
        private static bool suppressConfigEvents;

        // Live reload of the .cfg file when it is edited while the game is running
        private FileSystemWatcher configWatcher;
        private volatile bool reloadPending;
        private long lastFileChangeTicks;

        public void Awake()
        {
            Instance = this;
            FollowStatusEffects = Config.Bind("HUD", "FollowMinimalStatusEffects", true, "Follow the live status list when MinimalStatusEffects is installed.");
            EffectGap = Config.Bind("HUD", "EffectGap", 10f, "Gap below status effects in canvas units.");
            HudPosition = Config.Bind("HUD", "Position", new Vector2(-30, -260), "Top-right offset used without MinimalStatusEffects.");
            logger.LogInfo("Trophy Percent Mod is loading...");

            // Bind our config file to store a string of pinned trophies
            // Added a formatting example so users know how to manually edit this file
            PinnedTrophiesConfig = Config.Bind("General", "PinnedTrophies", "", "Comma-separated list of pinned trophy prefab names. Example: TrophyBoar,TrophyNeck,TrophyDeer");
            TrophyManager.LoadConfig(PinnedTrophiesConfig.Value);

            ShowUndiscoveredNamesConfig = Config.Bind("Display", "ShowUndiscoveredNames", false, "If true, trophies of enemies you have not encountered yet show their real name instead of 'Not discovered yet' (the icon stays a question mark).");

            // Apply changes immediately (config manager, or the file watcher below)
            PinnedTrophiesConfig.SettingChanged += OnPinnedTrophiesChanged;
            ShowUndiscoveredNamesConfig.SettingChanged += OnDisplayChanged;
            StartConfigWatcher();

            Assembly assembly = Assembly.GetExecutingAssembly();
            HarmonyInstance.PatchAll(assembly);

            logger.LogInfo("Trophy Percent Mod loaded successfully!");
        }

        public void OnDestroy()
        {
            if (configWatcher != null)
            {
                configWatcher.EnableRaisingEvents = false;
                configWatcher.Dispose();
                configWatcher = null;
            }
        }

        // The watcher fires on a worker thread; the actual reload happens here on the main thread
        public void Update()
        {
            if (!reloadPending) return;

            // Editors often write a file in several steps - wait until it has been quiet for 0.5 s
            long since = DateTime.UtcNow.Ticks - Interlocked.Read(ref lastFileChangeTicks);
            if (since < TimeSpan.TicksPerMillisecond * 500) return;

            reloadPending = false;
            try
            {
                // Fires SettingChanged for every entry whose value actually changed
                Config.Reload();
            }
            catch (Exception e)
            {
                logger.LogWarning("Reloading config failed: " + e.Message);
            }
        }

        private void StartConfigWatcher()
        {
            try
            {
                string path = Config.ConfigFilePath;
                configWatcher = new FileSystemWatcher(Path.GetDirectoryName(path), Path.GetFileName(path));
                configWatcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName;
                FileSystemEventHandler onChange = (s, e) => MarkConfigChanged();
                configWatcher.Changed += onChange;
                configWatcher.Created += onChange;
                configWatcher.Renamed += (s, e) => MarkConfigChanged();
                configWatcher.EnableRaisingEvents = true;
            }
            catch (Exception e)
            {
                logger.LogWarning("Config file watching unavailable (changes need a restart): " + e.Message);
            }
        }

        private void MarkConfigChanged()
        {
            Interlocked.Exchange(ref lastFileChangeTicks, DateTime.UtcNow.Ticks);
            reloadPending = true;
        }

        private void OnPinnedTrophiesChanged(object sender, EventArgs e)
        {
            if (suppressConfigEvents) return;
            TrophyManager.LoadConfig(PinnedTrophiesConfig.Value);
            RefreshUi();
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            if (suppressConfigEvents) return;
            RefreshUi();
        }

        // Rebuilds everything that depends on the config; never lets an exception reach the game
        private static void RefreshUi()
        {
            try { ProgressList.UpdatePinnedUI(); }
            catch (Exception e) { logger.LogWarning("HUD refresh failed: " + e.Message); }

            try { TrophyManager.RefreshTrophyScreen(); }
            catch (Exception e) { logger.LogWarning("Trophy screen refresh failed: " + e.Message); }
        }

        public void SavePinnedConfig()
        {
            suppressConfigEvents = true;
            try
            {
                // Join the HashSet into a string and save it to the config file
                PinnedTrophiesConfig.Value = string.Join(",", TrophyManager.PinnedTrophies);
                Config.Save();
            }
            finally
            {
                suppressConfigEvents = false;
            }
        }
    }
}
