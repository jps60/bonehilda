using System;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Entities;
using UnityEngine;

namespace Bonehilda;

// Geometry gathered once per bout: the displayed model's outer bounds in a frame
// facing the maid, its classification, and a sampled contact path snapped to the
// visible silhouette with the duster handle kept outside it.
internal sealed class StandDustPlan
{
    internal const float Rate = 30f, Clearance = .018f, LiftDistance = .075f, HandleLength = .50f;
    internal Piece Piece = null!;
    internal string Kind = "", Display = "", Signature = "";
    internal DustMount Mount;
    internal DustHeight Height;
    internal DustShape Shape;
    internal DustFamily Family;
    internal Vector3 Center, Right, Normal, Min, Max, StandPoint, Outward;
    internal float Working, Total, FeetY, ShoulderHeight;
    internal Vector3[] Contact = Array.Empty<Vector3>(), Surface = Array.Empty<Vector3>(), Handle = Array.Empty<Vector3>(), Stroke = Array.Empty<Vector3>();
    internal float[] Touch = Array.Empty<float>();
    internal int Snapped, Air, Unsafe, Trimmed;
    internal bool MeshProbes;
    // Every pass of the bout, in order; the first is Family.
    internal DustFamily[] Passes = Array.Empty<DustFamily>();
    internal string Chain => StandDustPolicy.Encode(Passes);
    // Per family: the tip zone's match coefficient (-1 = not evaluated), its two
    // factors, and whether her posture allows the family here.
    internal float[] Scores = Filled(-1f), SurfaceFit = Filled(0f), SizeFit = Filled(0f);
    internal bool[] Allowed = new bool[StandDustPolicy.FamilyCount];
    private static float[] Filled(float v) { var a = new float[StandDustPolicy.FamilyCount]; for (var i = 0; i < a.Length; i++) a[i] = v; return a; }
    private static readonly string[] FamilyNames = { "flicks", "broad", "rim", "wipe", "overhead" };
    internal string MatchSummary => string.Join(" ", Scores.Select((s, f) => s < 0 ? null : FamilyNames[f] + "=" + s.ToString("F2") + (Allowed[f] ? "" : "(x)")).Where(x => x != null));

    internal string Describe => $"{Kind} '{Utils.GetPrefabName(Piece.gameObject)}' display={(Display.Length == 0 ? "stand" : Display)} mount={Mount} height={Height} shape={Shape} family={Family} "
        + $"{(Upright ? "upright " : "")}size={(Max - Min).ToString("F2")} passes={string.Join(">", Passes.Select(p => FamilyNames[(int)p]))} "
        + $"match=[{MatchSummary}] samples={Contact.Length} snapped={Snapped} air={Air} handleUnsafe={Unsafe} trimmedAxes={Trimmed} meshProbes={MeshProbes}";

    internal static StandDustPlan? Build(Piece piece, Vector3 outward, float shoulderHeight, int family, int seed, float feetHint, string? chain = null, bool survey = false)
    {
        if (!piece) return null;
        var prefab = Utils.GetPrefabName(piece.gameObject);
        var stand = piece.GetComponent<ItemStand>();
        var armor = piece.GetComponent<ArmorStand>();
        var kind = StandDustPolicy.Kind(prefab, stand, armor, piece.GetComponent<PrivateArea>(), piece.GetComponent<Container>());
        if (kind == null && survey) kind = "survey";
        if (kind == null) return null;
        var plan = new StandDustPlan { Piece = piece, Kind = kind, ShoulderHeight = shoulderHeight };
        var renderers = DisplayRenderers(piece, stand, armor, out plan.Display, out plan.Signature);
        if (renderers.Count == 0) return null;
        plan.Mount = stand ? (stand.m_orientationType == ItemStand.Orientation.Horizontal || prefab.EndsWith("h", StringComparison.Ordinal)
                ? DustMount.Horizontal : DustMount.Vertical)
            : kind == "crystal wall" || kind == "adornment" ? DustMount.Vertical : DustMount.Freestanding;

        // Snap the facing to the nearest horizontal axis of the piece so the near
        // face lines up with walls, plaques and chest fronts.
        outward.y = 0;
        if (outward.sqrMagnitude < .0001f) outward = piece.transform.forward;
        outward.Normalize();
        var best = -2f; var normal = outward;
        foreach (var axis in new[] { piece.transform.forward, -piece.transform.forward, piece.transform.right, -piece.transform.right })
        {
            var flat = new Vector3(axis.x, 0, axis.z);
            if (flat.sqrMagnitude < .01f) continue;
            flat.Normalize();
            var dot = Vector3.Dot(flat, outward);
            if (dot > best) { best = dot; normal = flat; }
        }
        var points = new List<Vector3>(4096);
        foreach (var renderer in renderers) Vertices(renderer, points);
        if (points.Count == 0) return null;
        // Remote clients rebuild the plan from this approach direction, so it is
        // stored as is: the final Normal can be reframed (protruding carvings,
        // long items lying flat) and would not reproduce the same plan.
        plan.Outward = outward;
        plan.Frame(points, normal);
        var half = plan.Max;
        // Carvings that jut far out from their wall (the Raven adornment) are
        // dusted along their long side like a freestanding piece, not on the tip.
        if (plan.Mount == DustMount.Vertical && !stand && half.z > 1.6f * half.x) plan.Mount = DustMount.Freestanding;
        // Long displays lying flat (a sword on a horizontal stand) are worked
        // from their long side, not from the tip.
        if (plan.Mount != DustMount.Vertical && half.z > 1.6f * half.x)
        {
            plan.Frame(points, Vector3.Dot(plan.Right, outward) >= 0 ? plan.Right : -plan.Right);
            half = plan.Max;
        }
        // An item standing upright on a horizontal stand is cleaned on its face.
        if (plan.Mount == DustMount.Horizontal && half.y > 1.3f * Mathf.Max(half.x, half.z)) { plan.Mount = DustMount.Vertical; plan.Upright = true; }
        normal = plan.Normal;
        var roundness = 0f;
        foreach (var p in points)
        {
            var d = p - plan.Center;
            var x = Vector3.Dot(d, plan.Right) / Mathf.Max(.01f, half.x);
            var z = Vector3.Dot(d, normal) / Mathf.Max(.01f, half.z);
            roundness = Mathf.Max(roundness, x * x + z * z);
        }

        // Stand back from the near face, offset left so the right arm is centred.
        var height0 = plan.Mount == DustMount.Vertical ? plan.Center.y : Mathf.Min(plan.Center.y + half.y, plan.Center.y + .25f);
        var guessFeet = Floor(plan.Center + normal * (half.z + .45f), piece, feetHint);
        plan.Height = StandDustPolicy.Height(height0 - guessFeet, shoulderHeight);
        plan.Shape = StandDustPolicy.Shape(2 * half.x, 2 * half.y, 2 * half.z, roundness);
        // Her idle stride puts the front foot well ahead of her root; keep that toe
        // clear. Scaled from shoulder height so every client derives the same spot.
        var toe = shoulderHeight * .28f;
        var stand0 = plan.Center + normal * (half.z + Mathf.Max(StandDustPolicy.Standoff(plan.Height) + StandDustPolicy.WallStandoff(plan.Wall, plan.Height), toe + .16f)) - plan.Right * StandDustPolicy.SideStep(plan.Height);
        plan.FeetY = Floor(stand0, piece, guessFeet);
        plan.StandPoint = new Vector3(stand0.x, plan.FeetY, stand0.z);
        plan.Height = StandDustPolicy.Height(height0 - plan.FeetY, shoulderHeight);

        bool narrow = 2 * half.x < .28f, mirror = (seed & 4) != 0;
        using var probes = new DisplayProbes(renderers, piece);
        plan.MeshProbes = probes.FromMeshes;
        plan.probesForMatch = probes;
        // A chain from the bout's owner is used as given. Otherwise each family's
        // tip zone is matched to this display, and the family and any further
        // passes are picked by how well they fit.
        var passes = chain == null ? Array.Empty<DustFamily>() : StandDustPolicy.Decode(chain, family);
        if (passes.Length == 0)
        {
            for (var f = 0; f < StandDustPolicy.FamilyCount; f++)
            {
                plan.Allowed[f] = StandDustPolicy.Allowed((DustFamily)f, plan.Mount, plan.Height, plan.Shape, plan.Wall, half.x, Mathf.Max(half.x, half.z));
                if (!plan.Allowed[f] && !survey) { plan.Scores[f] = -1; continue; }
                plan.Scores[f] = plan.Match(StandDustPolicy.Path((DustFamily)f, plan.Mount, narrow, mirror), out plan.SurfaceFit[f], out plan.SizeFit[f]);
            }
            var usable = plan.Scores.Select((s, f) => plan.Allowed[f] ? s : -1f).ToArray();
            var first = family >= 0 && family < StandDustPolicy.FamilyCount ? (DustFamily)family
                : StandDustPolicy.Pick(usable, plan.Mount, plan.Height, plan.Shape, seed, 1);
            passes = StandDustPolicy.Chain(first, usable, plan.Mount, plan.Height, plan.Shape, seed);
        }
        plan.Passes = passes;
        plan.Family = passes[0];
        var keys = StandDustPolicy.Passes(passes, plan.Mount, narrow, mirror);
        plan.Working = StandDustPolicy.WorkingSeconds(keys);
        plan.Total = StandDustPolicy.TotalSeconds(keys);
        plan.Sample(keys, probes);
        plan.probesForMatch = null;
        return plan;
    }

