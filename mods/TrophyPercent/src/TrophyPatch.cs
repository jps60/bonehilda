using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;
using System.Linq;

namespace ValheimTrophyPercent
{
    // Container object for re-sorting the UI elements
    public class TrophyItemData
    {
        public GameObject GameObject;
        public string PrefabName;
        public string DisplayName;
        public int X;
        public int Biome;
        public int Tier; // 0 boss, 1 miniboss, 2 normal
        public int Status; // 0 collected, 1 killed but missing, 2 undiscovered
    }

    [HarmonyPatch(typeof(InventoryGui), "UpdateTrophyList")]
    public static class InventoryGui_UpdateTrophyList_Patch
    {
        public static void Postfix(InventoryGui __instance, ref List<GameObject> ___m_trophyList, RectTransform ___m_trophieListRoot, GameObject ___m_trophieElementPrefab, float ___m_trophieListSpace)
        {
            try
            {
                Build(__instance, ___m_trophyList, ___m_trophieListRoot, ___m_trophieElementPrefab, ___m_trophieListSpace);
            }
            catch (Exception e)
            {
                // Never break the inventory screen because of us
                ValheimMod.logger.LogError("Building trophy list failed: " + e);
            }
        }

        private static void Build(InventoryGui gui, List<GameObject> trophyList, RectTransform listRoot, GameObject elementPrefab, float elementSpace)
        {
            if (Player.m_localPlayer == null || elementPrefab == null) return;

            // Gather Valheim's internal data and sprites
            TrophyManager.LoadToggleSprites();
            TrophyManager.CacheEnemyData();

            List<string> collected = Player.m_localPlayer.GetTrophies();
            int total = TrophyManager.GetTotalTrophies();
            int collectedCount = TrophyManager.CountUniqueNames(collected);

            Transform panel = gui.m_trophiesPanel.transform;

            // 1. Append counter to the native title text
            string localizedTitle = Localization.instance.Localize("$inventory_trophies");
            TMP_Text titleText = null;

            foreach (TMP_Text t in panel.GetComponentsInChildren<TMP_Text>(true))
            {
                string tName = t.name.ToLower();
                if (tName == "topic" || tName == "title" || tName == "text_title")
                {
                    titleText = t;
                    break;
                }
                if (t.text.StartsWith(localizedTitle) || t.text.StartsWith(localizedTitle.ToUpper()))
                {
                    titleText = t;
                    break;
                }
            }

            if (titleText != null)
            {
                titleText.overflowMode = TextOverflowModes.Overflow;
                titleText.textWrappingMode = TextWrappingModes.NoWrap;

                string baseText = localizedTitle;
                if (titleText.text.StartsWith(localizedTitle.ToUpper()))
                    baseText = localizedTitle.ToUpper();

                titleText.text = $"{baseText} <color=orange>({collectedCount}/{total})</color>";
            }

            List<TrophyItemData> allTrophies = new List<TrophyItemData>();

            // 2. Collected trophies: pin button, tooltip, frame, sorting data
            for (int i = 0; i < collected.Count && i < trophyList.Count; i++)
            {
                GameObject uiElement = trophyList[i];
                string trophyPrefabName = collected[i];

                GameObject prefab = ObjectDB.instance.GetItemPrefab(trophyPrefabName);
                if (prefab != null)
                {
                    ItemDrop drop = prefab.GetComponent<ItemDrop>();
                    string locName = Localization.instance.Localize(drop.m_itemData.m_shared.m_name);
                    Vector2Int pos = drop.m_itemData.m_shared.m_trophyPos;
                    int tier = TrophyManager.GetTier(trophyPrefabName, locName);

                    ApplyFrame(uiElement, tier);
                    AddKillTooltip(uiElement, locName, trophyPrefabName);

                    allTrophies.Add(new TrophyItemData
                    {
                        GameObject = uiElement,
                        PrefabName = trophyPrefabName,
                        DisplayName = locName,
                        X = pos.x,
                        Biome = TrophyManager.ResolveBiome(trophyPrefabName, locName, pos.y),
                        Tier = tier,
                        Status = 0
                    });
                }

                AddPinButtonToElement(uiElement, trophyPrefabName);
            }

            // 3. "Killed but missing" trophies: greyed out, no extra text
            List<string> missing = TrophyManager.GetKilledButMissingTrophies();
            HashSet<string> known = new HashSet<string>(collected);

            foreach (string missingTrophy in missing)
            {
                known.Add(missingTrophy);

                GameObject itemPrefab = ObjectDB.instance.GetItemPrefab(missingTrophy);
                if (itemPrefab == null) continue;

                ItemDrop component = itemPrefab.GetComponent<ItemDrop>();
                GameObject element = UnityEngine.Object.Instantiate(elementPrefab, listRoot);
                element.SetActive(true);

                string locName = Localization.instance.Localize(component.m_itemData.m_shared.m_name);

                Image iconImg = element.transform.Find("icon_bkg/icon").GetComponent<Image>();
                iconImg.sprite = component.m_itemData.GetIcon();
                iconImg.color = new Color(0.2f, 0.2f, 0.2f, 0.8f);

                TMP_Text nameText = element.transform.Find("name").GetComponent<TMP_Text>();
                nameText.text = locName;
                nameText.color = new Color(0.6f, 0.6f, 0.6f, 1f);
                TMP_Text descText = element.transform.Find("description").GetComponent<TMP_Text>();
                descText.text = "You have slain this beast, but the trophy eludes you...";
                descText.color = new Color(0.5f, 0.5f, 0.5f, 1f);

                trophyList.Add(element);

                Vector2Int pos = component.m_itemData.m_shared.m_trophyPos;
                int tier = TrophyManager.GetTier(missingTrophy, locName);

                ApplyFrame(element, tier);
                AddKillTooltip(element, locName, missingTrophy);
                AddPinButtonToElement(element, missingTrophy);

                allTrophies.Add(new TrophyItemData
                {
                    GameObject = element,
                    PrefabName = missingTrophy,
                    DisplayName = locName,
                    X = pos.x,
                    Biome = TrophyManager.ResolveBiome(missingTrophy, locName, pos.y),
                    Tier = tier,
                    Status = 1
                });
            }

            // 3b. "Not discovered yet" placeholders for every trophy we know nothing about
            foreach (GameObject item in ObjectDB.instance.m_items)
            {
                if (item == null) continue;
                ItemDrop drop = item.GetComponent<ItemDrop>();
                if (drop == null || drop.m_itemData.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Trophy) continue;
                if (TrophyManager.IsHiddenTrophy(item.name, drop)) continue;
                if (known.Contains(item.name)) continue;
                known.Add(item.name);

                string locName = Localization.instance.Localize(drop.m_itemData.m_shared.m_name);
                Vector2Int pos = drop.m_itemData.m_shared.m_trophyPos;
                int tier = TrophyManager.GetTier(item.name, locName);

                GameObject element = CreatePlaceholder(elementPrefab, listRoot, locName);
                trophyList.Add(element);
                ApplyFrame(element, tier);

                allTrophies.Add(new TrophyItemData
                {
                    GameObject = element,
                    PrefabName = item.name,
                    DisplayName = locName,
                    X = pos.x,
                    Biome = TrophyManager.ResolveBiome(item.name, locName, pos.y),
                    Tier = tier,
                    Status = 2
                });
            }

            // 3c. Different prefabs can share one display name (e.g. Draugr, Troll): show each name once,
            // preferring collected > killed-but-missing > undiscovered
            Dictionary<string, TrophyItemData> seen = new Dictionary<string, TrophyItemData>();
            List<TrophyItemData> unique = new List<TrophyItemData>();
            foreach (TrophyItemData t in allTrophies.OrderBy(x => x.Status))
            {
                string key = TrophyManager.Normalize(t.DisplayName);
                if (key.Length == 0) key = t.PrefabName;

                if (seen.ContainsKey(key))
                {
                    trophyList.Remove(t.GameObject);
                    UnityEngine.Object.Destroy(t.GameObject);
                    continue;
                }
                seen[key] = t;
                unique.Add(t);
            }
            allTrophies = unique;

            // 4. Custom grid & wrapping layout
            foreach (Transform child in listRoot)
            {
                if (child.name.StartsWith("BiomeHeader")) UnityEngine.Object.Destroy(child.gameObject);
            }

            var groupedTrophies = allTrophies.GroupBy(t => t.Biome).OrderBy(g => TrophyManager.BiomeOrder(g.Key));

            float currentY = -20f;
            // Full width (the old "-20" margin cost one trophy per row). Raise RowWidthPadding
            // if a row clips on the right, lower it (negative) to squeeze in more.
            const float RowWidthPadding = 0f;
            const float GroupGapExtra = 40f;
            float maxWidth = (listRoot.rect.width > 100f ? listRoot.rect.width : 650f) + RowWidthPadding;
            bool firstGroup = true;

            foreach (var group in groupedTrophies)
            {
                if (!firstGroup)
                {
                    // Extra room so a 4-line description above never touches the divider
                    currentY -= GroupGapExtra;
                    CreateRule(listRoot, currentY + 10f);
                }
                firstGroup = false;

                CreateBiomeHeader(listRoot, GetBiomeName(group.Key), currentY, elementPrefab);
                currentY -= 40f;

                float currentX = 0f;
                // Bosses first, then minibosses, then everything else alphabetically
                // (the order used on the Valheim wiki's trophy list)
                foreach (var item in group.OrderBy(t => t.Tier).ThenBy(t => t.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.PrefabName))
                {
                    if (currentX + elementSpace > maxWidth)
                    {
                        currentX = 0f;
                        currentY -= elementSpace;
                    }

                    RectTransform rt = item.GameObject.transform as RectTransform;
                    rt.anchoredPosition = new Vector2(currentX, currentY);

                    currentX += elementSpace;
                }

                currentY -= elementSpace;
            }

            float finalSize = Mathf.Abs(currentY) + 100f;
            listRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, finalSize);
        }

