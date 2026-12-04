using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using UnityEngine;

// Private-world survey of what each stand dusting family fits. Every hammer
// piece outside the structural categories, and every item an item stand
// accepts, is staged at several heights off the floor; the production plan
// matches each family's feather-tip zone to it and the coefficients are written
// to dust-review/dust-survey.csv. Nothing is rendered or animated.
internal static class StandDustSurvey
{
    private static readonly float[] PieceHeights = { 0f, .45f, .85f, 1.25f, 1.85f };
    private static readonly float[] WallStandHeights = { .85f, 1.25f, 1.85f };
    private static readonly float[] FloorStandHeights = { 0f, .45f, .85f, 1.25f, 1.65f };
    private static readonly string[] Families = { "flicks", "broad", "rim", "wipe", "overhead" };

    internal static IEnumerator Run()
    {
        while (!Player.m_localPlayer) yield return null;
        var output = Path.Combine(Paths.ConfigPath, "dust-review"); Directory.CreateDirectory(output);
        var origin = Player.m_localPlayer.transform.position + Vector3.up * 115;
        var planType = AccessTools.TypeByName("Bonehilda.StandDustPlan");
        var build = AccessTools.Method(planType, "Build");
        var policy = AccessTools.TypeByName("Bonehilda.StandDustPolicy");
        var kindOf = AccessTools.Method(policy, "Kind");

        // Her shoulder height, measured on a real maid in her idle pose.
        var coffin = UnityEngine.Object.Instantiate(ZNetScene.instance.GetPrefab("BH_Coffin_0Star"), origin + Vector3.right * 9, Quaternion.identity);
        ((MonoBehaviour)coffin.GetComponent("Coffin")).enabled = false;
        var worker = UnityEngine.Object.Instantiate(ZNetScene.instance.GetPrefab("BH_Bonehilda"), origin + Vector3.right * 6, Quaternion.identity);
        var maid = (MonoBehaviour)worker.GetComponent("Maid"); maid.enabled = false;
        AccessTools.Method(maid.GetType(), "Bind").Invoke(maid, new object[] { coffin.GetComponent("Coffin"), false });
        yield return null;
        worker.GetComponent<MonsterAI>().enabled = false;
        worker.GetComponent<Rigidbody>().isKinematic = true;
        var animator = worker.GetComponentInChildren<Animator>();
        animator.enabled = false; animator.SetBool("wakeup", false); animator.SetBool("onGround", true); animator.SetFloat("forward_speed", 0);
        for (var warmup = 0; warmup < 150; warmup++) animator.Update(1f / 30f);
        var shoulderHeight = animator.GetBoneTransform(HumanBodyBones.RightUpperArm).position.y - worker.transform.position.y;
        foreach (var leftover in new[] { worker, coffin }) if (leftover) { try { ZNetScene.instance.Destroy(leftover); } catch (Exception ex) { Debug.Log("STAND DUST SURVEY cleanup: " + ex.Message); } }
        Debug.Log("STAND DUST SURVEY shoulder height " + shoulderHeight.ToString("F3", CultureInfo.InvariantCulture));

        var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
        platform.transform.position = origin - Vector3.up * .11f; platform.transform.localScale = new Vector3(9, .2f, 9);
        var rows = new List<string> { "group,prefab,label,category,currentKind,stagedHeight,band,mount,shape,sizeX,sizeY,sizeZ,meshProbes,chosen,"
            + string.Join(",", Families.Select(f => f + "," + f + "Surface," + f + "Size," + f + "Allowed")) };
        string F(float v) => v.ToString("F3", CultureInfo.InvariantCulture);
        string Csv(string s) => "\"" + (s ?? "").Replace("\"", "'") + "\"";
        var spot = origin + Vector3.forward * 1.5f;

        // Pieces from the hammer, outside the walls, floors, roofs and beams.
        var hammer = ObjectDB.instance.GetItemPrefab("Hammer").GetComponent<ItemDrop>().m_itemData.m_shared.m_buildPieces;
        var pieces = hammer.m_pieces.Where(p => p && p.GetComponent<Piece>()).Select(p => p.GetComponent<Piece>())
            .Where(p => !p.m_category.ToString().StartsWith("Building", StringComparison.Ordinal) && !p.GetComponent<Ship>() && !p.GetComponent<Vagon>()
                && !p.name.StartsWith("BH_", StringComparison.Ordinal)
                // Newer building categories are not named Building*; leave out their
                // structure by name, but keep anything already dusted (the crystal wall).
                && (!System.Text.RegularExpressions.Regex.IsMatch(p.name, "_wall|wall_|roof|beam|pole|floor|stair|ladder|door|window|arch|_corner", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                    || kindOf.Invoke(null, new object[] { p.name, (bool)p.GetComponent<ItemStand>(), (bool)p.GetComponent<ArmorStand>(), (bool)p.GetComponent<PrivateArea>(), (bool)p.GetComponent<Container>() }) != null))
            .Distinct().ToList();
        Debug.Log("STAND DUST SURVEY pieces " + pieces.Count);
        // "items" in the trigger file skips the pieces and surveys stand items only.
        var itemsOnly = File.ReadAllText(Path.Combine(Paths.ConfigPath, "dust-survey.test")).Contains("items");
        var file = itemsOnly ? "dust-survey-items.csv" : "dust-survey.csv";
        if (itemsOnly) pieces.Clear();
        foreach (var prefab in pieces)
        {
            var kind = (string)kindOf.Invoke(null, new object[] { prefab.name, (bool)prefab.GetComponent<ItemStand>(), (bool)prefab.GetComponent<ArmorStand>(),
                (bool)prefab.GetComponent<PrivateArea>(), (bool)prefab.GetComponent<Container>() }) ?? "";
            foreach (var height in PieceHeights)
            {
                var staged = Stage(prefab.gameObject, spot, height, out var obj);
                if (!obj) { Cleanup(staged); continue; }
                yield return null;
                Measure("piece", prefab.name, Localization.instance.Localize(prefab.m_name), prefab.m_category.ToString(), kind, height, obj!);
                Cleanup(staged);
            }
            yield return null;
        }

        // Items on the wall stand and on the floor stand.
        var canAttach = AccessTools.Method(typeof(ItemStand), "CanAttach");
        bool Attachable(ItemStand stand, GameObject item)
        {
            // Some items have no drop prefab, and the game throws on them.
            // The game checks the drop prefab, which is only set on spawned items.
            try { var data = item.GetComponent<ItemDrop>().m_itemData.Clone(); data.m_dropPrefab = item; return (bool)canAttach.Invoke(stand, new object[] { data }); }
            catch { return false; }
        }
        File.WriteAllLines(Path.Combine(output, file), rows.ToArray());
        foreach (var standName in new[] { "itemstand", "itemstandh" })
        {
            var heights = standName == "itemstand" ? WallStandHeights : FloorStandHeights;
            var standPrefab = ZNetScene.instance.GetPrefab(standName);
            var probe = UnityEngine.Object.Instantiate(standPrefab, origin + Vector3.down * 30, Quaternion.identity);
            yield return null;
            var probeStand = probe.GetComponent<ItemStand>();
            var items = ObjectDB.instance.m_items.Where(i => i && i.GetComponent<ItemDrop>() && ItemStand.GetAttachPrefab(i)
                && Attachable(probeStand, i)).ToList();
            ZNetScene.instance.Destroy(probe);
            Debug.Log("STAND DUST SURVEY " + standName + " items " + items.Count);
            foreach (var item in items)
            {
                foreach (var height in heights)
                {
                    var staged = Stage(standPrefab, spot, height, out var obj);
                    if (!obj) { Cleanup(staged); continue; }
                    yield return null;
                    var zdo = obj!.GetComponent<ZNetView>().GetZDO();
                    zdo.Set("item", item.name.GetStableHashCode()); zdo.Set("variant", 0); zdo.Set("quality", 1);
                    try { AccessTools.Method(typeof(ItemStand), "UpdateVisual").Invoke(obj.GetComponent<ItemStand>(), null); }
                    catch (Exception e) { Debug.Log("STAND DUST SURVEY dress failed " + item.name + ": " + e.InnerException?.Message); Cleanup(staged); continue; }
                    yield return null;
                    var shared = item.GetComponent<ItemDrop>().m_itemData.m_shared;
                    Measure(standName == "itemstand" ? "wall stand" : "floor stand", item.name, Localization.instance.Localize(shared.m_name), shared.m_itemType.ToString(), "item stand", height, obj);
                    Cleanup(staged);
                }
                yield return null;
            }
        }
        UnityEngine.Object.Destroy(platform);
        File.WriteAllLines(Path.Combine(output, file), rows.ToArray());
        Debug.Log("STAND DUST SURVEY COMPLETE rows=" + (rows.Count - 1) + " gpuCopies=" + AccessTools.Field(planType, "GpuCopies").GetValue(null) + " gpuCopyFailures=" + AccessTools.Field(planType, "GpuCopyFailures").GetValue(null));

        void Measure(string group, string prefab, string label, string category, string kind, float height, GameObject obj)
        {
            var piece = obj.GetComponent<Piece>();
            object? plan = null;
            try
            {
                // Work an item stand from the side its item hangs on.
                var outward = Vector3.back;
                var stand = obj.GetComponent<ItemStand>();
                var visual = stand ? (GameObject)AccessTools.Field(typeof(ItemStand), "m_visualItem").GetValue(stand) : null;
                if (visual)
                {
                    var renderers = visual!.GetComponentsInChildren<Renderer>();
                    if (renderers.Length > 0)
                    {
                        var b = renderers[0].bounds; foreach (var r in renderers) b.Encapsulate(r.bounds);
                        var flat = b.center - obj.transform.position; flat.y = 0;
                        if (flat.sqrMagnitude > .0004f) outward = flat.normalized;
                    }
                }
                plan = build.Invoke(null, new object?[] { piece, outward, shoulderHeight, -1, 1, origin.y, null, true });
            }
            catch (Exception e) { Debug.Log("STAND DUST SURVEY plan failed " + prefab + "@" + height + ": " + (e.InnerException ?? e).Message); }
            if (plan == null) { rows.Add(string.Join(",", group, Csv(prefab), Csv(label), category, Csv(kind), F(height), "none")); return; }
            T Get<T>(string field) => (T)AccessTools.Field(planType, field).GetValue(plan);
            var size = Get<Vector3>("Max") - Get<Vector3>("Min");
            var scores = Get<float[]>("Scores"); var surface = Get<float[]>("SurfaceFit"); var fit = Get<float[]>("SizeFit"); var allowed = Get<bool[]>("Allowed");
            var chosen = Families[Convert.ToInt32(Get<object>("Family"))];
            rows.Add(string.Join(",", new[] { group, Csv(prefab), Csv(label), category, Csv(kind), F(height), Get<object>("Height").ToString(), Get<object>("Mount").ToString(),
                Get<object>("Shape").ToString(), F(size.x), F(size.y), F(size.z), Get<bool>("MeshProbes") ? "1" : "0", chosen }
                .Concat(Enumerable.Range(0, Families.Length).Select(f => F(scores[f]) + "," + F(surface[f]) + "," + F(fit[f]) + "," + (allowed[f] ? "1" : "0")))));
        }

        // The piece itself at the height, on a plain plinth when raised, facing
        // the open side (-z) like the review captures.
        List<GameObject> Stage(GameObject prefab, Vector3 at, float height, out GameObject? obj)
        {
            var staged = new List<GameObject>(); obj = null;
            if (height > 0)
            {
                var plinth = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plinth.transform.position = at + Vector3.up * (height * .5f); plinth.transform.localScale = new Vector3(.55f, height, .55f);
                staged.Add(plinth);
            }
            try
            {
                obj = UnityEngine.Object.Instantiate(prefab, at + Vector3.up * height, Quaternion.Euler(0, 180, 0));
                staged.Add(obj);
                foreach (var body in obj.GetComponentsInChildren<Rigidbody>()) body.isKinematic = true;
            }
            catch (Exception e) { Debug.Log("STAND DUST SURVEY stage failed " + prefab.name + ": " + e.Message); obj = null; }
            Physics.SyncTransforms();
            return staged;
        }
    }

    private static void Cleanup(List<GameObject> staged)
    {
        foreach (var g in staged)
        {
            if (!g) continue;
            try
            {
                if (g.GetComponent<ZNetView>() && g.GetComponent<ZNetView>().IsValid()) ZNetScene.instance.Destroy(g);
                else UnityEngine.Object.Destroy(g);
            }
            catch (Exception e) { Debug.Log("STAND DUST SURVEY cleanup: " + e.Message); UnityEngine.Object.Destroy(g); }
        }
    }
}