    internal bool Upright;
    // A face on a wall (wall stands, adornments, crystal walls), not an item
    // standing upright on a floor or table stand.
    internal bool Wall => Mount == DustMount.Vertical && !Upright;

    private void Frame(List<Vector3> points, Vector3 normal)
    {
        Normal = normal;
        Right = Vector3.Cross(Vector3.up, -normal).normalized;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
        foreach (var p in points)
        {
            var local = new Vector3(Vector3.Dot(p, Right), p.y, Vector3.Dot(p, normal));
            min = Vector3.Min(min, local); max = Vector3.Max(max, local);
        }
        var mid = (min + max) * .5f;
        Center = Right * mid.x + Vector3.up * mid.y + normal * mid.z;
        Min = min - mid; Max = max - mid;
    }

    // Valheim imports differ in where unit scale lives. Bake once, then pick the
    // placement whose bounds agree with the renderer's own world bounds.
    private static bool Geometry(Renderer renderer, out Mesh? mesh, out Matrix4x4 matrix, out bool owned)
    {
        mesh = null; owned = false; matrix = renderer.transform.localToWorldMatrix;
        if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh)
        {
            try { mesh = new Mesh(); skin.BakeMesh(mesh); owned = true; }
            catch { if (mesh) UnityEngine.Object.Destroy(mesh); mesh = null; owned = false; return false; }
            var unscaled = Matrix4x4.TRS(renderer.transform.position, renderer.transform.rotation, Vector3.one);
            var world = renderer.bounds;
            var localBounds = mesh.bounds;
            float Score(Matrix4x4 m)
            {
                var b = Transform(localBounds, m);
                return Mathf.Abs(Mathf.Log((b.size.magnitude + .001f) / (world.size.magnitude + .001f)))
                    + (b.center - world.center).magnitude / Mathf.Max(.1f, world.size.magnitude);
            }
            if (Score(unscaled) < Score(matrix)) matrix = unscaled;
            return mesh.vertexCount > 0;
        }
        if (renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
            mesh = filter.sharedMesh.isReadable ? filter.sharedMesh : GpuCopy(filter.sharedMesh);
        return mesh != null && mesh.vertexCount > 0;
    }

