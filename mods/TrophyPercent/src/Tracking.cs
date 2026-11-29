using System;
using System.Globalization;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace ValheimTrophyPercent
{
    public static class DropReader
    {
        // Loaded player counters may belong to an earlier world or loot owner.
        // Only a roll observed in this session establishes a usable local counter.
        static readonly Dictionary<int, int> observed = new Dictionary<int, int>();
        static int Key(string trophy, float chance) => unchecked(trophy.GetStableHashCode() + (int)(chance * 1000f));

        public static void Clear() => observed.Clear();

        public static void ObserveLocalRoll(string trophy, float chance)
        {
            int key = Key(trophy, chance);
            observed.Remove(key);
            int value;
            if (chance > 0 && chance <= .3f && ZoneSystem.instance != null &&
                !ZoneSystem.instance.GetGlobalKey(GlobalKeys.NoPseudoDrops) &&
                CharacterDrop.s_pseudoCounter.TryGetValue(key, out value)) observed[key] = value;
        }

        public static void InvalidateEnemy(string enemy)
        {
            // Clear conservatively even for unknown/modded creature mappings. Vanilla
            // registers a kill before rolling its loot; a local roll then re-establishes
            // its counter. A remote roll cannot silently leave an old number visible.
            observed.Clear();
        }

        [HarmonyPatch(typeof(Player), nameof(Player.Load))]
        static class PlayerLoad
        {
            static void Prefix() => Clear();
        }

        [HarmonyPatch(typeof(Game), nameof(Game.RPC_RegisterKill))]
        static class RegisterKill
        {
            static void Postfix(string enemyName) => InvalidateEnemy(enemyName);
        }

        [HarmonyPatch(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList))]
        static class LootRolled
        {
            static void Postfix(CharacterDrop __instance, Character ___m_character)
            {
                int multiplier = ___m_character == null ? 1 : Math.Max(1, (int)Math.Pow(2, ___m_character.GetLevel() - 1));
                foreach (var drop in __instance.m_drops)
                    if (drop.m_prefab != null)
                        ObserveLocalRoll(drop.m_prefab.name, drop.m_chance * (drop.m_levelMultiplier ? multiplier : 1));
            }
        }

        public static bool TryRemaining(string trophy, float chance, out int remaining)
        {
            remaining = 0;
            if (chance <= 0 || chance > 0.3f || ZoneSystem.instance == null ||
                ZoneSystem.instance.GetGlobalKey(GlobalKeys.NoPseudoDrops)) return false;
            int value;
            // Match GenerateDropList exactly: truncation, not rounding or nearest-hash guesses.
            if (!observed.TryGetValue(Key(trophy, chance), out value)) return false;
            remaining = Math.Max(1, value);
            return true;
        }
    }

    public static class KillTracker
    {
        const string Prefix = "Swiftfingers.TrophyPercent.kills.";
        public static int GetCount(string key)
        {
            int native = NativeCount(key);
            int observed = 0;
            string stored;
            if (Player.m_localPlayer != null && Player.m_localPlayer.m_customData.TryGetValue(Prefix + key, out stored))
                int.TryParse(stored, NumberStyles.Integer, CultureInfo.InvariantCulture, out observed);
            return Math.Max(native, observed);
        }

        static int NativeCount(string key)
        {
            if (Game.instance == null) return 0;
            var stats = Game.instance.GetPlayerProfile()?.m_playerStats[0]?.m_enemyStats[0];
            if (stats == null) return 0;
            float value;
            return stats.TryGetValue(key, out value) ? Math.Max(0, (int)value) : 0;
        }

        [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
        static class Death
        {
            // Prefix runs before vanilla may send RPC_RegisterKill, avoiding a double increment.
            static void Prefix(Character __instance, HitData ___m_lastHit, ZNetView ___m_nview)
            {
                var player = Player.m_localPlayer;
                if (player == null || __instance.IsPlayer() || !___m_nview || !___m_nview.IsOwner()) return;
                var zdo = ___m_nview.GetZDO();
                if (zdo == null) return;
                bool participated = ___m_lastHit?.GetAttacker() == player ||
                    zdo.GetBool(ZDOVars.s_attackers + player.GetPlayerName());
                if (!participated || zdo.GetBool("Swiftfingers.TrophyPercent.counted")) return;
                zdo.Set("Swiftfingers.TrophyPercent.counted", true);
                string key = __instance.m_name;
                player.m_customData[KillTracker.Prefix + key] = (GetCount(key) + 1).ToString(CultureInfo.InvariantCulture);
            }
        }
    }

}
