using System;
using System.Globalization;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace ValheimTrophyPercent
{
    public static class DropReader
    {
        public static bool TryRemaining(string trophy, float chance, out int remaining)
        {
            remaining = 0;
            if (chance <= 0 || chance > 0.3f || ZoneSystem.instance == null ||
                ZoneSystem.instance.GetGlobalKey(GlobalKeys.NoPseudoDrops)) return false;
            int value;
            // Match GenerateDropList exactly: truncation, not rounding or nearest-hash guesses.
            if (!CharacterDrop.s_pseudoCounter.TryGetValue(unchecked(trophy.GetStableHashCode() + (int)(chance * 1000f)), out value)) return false;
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