    // Many newer items ship meshes without a CPU copy, so the plan could not see
    // their surface and fell back to the stand's collider. Read positions and
    // triangles back from the GPU once per mesh into a readable copy.
    private static readonly Dictionary<Mesh, Mesh?> gpuCopies = new Dictionary<Mesh, Mesh?>();
    internal static int GpuCopies, GpuCopyFailures;
    private static Mesh? GpuCopy(Mesh source)
    {
        if (gpuCopies.TryGetValue(source, out var cached)) return cached;
        Mesh? copy = null;
        try
        {
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null
                && source.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Position)
                && source.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.Position) == UnityEngine.Rendering.VertexAttributeFormat.Float32
                && source.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.Position) >= 3)
            {
                var stream = source.GetVertexAttributeStream(UnityEngine.Rendering.VertexAttribute.Position);
                var offset = source.GetVertexAttributeOffset(UnityEngine.Rendering.VertexAttribute.Position);
                var stride = source.GetVertexBufferStride(stream);
                var count = source.vertexCount;
                var raw = new byte[stride * count];
                using (var vertices = source.GetVertexBuffer(stream)) vertices.GetData(raw);
                var positions = new Vector3[count];
                for (var i = 0; i < count; i++)
                    positions[i] = new Vector3(BitConverter.ToSingle(raw, i * stride + offset), BitConverter.ToSingle(raw, i * stride + offset + 4), BitConverter.ToSingle(raw, i * stride + offset + 8));
                var wide = source.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32;
                var indexCount = 0;
                for (var s = 0; s < source.subMeshCount; s++) indexCount = Math.Max(indexCount, (int)(source.GetIndexStart(s) + source.GetIndexCount(s)));
                var indexBytes = new byte[indexCount * (wide ? 4 : 2)];
                using (var indices = source.GetIndexBuffer()) indices.GetData(indexBytes, 0, 0, indexBytes.Length);
                var triangles = new List<int>(indexCount);
                for (var s = 0; s < source.subMeshCount; s++)
                {
                    if (source.GetTopology(s) != MeshTopology.Triangles) continue;
                    int start = (int)source.GetIndexStart(s), end = start + (int)source.GetIndexCount(s), baseVertex = (int)source.GetBaseVertex(s);
                    for (var i = start; i < end; i++)
                    {
                        var index = (wide ? (int)BitConverter.ToUInt32(indexBytes, i * 4) : BitConverter.ToUInt16(indexBytes, i * 2)) + baseVertex;
                        triangles.Add(index < count ? index : 0);
                    }
                }
                // A read that came back empty (all zero) is not a mesh.
                if (triangles.Count >= 3 && positions.Any(p => p.sqrMagnitude > 1e-8f))
                {
                    copy = new Mesh { name = "BH_" + source.name, hideFlags = HideFlags.DontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    copy.vertices = positions; copy.SetTriangles(triangles, 0); copy.RecalculateBounds();
                    // The read must agree with the mesh's own bounds, or it is discarded.
                    if ((copy.bounds.size - source.bounds.size).magnitude > .05f * source.bounds.size.magnitude + .01f) { UnityEngine.Object.Destroy(copy); copy = null; }
                }
            }
        }
        catch (Exception e) { if (copy) UnityEngine.Object.Destroy(copy); copy = null; Plugin.Instance.LogInfo("Stand dusting could not read mesh " + source.name + ": " + e.Message); }
        if (copy) GpuCopies++; else GpuCopyFailures++;
        gpuCopies[source] = copy;
        return copy;
    }

    private static Bounds Transform(Bounds local, Matrix4x4 m)
    {
        var b = new Bounds(m.MultiplyPoint3x4(local.center), Vector3.zero);
        for (var c = 0; c < 8; c++)
            b.Encapsulate(m.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1))));
        return b;
    }

    private static List<Renderer> DisplayRenderers(Piece piece, ItemStand? stand, ArmorStand? armor, out string display, out string signature)
    {
        display = ""; signature = "";
        IEnumerable<Renderer> source = piece.GetComponentsInChildren<Renderer>();
        if (stand)
        {
            display = stand!.m_currentItemName ?? "";
            signature = display + "/" + stand.m_visualVariant + "/" + stand.m_orientation;
            if (stand.m_visualItem)
            {
                var item = stand.m_visualItem.GetComponentsInChildren<Renderer>().Where(Usable).ToList();
                var size = item.Count == 0 ? Vector3.zero : item.Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; }).size;
                if (size.magnitude > .08f) source = item;
            }
        }
        if (armor)
        {
            display = string.Join("+", armor!.m_slots.Where(s => !string.IsNullOrEmpty(s.m_currentItemName)).Select(s => s.m_currentItemName));
            signature = display + "/" + armor.m_pose;
        }
        var lower = new HashSet<Renderer>();
        foreach (var group in piece.GetComponentsInChildren<LODGroup>())
        {
            var levels = group.GetLODs();
            for (var i = 1; i < levels.Length; i++) foreach (var r in levels[i].renderers) if (r) lower.Add(r);
        }
        return source.Where(r => Usable(r) && !lower.Contains(r)).ToList();
    }

    private static bool Usable(Renderer r) => r && r.enabled && r.gameObject.activeInHierarchy
        && (r is MeshRenderer || r is SkinnedMeshRenderer) && !r.name.StartsWith("BH_", StringComparison.Ordinal);

    private static void Vertices(Renderer renderer, List<Vector3> points)
    {
        if (Geometry(renderer, out var mesh, out var matrix, out var owned))
        {
            var vertices = mesh!.vertices;
            var stride = Mathf.Max(1, vertices.Length / 3000);
            for (var i = 0; i < vertices.Length; i += stride) points.Add(matrix.MultiplyPoint3x4(vertices[i]));
        }
        else
        {
            var b = renderer.bounds;
            for (var c = 0; c < 8; c++)
                points.Add(b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)));
        }
        if (owned && mesh) UnityEngine.Object.Destroy(mesh);
    }
    private static float Floor(Vector3 near, Piece target, float fallback)
    {
        var hits = Physics.RaycastAll(near + Vector3.up * 1.2f, Vector3.down, 3.5f, RepairGeometry.Solids, QueryTriggerInteraction.Ignore)
            .Where(h => h.normal.y > .6f && h.collider.GetComponentInParent<Piece>() != target).ToArray();
        return hits.Length == 0 ? fallback : hits.OrderBy(h => h.distance).First().point.y;
    }

    // The reachable patch of the display a pass works: half sizes and centre.
    private struct Window { internal float Hx, Hy, Hz, Xc, Yc; }
    // Full window half sizes, which the authored paths are drawn for.
    private const float FrontHalfX = .34f, TopHalfX = .44f, HalfY = .40f, HalfZ = .30f;

    private Window Fit(DustFace face, DisplayProbes probes)
    {
        var half = Max;
        // Strokes stay inside a reachable window; large faces are cleaned locally.
        // Tops are worked with a torso turn, so they allow a longer reach.
        var topFace = face == DustFace.Top;
        var hx = Mathf.Min(half.x, topFace ? TopHalfX : FrontHalfX); var hy = Mathf.Min(half.y, HalfY); var hz = Mathf.Min(half.z, HalfZ);
        var low = FeetY + ShoulderHeight * (Height == DustHeight.Overhead ? .95f : .45f);
        var high = FeetY + ShoulderHeight * (Height == DustHeight.Overhead ? 1.45f : 1.12f);
        var yc = Mathf.Clamp(Mathf.Clamp(Center.y, low, high), Center.y + Min.y + hy, Center.y + Max.y - hy);
        if (Height == DustHeight.Overhead) yc = Mathf.Min(Center.y + Max.y - hy, FeetY + ShoulderHeight * 1.30f);
        // On a display larger than the stroke window, work the patch with the most
        // surface in it rather than the bounds' centre, which on open carvings (a
        // raven perched above its bracket) can be empty air.
        var xc = 0f;
        if (!topFace)
        {
            var frontFace = face == DustFace.Front;
            float yMin = Mathf.Max(Center.y + Min.y + hy, low - hy), yMax = Mathf.Min(Center.y + Max.y - hy, high);
            float xMin = frontFace ? Min.x + hx : 0, xMax = frontFace ? Max.x - hx : 0;
            float Score(float x, float y)
            {
                var hits = 0;
                for (var u = -2; u <= 2; u++)
                    for (var v = -1; v <= 1; v++)
                    {
                        var from = new Vector3(Center.x, y + v * hy * .8f, Center.z) + Right * (x + u * hx * .45f) + Normal * (Max.z + .30f);
                        if (probes.Hit(from, -Normal, .30f + 2 * half.z, out _)) hits++;
                    }
                return hits;
            }
            var bestScore = Score(xc, yc) + .5f;
            for (var a = 0; a <= 6; a++)
                for (var b = 0; b <= 6; b++)
                {
                    float x = Mathf.Lerp(xMin, xMax, a / 6f), y = yMax >= yMin ? Mathf.Lerp(yMin, yMax, b / 6f) : yc;
                    var s = Score(x, y) - .02f * (Mathf.Abs(x) + Mathf.Abs(y - yc)) / Mathf.Max(.1f, hx);
                    if (s > bestScore) { bestScore = s; xc = x; yc = y; }
                }
        }
        // A wall face that runs down to the floor is wiped from above shin height;
        // reaching lower folds her arm across her lap in a deep crouch.
        var shin = FeetY + ShoulderHeight * .32f;
        if (Wall && !topFace && yc - hy < shin)
        {
            var top = Mathf.Min(yc + hy, Center.y + Max.y);
            hy = Mathf.Max(.12f, (top - shin) * .5f); yc = Mathf.Max(top, shin + .24f) - hy;
        }
        return new Window { Hx = hx, Hy = hy, Hz = hz, Xc = xc, Yc = yc };
    }

    // Where a path key puts the feathers on the window's outer shell, the face
    // normal there, how deep a probe may look, and the fan's two tangents.
    private void ZonePoint(DustKey key, Window w, out Vector3 p, out Vector3 n, out float depth, out Vector3 t1, out Vector3 t2)
    {
        var half = Max;
        switch (key.Face)
        {
            case DustFace.Top:
                p = Center + Right * (key.A * w.Hx) + Vector3.up * Max.y + Normal * (Max.z - w.Hz * (1 - key.B));
                n = Vector3.up; break;
            case DustFace.Rim:
                var a = Mathf.Max(.04f, half.x); var c = Mathf.Max(.04f, half.z);
                var theta = key.A * Mathf.Min(1f, Mathf.Asin(Mathf.Clamp01(.30f / a)) / 1.25f);
                p = new Vector3(Center.x, w.Yc + key.B * w.Hy, Center.z) + Right * (Mathf.Sin(theta) * a) + Normal * (Mathf.Cos(theta) * c);
                n = (Right * (Mathf.Sin(theta) / a) + Normal * (Mathf.Cos(theta) / c)).normalized; break;
            default:
                p = new Vector3(Center.x, w.Yc + key.B * w.Hy, Center.z) + Right * (w.Xc + key.A * w.Hx) + Normal * Max.z;
                n = Normal; break;
        }
        depth = key.Face == DustFace.Top ? 2 * half.y : key.Face == DustFace.Rim ? Mathf.Max(half.x, half.z) : 2 * half.z;
        switch (key.Face)
        {
            case DustFace.Top: t1 = Right; t2 = Normal; break;
            case DustFace.Rim: t1 = Vector3.up; t2 = Vector3.Cross(Vector3.up, n).normalized; break;
            default: t1 = Right; t2 = Vector3.up; break;
        }
    }

    // Match coefficient of a path to this display: the zone the feather tip
    // sweeps while touching, laid on the display's reachable window, scored by
    // how much of it lies on real surface (0 = all air, 1 = the fan rides the
    // surface throughout), times how little the authored stroke had to shrink
    // to fit the display (a broad sweep squeezed onto a ring is no sweep).
    internal float Match(DustKey[] keys, out float surfaceFit, out float sizeFit)
    {
        surfaceFit = sizeFit = 0;
        if (keys.Length == 0 || probesForMatch == null) return 0;
        var face = keys[0].Face;
        var w = Fit(face, probesForMatch);
        // Only the axes the stroke really travels along count toward shrinking.
        float minA = float.MaxValue, maxA = float.MinValue, minB = float.MaxValue, maxB = float.MinValue;
        foreach (var k in keys)
        {
            if (k.Lift > .5f) continue;
            minA = Mathf.Min(minA, k.A); maxA = Mathf.Max(maxA, k.A); minB = Mathf.Min(minB, k.B); maxB = Mathf.Max(maxB, k.B);
        }
        var shrink = 1f;
        if (face == DustFace.Rim)
        {
            // The rim stroke's travel is its arc, set by the outline's radius.
            shrink = Mathf.Min(1f, Mathf.Max(Max.x, Max.z) / .22f);
            if (maxB - minB > .4f) shrink = Mathf.Min(shrink, w.Hy / HalfY);
        }
        else
        {
            if (maxA - minA > .4f) shrink = Mathf.Min(shrink, w.Hx / (face == DustFace.Top ? TopHalfX : FrontHalfX));
            if (maxB - minB > .4f) shrink = Mathf.Min(shrink, (face == DustFace.Top ? w.Hz / HalfZ : w.Hy / HalfY));
        }
        sizeFit = Mathf.Clamp01((shrink - .12f) / .38f);

        var working = StandDustPolicy.WorkingSeconds(keys);
        var weights = new List<float>(); var insets = new List<float>();
        for (var t = 0f; t <= working; t += .1f)
        {
            var key = StandDustPolicy.Sample(keys, t);
            var weight = 1 - key.Lift;
            if (weight < .5f) continue;
            ZonePoint(key, w, out var p, out var n, out var depth, out var t1, out var t2);
            var inset = float.NaN;
            // The same patch under the fan that the path itself probes.
            foreach (var o in Patch)
                if (probesForMatch.Hit(p + t1 * o.x + t2 * o.y + n * .30f, -n, .30f + depth, out var distance) && (float.IsNaN(inset) || distance - .30f < inset))
                    inset = distance - .30f;
            weights.Add(weight); insets.Add(inset);
        }
        if (weights.Count == 0) return 0;
        // The feathers ride the outermost surface near them; a sample scores by
        // how close the surface under it is to that, and a miss is air.
        float sum = 0, total = 0;
        for (var i = 0; i < insets.Count; i++)
        {
            total += weights[i];
            if (float.IsNaN(insets[i])) continue;
            var outer = insets[i];
            for (var j = Mathf.Max(0, i - 2); j <= Mathf.Min(insets.Count - 1, i + 2); j++)
                if (!float.IsNaN(insets[j])) outer = Mathf.Min(outer, insets[j]);
            var gap = (insets[i] - outer) / .06f;
            sum += weights[i] * Mathf.Exp(-gap * gap);
        }
        surfaceFit = sum / total;
        return surfaceFit * sizeFit;
    }
    private DisplayProbes? probesForMatch;

    private void Sample(DustKey[] keys, DisplayProbes probes)
    {
        var count = Mathf.CeilToInt(Working * Rate) + 1;
        Contact = new Vector3[count]; Surface = new Vector3[count]; Handle = new Vector3[count]; Stroke = new Vector3[count]; Touch = new float[count];
        var half = Max;
        var w = Fit(keys.Length > 0 ? keys[0].Face : DustFace.Front, probes);
        Trimmed = (w.Hx < half.x ? 1 : 0) + (w.Hy < half.y ? 1 : 0) + (w.Hz < half.z ? 1 : 0);
        var depthOffset = new float[count];
        var normals = new Vector3[count];
        var shell = new Vector3[count];
        for (var i = 0; i < count; i++)
        {
            var key = StandDustPolicy.Sample(keys, i / Rate);
            ZonePoint(key, w, out var p, out var n, out var depth, out var t1, out var t2);
            normals[i] = n; shell[i] = p; Touch[i] = 1 - key.Lift;
            // The feather fan is wider than a blade or a rim, so probe a small
            // patch under it and keep the outermost hit.
            var outer = float.NaN;
            foreach (var o in Patch)
            {
                var from = p + t1 * o.x + t2 * o.y + n * .30f;
                if (probes.Hit(from, -n, .30f + depth, out var distance) && (float.IsNaN(outer) || .30f - distance > outer)) outer = .30f - distance;
            }
            depthOffset[i] = outer;
        }
        // Gaps the patch missed take their neighbours' depth instead of
        // dropping to the bounding box, which made the hand bob.
        for (var i = 0; i < count; i++)
        {
            if (!float.IsNaN(depthOffset[i])) { if (Touch[i] > .5f) Snapped++; continue; }
            if (Touch[i] > .5f) Air++;
            int before = i - 1, after = i + 1;
            while (before >= 0 && float.IsNaN(depthOffset[before])) before--;
            while (after < count && float.IsNaN(depthOffset[after])) after++;
            depthOffset[i] = before < 0 && after >= count ? 0f : before < 0 ? Raw(after) : after >= count ? Raw(before)
                : Mathf.Lerp(Raw(before), Raw(after), (i - before) / (float)(after - before));
        }
        float Raw(int k) => depthOffset[k];
        // Follow the outer limit: a windowed maximum rides over gaps between a
        // blade and its guard, then a blur removes the steps it leaves.
        var outerLimit = SlopeLimit(Blur(WindowMax(depthOffset, 5), 3), DepthStep);
        for (var i = 0; i < count; i++)
            Surface[i] = shell[i] + normals[i] * Mathf.Min(0, outerLimit[i]);

        // Handle: from the feathers back toward her right side at a band-specific
        // elevation, so the hand stays low and relaxed. The hand leads the
        // feathers along a stroke. Blocked handles tip toward the face normal.
        // Overhead work keeps the hand out to her right, clear of her face.
        // Overhead keeps the hand out to her right, clear of her face; floor and low
        // work keeps it outside her right leg.
        var flatWall = Wall && Height >= DustHeight.Table && Height != DustHeight.Overhead;
        var body = StandPoint + Right * (flatWall ? .32f : StandDustPolicy.HandSide(Height));
        var elevation = StandDustPolicy.HandleElevation(Height) * Mathf.Deg2Rad;
        var unsafeWeight = new float[count];
        for (var i = 0; i < count; i++)
        {
            var n = normals[i];
            var contact = Surface[i] + n * (Clearance + LiftDistance * (1 - Touch[i]));
            var flat = Vector3.ProjectOnPlane(body - contact, Vector3.up);
            if (flat.sqrMagnitude < .0001f) flat = Normal;
            // Wall faces take a flatter handle so its butt end stays clear of her chest.
            var tilt = flatWall ? Mathf.Min(elevation, 20f * Mathf.Deg2Rad) : elevation;
            // At and above shoulder height the hand drops below the feathers and the
            // duster angles up, instead of the hand rising to her face.
            var shoulderY = FeetY + ShoulderHeight;
            tilt = Mathf.Lerp(tilt, Mathf.Min(tilt, -25f * Mathf.Deg2Rad), Mathf.InverseLerp(shoulderY - .20f, shoulderY + .20f, contact.y));
            var preferred = (flat.normalized * Mathf.Cos(tilt) + Vector3.up * Mathf.Sin(tilt)).normalized;
            var along = Surface[Mathf.Min(count - 1, i + 2)] - Surface[Mathf.Max(0, i - 2)];
            along = Vector3.ProjectOnPlane(along, n) * (Rate / 4f);
            var lead = Vector3.ClampMagnitude(along * .30f, .22f) * Touch[i];
            preferred = (preferred + lead).normalized;
            var safe = false;
            foreach (var weight in new[] { 0f, .30f, .60f, 1f })
            {
                var dir = (preferred * (1 - weight) + n * weight).normalized;
                Handle[i] = dir;
                if (!probes.Hit(contact + dir * .06f, dir, HandleLength, out _)) { safe = true; break; }
            }
            if (!safe) { Unsafe++; unsafeWeight[i] = 1; }
        }
        Handle = Blur(Handle, 4);
        unsafeWeight = Blur(WindowMax(unsafeWeight, 3), 3);
        for (var i = 0; i < count; i++) Touch[i] *= 1 - unsafeWeight[i];
        for (var i = 0; i < count; i++)
            Contact[i] = Surface[i] + normals[i] * (Clearance + LiftDistance * (1 - Touch[i]) + .08f * unsafeWeight[i]);
        for (var i = 0; i < count; i++)
        {
            var d = Contact[Mathf.Min(count - 1, i + 1)] - Contact[Mathf.Max(0, i - 1)];
            Stroke[i] = Vector3.ProjectOnPlane(d, normals[i]);
        }
        // Where she looks and turns: a slow average of the feathers' path, so the
        // head and torso drift with the work instead of twitching with each flick.
        Focus = Blur(Contact, 9);
        normalsCache = normals;
    }

    private static readonly Vector2[] Patch =
    {
        Vector2.zero, new Vector2(0, .025f), new Vector2(0, -.025f), new Vector2(0, .05f), new Vector2(0, -.05f),
        new Vector2(.025f, 0), new Vector2(-.025f, 0)
    };

    // Fastest the feathers may move in or out along the face normal, per sample.
    private const float DepthStep = .025f;

    // Upper envelope with a bounded slope: a step in the surface depth (the
    // carving's near side giving way to a deep section) becomes a ramp, resolved
    // toward the outer surface so the feathers rise early and sink late, never
    // into the display.
    private static float[] SlopeLimit(float[] values, float step)
    {
        var result = (float[])values.Clone();
        for (var i = 1; i < result.Length; i++) result[i] = Mathf.Max(result[i], result[i - 1] - step);
        for (var i = result.Length - 2; i >= 0; i--) result[i] = Mathf.Max(result[i], result[i + 1] - step);
        return result;
    }

    private static float[] WindowMax(float[] values, int radius)
    {
        var result = new float[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var m = float.NegativeInfinity;
            for (var j = Mathf.Max(0, i - radius); j <= Mathf.Min(values.Length - 1, i + radius); j++) m = Mathf.Max(m, values[j]);
            result[i] = m;
        }
        return result;
    }

    private static float Weight(int offset, int radius) { var x = offset / (radius * .5f + .0001f); return Mathf.Exp(-.5f * x * x); }

    private static float[] Blur(float[] values, int radius)
    {
        var result = new float[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            float sum = 0, total = 0;
            for (var j = Mathf.Max(0, i - radius); j <= Mathf.Min(values.Length - 1, i + radius); j++)
            { var w = Weight(j - i, radius); sum += values[j] * w; total += w; }
            result[i] = sum / total;
        }
        return result;
    }

    private static Vector3[] Blur(Vector3[] values, int radius)
    {
        var result = new Vector3[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var sum = Vector3.zero; float total = 0;
            for (var j = Mathf.Max(0, i - radius); j <= Mathf.Min(values.Length - 1, i + radius); j++)
            { var w = Weight(j - i, radius); sum += values[j] * w; total += w; }
            result[i] = sum / total;
        }
        return result;
    }

    private Vector3[] normalsCache = Array.Empty<Vector3>();
    internal Vector3[] Focus = Array.Empty<Vector3>();

    internal void At(float time, out Vector3 contact, out Vector3 normal, out Vector3 handle, out Vector3 stroke, out float touch, out Vector3 focus)
    {
        var f = Mathf.Clamp(time * Rate, 0, Contact.Length - 1);
        var i = Mathf.Min(Contact.Length - 2, Mathf.FloorToInt(f)); var u = f - i;
        if (Contact.Length < 2) i = 0;
        var j = Mathf.Min(Contact.Length - 1, i + 1);
        contact = Vector3.Lerp(Contact[i], Contact[j], u);
        normal = Vector3.Slerp(normalsCache[i], normalsCache[j], u).normalized;
        handle = Vector3.Slerp(Handle[i], Handle[j], u).normalized;
        stroke = Vector3.Lerp(Stroke[i], Stroke[j], u) * Rate * .5f;
        touch = Mathf.Lerp(Touch[i], Touch[j], u);
        focus = Vector3.Lerp(Focus[i], Focus[j], u);
    }

    internal bool Inside(Vector3 world, float margin)
    {
        var d = world - Center;
        var local = new Vector3(Vector3.Dot(d, Right), d.y, Vector3.Dot(d, Normal));
        return local.x > Min.x + margin && local.x < Max.x - margin && local.y > Min.y + margin && local.y < Max.y - margin
            && local.z > Min.z + margin && local.z < Max.z - margin;
    }

    // Temporary mesh colliders for the visible display, disabled and destroyed
    // before the next physics step; physical colliders are only a fallback.
    private sealed class DisplayProbes : IDisposable
    {
        private readonly List<Collider> faces = new List<Collider>();
        private readonly List<GameObject> owned = new List<GameObject>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        internal bool FromMeshes => owned.Count > 0;

        internal DisplayProbes(List<Renderer> renderers, Piece piece)
        {
            foreach (var renderer in renderers)
            {
                if (!Geometry(renderer, out var mesh, out var matrix, out var bakedMesh)) continue;
                if (bakedMesh) meshes.Add(mesh!);
                var probe = new GameObject("BH_DisplayProbe") { layer = 2, hideFlags = HideFlags.DontSave };
                probe.transform.position = matrix.MultiplyPoint3x4(Vector3.zero);
                probe.transform.rotation = matrix.rotation;
                probe.transform.localScale = matrix.lossyScale;
                try
                {
                    var collider = probe.AddComponent<MeshCollider>(); collider.sharedMesh = mesh;
                    faces.Add(collider); owned.Add(probe);
                }
                catch { UnityEngine.Object.Destroy(probe); }
            }
            if (faces.Count == 0) faces.AddRange(piece.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger));
        }

        internal bool Hit(Vector3 from, Vector3 direction, float length, out float distance)
        {
            distance = length; var found = false;
            var ray = new Ray(from, direction);
            foreach (var face in faces)
            {
                if (!face || !face.enabled || !face.Raycast(ray, out var hit, distance)) continue;
                distance = hit.distance; found = true;
            }
            return found;
        }

        public void Dispose()
        {
            foreach (var probe in owned) { probe.GetComponent<Collider>().enabled = false; UnityEngine.Object.Destroy(probe); }
            foreach (var mesh in meshes) UnityEngine.Object.Destroy(mesh);
        }
    }
}

