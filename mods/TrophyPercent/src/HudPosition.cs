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
        static readonly string[] VisualNames = { "Icon", "Name", "TimeText" };
        float iconOffset = 16f;
        static readonly System.Reflection.FieldInfo Effects = AccessTools.Field(typeof(Hud), "m_statusEffects");
        void LateUpdate()
        {
            var rect = (RectTransform)transform;
            var config = ValheimMod.Instance;
            rect.pivot = new Vector2(1, 1);
            rect.anchoredPosition = config.HudPosition.Value;
            if (!config.FollowStatusEffects.Value ||
                !Chainloader.PluginInfos.ContainsKey("randyknapp.mods.minimalstatuseffects") || Hud.instance == null) return;
            var root = Hud.instance.m_statusEffectListRoot;
            if (root == null || !root.gameObject.activeInHierarchy) return;
            var parent = (RectTransform)rect.parent;
            root.GetWorldCorners(corners);
            var origin = parent.InverseTransformPoint(root.position);
            float left = origin.x + iconOffset;
            float bottom = origin.y + 16f;
            bool any = false;
            var effects = Effects?.GetValue(Hud.instance) as System.Collections.Generic.List<RectTransform>;
            if (effects == null) return;
            foreach (var effect in effects)
            {
                if (effect == null || !effect.gameObject.activeInHierarchy) continue;
                // The status root and row rectangles contain unused layout space.
                // Align with the actual icon column and measure visible graphics instead.
                var icon = effect.Find("Icon") as RectTransform;
                if (icon != null && !any)
                {
                    icon.GetWorldCorners(corners);
                    left = parent.InverseTransformPoint(corners[0]).x;
                    iconOffset = left - origin.x;
                }
                foreach (string name in VisualNames)
                {
                    var visual = effect.Find(name) as RectTransform;
                    if (visual == null || !visual.gameObject.activeInHierarchy) continue;
                    visual.GetWorldCorners(corners);
                    foreach (var corner in corners)
                    {
                        float y = parent.InverseTransformPoint(corner).y;
                        bottom = any ? Math.Min(bottom, y) : y;
                        any = true;
                    }
                }
            }
            // With zero effects use the root's top edge, not its unused configured height.
            rect.pivot = new Vector2(0, 1);
            rect.localPosition = new Vector3(left, bottom - Math.Max(0, config.EffectGap.Value), rect.localPosition.z);
        }
    }
}