        private static string GetBiomeName(int biome)
        {
            switch (biome)
            {
                case 0: return "Meadows";
                case 1: return "Black Forest";
                case 2: return "Swamp";
                case 3: return "Mountains";
                case 4: return "Plains";
                case 5: return "Ocean";
                case 6: return "Mistlands";
                case 7: return "Ashlands";
                case 8: return "Deep North";
                default: return "Other";
            }
        }

        private static void CreateRule(RectTransform root, float yPos)
        {
            GameObject ruleObj = new GameObject("BiomeHeader_Rule");
            ruleObj.transform.SetParent(root, false);

            RectTransform rt = ruleObj.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(10f, yPos);
            rt.sizeDelta = new Vector2(-20f, 2f);

            Image line = ruleObj.AddComponent<Image>();
            line.color = new Color(0.65f, 0.65f, 0.65f, 0.15f);
            line.raycastTarget = false;
        }

        private static void CreateBiomeHeader(RectTransform root, string title, float yPos, GameObject elementPrefab)
        {
            GameObject headerObj = new GameObject("BiomeHeader");
            // Inactive while adding the TMP component, so TMP does not try to load its (missing)
            // default LiberationSans font and spam warnings before we assign Valheim's font.
            headerObj.SetActive(false);
            headerObj.transform.SetParent(root, false);

            RectTransform rt = headerObj.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0, 1);