// Manual review draft. Approach, pose and restore only; it never changes
// displayed items, containers, ward or lamp state, ownership, damage or buffs.
internal sealed class StandDustDraft : MonoBehaviour
{
    internal const string StartKey = "BH_standDustStart", TargetKey = "BH_standDustTarget", NormalKey = "BH_standDustNormal",
        FamilyKey = "BH_standDustFamily", SeedKey = "BH_standDustSeed", ChainKey = "BH_standDustChain", SecondsKey = "BH_standDustSeconds", ShoulderKey = "BH_standDustShoulder";
    private Maid maid = null!;
    private ZNetView view = null!;
    private FeatherDuster duster = null!;
    private Transform spine = null!, head = null!, shoulder = null!, elbow = null!, hand = null!;
    private Transform freeArm = null!, freeElbow = null!, freeHand = null!, freeThigh = null!, freeKnee = null!;
    private Transform hips = null!, rightThigh = null!, rightKnee = null!, leftFoot = null!, rightFoot = null!;
    private DustingStance stance = null!;
    private Quaternion spineRest, headRest, shoulderRest, elbowRest, handRest, freeArmRest, freeElbowRest, freeHandRest;
    private bool posed, lent;
    private StandDustPlan? plan;
    private long planStart;
    private float lastTouch, signatureCheck;
    private Piece? pending;
    private StandDustPlan? pendingPlan;
    private float pendingDeadline, arrived;
    internal float ContactError { get; private set; }
    internal float ReachBend { get; private set; }
    // Distance from her wrist to the feather fan, measured while she holds the
    // duster; used to place the wrist for the reach fit.
    private float featherReach = .48f;
    internal int HandleInside { get; private set; }
    internal int BodyClip { get; private set; }
    internal int StandClip { get; private set; }

