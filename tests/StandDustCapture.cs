using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using UnityEngine;

// Private-world rendered review and structural checks for the stand/decoration
// dusting draft. Stages real Valheim pieces and displayed items, places the maid
// at the planned stance and records the production pose code from two cameras.
internal static class StandDustCapture
{
    private sealed class Scene
    {
        internal string Name = "", Prefab = "";
        internal string[] Items = Array.Empty<string>();
        internal float Height;
        internal bool Wall, Plinth;
        internal int Family = -1, Base = -1;
    }

    private static readonly Scene[] Scenes =
    {
        new Scene { Name = "wall-sword-chest", Prefab = "itemstand", Items = new[] { "SwordIron" }, Height = 1.25f, Wall = true },
        new Scene { Name = "wall-shield-chest", Prefab = "itemstand", Items = new[] { "ShieldWood" }, Height = 1.15f, Wall = true, Family = 3 },
        new Scene { Name = "wall-shield-overhead", Prefab = "itemstand", Items = new[] { "ShieldBronzeBuckler", "ShieldWood" }, Height = 1.85f, Wall = true },
        new Scene { Name = "floor-stand-axe", Prefab = "itemstandh", Items = new[] { "AxeBronze", "AxeIron" }, Height = 0f },
        new Scene { Name = "low-stand-shield", Prefab = "itemstandh", Items = new[] { "ShieldWood" }, Height = .45f, Plinth = true, Family = 1 },
        new Scene { Name = "table-stand-sword", Prefab = "itemstandh", Items = new[] { "SwordIron" }, Height = .85f, Plinth = true },
        new Scene { Name = "head-stand-helmet", Prefab = "itemstandh", Items = new[] { "HelmetBronze", "HelmetLeather" }, Height = 1.65f, Plinth = true },
        new Scene { Name = "armor-stand", Prefab = "ArmorStand", Items = new[] { "HelmetBronze", "ArmorBronzeChest", "ArmorBronzeLegs", "CapeDeerHide", "SwordIron", "ShieldWood" } },
        new Scene { Name = "pot-large", Prefab = "piece_pot2" },
        new Scene { Name = "lava-lantern", Prefab = "piece_Lavalantern" },
        new Scene { Name = "asksvin-skeleton", Prefab = "piece_asksvinskeleton" },
        new Scene { Name = "ward", Prefab = "guard_stone" },
        new Scene { Name = "treasure-chest", Prefab = "piece_chest_treasure" },
        new Scene { Name = "crystal-wall", Prefab = "crystal_wall_1x1" },
        new Scene { Name = "raven-adornment", Prefab = "darkwood_raven", Height = 1.2f, Wall = true },
    };

    private const int Layer = 30, Fps = 30;

