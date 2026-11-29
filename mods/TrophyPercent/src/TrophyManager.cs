using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace ValheimTrophyPercent
{
    public static class TrophyManager
    {
        // Store our pinned trophy prefab names (e.g., "TrophyBoar")
        public static HashSet<string> PinnedTrophies = new HashSet<string>();

        // Caches the total number of trophies in the game
        public static int TotalTrophiesInGame = -1;
        public static TMP_FontAsset ValheimFont;

        // caches to map "TrophyBoar" -> "Boar" and its drop chance (e.g. 0.15)
        public static Dictionary<string, string> TrophyToEnemy = new Dictionary<string, string>();
        public static Dictionary<string, float> TrophyDropChances = new Dictionary<string, float>();

        // Trophies dropped by creatures flagged as bosses (filled in CacheEnemyData)
        public static HashSet<string> BossTrophies = new HashSet<string>();

        // Sprites for our native checkbox look
        public static Sprite CheckboxBackground;
        public static Sprite Checkmark;
        public static GameObject DefaultTooltipPrefab;



        // ------------------------------------------------------------------
        // Classification (edit these lists freely). Names are lower-case,
        // without "Trophy" prefix and without spaces/punctuation.
        // ------------------------------------------------------------------
        private static readonly HashSet<string> BossNames = new HashSet<string>
        {
            "eikthyr", "theelder", "bonemass", "dragonqueen", "goblinking", "seekerqueen", "fader",
            "kall", "kallfimbulbringer", "fimbulbringer"
        };

        // Per the Valheim wiki: the optional named creatures from Hildir's quests.
        // Only this list counts - a 100% drop chance alone does NOT make a miniboss (e.g. Kvastur).
        private static readonly HashSet<string> MiniBossNames = new HashSet<string>
        {
            "brenna", "geirrhafa", "zil", "thungr"
        };

        // Corrections for trophies the game files under the wrong biome.
        // 0 Meadows, 1 Black Forest, 2 Swamp, 3 Mountains, 4 Plains, 5 Ocean, 6 Mistlands, 7 Ashlands, 8 Deep North
        private static readonly Dictionary<string, int> BiomeOverrides = new Dictionary<string, int>
        {
            // Black Forest
            { "brenna", 1 }, { "ghost", 1 }, { "bjorn", 1 }, { "bear", 1 },
            // Swamp
            { "surtling", 2 }, { "wraith", 2 }, { "writhan", 2 }, { "kvastur", 2 },
            // Mountains
            { "geirrhafa", 3 },
            // Plains
            { "vile", 4 }, { "zil", 4 }, { "thungr", 4 },
            // Ocean
            { "serpent", 5 },
            // Mistlands
            { "seeker", 6 }, { "tick", 6 }, { "hare", 6 }, { "seekerbrute", 6 }, { "seekersoldier", 6 },
            { "gjall", 6 }, { "dvergr", 6 }, { "dverger", 6 }, { "thequeen", 6 }, { "seekerqueen", 6 }, { "queen", 6 },
            // Ashlands
            { "fader", 7 }, { "bonemaw", 7 }, { "bonemawserpent", 7 }, { "vulture", 7 },
            // Deep North
            { "seal", 8 }, { "moose", 8 }, { "barka", 8 }, { "elaking", 8 }, { "elkking", 8 },
            { "hexen", 8 }, { "kriegen", 8 }, { "pulp", 8 },
            { "kall", 8 }, { "kallfimbulbringer", 8 }, { "fimbulbringer", 8 }
        };

        // Trophies that exist in the game files but cannot be obtained normally
        private static readonly HashSet<string> HiddenTrophies = new HashSet<string>
        {
            "deerwhite", "whitedeer"
        };

        // Fallback for names we only know partially: biome is used when ALL parts occur in the
        // normalized prefab or display name (e.g. "krieg" also matches "kriegen", "frost"+"blob" matches "Frost Blob")
        private static readonly List<KeyValuePair<string[], int>> BiomePartOverrides = new List<KeyValuePair<string[], int>>
        {
            new KeyValuePair<string[], int>(new[] { "krieg" }, 8),
            new KeyValuePair<string[], int>(new[] { "frost", "blob" }, 3)
        };

        private static bool TryPartOverride(string normalized, out int biome)
        {
            foreach (KeyValuePair<string[], int> entry in BiomePartOverrides)
            {
                bool all = true;
                foreach (string part in entry.Key)
                    if (!normalized.Contains(part)) { all = false; break; }
                if (all) { biome = entry.Value; return true; }
            }
            biome = 0;
            return false;
        }

        public const int OtherBiome = 99;

        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.ToLowerInvariant();
            if (s.StartsWith("trophy")) s = s.Substring(6);
            if (s.EndsWith("trophy")) s = s.Substring(0, s.Length - 6);
            var sb = new System.Text.StringBuilder();
            foreach (char c in s)
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>0 = boss, 1 = miniboss, 2 = normal</summary>
        public static int GetTier(string prefabName, string localizedName)
        {
            string a = Normalize(prefabName);
            string b = Normalize(localizedName);
            if (BossTrophies.Contains(prefabName) || BossNames.Contains(a) || BossNames.Contains(b)) return 0;
            if (MiniBossNames.Contains(a) || MiniBossNames.Contains(b)) return 1;
            return 2;
        }

        public static int ResolveBiome(string prefabName, string localizedName, int gameY)
        {
            int biome;
            if (BiomeOverrides.TryGetValue(Normalize(prefabName), out biome)) return biome;
            if (BiomeOverrides.TryGetValue(Normalize(localizedName), out biome)) return biome;
            if (TryPartOverride(Normalize(prefabName), out biome)) return biome;
            if (TryPartOverride(Normalize(localizedName), out biome)) return biome;
            if (gameY >= 0 && gameY <= 8) return gameY;

            if (LoggedOther.Add(prefabName))
                ValheimMod.logger.LogInfo("[Biome] no biome for " + prefabName + " (\"" + localizedName + "\", game y=" + gameY + ") -> Other");
            return OtherBiome;
        }

        private static readonly HashSet<string> LoggedOther = new HashSet<string>();

        /// <summary>Display order of the biome groups (Ocean comes right after the Black Forest).</summary>
        public static int BiomeOrder(int biome)
        {
            switch (biome)
            {
                case 0: return 0; // Meadows
                case 1: return 1; // Black Forest
                case 5: return 2; // Ocean
                case 2: return 3; // Swamp
                case 3: return 4; // Mountains
                case 4: return 5; // Plains
                case 6: return 6; // Mistlands
                case 7: return 7; // Ashlands
                case 8: return 8; // Deep North
                default: return 100;
            }
        }

        public static bool IsHiddenTrophy(string prefabName, ItemDrop drop)
        {
            if (HiddenTrophies.Contains(Normalize(prefabName))) return true;
            string token = drop != null ? drop.m_itemData.m_shared.m_name : null;
            return token != null && token.ToLowerInvariant().Contains("deer_white");
        }

        private static string UniqueKey(string prefabName)
        {
            string name = prefabName;
            if (ObjectDB.instance != null)
            {
                GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabName);
                ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
                if (drop != null && Localization.instance != null)
                    name = Localization.instance.Localize(drop.m_itemData.m_shared.m_name);
            }
            string key = Normalize(name);
            return key.Length > 0 ? key : prefabName;
        }

        /// <summary>Number of distinct trophies (variants sharing a display name count once).</summary>
        public static int CountUniqueNames(List<string> prefabNames)
        {
            HashSet<string> keys = new HashSet<string>();
            foreach (string n in prefabNames) keys.Add(UniqueKey(n));
            return keys.Count;
        }

        public static GameObject GetTooltipPrefab()
        {
            if (DefaultTooltipPrefab != null) return DefaultTooltipPrefab;
            foreach (UITooltip t in Resources.FindObjectsOfTypeAll<UITooltip>())
            {
                if (t != null && t.m_tooltipPrefab != null)
                {
                    DefaultTooltipPrefab = t.m_tooltipPrefab;
                    break;
                }
            }
            return DefaultTooltipPrefab;
        }

        // Searches memory for an authentic Valheim checkbox and steals its sprites
        public static void LoadToggleSprites()
        {
            if (CheckboxBackground == null || Checkmark == null)
            {
                Toggle[] toggles = Resources.FindObjectsOfTypeAll<Toggle>();
                foreach (Toggle t in toggles)
                {
                    if (t.targetGraphic != null && t.graphic != null)
                    {
                        Image bg = t.targetGraphic as Image;
                        Image check = t.graphic as Image;
                        if (bg != null && check != null && bg.sprite != null && check.sprite != null)
                        {
                            string bgName = bg.sprite.name.ToLower();
                            string checkName = check.sprite.name.ToLower();
                            string toggleName = t.name.ToLower();

                            // Aggressive filtering to exclude map, public, and circular radio buttons
                            if (toggleName.Contains("map") || toggleName.Contains("public") ||
                                bgName.Contains("map") || bgName.Contains("circle") || checkName.Contains("circle") ||
                                bgName.Contains("radio") || checkName.Contains("radio"))
                                continue;

                            CheckboxBackground = bg.sprite;
                            Checkmark = check.sprite;

                            // If we find the exact settings checkbox, break immediately to lock it in.
                            if (bgName.Contains("checkbox") && checkName.Contains("check"))
                            {
                                break;
                            }
                        }
                    }
                }
            }

            // Grab the native Tooltip Prefab to prevent hover crashes
            if (DefaultTooltipPrefab == null)
            {
                UITooltip[] tooltips = Resources.FindObjectsOfTypeAll<UITooltip>();
                foreach (UITooltip t in tooltips)
                {
                    if (t.m_tooltipPrefab != null)
                    {
                        DefaultTooltipPrefab = t.m_tooltipPrefab;
                        break;
                    }
                }
            }
        }

        public static void LoadConfig(string configStr)
        {
            PinnedTrophies.Clear();
            if (!string.IsNullOrEmpty(configStr))
            {
                string[] parts = configStr.Split(',');
                foreach (string p in parts)
                {
                    string name = p.Trim();
                    if (name.Length > 0) PinnedTrophies.Add(name);
                }
            }
        }

        /// <summary>Rebuilds the trophy screen if it is currently open (used after config changes).</summary>
        public static void RefreshTrophyScreen()
        {
            InventoryGui gui = InventoryGui.instance;
            if (gui == null || gui.m_trophiesPanel == null || !gui.m_trophiesPanel.activeInHierarchy) return;

            System.Reflection.MethodInfo update = HarmonyLib.AccessTools.Method(typeof(InventoryGui), "UpdateTrophyList");
            if (update != null) update.Invoke(gui, null);
        }

        public static TMP_FontAsset GetValheimFont()
        {
            if (ValheimFont == null)
            {
                TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                foreach (TMP_FontAsset font in fonts)
                {
                    if (font.name == "AveriaSerifLibre-Bold" || font.name == "AveriaSerifLibre-Light")
                    {
                        ValheimFont = font;
                        return ValheimFont;
                    }
                }
                if (fonts.Length > 0) ValheimFont = fonts[0];
            }
            return ValheimFont;
        }

        public static void TogglePin(string trophyPrefabName)
        {
            if (PinnedTrophies.Contains(trophyPrefabName))
                PinnedTrophies.Remove(trophyPrefabName);
            else
                PinnedTrophies.Add(trophyPrefabName);

            // Save immediately whenever the user clicks the checkbox
            try { ValheimMod.Instance.SavePinnedConfig(); }
            catch (Exception e) { ValheimMod.logger.LogWarning("Saving pinned trophies failed: " + e.Message); }

            // A HUD refresh problem must never break the click handler
            try { ProgressList.UpdatePinnedUI(); }
            catch (Exception e) { ValheimMod.logger.LogWarning("HUD refresh failed: " + e.Message); }
        }

        public static void CacheEnemyData()
        {
            if (TrophyToEnemy.Count > 0 || ZNetScene.instance == null) return;

            foreach (GameObject prefab in ZNetScene.instance.m_prefabs)
            {
                if (prefab == null) continue;
                CharacterDrop charDrop = prefab.GetComponent<CharacterDrop>();
                Character character = prefab.GetComponent<Character>();

                if (charDrop != null && character != null)
                {
                    // use m_name (e.g., "$enemy_neck") to match Valheim's internal kill tracker perfectly
                    string enemyKey = character.m_name;

                    foreach (var drop in charDrop.m_drops)
                    {
                        if (drop.m_prefab == null) continue;
                        ItemDrop itemDrop = drop.m_prefab.GetComponent<ItemDrop>();

                        if (itemDrop != null && itemDrop.m_itemData.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Trophy)
                        {
                            string trophyName = drop.m_prefab.name;
                            if (!TrophyToEnemy.ContainsKey(trophyName))
                            {
                                TrophyToEnemy[trophyName] = enemyKey;
                                TrophyDropChances[trophyName] = drop.m_chance;
                                if (character.m_boss) BossTrophies.Add(trophyName);
                            }
                        }
                    }
                }
            }
        }

        public static int GetKillCount(string enemyKey) => KillTracker.GetCount(enemyKey);

        public static string HudText(string trophy, string name)
        {
            string key;
            int kills = TrophyToEnemy.TryGetValue(trophy, out key) ? GetKillCount(key) : 0;
            float chance;
            TrophyDropChances.TryGetValue(trophy, out chance);
            int remaining;
            string summary = chance >= 1 ? "Guaranteed next kill" :
                DropReader.TryRemaining(trophy, chance, out remaining) ? "Local: " + remaining + " left (0 stars)" :
                (chance * 100).ToString("0.#") + "% base (no counter)";
            return name + " · " + kills + " kills\n" + summary;
        }

        public static string DropText(string trophyPrefab)
        {
            float chance;
            TrophyDropChances.TryGetValue(trophyPrefab, out chance);
            int remaining;
            string text;
            if (chance >= 1) text = "Guaranteed next kill";
            else if (DropReader.TryRemaining(trophyPrefab, chance, out remaining)) text = remaining + " kills left (local loot owner, 0 stars)\nOnly valid when this client rolls the loot.";
            else text = (chance * 100).ToString("0.#") + "% base chance (loot-owner counter unavailable)\nRemote loot counters are not synchronized by Valheim.";
            string key;
            return text + (TrophyToEnemy.TryGetValue(trophyPrefab, out key) ? " | " + GetKillCount(key) + " kills" : "");
        }
        public static int GetTotalTrophies()
        {
            if (TotalTrophiesInGame != -1) return TotalTrophiesInGame;

            HashSet<string> keys = new HashSet<string>();
            foreach (GameObject item in ObjectDB.instance.m_items)
            {
                ItemDrop drop = item.GetComponent<ItemDrop>();
                if (drop == null || drop.m_itemData.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Trophy) continue;
                if (IsHiddenTrophy(item.name, drop)) continue;

                string key = Normalize(Localization.instance.Localize(drop.m_itemData.m_shared.m_name));
                keys.Add(key.Length > 0 ? key : item.name);
            }
            TotalTrophiesInGame = keys.Count;
            return TotalTrophiesInGame;
        }

        public static List<string> GetKilledButMissingTrophies()
        {
            CacheEnemyData(); // ensure we have data
            List<string> missing = new List<string>();
            List<string> collected = Player.m_localPlayer.GetTrophies();

            foreach (var kvp in TrophyToEnemy)
            {
                string trophyName = kvp.Key;
                string enemyKey = kvp.Value;

                if (!collected.Contains(trophyName) && GetKillCount(enemyKey) > 0)
                {
                    missing.Add(trophyName);
                }
            }
            return missing;
        }
    }
}