    private static Vector3 Cubic(Vector3 a, Vector3 c1, Vector3 c2, Vector3 b, float t)
        => Bezier(Vector3.Lerp(a, c1, t), Vector3.Lerp(c1, c2, t), Vector3.Lerp(c2, b, t), t);

    private static Vector3 Bezier(Vector3 a, Vector3 control, Vector3 b, float t)
        => Vector3.Lerp(Vector3.Lerp(a, control, t), Vector3.Lerp(control, b, t), t);

    // Points along the forearm, hand and duster that must stay outside her body.
    private Vector3[] ArmPoints(Transform? tool)
    {
        var list = new List<Vector3> { elbow.position, Vector3.Lerp(elbow.position, hand.position, .33f),
            Vector3.Lerp(elbow.position, hand.position, .66f), hand.position,
            Vector3.Lerp(shoulder.position, elbow.position, .6f) };
        if (tool)
            for (var k = 1; k <= 5; k++) list.Add(tool!.TransformPoint(Vector3.up * (.09f * k)));
        return list.ToArray();
    }

    private static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a; var t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
        return a + ab * t;
    }

    // Deepest penetration of any point into a simple body model (torso and
    // pelvis capsule, head sphere, thigh capsules), and the direction out.
    private int lastPart;
    internal string BodyClipDetail { get; private set; } = "";
    private float Penetration(Vector3[] points, float scale, out Vector3 away)
    {
        var outward = transform.right; var deepest = 0f;
        var neck = head.position - Vector3.up * (.12f * scale);
        var crown = head.position + Vector3.up * (.05f * scale);
        var starts = new[] { hips.position, crown, rightThigh.position, freeThigh.position };
        var ends = new[] { neck, crown, rightKnee.position, freeKnee.position };
        var radii = new[] { .15f, .13f, .08f, .08f };
        foreach (var p in points)
            for (var part = 0; part < starts.Length; part++)
            {
                var offset = p - Closest(p, starts[part], ends[part]);
                var depth = radii[part] * scale - offset.magnitude;
                if (part == 0 && offset.sqrMagnitude > 1e-8f)
                {
                    // Her torso is an oval, shallower front to back than side to
                    // side: an arm reaching across the front of her chest is clear.
                    var axis = (ends[0] - starts[0]).normalized;
                    var lateral = Vector3.ProjectOnPlane(shoulder.position - freeArm.position, axis).normalized;
                    var front = Vector3.Cross(lateral, axis);
                    float x = Vector3.Dot(offset, lateral) / (.16f * scale), z = Vector3.Dot(offset, front) / (.11f * scale);
                    // Rounded ends: a point beyond the neck or below the hips is outside
                    // once it is clear of the end along the body's axis too.
                    var along = Vector3.Dot(p - starts[0], axis); var length = Vector3.Distance(starts[0], ends[0]);
                    var a = (along > length ? along - length : along < 0 ? -along : 0) / (.10f * scale);
                    var ellipse = Mathf.Sqrt(x * x + z * z + a * a);
                    depth = ellipse < 1 ? offset.magnitude / Mathf.Max(ellipse, 1e-4f) - offset.magnitude : -1f;
                }
                if (depth <= deepest) continue;
                deepest = depth; lastPart = part;
                var flat = Vector3.ProjectOnPlane(offset, Vector3.up);
                // Torso hits push the elbow out to her right side along the shoulder
                // line; pushing it straight out from the spine walked it round to the
                // front of her chest.
                outward = part == 0 ? Vector3.ProjectOnPlane(shoulder.position - freeArm.position, Vector3.up).normalized
                    : flat.sqrMagnitude > 1e-6f ? flat.normalized : transform.right;
            }
        away = outward;
        return deepest;
    }
    internal StandDustPlan? Plan => plan;
    internal static string LastDiagnostic = "";

    internal bool Busy => pending || Running;
    private bool Running
    {
        get
        {
            if (!view || !view.IsValid() || !ZNet.instance) return false;
            var start = view.GetZDO().GetLong(StartKey);
            // Chained passes make bouts longer than one pass; the owner stores the length.
            var seconds = view.GetZDO().GetFloat(SecondsKey, 9f) + .5f;
            return start != 0 && (ZNet.instance.GetTime().Ticks - start) < seconds * TimeSpan.TicksPerSecond;
        }
    }

    private bool CanRun => maid.AvailableForSocial && SessionSupport.Active && !maid.GetComponent<Character>().IsDead()
        && !maid.GetComponent<MaidSeating>().Attached && view.GetZDO().GetString("BH_idleEmote").Length == 0
        && GetComponent<RugSweepDraft>()?.HoldIdle != true
        && (view.GetZDO().GetLong(FeatherDuster.StartKey) == 0
            || (ZNet.instance.GetTime().Ticks - view.GetZDO().GetLong(FeatherDuster.StartKey)) / (double)TimeSpan.TicksPerSecond >= FeatherDuster.Seconds);

    private void Start()
    {
        maid = GetComponent<Maid>(); view = GetComponent<ZNetView>(); duster = GetComponent<FeatherDuster>();
        var animator = GetComponentInChildren<Animator>();
        spine = animator.GetBoneTransform(HumanBodyBones.Spine); head = animator.GetBoneTransform(HumanBodyBones.Head);
        shoulder = animator.GetBoneTransform(HumanBodyBones.RightUpperArm); elbow = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        freeArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm); freeElbow = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        freeHand = animator.GetBoneTransform(HumanBodyBones.LeftHand); freeThigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        freeKnee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        rightThigh = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg); rightKnee = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot); rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        stance = new DustingStance(animator);
    }

    internal float ShoulderHeight => shoulder ? shoulder.position.y - transform.position.y : 1.3f;

    internal StandDustPlan? Preview(Piece piece, int family, int seed)
        => StandDustPlan.Build(piece, transform.position - piece.transform.position, ShoulderHeight, family, seed, transform.position.y);

    // Owner request: walk to the planned stance, face the display, then start.
    internal StandDustPlan? Request(Piece piece, int family)
    {
        if (!view.IsOwner() || !CanRun || Busy) return null;
        var seed = UnityEngine.Random.Range(0, 1 << 20);
        var built = Preview(piece, family, seed);
        if (built == null) return null;
        pending = piece; pendingPlan = built; pendingDeadline = Time.time + 15f; arrived = 0;
        var data = view.GetZDO();
        data.Set(FamilyKey, (int)built.Family); data.Set(SeedKey, seed); data.Set(NormalKey, built.Outward); data.Set(ShoulderKey, built.ShoulderHeight);
        data.Set(ChainKey, built.Chain); data.Set(SecondsKey, built.Total);
        return built;
    }

    // Start immediately from the current spot (review captures and tests).
    internal bool BeginNow(Piece piece, StandDustPlan built, int seed)
    {
        if (!view.IsOwner()) return false;
        var data = view.GetZDO();
        data.Set(ShooGesture.StartKey, 0L);
        data.Set(FamilyKey, (int)built.Family); data.Set(SeedKey, seed); data.Set(NormalKey, built.Outward); data.Set(ShoulderKey, built.ShoulderHeight);
        data.Set(ChainKey, built.Chain); data.Set(SecondsKey, built.Total);
        data.Set(TargetKey, piece.GetComponent<ZNetView>().GetZDO().m_uid);
        data.Set(StartKey, ZNet.instance.GetTime().Ticks);
        plan = built; planStart = data.GetLong(StartKey);
        LastDiagnostic = built.Describe;
        return true;
    }

    internal void Cancel(string reason)
    {
        if (pending || Running) Plugin.Instance.LogInfo("Stand dusting draft stopped: " + reason);
        pending = null; pendingPlan = null;
        if (view && view.IsValid() && view.IsOwner() && view.GetZDO().GetLong(StartKey) != 0) view.GetZDO().Set(StartKey, 0L);
    }

    // Called from the maid's idle tick on the owner. True while this draft holds idle.
    internal bool Hold(MonsterAI ai, float delta)
    {
        if (!view || !view.IsValid() || !view.IsOwner()) return false;
        if (Running)
        {
            maid.StopNavigation(); ai.StopMoving();
            if (plan != null) ai.LookAt(plan.Center);
            return true;
        }
        if (!pending) { pending = null; return false; }
        if (Time.time > pendingDeadline || !CanRun || pendingPlan == null) { Cancel("approach timed out or interrupted"); return false; }
        var target = pendingPlan.StandPoint;
        var flat = target - transform.position; flat.y = 0;
        if (flat.magnitude > .22f && arrived == 0)
        {
            maid.Navigate(target, delta, .1f, flat.magnitude < 2f);
            return true;
        }
        if (arrived == 0) arrived = Time.time;
        maid.StopNavigation(); ai.StopMoving(); ai.LookAt(pendingPlan.Center);
        var facing = Vector3.Angle(new Vector3(transform.forward.x, 0, transform.forward.z), -pendingPlan.Normal);
        if (facing > 14f && Time.time - arrived < 1.6f) return true;
        // Re-plan from where she actually stopped; keep the chosen family.
        var seed = view.GetZDO().GetInt(SeedKey);
        var built = StandDustPlan.Build(pending!, pendingPlan.Outward, pendingPlan.ShoulderHeight, (int)pendingPlan.Family, seed, transform.position.y, pendingPlan.Chain) ?? pendingPlan;
        var piece = pending!;
        pending = null; pendingPlan = null;
        BeginNow(piece, built, seed);
        WorkSounds.IdleVoice(maid, .6f);
        return true;
    }

    private void Update() => Restore();
    private void OnDisable() { Restore(); ReturnTool(); }

    private void Restore()
    {
        if (!posed) return;
        stance.Restore();
        spine.localRotation = spineRest; head.localRotation = headRest;
        shoulder.localRotation = shoulderRest; elbow.localRotation = elbowRest; hand.localRotation = handRest;
        freeArm.localRotation = freeArmRest; freeElbow.localRotation = freeElbowRest; freeHand.localRotation = freeHandRest;
        duster.Grip?.Restore();
        duster.RestoreBelt();
        posed = false;
    }

    // Hand the duster back to its belt loop. The stow path ends with the duster
    // exactly at the loop, so the switch is invisible.
    private void ReturnTool()
    {
        if (!lent || !duster) return;
        duster.Lent = false; lent = false;
        var tool = duster.Tool; var belt = duster.Belt;
        if (tool && belt && tool!.parent != belt)
        {
            tool.SetParent(belt, true); tool.localPosition = Vector3.zero; tool.localRotation = Quaternion.identity;
        }
    }

    private void LateUpdate()
    {
        if (!view || !view.IsValid() || !ZNet.instance || !spine) return;
        var data = view.GetZDO();
        if (pending && view.IsOwner() && !CanRun) Cancel("interrupted before starting");
        var start = data.GetLong(StartKey);
        if (start == 0) { ReturnTool(); return; }
        var elapsed = (float)((ZNet.instance.GetTime().Ticks - start) / (double)TimeSpan.TicksPerSecond);
        if (plan == null || planStart != start)
        {
            plan = null; planStart = start;
            var obj = ZNetScene.instance ? ZNetScene.instance.FindInstance(data.GetZDOID(TargetKey)) : null;
            var piece = obj ? obj!.GetComponent<Piece>() : null;
            var normal = data.GetVec3(NormalKey, transform.forward * -1f);
            // The owner's shoulder height: hers sways with the idle pose, and a display
            // near a band edge would otherwise get a different plan.
            if (piece) plan = StandDustPlan.Build(piece!, normal, data.GetFloat(ShoulderKey, ShoulderHeight), data.GetInt(FamilyKey), data.GetInt(SeedKey), transform.position.y, data.GetString(ChainKey));
            if (plan == null) { if (view.IsOwner()) Cancel("target unavailable"); ReturnTool(); return; }
        }
        if (elapsed < 0 || elapsed >= plan.Total)
        {
            ReturnTool();
            if (view.IsOwner() && elapsed >= plan.Total) data.Set(StartKey, 0L);
            return;
        }
        if (!plan.Piece || !CanRun) { if (view.IsOwner()) Cancel("target removed or maid busy"); ReturnTool(); return; }
        if (Time.time > signatureCheck)
        {
            signatureCheck = Time.time + .5f;
            var stand = plan.Piece.GetComponent<ItemStand>(); var armor = plan.Piece.GetComponent<ArmorStand>();
            var now = stand ? (stand!.m_currentItemName ?? "") + "/" + stand.m_visualVariant + "/" + stand.m_orientation
                : armor ? string.Join("+", armor!.m_slots.Where(s => !string.IsNullOrEmpty(s.m_currentItemName)).Select(s => s.m_currentItemName)) + "/" + armor.m_pose : "";
            if (now != plan.Signature) { if (view.IsOwner()) Cancel("displayed item changed"); ReturnTool(); return; }
        }
        Pose(plan, elapsed);
    }

    private static float Ease(float from, float to, float x) => Mathf.SmoothStep(0, 1, Mathf.Clamp01((x - from) / (to - from)));

    // The fan's middle, pushed out to its outermost feather along the surface
    // normal. Tracking one extreme feather hopped between vanes as the duster
    // turned and jerked the wrist sideways.
    private static Vector3 Fan(Transform tool, Transform plume, Vector3 normal)
    {
        var center = Vector3.Lerp(tool.TransformPoint(Vector3.up * .45f), plume.TransformPoint(Vector3.up * .23f), .84f);
        var outer = DusterPlume.Extreme(tool, plume, -normal);
        return center - normal * Vector3.Dot(outer - center, -normal);
    }

    private void Pose(StandDustPlan plan, float elapsed)
    {
        var tool = duster.Tool; var plume = duster.Plume; var grip = duster.Grip; var belt = duster.Belt;
        if (!tool || !plume || grip == null || !belt) return;
        var socket = grip.Socket;
        // Draw and stow share one timeline: e runs 0 -> 1 while drawing, stays 1
        // while working and runs 1 -> 0 while stowing. The loop hangs on her left
        // hip (her hammer is on the right): her left hand lifts the duster out and
        // offers it in front of her, the right hand takes it there at Grab and
        // carries it to the first stroke. Stowing runs the same in reverse.
        var e = Mathf.Clamp01(Mathf.Min(elapsed / StandDustPolicy.Settle, (plan.Total - elapsed) / StandDustPolicy.Recover));
        const float grab = StandDustPolicy.Grab;
        var carry = Ease(grab, 1, e);
        var body = Ease(0, 1, e);
        var holding = e >= grab;
        var scale = ShoulderHeight / 1.35f;
        var lift = Ease(.16f, grab, e);
        {
            var f = transform.forward; var r = transform.right;
            var loop = belt!.position; var loopRotation = belt.rotation;
            var handoff = hips.position + (f * .40f + Vector3.up * .14f + r * .02f) * scale;
            var pass = loop + (f * .16f + Vector3.up * .05f) * scale;
            // Offered handle-first to the right hand, feathers out ahead and to her left.
            var offered = Quaternion.FromToRotation(Vector3.up, f * .70f - Vector3.up * .45f - r * .35f);
            belt.position = Bezier(loop, pass, handoff, lift);
            belt.rotation = Quaternion.Slerp(loopRotation, offered, Ease(.10f, .85f, lift));
        }
        if (holding && !lent)
        {
            duster.Lent = true; lent = true;
            tool!.SetParent(socket, true);
        }
        else if (!holding && lent) ReturnTool();

        plan.At(Mathf.Clamp(elapsed - StandDustPolicy.Settle, 0, plan.Working), out var contact, out var normal, out var handleDir, out var stroke, out var touch, out var focus);
        // Hover clear of the display while the duster travels in and out.
        contact += normal * (.12f * (1 - carry));
        touch *= carry; stroke *= carry;

        spineRest = spine.localRotation; headRest = head.localRotation;
        shoulderRest = shoulder.localRotation; elbowRest = elbow.localRotation; handRest = hand.localRotation;
        freeArmRest = freeArm.localRotation; freeElbowRest = freeElbow.localRotation; freeHandRest = freeHand.localRotation;
        posed = true;

        // Body: turn toward the slow focus path, lead slightly with the shoulder
        // along a stroke, and shift weight toward the side being worked.
        var forward = transform.forward; var right = transform.right;
        var flat = Vector3.ProjectOnPlane(focus - spine.position, Vector3.up);
        // Turn the torso toward the work rather than reaching across her chest.
        // Work on her left (across her body) gets the fuller turn.
        var bearing = Vector3.SignedAngle(forward, flat, Vector3.up);
        var yaw = Mathf.Clamp(bearing, -45f, 40f) * (bearing < 0 ? 1f : .85f);
        yaw += Mathf.Clamp(Vector3.Dot(stroke, right) * 4f, -3.5f, 3.5f);
        // Wall faces at working height are dusted upright, not leaning into the wall.
        var lean = plan.Wall && plan.Height >= DustHeight.Table && plan.Height != DustHeight.Overhead
            ? Mathf.Min(StandDustPolicy.Lean(plan.Height), 5f) : StandDustPolicy.Lean(plan.Height);
        // Square up and look down a little at the handoff in front of her.
        var draw = Ease(0, grab, e) * (1 - Ease(grab, grab + .32f, e));
        var torso = Quaternion.AngleAxis(yaw * body - 4f * draw, Vector3.up) * Quaternion.AngleAxis(lean * body + 4f * draw, right);
        spine.rotation = torso * spine.rotation;

        var armSpan = Vector3.Distance(shoulder.position, elbow.position) + Vector3.Distance(elbow.position, hand.position);
        var legLength = Vector3.Distance(freeThigh.position, freeKnee.position) * 2f;
        var need = shoulder.position.y - focus.y - .80f * armSpan - .22f;
        var minDrop = plan.Height == DustHeight.Floor ? .18f * legLength : .015f;
        var drop = Mathf.Clamp(need, minDrop, Mathf.Max(minDrop, StandDustPolicy.MaxDrop(plan.Height) * legLength));
        var advance = plan.Height <= DustHeight.Low ? .10f : .05f;
        var sway = Mathf.Clamp(Vector3.Dot(focus - plan.Center, plan.Right) * .10f, -.035f, .035f);
        // Reach fit: when the work is beyond a comfortable arm's length, shift her
        // hips toward it and dip, then bend from the waist for the rest, instead of
        // locking the arm short of the display. The hips follow the slow focus
        // path; the waist follows the strokes more closely.
        var comfortable = armSpan * .90f;
        var slowWrist = focus + handleDir * featherReach;
        var toSlow = slowWrist - shoulder.position;
        var slowShort = Mathf.Max(0, toSlow.magnitude - comfortable) * carry;
        var toward = Vector3.ProjectOnPlane(toSlow, Vector3.up);
        // Work nearly straight above the shoulder has no stable direction to
        // step or lean in (overhead carvings flipped it in a single frame), so
        // both fade out as the horizontal reach shrinks.
        var level = Mathf.Clamp01(toward.magnitude / (.18f * ShoulderHeight / 1.35f));
        toward = toward.sqrMagnitude > 1e-6f ? toward.normalized : forward;
        var below = Mathf.Clamp01(-toSlow.normalized.y * 1.5f);
        // Never step so far that her pelvis meets her own hand: low work keeps the
        // wrist a forearm's length ahead of her hips and is reached by dipping.
        var scaleNow = ShoulderHeight / 1.35f;
        var hipGap = Vector3.ProjectOnPlane(slowWrist - hips.position, Vector3.up).magnitude - .42f * scaleNow;
        var step = Mathf.Clamp(Mathf.Min(slowShort * .65f, .16f * scaleNow), 0, Mathf.Max(0, hipGap)) * level;
        // Work that comes in under her (a low stroke close to her feet): sit the
        // hips back from it instead.
        if (hipGap < 0)
        {
            var sitBack = plan.Height <= DustHeight.Low ? 1f : Mathf.Clamp01((hips.position.y + .05f * scaleNow - slowWrist.y) / (.10f * scaleNow));
            step = Mathf.Lerp(step, Mathf.Max(hipGap, -.14f * scaleNow) * carry * level, sitBack);
        }
        var dip = Mathf.Min((slowShort - step * .5f) * .70f * below, .16f * legLength);
        // Close in front of her, a dip would sit her lap on her own hand: keep the
        // hips above the wrist there and bend from the waist instead.
        var close = 1 - Mathf.Clamp01((hipGap + .42f * scaleNow) / (.62f * scaleNow));
        dip = Mathf.Clamp(dip, 0, Mathf.Lerp(dip, Mathf.Max(0, hips.position.y - slowWrist.y - .14f * scaleNow), close));
        // Step forward only: a sideways step slides her torso under her own arm and
        // folds it against her side. Sideways reach comes from the lean below.
        // Sitting back moves straight away from the work.
        // Work ahead and to her right is reached with the lean alone; stepping in
        // there still folds the elbow back against her ribs.
        var lowWork = Mathf.Clamp01((hips.position.y - slowWrist.y) / (.20f * scaleNow));
        var stepDirection = step >= 0 ? Vector3.Lerp(forward * Mathf.Clamp01((Vector3.Dot(toward, forward) - .80f) / .15f), toward, lowWork) : toward;
        stance.Shift((forward * advance - Vector3.up * drop + right * sway) * body + stepDirection * step - Vector3.up * dip, forward, right);
        var reachWrist = Vector3.Lerp(focus, contact, .6f) + handleDir * featherReach;
        var fromSpine = shoulder.position - spine.position; var toReach = reachWrist - spine.position;
        var shortfall = Mathf.Max(0, Vector3.Distance(reachWrist, shoulder.position) - comfortable) * carry;
        var reachFlat = Vector3.ProjectOnPlane(toReach, Vector3.up);
        if (shortfall > 0 && reachFlat.sqrMagnitude > 1e-6f)
        {
            // A pure lean toward the work: rotating about any axis with a vertical
            // part also twists her chest into her own upper arm.
            var bend = Mathf.Min(Mathf.Rad2Deg * shortfall / fromSpine.magnitude, Vector3.Angle(fromSpine, toReach), 26f)
                * Mathf.Clamp01(reachFlat.magnitude / (.18f * ShoulderHeight / 1.35f));
            spine.rotation = Quaternion.AngleAxis(bend, Vector3.Cross(Vector3.up, reachFlat).normalized) * spine.rotation;
        }
        ReachBend = shortfall;

        // Glance down at the belt loop while reaching for it, then follow the work.
        var look = Vector3.Lerp(belt!.position, Vector3.Lerp(focus, contact, .35f), Ease(.15f, .65f, e));
        var nod = Quaternion.FromToRotation(torso * forward, look - head.position);
        head.rotation = Quaternion.RotateTowards(Quaternion.identity, nod, (plan.Height == DustHeight.Overhead ? 34f : 28f) * Ease(0, .4f, e)) * head.rotation;

        // Spare hand: on the knee for floor work, otherwise on her hip with the
        // elbow out, clear of the duster's path.
        var width = Vector3.Distance(freeArm.position, shoulder.position);
        var floor = plan.Height == DustHeight.Floor;
        var rest = floor
            ? freeKnee.position + Vector3.up * .06f + forward * .04f - right * .02f
            : freeThigh.position + width * (Vector3.up * .50f - right * .30f - forward * .14f);
        // While drawing, the spare hand holds the stem just below the feathers and
        // carries the loop's duster to the handoff, then returns to its rest.
        var hold = Ease(0, .16f, e) * (1 - Ease(grab, grab + .20f, e));
        var stem = belt!.position + belt.rotation * Vector3.up * (.10f * scale);
        var restPole = floor ? -right - forward * .45f : -right - forward * .55f;
        DustingStance.Reach(freeArm, freeElbow, freeHand.position, Vector3.Lerp(rest, stem, hold),
            Vector3.Lerp(restPole, -right * .85f - Vector3.up * .45f + forward * .10f, hold), Mathf.Max(body, hold));

        // Right arm. Work pose: the duster lies along the planned handle
        // direction and the outermost feathers meet the contact point. The roll
        // hint changes continuously so the wrist never flips.
        grip.CloseFingers();
        // High strokes on a tall display brought the hand up in front of her face.
        // Where the wrist would come near her head, the handle swings out to her
        // right and down about the feathers, by how near it would come, so the
        // feathers stay on the work and the change is continuous.
        {
            var wristGuess = contact + handleDir * featherReach;
            var nearHead = Vector3.Distance(wristGuess, head.position + forward * (.04f * scale));
            var swing = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.32f * scale, .16f * scale, nearHead));
            if (swing > 0) handleDir = (handleDir + (right * .75f - Vector3.up * .55f) * (1.4f * swing)).normalized;
        }
        var socketRotation = Quaternion.Inverse(hand.rotation) * socket.rotation;
        var socketOffset = Quaternion.Inverse(hand.rotation) * (socket.position - hand.position);
        var pointing = -handleDir;
        var steep = Ease(.70f, .95f, Mathf.Abs(Vector3.Dot(pointing, Vector3.up)));
        var upHint = Vector3.Slerp(Vector3.up, -forward, steep);
        var work = Quaternion.LookRotation(pointing, upHint) * Quaternion.Inverse(Quaternion.LookRotation(socket.up, grip.Dorsal)) * hand.rotation;
        var held = lent ? tool!.localRotation : Quaternion.identity;
        if (lent) { tool!.localPosition = Vector3.zero; tool.localRotation = Quaternion.identity; }
        var saved = hand.rotation;
        hand.rotation = work;
        var featherOffset = lent ? Fan(tool!, plume!, normal) - hand.position : work * socketOffset;
        hand.rotation = saved;
        if (lent) tool!.localRotation = held;
        var goal = contact - normal * (.006f * touch);
        var workWrist = goal - featherOffset;

        // Belt pose: point the socket along the hanging duster, palm at the loop.
        var beltUp = belt.rotation * Vector3.up;
        var grabRotation = Quaternion.FromToRotation(work * socketRotation * Vector3.up, beltUp) * work;
        var grabWrist = belt.position - grabRotation * socketOffset;

        // The right hand meets the offered duster in front of her, a short reach
        // forward from her own side, then carries it up and out to the work.
        var restWrist = hand.position; var restHand = hand.rotation;
        var reach = Ease(.10f, grab, e);
        var reachControl = Vector3.Lerp(restWrist, grabWrist, .5f) + (forward * .10f + right * .05f) * scale;
        var carryControl = grabWrist + (Vector3.up * .30f + right * .12f + forward * .04f) * scale;
        Vector3 wristTarget; Quaternion handTarget;
        if (!holding)
        {
            wristTarget = Bezier(restWrist, reachControl, grabWrist, reach);
            handTarget = Quaternion.Slerp(restHand, grabRotation, Ease(.35f, 1f, reach));
        }
        else
        {
            // Two bends: up and out from the handoff, then in to the work from the
            // front and right, so neither carry nor stow crosses her torso.
            var approach = workWrist + (forward * .14f + right * .16f) * scale;
            wristTarget = Cubic(grabWrist, carryControl, approach, workWrist, Ease(0, .90f, carry));
            handTarget = Quaternion.Slerp(grabRotation, work, Ease(.12f, .90f, carry));
        }
        var workPole = plan.Height == DustHeight.Overhead ? right * .95f - forward * .10f - Vector3.up * .15f
            : right * 1.0f - Vector3.up * .45f - forward * .08f;
        var pole = Vector3.Lerp(right * 1.0f - Vector3.up * .15f - forward * .12f, workPole, carry);
        // Solve, then swing the elbow away from any part of her body the arm or
        // duster would pass through, and solve again.
        for (var attempt = 0; attempt < 4; attempt++)
        {
            hand.rotation = handTarget;
            DustingStance.Reach(shoulder, elbow, hand.position, wristTarget, pole, 1f);
            hand.rotation = handTarget;
            var depth = Penetration(ArmPoints(lent ? tool : null), scale, out var away);
            if (depth <= .005f) break;
            pole = (pole.normalized + away * (1.2f + attempt)).normalized;
        }
        var armBlend = holding ? 1f : Ease(0, .25f, reach);
        shoulder.localRotation = Quaternion.Slerp(shoulderRest, shoulder.localRotation, armBlend);
        elbow.localRotation = Quaternion.Slerp(elbowRest, elbow.localRotation, armBlend);
        hand.localRotation = Quaternion.Slerp(handRest, hand.localRotation, armBlend);

        if (lent)
        {
            // Settle the duster into the hand while it rises; at the loop it sits
            // exactly as it hangs from the belt.
            var atBelt = Quaternion.Inverse(grabRotation * socketRotation) * belt.rotation;
            tool!.localPosition = Vector3.zero;
            tool.localRotation = Quaternion.Slerp(atBelt, Quaternion.identity, Ease(0, .45f, carry));
        }
        var feathers = lent ? Fan(tool!, plume!, normal) : goal;
        if (lent && carry >= 1) featherReach = Mathf.Clamp(Vector3.Distance(feathers, hand.position), .25f, .70f);
        ContactError = lent && carry >= 1 && touch > .5f ? Vector3.Distance(feathers, goal) : 0f;
        var speed = Mathf.Clamp(stroke.magnitude * 2f, 0, 1.2f);
        if (lent) DusterPlume.Bend(plume!, tool!, stroke.sqrMagnitude > .0001f ? stroke.normalized : Vector3.zero, speed, touch, carry);

        // Conservative clipping metric: handle points inside the display bounds.
        var inside = 0;
        if (lent) for (var k = 0; k <= 5; k++) if (plan.Inside(tool!.TransformPoint(Vector3.up * (.04f * k)), .01f)) inside++;
        HandleInside = inside;
        // Self-clipping: arm and duster points inside her body; and her own legs
        // and hips inside the display she is cleaning.
        var points = ArmPoints(lent ? tool : null);
        var clips = 0;
        var detail = new System.Text.StringBuilder();
        for (var k = 0; k < points.Length; k++)
        {
            lastPart = -1; var depth = Penetration(new[] { points[k] }, scale, out _);
            if (depth <= .01f) continue;
            clips++; detail.Append(k).Append('@').Append("THRL"[lastPart]).Append(Mathf.RoundToInt(depth * 100)).Append(' ');
        }
        BodyClipDetail = detail.ToString().Trim();
        BodyClip = clips;
        var standing = 0;
        foreach (var bone in new[] { hips, freeKnee, rightKnee, leftFoot, rightFoot })
            if (bone && plan.Inside(bone.position, -.04f)) standing++;
        StandClip = standing;

        if (lastTouch > .5f && touch <= .5f && stroke.sqrMagnitude > .0001f) duster.Dust?.Puff(feathers, stroke.normalized);
        lastTouch = touch;
    }
}