            // Indent the title slightly
            rt.anchoredPosition = new Vector2(10f, yPos);
            rt.sizeDelta = new Vector2(0, 30);

            TextMeshProUGUI txt = headerObj.AddComponent<TextMeshProUGUI>();
            ApplyTrophyFont(txt, elementPrefab);
            txt.text = title;
            txt.fontSize = 24;
            txt.color = new Color(1f, 0.7f, 0.2f);
            txt.alignment = TextAlignmentOptions.Left;
            txt.raycastTarget = false;

            headerObj.SetActive(true);
        }

        private static Sprite glowSprite;

        // Fraction of the glow texture covered by the tile itself; the rest is the soft halo
        private const float GlowCoreFraction = 0.72f;

        // Soft halo around a rounded square: transparent inside, fading out towards the edge
        private static Sprite GetGlowSprite()
        {
            if (glowSprite != null) return glowSprite;

            const int size = 64;
            float half = size / 2f;
            float inner = half * GlowCoreFraction;
            float radius = 5f;

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - half);
                    float py = Mathf.Abs(y + 0.5f - half);
                    float dx = Mathf.Max(px - (inner - radius), 0f);
                    float dy = Mathf.Max(py - (inner - radius), 0f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy) - radius; // distance outside the tile edge

                    float a = 0f;
                    if (d >= 0f)
                    {
                        float t = Mathf.Clamp01(d / (half - inner));
                        a = (1f - t) * (1f - t);
                    }
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();

            glowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return glowSprite;
        }

        // Tier 0 = boss (golden glow), tier 1 = miniboss (pale silver-blue glow)
        private static void ApplyFrame(GameObject element, int tier)
        {
            if (tier >= 2) return;

            RectTransform bkg = element.transform.Find("icon_bkg") as RectTransform;
            if (bkg == null || bkg.Find("TierGlow") != null) return;

            Color color = tier == 0
                ? new Color(1f, 0.75f, 0.2f, 0.9f)
                : new Color(0.75f, 0.88f, 1f, 0.75f);

            float w = bkg.rect.width > 1f ? bkg.rect.width : 64f;
            float h = bkg.rect.height > 1f ? bkg.rect.height : 64f;
            float grow = 1f / GlowCoreFraction - 1f; // total extra size relative to the tile
            // Minibosses get a glow 60% as wide as the boss glow
            float widthScale = tier == 0 ? 1f : 0.6f;
            Vector2 outset = new Vector2(w * grow / 2f, h * grow / 2f) * widthScale;

            GameObject glow = new GameObject("TierGlow");
            glow.transform.SetParent(bkg, false);
            glow.transform.SetAsFirstSibling();

            RectTransform rt = glow.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = -outset;
            rt.offsetMax = outset;

            LayoutElement le = glow.AddComponent<LayoutElement>();
            le.ignoreLayout = true;

            Image img = glow.AddComponent<Image>();
            img.sprite = GetGlowSprite();
            img.color = color;
            img.raycastTarget = false;
        }

        private static void AddKillTooltip(GameObject element, string locName, string prefabName)
        {
            // Hang the tooltip on the icon frame: a visible graphic with a solid hover area
            // (the element root has no reliable hit area, which made hovering flaky)
            Transform frame = element.transform.Find("icon_bkg");
            GameObject host = frame != null ? frame.gameObject : element;
            if (host.GetComponent<UITooltip>() != null) return;


            Graphic hit = host.GetComponent<Graphic>();
            if (hit == null)
            {
                Image img = host.AddComponent<Image>();
                img.color = new Color(0f, 0f, 0f, 0f);
            }
            else
            {
                hit.raycastTarget = true;
            }

            UITooltip tip = host.AddComponent<UITooltip>();
            tip.m_topic = locName;
            tip.m_text = TrophyManager.DropText(prefabName);

            GameObject tooltipPrefab = TrophyManager.GetTooltipPrefab();
            if (tooltipPrefab != null) tip.m_tooltipPrefab = tooltipPrefab;
        }

        // Same font/material as the trophy names, so headers and "?" match the vanilla look
        private static void ApplyTrophyFont(TMP_Text target, GameObject elementPrefab)
        {
            Transform nameT = elementPrefab.transform.Find("name");
            TMP_Text source = nameT != null ? nameT.GetComponent<TMP_Text>() : null;
            if (source != null)
            {
                target.font = source.font;
                target.fontSharedMaterial = source.fontSharedMaterial;
            }
            else
            {
                TMP_FontAsset font = TrophyManager.GetValheimFont();
                if (font != null) target.font = font;
            }
        }

        private static GameObject CreatePlaceholder(GameObject elementPrefab, RectTransform listRoot, string realName)
        {
            GameObject element = UnityEngine.Object.Instantiate(elementPrefab, listRoot);
            element.SetActive(true);

            Transform iconBkg = element.transform.Find("icon_bkg");
            Transform iconT = element.transform.Find("icon_bkg/icon");
            if (iconT != null)
            {
                Image icon = iconT.GetComponent<Image>();
                icon.sprite = null;
                icon.enabled = false;
            }

            // Big question mark inside the frame
            if (iconBkg != null)
            {
                GameObject q = new GameObject("QuestionMark");
                q.SetActive(false);
                q.transform.SetParent(iconBkg, false);

                RectTransform qrt = q.AddComponent<RectTransform>();
                qrt.anchorMin = Vector2.zero;
                qrt.anchorMax = Vector2.one;
                qrt.sizeDelta = Vector2.zero;
                qrt.anchoredPosition = Vector2.zero;

                TextMeshProUGUI qt = q.AddComponent<TextMeshProUGUI>();
                ApplyTrophyFont(qt, elementPrefab);
                qt.text = "?";
                qt.fontSize = 48;
                qt.alignment = TextAlignmentOptions.Center;
                qt.color = new Color(0.55f, 0.55f, 0.55f, 1f);
                qt.raycastTarget = false;

                q.SetActive(true);
            }

            Transform nameT = element.transform.Find("name");
            if (nameT != null)
            {
                TMP_Text nameText = nameT.GetComponent<TMP_Text>();
                bool showNames = ValheimMod.Instance != null && ValheimMod.Instance.ShowUndiscoveredNamesConfig.Value;
                nameText.text = showNames ? realName : "Not discovered yet";
                nameText.color = new Color(0.5f, 0.5f, 0.5f, 1f);
            }

            Transform descT = element.transform.Find("description");
            if (descT != null) descT.GetComponent<TMP_Text>().text = "";

            return element;
        }

        private static void AddPinButtonToElement(GameObject uiElement, string trophyPrefabName)
        {
            // create a small UI Button in the corner of the trophy element
            GameObject btnObj = new GameObject("PinButton");
            btnObj.transform.SetParent(uiElement.transform, false);

            RectTransform btnRect = btnObj.AddComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(1, 1);
            btnRect.anchorMax = new Vector2(1, 1);
            btnRect.anchoredPosition = new Vector2(-22, -22);
            btnRect.sizeDelta = new Vector2(28, 28);

            // 1. The Background Box
            Image bgImg = btnObj.AddComponent<Image>();
            if (TrophyManager.CheckboxBackground != null) bgImg.sprite = TrophyManager.CheckboxBackground;
            else bgImg.color = new Color(0, 0, 0, 0.5f);

            Button btn = btnObj.AddComponent<Button>();
            btn.targetGraphic = bgImg;

            // 2. The Checkmark
            GameObject checkObj = new GameObject("Checkmark");
            checkObj.transform.SetParent(btnObj.transform, false);
            RectTransform checkRect = checkObj.AddComponent<RectTransform>();
            checkRect.anchorMin = Vector2.zero;
            checkRect.anchorMax = Vector2.one;
            checkRect.sizeDelta = Vector2.zero;
            checkRect.anchoredPosition = Vector2.zero;

            Image checkImg = checkObj.AddComponent<Image>();
            if (TrophyManager.Checkmark != null) checkImg.sprite = TrophyManager.Checkmark;
            checkImg.raycastTarget = false;

            checkImg.color = new Color(0.8f, 0.5f, 0.2f, 1f);
            checkImg.enabled = TrophyManager.PinnedTrophies.Contains(trophyPrefabName);

            // Toggle state on click (TogglePin is exception-safe now)
            btn.onClick.AddListener(() =>
            {
                TrophyManager.TogglePin(trophyPrefabName);
                checkImg.enabled = TrophyManager.PinnedTrophies.Contains(trophyPrefabName);
            });

            // 3. Valheim's native hover tooltip
            UITooltip tooltip = btnObj.AddComponent<UITooltip>();
            tooltip.m_topic = "Track Trophy";
            tooltip.m_text = "Pin this trophy's progress to your HUD.";
            GameObject pinTooltipPrefab = TrophyManager.GetTooltipPrefab();
            if (pinTooltipPrefab != null) tooltip.m_tooltipPrefab = pinTooltipPrefab;

        }
    }
}