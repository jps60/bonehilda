using System;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
namespace ValheimTrophyPercent
{
    // LateUpdate follows both vanilla and MinimalStatusEffects layout, without referencing its DLL.
    public class TrophyHudPosition : MonoBehaviour
    {
        readonly Vector3[] corners = new Vector3[4];
        static readonly System.Reflection.FieldInfo Effects = AccessTools.Field(typeof(Hud), "m_statusEffects");
        void LateUpdate()
        {
            var rect = (RectTransform)transform;
            var config = ValheimMod.Instance;
            rect.anchoredPosition = config.HudPosition.Value;
            if (!config.FollowStatusEffects.Value ||
                !Chainloader.PluginInfos.ContainsKey("randyknapp.mods.minimalstatuseffects") || Hud.instance == null) return;
            var root = Hud.instance.m_statusEffectListRoot;
            if (root == null || !root.gameObject.activeInHierarchy) return;
            var parent = (RectTransform)rect.parent;
            root.GetWorldCorners(corners);
            float right = parent.InverseTransformPoint(corners[2]).x;
            float bottom = parent.InverseTransformPoint(corners[1]).y;
            bool any = false;
            var effects = Effects?.GetValue(Hud.instance) as System.Collections.Generic.List<RectTransform>;
            if (effects == null) return;
            foreach (var effect in effects)
            {
                if (effect == null || !effect.gameObject.activeInHierarchy) continue;
                effect.GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    float y = parent.InverseTransformPoint(corner).y;
                    bottom = any ? Math.Min(bottom, y) : y;
                    any = true;
                }
            }
            // With zero effects use the root's top edge, not its unused configured height.
            rect.localPosition = new Vector3(right, bottom - Math.Max(0, config.EffectGap.Value), rect.localPosition.z);
        }
    }
}