internal sealed class StandDustCommand : ConsoleCommand
{
    private static readonly string[] Names = { "flicks", "broad", "rim", "wipe", "overhead" };
    public override string Name => "bonehilda_dust";
    public override string Help => "Review stand/decoration dusting: auto|flicks|broad|rim|wipe|overhead [plan]. Look at (or stand near) an item stand, armor stand, pot, lava lantern, asksvin skeleton, ward, treasure chest or crystal wall within 6 m of a free owned maid. 'plan' prints the classification without moving her.";
    public override void Run(string[] args)
    {
        var player = Player.m_localPlayer;
        if (!player) return;
        var name = args.Length == 0 ? "auto" : args[0].ToLowerInvariant();
        var family = name == "auto" || name == "plan" ? -1 : Array.IndexOf(Names, name);
        if (family < 0 && name != "auto" && name != "plan") { Console.instance.Print(Help); return; }
        var planOnly = args.Any(a => a.Equals("plan", StringComparison.OrdinalIgnoreCase));
        var maid = Maid.Loaded.Where(m => m && m.View.IsValid() && m.View.IsOwner() && m.AvailableForSocial
            && (m.transform.position - player.transform.position).sqrMagnitude < 144f)
            .OrderBy(m => (m.transform.position - player.transform.position).sqrMagnitude).FirstOrDefault();
        if (!maid) { Console.instance.Print("No nearby free owned maid (12 m)."); return; }
        bool Eligible(Piece p) => p && p.IsPlacedByPlayer() && !p.GetComponent<Coffin>() && p.GetComponent<ZNetView>() && p.GetComponent<ZNetView>().IsValid()
            && StandDustPolicy.Kind(Utils.GetPrefabName(p.gameObject), p.GetComponent<ItemStand>(), p.GetComponent<ArmorStand>(), p.GetComponent<PrivateArea>(), p.GetComponent<Container>()) != null
            && (!p.GetComponent<Container>() || !p.GetComponent<Container>().IsInUse())
            && Maid.Allowed(p.transform.position, p.GetCreator()) && (p.transform.position - maid.transform.position).sqrMagnitude < 36f;
        var hover = player.GetHoverObject() ? player.GetHoverObject().GetComponentInParent<Piece>() : null;
        var target = hover && Eligible(hover!) ? hover : UnityEngine.Object.FindObjectsOfType<Piece>().Where(Eligible)
            .OrderBy(p => (p.transform.position - player.transform.position).sqrMagnitude).FirstOrDefault();
        if (!target) { Console.instance.Print("No eligible player-built display within 6 m of the maid."); return; }
        var dust = maid.GetComponent<StandDustDraft>();
        var built = planOnly ? dust.Preview(target!, family, UnityEngine.Random.Range(0, 1 << 20)) : dust.Request(target!, family);
        if (built == null) { Console.instance.Print("Dusting draft unavailable: she may be busy, or the display has no visible geometry."); return; }
        StandDustDraft.LastDiagnostic = built.Describe;
        Plugin.Instance.LogInfo("Stand dusting draft: " + built.Describe);
        Console.instance.Print((planOnly ? "Plan: " : "Dusting draft: ") + built.Describe);
    }
}
