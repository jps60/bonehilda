using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace ValheimTrophyPercent
{
    public static class ProgressList
    {
        private static GameObject PinnedPanel;
        private static RectTransform Container;
        private static bool errorLogged;

        [HarmonyPatch(typeof(Hud), "Awake")]
        public static class Hud_Awake_Patch
        {
            public static void Postfix(Hud __instance)
            {
                if (__instance.m_rootObject == null) return;

                PinnedPanel = new GameObject("PinnedTrophiesPanel");
                PinnedPanel.transform.SetParent(__instance.m_rootObject.transform, false);

                Container = PinnedPanel.AddComponent<RectTransform>();

                // Add a CanvasGroup to make the overlay completely transparent to mouse clicks
                CanvasGroup group = PinnedPanel.AddComponent<CanvasGroup>();
                group.interactable = false;
                group.blocksRaycasts = false;

                // Anchor to Top-Right of the screen
                Container.anchorMin = new Vector2(1, 1);
                Container.anchorMax = new Vector2(1, 1);
                Container.pivot = new Vector2(1, 1);

                // Offset down by 260 pixels (below the minimap's default footprint) and 30 pixels left
                Container.anchoredPosition = new Vector2(-30, -260);
                Container.sizeDelta = new Vector2(220, 0); // Allow it to shrink

                VerticalLayoutGroup layout = PinnedPanel.AddComponent<VerticalLayoutGroup>();
                layout.childAlignment = TextAnchor.UpperLeft;
                layout.spacing = 2f;
                // Stop the layout from spreading elements across the screen
                layout.childControlHeight = true;
                layout.childControlWidth = true;
                layout.childForceExpandHeight = false;
                layout.childForceExpandWidth = false;

                // Add size fitter so the list tightens up based on rows
                ContentSizeFitter fitter = PinnedPanel.AddComponent<ContentSizeFitter>();
                fitter.verticalFit = ContentSizeFitter.FitMode.MinSize;

                if (PinnedPanel.GetComponent<TrophyHudPosition>() == null) PinnedPanel.AddComponent<TrophyHudPosition>();
                SafeUpdate();
            }
        }

        // Keep the pinned list in sync with kills automatically
        [HarmonyPatch(typeof(Hud), "Update")]
        public static class Hud_Update_Patch
        {
            private static float updateTimer = 0f;
            public static void Postfix()
            {
                if (PinnedPanel == null || !PinnedPanel.activeInHierarchy) return;

                updateTimer += Time.deltaTime;
                if (updateTimer > 2f) // Refresh every 2 seconds
                {
                    updateTimer = 0f;
                    SafeUpdate();
                }
            }
        }

        // Never let an exception escape into Hud.Update (it used to spam the log every frame)
        private static void SafeUpdate()
        {
            try
            {
                UpdatePinnedUI();
            }
            catch (Exception e)
            {
                if (!errorLogged)
                {
                    errorLogged = true;
                    ValheimMod.logger.LogError("Updating pinned trophy HUD failed: " + e);
                }
            }
        }

        public static void UpdatePinnedUI()
        {
            if (PinnedPanel == null || ObjectDB.instance == null || Hud.instance == null) return;

            TrophyManager.CacheEnemyData();
            // Don't generate UI if cache isn't ready (prevents 0/1 bug when loading into world)
            if (TrophyManager.TrophyToEnemy.Count == 0) return;

            foreach (Transform child in PinnedPanel.transform)
            {
                UnityEngine.Object.Destroy(child.gameObject);
            }

            foreach (string trophyPrefab in TrophyManager.PinnedTrophies)
            {
                GameObject prefab = ObjectDB.instance.GetItemPrefab(trophyPrefab);
                if (prefab == null) continue;

                ItemDrop itemDrop = prefab.GetComponent<ItemDrop>();
                string localizedName = Localization.instance.Localize(itemDrop.m_itemData.m_shared.m_name);

                // Strip the word "Trophy" from the translation for a cleaner layout
                localizedName = localizedName.Replace(" trophy", "").Replace(" Trophy", "");

                Sprite icon = itemDrop.m_itemData.GetIcon();

                CreateRow(trophyPrefab, localizedName, icon);
            }
        }

        private static void CreateRow(string trophyPrefab, string localizedName, Sprite icon)
        {
            GameObject row = new GameObject("PinnedRow");
            row.transform.SetParent(PinnedPanel.transform, false);

            LayoutElement layoutElement = row.AddComponent<LayoutElement>();
            layoutElement.minHeight = 56f;
            layoutElement.minWidth = 220f;

            HorizontalLayoutGroup rowLayout = row.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 8f;
            rowLayout.childAlignment = TextAnchor.MiddleLeft;

            // disable forced expansion to prevent the icon from stretching vertically
            rowLayout.childControlWidth = false;
            rowLayout.childControlHeight = false;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = false;

            string displayText = TrophyManager.HudText(trophyPrefab, localizedName);

            GameObject textObj = UnityEngine.Object.Instantiate(Hud.instance.m_hoverName.gameObject, row.transform);
            textObj.name = "Text";

            TMP_Text text = textObj.GetComponent<TMP_Text>();
            text.text = displayText;
            text.fontSize = 16;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Left;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false; // Disable Raycasts on text
            text.GetComponent<RectTransform>().sizeDelta = new Vector2(180, 56);
            textObj.SetActive(true);

            // Add Icon
            GameObject iconObj = new GameObject("Icon");
            iconObj.transform.SetParent(row.transform, false);
            iconObj.transform.SetAsFirstSibling();
            Image img = iconObj.AddComponent<Image>();
            img.sprite = icon;
            img.preserveAspect = true;
            img.raycastTarget = false; // Disable Raycasts on image
            iconObj.GetComponent<RectTransform>().sizeDelta = new Vector2(32, 32);
        }
    }
}