    internal static IEnumerator Run()
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            throw new Exception("Stand dust review needs a private rendered probe");
        while (!Player.m_localPlayer) yield return null;
        foreach (var prefab in ZNetScene.instance.m_prefabs.Where(p => p && p.GetComponent<Piece>()))
        {
            var label = Localization.instance.Localize(prefab.GetComponent<Piece>().m_name);
            var lookup = (prefab.name + " " + label).ToLowerInvariant();
            if (lookup.Contains("ward") || lookup.Contains("adorn") || lookup.Contains("guard") || lookup.Contains("itemstand") || prefab.GetComponent<PrivateArea>())
                Debug.Log("STAND DUST PREFAB: " + prefab.name + " = " + label + "; ward=" + (bool)prefab.GetComponent<PrivateArea>() + "; itemStand=" + (bool)prefab.GetComponent<ItemStand>());
        }
        var output = Path.Combine(Paths.ConfigPath, "dust-review"); Directory.CreateDirectory(output);
        // Optional scene filter: comma-separated scene names in the trigger file.
        var trigger = Path.Combine(Paths.ConfigPath, "dust-render.test");
        var only = File.Exists(trigger) ? File.ReadAllText(trigger).Split(new[] { ',', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries) : new string[0];
        var origin = Player.m_localPlayer.transform.position + Vector3.up * 115;
        var coffin = UnityEngine.Object.Instantiate(ZNetScene.instance.GetPrefab("BH_Coffin_0Star"), origin + Vector3.right * 9, Quaternion.identity);
        ((MonoBehaviour)coffin.GetComponent("Coffin")).enabled = false;
        var worker = UnityEngine.Object.Instantiate(ZNetScene.instance.GetPrefab("BH_Bonehilda"), origin, Quaternion.identity);
        var maid = (MonoBehaviour)worker.GetComponent("Maid"); maid.enabled = false;
        AccessTools.Method(maid.GetType(), "Bind").Invoke(maid, new object[] { coffin.GetComponent("Coffin"), false });
        yield return null;
        worker.GetComponent<MonsterAI>().enabled = false;
        worker.GetComponent<Humanoid>().enabled = false;
        worker.GetComponent<ZSyncAnimation>().enabled = false;
        worker.GetComponent<Rigidbody>().isKinematic = true;
        foreach (var lod in worker.GetComponentsInChildren<LODGroup>()) lod.ForceLOD(0);
        var animator = worker.GetComponentInChildren<Animator>();
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.enabled = false;
        animator.SetBool("wakeup", false);
        animator.SetBool("onGround", true); animator.SetBool("falling", false); animator.SetBool("inWater", false);
        animator.SetFloat("forward_speed", 0);
        for (var warmup = 0; warmup < 150; warmup++) animator.Update(1f / 30f);
        var dust = (MonoBehaviour)worker.GetComponent("StandDustDraft"); dust.enabled = false;
        var duster = (MonoBehaviour)worker.GetComponent("FeatherDuster");
        var draftType = dust.GetType();
        var data = worker.GetComponent<ZNetView>().GetZDO();
        var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
        platform.transform.position = origin - Vector3.up * .11f; platform.transform.localScale = new Vector3(7, .2f, 7);
        var floorMaterial = ZNetScene.instance.GetPrefab("wood_floor").GetComponentInChildren<Renderer>().sharedMaterial;
        platform.GetComponent<Renderer>().sharedMaterial = floorMaterial;
        var key = new GameObject("Private review light").AddComponent<Light>(); key.type = LightType.Directional;
        key.transform.rotation = Quaternion.Euler(38, -35, 0); key.intensity = 1.5f; key.cullingMask = 1 << Layer;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.62f, .62f, .62f);
        var camera = new GameObject("Private review camera").AddComponent<Camera>(); camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.11f, .14f, .17f);
        camera.cullingMask = 1 << Layer; camera.orthographic = true;
        var target = new RenderTexture(480, 540, 24); camera.targetTexture = target;
        var image = new Texture2D(1440, 540, TextureFormat.RGB24, false);
        var measurements = new List<string> { "scene,time,touch,contactErrorMetres,handlePointsInsideBounds,handX,handY,handZ,tipX,tipY,tipZ,headX,headY,headZ,elbowX,elbowY,elbowZ,bodyClipPoints,standInsideDisplay,bodyClipDetail,stemThroughDisplay,goalX,goalY,goalZ,featherReach,reachBend" };
        string Point(Vector3 v) => string.Join(",", new[] { v.x, v.y, v.z }.Select(c => c.ToString("F4", CultureInfo.InvariantCulture)));
        var plans = new List<string>();
        var checkedStructure = false;

        // "metrics" records measurements without rendering; "families" runs every
        // family her posture allows on each display, not only the one picked.
        var metricsOnly = only.Contains("metrics"); var allFamilies = only.Contains("families");
        only = only.Where(o => o != "metrics" && o != "families").ToArray();
        var familyNames = new[] { "flicks", "broad", "rim", "wipe", "overhead" };
        var runs = Scenes.Where(s => only.Length == 0 || only.Contains(s.Name)).SelectMany(s => allFamilies
            ? Enumerable.Range(0, familyNames.Length).Select(fam => new Scene { Name = s.Name + "~" + familyNames[fam], Prefab = s.Prefab, Items = s.Items, Height = s.Height,
                Wall = s.Wall, Plinth = s.Plinth, Family = fam, Base = Array.IndexOf(Scenes, s) })
            : new[] { s }).ToList();
        foreach (var scene in runs)
        {
            var staged = new List<GameObject>();
            var prefab = ZNetScene.instance.GetPrefab(scene.Prefab);
            if (!prefab) { Debug.Log("STAND DUST SKIP " + scene.Name + ": missing prefab " + scene.Prefab); plans.Add(scene.Name + ": missing prefab " + scene.Prefab); continue; }
            var spot = origin + Vector3.forward * 1.0f;
            if (scene.Plinth)
            {
                var plinth = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plinth.transform.position = spot + Vector3.up * (scene.Height * .5f); plinth.transform.localScale = new Vector3(.55f, scene.Height, .55f);
                plinth.GetComponent<Renderer>().sharedMaterial = floorMaterial; staged.Add(plinth);
            }
            var obj = UnityEngine.Object.Instantiate(prefab, spot + Vector3.up * scene.Height, Quaternion.Euler(0, 180, 0));
            staged.Add(obj);
            var piece = obj.GetComponent<Piece>();
            yield return null;
            Dress(obj, scene);
            yield return null;
            // Put the maid on the open side of a wall stand, with a wall behind it.
            var outward = Vector3.back;
            var stand = obj.GetComponent<ItemStand>();
            if (stand && (GameObject)AccessTools.Field(typeof(ItemStand), "m_visualItem").GetValue(stand))
            {
                var flat = Bounds((GameObject)AccessTools.Field(typeof(ItemStand), "m_visualItem").GetValue(stand)).center - obj.transform.position; flat.y = 0;
                if (flat.sqrMagnitude > .0004f) outward = flat.normalized;
            }
            if (scene.Wall)
            {
                // Turn the wall's thin axis toward the room and stack it above the display.
                var probeWall = UnityEngine.Object.Instantiate(ZNetScene.instance.GetPrefab("woodwall"), origin + Vector3.down * 30, Quaternion.identity);
                var size = Bounds(probeWall).size; ZNetScene.instance.Destroy(probeWall);
                var facing = size.x < size.z ? Quaternion.LookRotation(Vector3.Cross(outward, Vector3.up)) : Quaternion.LookRotation(outward);
                var depth = Mathf.Min(size.x, size.z);
                for (var y = 0f; y < scene.Height + 1.2f; y += Mathf.Max(.5f, size.y))
                    staged.Add(UnityEngine.Object.Instantiate(ZNetScene.instance.GetPrefab("woodwall"),
                        new Vector3(spot.x, origin.y + y, spot.z) - outward * (.06f + depth * .5f), facing));
            }
            var center = Bounds(obj).center;
            worker.transform.position = new Vector3(center.x, origin.y, center.z) + outward * 1.1f;
            worker.transform.rotation = Quaternion.LookRotation(-outward);
            var seed = 1 + (scene.Base >= 0 ? scene.Base : Array.IndexOf(Scenes, scene)) * 7;
            var plan = AccessTools.Method(draftType, "Preview").Invoke(dust, new object[] { piece, scene.Family, seed });
            if (plan == null) { Debug.Log("STAND DUST SKIP " + scene.Name + ": no plan"); plans.Add(scene.Name + ": no plan"); Cleanup(staged); continue; }
            var stance = (Vector3)AccessTools.Field(plan.GetType(), "StandPoint").GetValue(plan);
            var normal = (Vector3)AccessTools.Field(plan.GetType(), "Normal").GetValue(plan);
            worker.transform.position = new Vector3(stance.x, origin.y, stance.z);
            worker.transform.rotation = Quaternion.LookRotation(-normal);
            animator.Update(.2f);
            plan = AccessTools.Method(draftType, "Preview").Invoke(dust, new object[] { piece, scene.Family, seed });
            if (scene.Family >= 0 && !((bool[])AccessTools.Field(plan.GetType(), "Allowed").GetValue(plan))[scene.Family])
            { Debug.Log("STAND DUST SKIP " + scene.Name + ": family not allowed here"); Cleanup(staged); continue; }
            var describe = (string)AccessTools.Property(plan.GetType(), "Describe").GetValue(plan, null);
            Debug.Log("STAND DUST PLAN " + scene.Name + ": " + describe);
            plans.Add(scene.Name + ": " + describe);
            if (!(bool)AccessTools.Method(draftType, "BeginNow").Invoke(dust, new object[] { piece, plan, seed }))
                throw new Exception("Could not begin stand dust review " + scene.Name);
            {
                // A remote client rebuilds the plan from the network data alone; it must
                // reproduce the owner's path exactly.
                var rebuilt = AccessTools.Method(plan.GetType(), "Build").Invoke(null, new object?[] { piece, data.GetVec3("BH_standDustNormal", Vector3.zero),
                    data.GetFloat("BH_standDustShoulder", 0f), data.GetInt("BH_standDustFamily"), data.GetInt("BH_standDustSeed"), worker.transform.position.y,
                    data.GetString("BH_standDustChain"), false });
                var ours = (Vector3[])AccessTools.Field(plan.GetType(), "Contact").GetValue(plan);
                var theirs = rebuilt == null ? new Vector3[0] : (Vector3[])AccessTools.Field(plan.GetType(), "Contact").GetValue(rebuilt);
                var drift = ours.Length != theirs.Length ? float.PositiveInfinity : ours.Zip(theirs, (a, b) => Vector3.Distance(a, b)).DefaultIfEmpty(0).Max();
                if (drift > .001f) throw new Exception("Remote rebuild of " + scene.Name + " differs from the owner plan by " + drift + " m");
                Debug.Log("STAND DUST CHECK PASS: remote rebuild matches the owner plan for " + scene.Name);
            }
            // The display's own surface, for checking that the duster stem never passes
            // through it (the plan's bounding box over-reports on open or irregular
            // displays such as skeletons and dressed armor stands).
            var surfaces = new List<Collider>();
            var geometry = AccessTools.Method(plan.GetType(), "Geometry");
            foreach (var rend in obj.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy && (r is MeshRenderer || r is SkinnedMeshRenderer) && !r.name.StartsWith("BH_")))
            {
                var args = new object?[] { rend, null, null, null };
                if (!(bool)geometry.Invoke(null, args)) continue;
                var m = (Matrix4x4)args[2]!;
                var surface = new GameObject("BH_TestSurface") { layer = 2 };
                surface.transform.position = m.MultiplyPoint3x4(Vector3.zero); surface.transform.rotation = m.rotation; surface.transform.localScale = m.lossyScale;
                var meshCollider = surface.AddComponent<MeshCollider>(); meshCollider.sharedMesh = (Mesh)args[1]!; meshCollider.enabled = false;
                surfaces.Add(meshCollider); staged.Add(surface);
            }
            if (surfaces.Count == 0) surfaces.AddRange(obj.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger));
            // The planned feather contact at a bout time, for finding path jumps.
            Vector3 Goal(float seconds)
            {
                var args = new object?[] { Mathf.Max(0, seconds - 1.15f), null, null, null, null, null, null };
                AccessTools.Method(plan.GetType(), "At").Invoke(plan, args);
                return (Vector3)args[1]!;
            }
            int StemThrough()
            {
                var held = (Transform)AccessTools.Property(duster.GetType(), "Tool").GetValue(duster, null);
                if (!held || held.parent == null || held.parent.name != "BH_DusterGrip") return 0;
                Vector3 a = held.TransformPoint(Vector3.up * -.06f), b = held.TransformPoint(Vector3.up * .22f);
                var hits = 0;
                foreach (var c in surfaces)
                {
                    var was = c.enabled; c.enabled = true;
                    if (c.Raycast(new Ray(a, b - a), out _, (b - a).magnitude) || c.Raycast(new Ray(b, a - b), out _, (b - a).magnitude)) hits++;
                    c.enabled = was;
                }
                return hits;
            }
            var total = (float)AccessTools.Field(plan.GetType(), "Total").GetValue(plan);
            var frames = Mathf.CeilToInt((total + .3f) * Fps);
            var top = Mathf.Max(Bounds(obj).max.y, worker.transform.position.y + 1.9f);
            var wide = Mathf.Max(1.15f, (top - origin.y) * .5f + .25f);
            for (var frame = 0; frame < frames; frame++)
            {
                // One engine frame per captured frame. Unity skins each renderer once
                // per frame, so several renders in one frame left the dress and body
                // behind the bones and the duster.
                yield return null;
                AccessTools.Method(draftType, "Update").Invoke(dust, null);
                animator.Update(1f / Fps);
                var time = frame / (float)Fps - .1f;
                data.Set("BH_standDustStart", ZNet.instance.GetTime().Ticks - (long)(time * TimeSpan.TicksPerSecond));
                AccessTools.Method(draftType, "LateUpdate").Invoke(dust, null);
                measurements.Add(string.Join(",", new[] { scene.Name, time.ToString("F3", CultureInfo.InvariantCulture),
                    ((float)AccessTools.Field(draftType, "lastTouch").GetValue(dust)).ToString("F2", CultureInfo.InvariantCulture),
                    ((float)AccessTools.Property(draftType, "ContactError").GetValue(dust, null)).ToString("F4", CultureInfo.InvariantCulture),
                    AccessTools.Property(draftType, "HandleInside").GetValue(dust, null).ToString(),
                    Point(animator.GetBoneTransform(HumanBodyBones.RightHand).position - origin),
                    Point(((Transform)AccessTools.Property(duster.GetType(), "Tool").GetValue(duster, null)).TransformPoint(Vector3.up * .5f) - origin),
                    Point(animator.GetBoneTransform(HumanBodyBones.Head).position - origin),
                    Point(animator.GetBoneTransform(HumanBodyBones.RightLowerArm).position - origin),
                    AccessTools.Property(draftType, "BodyClip").GetValue(dust, null).ToString(),
                    AccessTools.Property(draftType, "StandClip").GetValue(dust, null).ToString(),
                    (string)AccessTools.Property(draftType, "BodyClipDetail").GetValue(dust, null), StemThrough().ToString(), Point(Goal(time) - origin),
                    ((float)AccessTools.Field(draftType, "featherReach").GetValue(dust)).ToString("F4", CultureInfo.InvariantCulture),
                    ((float)AccessTools.Property(draftType, "ReachBend").GetValue(dust, null)).ToString("F4", CultureInfo.InvariantCulture) }));
                foreach (var g in staged.Concat(new[] { worker, platform })) foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                var focus = (worker.transform.position + Vector3.up * 1.0f + Bounds(obj).center) * .5f;
                var f = Vector3.ProjectOnPlane(center - worker.transform.position, Vector3.up).normalized; var r = Vector3.Cross(Vector3.up, f);

                if (metricsOnly) continue;
                for (var angle = 0; angle < 3; angle++)
                {
                    // Profile from her right, front three-quarter, and a close top-down view of the display.
                    camera.orthographicSize = angle == 2 ? .62f : wide;
                    var aim = angle == 2 ? (Bounds(obj).center + worker.transform.position) * .5f + f * .25f : focus;
                    camera.transform.position = aim + (angle == 0 ? r * 4f + Vector3.up * .5f : angle == 1 ? f * 2.6f + r * 3.0f + Vector3.up * 1.6f : Vector3.up * 4f);
                    camera.transform.LookAt(aim, angle == 2 ? f : Vector3.up); camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 480, 540), angle * 480, 0); image.Apply();
                }
                File.WriteAllBytes(Path.Combine(output, "dust-" + scene.Name + "-" + frame.ToString("D3") + ".png"), image.EncodeToPNG());
            }
            AccessTools.Method(draftType, "Update").Invoke(dust, null);
            data.Set("BH_standDustStart", 0L);
            AccessTools.Method(draftType, "LateUpdate").Invoke(dust, null);
            Debug.Log("STAND DUST CAPTURE " + scene.Name + " frames=" + frames);
            // Structural checks swap and re-dress the display, so they run after the
            // first recording rather than disturbing its planned path.
            if (!checkedStructure)
            {
                AccessTools.Method(draftType, "BeginNow").Invoke(dust, new object[] { piece, plan, seed });
                yield return Structure(worker, dust, duster, data, total, piece, scene); checkedStructure = true;
                AccessTools.Method(draftType, "Update").Invoke(dust, null);
                data.Set("BH_standDustStart", 0L);
                AccessTools.Method(draftType, "LateUpdate").Invoke(dust, null);
            }
            Cleanup(staged);
            yield return null;
        }
        File.WriteAllLines(Path.Combine(output, "dust-measurements.csv"), measurements.ToArray());
        File.WriteAllLines(Path.Combine(output, "dust-plans.txt"), plans.ToArray());
        RenderTexture.active = null; camera.targetTexture = null; target.Release();
        UnityEngine.Object.Destroy(image); UnityEngine.Object.Destroy(target); UnityEngine.Object.Destroy(camera.gameObject);
        UnityEngine.Object.Destroy(key.gameObject); UnityEngine.Object.Destroy(platform);
        // The coffin can already be gone with its bound maid; a throw here left the probe running.
        foreach (var leftover in new[] { worker, coffin }) if (leftover) { try { ZNetScene.instance.Destroy(leftover); } catch (Exception ex) { Debug.Log("STAND DUST cleanup: " + ex.Message); } }
        Debug.Log("STAND DUST CAPTURE COMPLETE " + output);
    }

    private static void Dress(GameObject obj, Scene scene)
    {
        var stand = obj.GetComponent<ItemStand>();
        var armor = obj.GetComponent<ArmorStand>();
        var zdo = obj.GetComponent<ZNetView>().GetZDO();
        if (stand)
        {
            var item = scene.Items.FirstOrDefault(i => ObjectDB.instance.GetItemPrefab(i));
            if (item == null) { Debug.Log("STAND DUST no item for " + scene.Name); return; }
            // Installed game: ZDO "item" holds the prefab's stable hash; UpdateVisual reads it.
            zdo.Set("item", item.GetStableHashCode()); zdo.Set("variant", 0); zdo.Set("quality", 1);
            AccessTools.Method(typeof(ItemStand), "UpdateVisual").Invoke(stand, null);
            Debug.Log("STAND DUST dressed " + scene.Name + " with " + stand.m_currentItemName + " visual=" + (bool)(GameObject)AccessTools.Field(typeof(ItemStand), "m_visualItem").GetValue(stand));
        }
        if (armor)
        {
            var used = new HashSet<string>();
            for (var i = 0; i < armor.m_slots.Count; i++)
            {
                var slot = armor.m_slots[i];
                var item = scene.Items.FirstOrDefault(n => !used.Contains(n) && ObjectDB.instance.GetItemPrefab(n)
                    && slot.m_supportedTypes.Contains(ObjectDB.instance.GetItemPrefab(n).GetComponent<ItemDrop>().m_itemData.m_shared.m_itemType));
                if (item == null) continue;
                used.Add(item);
                var itemKeys = (int[])AccessTools.Field(typeof(ArmorStand), "s_itemKeyHashes").GetValue(null);
                var variantKeys = (int[])AccessTools.Field(typeof(ArmorStand), "s_variantKeyHashes").GetValue(null);
                zdo.Set(itemKeys[i], item.GetStableHashCode()); zdo.Set(variantKeys[i], 0);
            }
            AccessTools.Method(typeof(ArmorStand), "UpdateVisual").Invoke(armor, null);
            Debug.Log("STAND DUST dressed armor stand: " + string.Join("+", armor.m_slots.Select(s => s.m_currentItemName)));
        }
    }

    private static IEnumerator Structure(GameObject worker, MonoBehaviour dust, MonoBehaviour duster, ZDO data, float total, Piece piece, Scene scene)
    {
        var type = dust.GetType();
        var animator = worker.GetComponentInChildren<Animator>();
        var bones = new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Head, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.LeftFoot }.Select(animator.GetBoneTransform).ToArray();
        var rot = bones.Select(b => b.localRotation).ToArray(); var pos = bones.Select(b => b.localPosition).ToArray();
        void At(float seconds) => data.Set("BH_standDustStart", ZNet.instance.GetTime().Ticks - (long)(seconds * TimeSpan.TicksPerSecond));
        At(1.6f);
        AccessTools.Method(type, "LateUpdate").Invoke(dust, null);
        if (Quaternion.Angle(rot[3], bones[3].localRotation) < 1) throw new Exception("Stand dusting did not move the working arm");
        var tool = (Transform)AccessTools.Property(duster.GetType(), "Tool").GetValue(duster, null);
        if (!(bool)AccessTools.Property(duster.GetType(), "Lent").GetValue(duster, null) || tool.parent.name != "BH_DusterGrip")
            throw new Exception("Duster was not taken into the hand");
        AccessTools.Method(type, "Update").Invoke(dust, null);
        for (var i = 0; i < bones.Length; i++)
            if (Quaternion.Angle(rot[i], bones[i].localRotation) > .01f || Vector3.Distance(pos[i], bones[i].localPosition) > .0001f)
                throw new Exception("Stand dusting left bone posed: " + bones[i].name);
        Debug.Log("STAND DUST CHECK PASS: pose applied and every body bone restored");
        At(total + .2f);
        AccessTools.Method(type, "LateUpdate").Invoke(dust, null);
        if ((bool)AccessTools.Property(duster.GetType(), "Lent").GetValue(duster, null) || data.GetLong("BH_standDustStart") != 0)
            throw new Exception("Finished bout did not return the duster or clear its start");
        AccessTools.Method(duster.GetType(), "LateUpdate").Invoke(duster, null);
        if (tool.parent.name != "BH_DusterLoop") throw new Exception("Duster was not returned to the belt loop");
        Debug.Log("STAND DUST CHECK PASS: finished bout returns the duster to the belt and clears its start");
        data.Set("BH_returning", true); At(1.2f);
        AccessTools.Method(type, "LateUpdate").Invoke(dust, null);
        data.Set("BH_returning", false);
        if (data.GetLong("BH_standDustStart") != 0) throw new Exception("Dismissal did not cancel stand dusting");
        AccessTools.Method(type, "Update").Invoke(dust, null);
        Debug.Log("STAND DUST CHECK PASS: dismissal cancels the bout");
        var stand = piece.GetComponent<ItemStand>();
        if (stand)
        {
            var plan = AccessTools.Method(type, "Preview").Invoke(dust, new object[] { piece, -1, 3 });
            AccessTools.Method(type, "BeginNow").Invoke(dust, new object[] { piece, plan, 3 }); At(1.2f);
            AccessTools.Method(type, "LateUpdate").Invoke(dust, null);
            AccessTools.Method(type, "Update").Invoke(dust, null);
            stand.m_currentItemName = "$item_shield_wood_changed";
            AccessTools.Field(type, "signatureCheck").SetValue(dust, 0f);
            AccessTools.Method(type, "LateUpdate").Invoke(dust, null);
            if (data.GetLong("BH_standDustStart") != 0) throw new Exception("Changed display did not cancel stand dusting");
            AccessTools.Method(type, "Update").Invoke(dust, null);
            Dress(piece.gameObject, scene);
            Debug.Log("STAND DUST CHECK PASS: a replaced displayed item cancels the stale trajectory");
        }
        yield return null;
    }

    private static Bounds Bounds(GameObject obj)
    {
        var renderers = obj.GetComponentsInChildren<Renderer>().Where(r => r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer)).ToArray();
        if (renderers.Length == 0) return new Bounds(obj.transform.position, Vector3.one * .1f);
        var b = renderers[0].bounds; foreach (var r in renderers.Skip(1)) b.Encapsulate(r.bounds);
        return b;
    }

    private static void Cleanup(List<GameObject> staged)
    {
        foreach (var g in staged)
        {
            if (!g) continue;
            if (g.GetComponent<ZNetView>() && g.GetComponent<ZNetView>().IsValid()) ZNetScene.instance.Destroy(g);
            else UnityEngine.Object.Destroy(g);
        }
    }
}
