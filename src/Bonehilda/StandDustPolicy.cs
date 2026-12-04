using System;
using System.Collections.Generic;

namespace Bonehilda;

internal enum DustMount { Vertical, Horizontal, Freestanding }
internal enum DustHeight { Floor, Low, Table, Chest, Overhead }
internal enum DustShape { LongNarrow, BroadFlat, Round, Bulky, Irregular }
internal enum DustFamily { ShortFlicks, BroadSweep, RimFollow, VerticalWipe, OverheadArc }
// Front: near vertical face (A across, B up). Top: upper face (A across, B toward maid).
// Rim: around the horizontal outline (A = radians from the maid's side, B up).
internal enum DustFace { Front, Top, Rim }

internal readonly struct DustKey
{
    internal readonly float Time, A, B, Lift;
    internal readonly DustFace Face;
    internal DustKey(float time, DustFace face, float a, float b, float lift)
    { Time = time; Face = face; A = a; B = b; Lift = lift; }
}

// Unity-free policy for the stand/decoration dusting draft. Paths are authored
// in a normalized frame around the displayed model's outer bounds; the runtime
// snaps them to the visible mesh and keeps the handle outside it.
internal static class StandDustPolicy
{
    // Settle: the left hand lifts the duster off its loop and offers it in front
    // of her, the right hand takes it (at Grab) and carries it to the first stroke.
    // Recover: the same in reverse, ending with the duster back in its loop.
    internal const float Settle = 1.15f, Recover = 1.0f, Grab = .44f;
    internal const int FamilyCount = 5;

    internal static string? Kind(string prefab, bool itemStand, bool armorStand, bool ward, bool container)
    {
        if (armorStand || prefab.StartsWith("ArmorStand", StringComparison.Ordinal)) return "armor stand";
        if (itemStand) return "item stand";
        if (prefab.StartsWith("piece_pot", StringComparison.Ordinal)) return "pot";
        if (prefab.Equals("piece_Lavalantern", StringComparison.Ordinal)) return "lava lantern";
        if (prefab.Equals("piece_asksvinskeleton", StringComparison.Ordinal)) return "asksvin skeleton";
        if (ward || prefab.StartsWith("guard_stone", StringComparison.Ordinal) || prefab == "dverger_guardstone") return "ward";
        if (prefab == "darkwood_raven" || prefab == "darkwood_wolf" || prefab.StartsWith("wood_dragon", StringComparison.Ordinal)
            || prefab.IndexOf("adorn", StringComparison.OrdinalIgnoreCase) >= 0) return "adornment";
        if (prefab.Equals("piece_chest_treasure", StringComparison.Ordinal)) return "treasure chest";
        if (prefab.StartsWith("crystal_wall", StringComparison.Ordinal)) return "crystal wall";
        return null;
    }

    // Ratio of work height to shoulder height keeps the bands valid for every tier.
    internal static DustHeight Height(float workHeight, float shoulderHeight)
    {
        var r = workHeight / Math.Max(.5f, shoulderHeight);
        return r < .25f ? DustHeight.Floor : r < .50f ? DustHeight.Low : r < .80f ? DustHeight.Table
            : r < 1.10f ? DustHeight.Chest : DustHeight.Overhead;
    }

    // width/depth: horizontal extents across and toward the maid; height: vertical.
    // roundness: max normalized ellipse radius of the outline (1 = ellipse, ~2 = box corners).
    internal static DustShape Shape(float width, float height, float depth, float roundness)
    {
        var dims = new[] { width, height, depth };
        Array.Sort(dims);
        float small = dims[0], mid = dims[1], large = dims[2];
        if (large >= 2.4f * mid && mid < .25f) return DustShape.LongNarrow;
        if (small < .35f * large && mid > .45f * large) return DustShape.BroadFlat;
        if (roundness <= 1.3f && Math.Abs(width - depth) <= .3f * Math.Max(width, depth)) return DustShape.Round;
        if (small > .45f) return DustShape.Bulky;
        return DustShape.Irregular;
    }

    internal static DustFamily[] Candidates(DustMount mount, DustHeight height, DustShape shape)
    {
        if (height == DustHeight.Overhead) return new[] { DustFamily.OverheadArc, DustFamily.ShortFlicks };
        switch (mount)
        {
            case DustMount.Vertical:
                return shape == DustShape.LongNarrow || height <= DustHeight.Low
                    ? new[] { DustFamily.ShortFlicks, DustFamily.VerticalWipe }
                    : new[] { DustFamily.VerticalWipe, DustFamily.ShortFlicks };
            case DustMount.Horizontal:
                switch (shape)
                {
                    case DustShape.BroadFlat: return new[] { DustFamily.BroadSweep, DustFamily.ShortFlicks };
                    case DustShape.Round: return new[] { DustFamily.RimFollow, DustFamily.ShortFlicks };
                    case DustShape.Bulky: return new[] { DustFamily.RimFollow, DustFamily.BroadSweep };
                    case DustShape.LongNarrow: return new[] { DustFamily.ShortFlicks, DustFamily.BroadSweep };
                    default: return new[] { DustFamily.ShortFlicks, DustFamily.RimFollow };
                }
            default:
                switch (shape)
                {
                    case DustShape.Round: return new[] { DustFamily.RimFollow, DustFamily.ShortFlicks };
                    case DustShape.BroadFlat:
                        return height >= DustHeight.Chest ? new[] { DustFamily.VerticalWipe, DustFamily.BroadSweep }
                            : new[] { DustFamily.BroadSweep, DustFamily.VerticalWipe };
                    case DustShape.Bulky:
                        return height >= DustHeight.Table ? new[] { DustFamily.VerticalWipe, DustFamily.RimFollow }
                            : new[] { DustFamily.RimFollow, DustFamily.BroadSweep };
                    case DustShape.LongNarrow: return new[] { DustFamily.VerticalWipe, DustFamily.ShortFlicks };
                    default: return new[] { DustFamily.ShortFlicks, DustFamily.RimFollow };
                }
        }
    }

    // Two out of three bouts take the preferred family; the alternative keeps variety.
    internal static DustFamily Choose(DustMount mount, DustHeight height, DustShape shape, int seed)
    {
        var options = Candidates(mount, height, shape);
        return options[(seed & 0x7fffffff) % 3 == 2 ? 1 : 0];
    }

    // Which face a family works. The matcher and the pass chain need it: passes
    // are only chained on the same face, since switching faces mid-air jumps.
    internal static DustFace FaceOf(DustFamily family, DustMount mount) => family switch
    {
        DustFamily.BroadSweep => DustFace.Top,
        DustFamily.RimFollow => DustFace.Rim,
        DustFamily.ShortFlicks => mount == DustMount.Horizontal ? DustFace.Top : DustFace.Front,
        _ => DustFace.Front
    };

    // Families her posture performs cleanly here. The tip-zone match only says a
    // stroke fits the display's surface; these rules come from running every
    // family on every review display and keeping the ones that stay out of her
    // body (CAPTURE-NOTES, 0.4.47). halfWidth is the half width across her view,
    // radius the larger horizontal half size.
    internal static bool Allowed(DustFamily family, DustMount mount, DustHeight height, DustShape shape, bool wall, float halfWidth, float radius)
    {
        if (height == DustHeight.Overhead)
            // The arc's stem crossed a freestanding carving's body.
            return family == DustFamily.ShortFlicks || family == DustFamily.OverheadArc && mount != DustMount.Freestanding;
        if (family == DustFamily.OverheadArc) return false;
        // Faces on a wall: across-face flicks on a broad face pulled the hand into
        // her chest; a long narrow face is flicked top to bottom instead.
        if (wall) return family == DustFamily.VerticalWipe || family == DustFamily.ShortFlicks && shape == DustShape.LongNarrow;
        // Items lying on a stand: the rim arc and the front wipe folded the hand
        // into her torso.
        if (mount == DustMount.Horizontal) return family == DustFamily.ShortFlicks || family == DustFamily.BroadSweep;
        // Items standing upright on a stand: everything but the rim arc.
        if (mount == DustMount.Vertical) return family != DustFamily.RimFollow;
        switch (family)
        {
            // A chest-height top is out of reach.
            case DustFamily.BroadSweep: return height <= DustHeight.Table;
            // Around a small outline the arc wraps back into her body.
            case DustFamily.RimFollow: return radius >= .30f;
            // Flicks across a wide front below chest height fold the elbow into her ribs.
            case DustFamily.ShortFlicks: return height >= DustHeight.Chest || halfWidth < .30f;
            // A front wipe slides off a wide round body below chest height.
            case DustFamily.VerticalWipe: return shape != DustShape.Round || height >= DustHeight.Chest || halfWidth < .30f;
            default: return false;
        }
    }

    // Match coefficients below this are a poor fit; the best allowed family still
    // runs if nothing reaches it.
    internal const float MinMatch = .45f;
    // The shape table's first choice gets a small bonus, so a near tie keeps the
    // reviewed default.
    internal const float PreferredBonus = .08f;

    // Deterministic [0, 1) from the bout seed, so every client derives the same chain.
    internal static float Hash(int seed, int salt)
    {
        unchecked
        {
            var h = (uint)seed * 2654435761u ^ (uint)salt * 2246822519u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
            return (h & 0xffffff) / 16777216f;
        }
    }

    // Picks a family weighted by its match coefficient, among allowed families
    // that fit nearly as well as the best. A negative score marks a disallowed
    // family. With a face given, only that face's families count, and -1 comes
    // back when none is allowed.
    internal static DustFamily Pick(float[] scores, DustMount mount, DustHeight height, DustShape shape, int seed, int salt, DustFace? face = null)
    {
        var preferred = Candidates(mount, height, shape)[0];
        var adjusted = new float[FamilyCount];
        var best = -1f; var bestFamily = preferred;
        for (var f = 0; f < FamilyCount; f++)
        {
            adjusted[f] = scores[f] < 0 || face.HasValue && FaceOf((DustFamily)f, mount) != face.Value ? -1f
                : scores[f] + ((DustFamily)f == preferred ? PreferredBonus : 0f);
            if (adjusted[f] > best) { best = adjusted[f]; bestFamily = (DustFamily)f; }
        }
        if (best < 0) return face.HasValue ? (DustFamily)(-1) : preferred;
        var floor = Math.Max(MinMatch, .80f * best);
        float total = 0;
        for (var f = 0; f < FamilyCount; f++) if (adjusted[f] >= floor) total += adjusted[f];
        if (total <= 0) return bestFamily;
        var roll = Hash(seed, salt) * total;
        for (var f = 0; f < FamilyCount; f++)
        {
            if (adjusted[f] < floor) continue;
            roll -= adjusted[f];
            if (roll < 0) return (DustFamily)f;
        }
        return bestFamily;
    }

    // Looping: after each pass she keeps going on the same display, with a chance
    // that decays every pass, then stows the duster.
    internal const float ContinueChance = .60f, ContinueDecay = .55f, PassGap = .34f;
    internal const int MaxPasses = 4;
    internal static float ContinueAfter(int passesDone) => passesDone >= MaxPasses || passesDone < 1 ? 0f
        : ContinueChance * (float)Math.Pow(ContinueDecay, passesDone - 1);

    // The full chain of passes for a bout: the first family, then same-face
    // families picked by match for as long as the decaying roll says to continue.
    internal static DustFamily[] Chain(DustFamily first, float[]? scores, DustMount mount, DustHeight height, DustShape shape, int seed)
    {
        var chain = new List<DustFamily> { first };
        var face = FaceOf(first, mount);
        while (Hash(seed, 100 + chain.Count) < ContinueAfter(chain.Count))
        {
            var next = scores == null ? first : Pick(scores, mount, height, shape, seed, 200 + chain.Count, face);
            chain.Add((int)next < 0 ? first : next);
        }
        return chain.ToArray();
    }

    internal static string Encode(DustFamily[] chain) => string.Join(",", Array.ConvertAll(chain, f => ((int)f).ToString()));
    internal static DustFamily[] Decode(string? text, int fallback)
    {
        var list = new List<DustFamily>();
        foreach (var part in (text ?? "").Split(','))
            if (int.TryParse(part, out var f) && f >= 0 && f < FamilyCount) list.Add((DustFamily)f);
        if (list.Count == 0 && fallback >= 0 && fallback < FamilyCount) list.Add((DustFamily)fallback);
        return list.ToArray();
    }

    // A chain's passes joined into one path. Each pass alternates direction, and
    // the duster travels lifted from the end of one pass to the start of the next.
    internal static DustKey[] Passes(DustFamily[] chain, DustMount mount, bool narrow, bool mirror)
    {
        var keys = new List<DustKey>();
        for (var pass = 0; pass < chain.Length; pass++)
        {
            var path = Path(chain[pass], mount, narrow, mirror ^ (pass % 2 == 1));
            var offset = pass == 0 ? 0f : keys[keys.Count - 1].Time + PassGap;
            foreach (var k in path) keys.Add(new DustKey(k.Time + offset, k.Face, k.A, k.B, k.Lift));
        }
        return keys.ToArray();
    }

    // Authored beats: slower working strokes, quicker lifted resets, unequal spacing.
    internal static DustKey[] Path(DustFamily family, DustMount mount, bool narrow, bool mirror)
    {
        var keys = new List<DustKey>();
        var t = 0f;
        var s = mirror ? -1f : 1f;
        void Add(float dt, DustFace face, float a, float b, float lift)
        { t += dt; keys.Add(new DustKey(t, face, a * s, b, lift)); }
        switch (family)
        {
            case DustFamily.VerticalWipe:
            {
                var c1 = narrow ? 0f : -.42f; var c2 = narrow ? .05f : .40f;
                keys.Add(new DustKey(0, DustFace.Front, c1 * s, .78f, 1));
                Add(.22f, DustFace.Front, c1, .74f, 0);
                Add(.78f, DustFace.Front, c1 + .04f, -.62f, 0);
                Add(.16f, DustFace.Front, c1 + .10f, -.72f, .7f);
                Add(.34f, DustFace.Front, c2, .82f, 1);
                Add(.18f, DustFace.Front, c2, .76f, 0);
                Add(.70f, DustFace.Front, c2 - .03f, -.56f, 0);
                Add(.20f, DustFace.Front, c2 + .22f, -.70f, .15f);
                Add(.22f, DustFace.Front, c2 + .30f, -.66f, 1);
                break;
            }
            case DustFamily.ShortFlicks:
            {
                // Overlapping flicks that work steadily from one end to the other and
                // push the dust off the far end: land while moving, drag, flick off,
                // loop back through the air to just behind where the last one ended.
                var face = mount == DustMount.Horizontal ? DustFace.Top : DustFace.Front;
                // Narrow upright pieces on a wall are worked top to bottom instead.
                var downward = narrow && face == DustFace.Front;
                var starts = new[] { -1.00f, -.50f, -.02f, .46f };
                var drift = face == DustFace.Top ? new[] { .58f, .50f, .55f, .47f } : new[] { .10f, -.04f, .12f, -.02f };
                var drags = new[] { .28f, .32f, .28f, .27f };
                var returns = new[] { 0f, .26f, .30f, .25f };
                const float reach = .52f, flick = .14f;
                void Flick(float dt, float along, float across, float lift)
                {
                    if (downward) Add(dt, face, across, -along * .9f, lift);
                    else Add(dt, face, along, across, lift);
                }
                if (downward) keys.Add(new DustKey(0, face, drift[0] * s, -(starts[0] - .12f) * .9f, 1));
                else keys.Add(new DustKey(0, face, (starts[0] - .12f) * s, drift[0] + .04f, 1));
                for (var i = 0; i < starts.Length; i++)
                {
                    if (i > 0) Flick(returns[i], starts[i] - .08f, drift[i] + .05f, 1);
                    Flick(.10f, starts[i], drift[i], 0);
                    Flick(drags[i], starts[i] + reach, drift[i] - .03f, 0);
                    Flick(.12f, starts[i] + reach + flick, drift[i] + .05f, .9f);
                }
                break;
            }
            case DustFamily.BroadSweep:
            {
                keys.Add(new DustKey(0, DustFace.Top, -.88f * s, .48f, 1));
                Add(.20f, DustFace.Top, -.86f, .46f, 0);
                Add(1.00f, DustFace.Top, .84f, .40f, 0);
                Add(.16f, DustFace.Top, .92f, .30f, .8f);
                Add(.26f, DustFace.Top, .82f, -.18f, 1);
                Add(.14f, DustFace.Top, .80f, -.20f, 0);
                Add(.92f, DustFace.Top, -.78f, -.12f, 0);
                Add(.14f, DustFace.Top, -.66f, .10f, .2f);
                Add(.34f, DustFace.Top, -.60f, .88f, 0);
                Add(.18f, DustFace.Top, -.58f, 1.05f, 1);
                break;
            }
            case DustFamily.RimFollow:
            {
                keys.Add(new DustKey(0, DustFace.Rim, -1.25f * s, .55f, 1));
                Add(.22f, DustFace.Rim, -1.20f, .55f, 0);
                Add(1.25f, DustFace.Rim, 1.10f, .48f, 0);
                Add(.16f, DustFace.Rim, 1.25f, .40f, .8f);
                Add(.30f, DustFace.Rim, .95f, -.15f, 1);
                Add(.14f, DustFace.Rim, .92f, -.18f, 0);
                Add(1.00f, DustFace.Rim, -.95f, -.05f, 0);
                Add(.20f, DustFace.Rim, -1.15f, .10f, 1);
                break;
            }
            default:
            {
                // Overhead: an upward-bowed arc along the upper edge, then a lower return.
                keys.Add(new DustKey(0, DustFace.Front, -.86f * s, .92f, 1));
                Add(.24f, DustFace.Front, -.84f, .90f, 0);
                Add(.55f, DustFace.Front, 0f, .70f, 0);
                Add(.55f, DustFace.Front, .84f, .90f, 0);
                Add(.18f, DustFace.Front, .92f, .82f, .9f);
                Add(.32f, DustFace.Front, .70f, .32f, 1);
                Add(.14f, DustFace.Front, .68f, .30f, 0);
                Add(.90f, DustFace.Front, -.70f, .36f, 0);
                Add(.20f, DustFace.Front, -.84f, .22f, 1);
                break;
            }
        }
        return keys.ToArray();
    }

    internal static float WorkingSeconds(DustKey[] keys) => keys.Length == 0 ? 0 : keys[keys.Length - 1].Time;
    internal static float TotalSeconds(DustKey[] keys) => Settle + WorkingSeconds(keys) + Recover;

    // A spline through the authored keys: velocity carries through each key
    // instead of stopping dead, and the path starts and ends at rest. Face
    // changes only happen while lifted.
    internal static DustKey Sample(DustKey[] keys, float time)
    {
        if (keys.Length == 0) return default;
        if (time <= keys[0].Time) return keys[0];
        var n = keys.Length;
        for (var i = 1; i < n; i++)
        {
            if (time > keys[i].Time) continue;
            var a = keys[i - 1]; var b = keys[i];
            var p = i >= 2 ? keys[i - 2] : a; var q = i + 1 < n ? keys[i + 1] : b;
            var d = Math.Max(.0001f, b.Time - a.Time);
            var u = (time - a.Time) / d;
            float Tangent(float before, float after, float span) => span > .0001f ? (after - before) / span : 0;
            float Curve(float pv, float av, float bv, float qv)
            {
                var ma = i >= 2 ? Tangent(pv, bv, b.Time - p.Time) * d : 0;
                var mb = i + 1 < n ? Tangent(av, qv, q.Time - a.Time) * d : 0;
                var u2 = u * u; var u3 = u2 * u;
                return (2 * u3 - 3 * u2 + 1) * av + (u3 - 2 * u2 + u) * ma + (-2 * u3 + 3 * u2) * bv + (u3 - u2) * mb;
            }
            var lift = Math.Max(0f, Math.Min(1f, Curve(p.Lift, a.Lift, b.Lift, q.Lift)));
            return new DustKey(time, a.Face == b.Face ? a.Face : u < .5f ? a.Face : b.Face,
                Curve(p.A, a.A, b.A, q.A), Curve(p.B, a.B, b.B, q.B), lift);
        }
        return keys[n - 1];
    }

    // Preferred handle elevation above horizontal, by band: steep for floor work,
    // shallow at table height so the hand stays near the chest, below for overhead.
    internal static float HandleElevation(DustHeight height) => height switch
    {
        DustHeight.Floor => 62f, DustHeight.Low => 40f, DustHeight.Table => 30f, DustHeight.Chest => 16f, _ => -20f
    };

    // Standoff from the near face to her root, by band: enough room for the lean,
    // the arm and a 50 cm duster. The plan also keeps her front toe clear.
    internal static float Standoff(DustHeight height) => height switch
    {
        DustHeight.Floor => .72f, DustHeight.Low => .80f, DustHeight.Table => .76f,
        DustHeight.Chest => .80f, _ => 1.00f
    };

    // Torso lean in degrees (negative leans back) and the knee drop as a fraction of leg length.
    // Wall-mounted faces: further back at working heights so the level duster
    // fits between her and the wall, closer overhead so she can reach up to it.
    internal static float WallStandoff(bool vertical, DustHeight height)
        => !vertical ? 0f : height == DustHeight.Overhead ? -.10f : height >= DustHeight.Table ? .06f : 0f;

    // How far she stands to the left of the display's centre, so it sits off her
    // working (right) side; low work needs the most so her arm hangs outside her leg.
    internal static float SideStep(DustHeight height) => height switch
    {
        DustHeight.Floor => .28f, DustHeight.Low => .24f, DustHeight.Table => .15f, DustHeight.Overhead => .16f, _ => .12f
    };
    // Where the handle aims, to the right of her root: hip-wide for low work, out
    // past her face overhead.
    internal static float HandSide(DustHeight height) => height switch
    {
        DustHeight.Floor => .40f, DustHeight.Low => .36f, DustHeight.Table => .28f, DustHeight.Overhead => .40f, _ => .20f
    };
    internal static float Lean(DustHeight height) => height switch
    {
        DustHeight.Floor => 34f, DustHeight.Low => 24f, DustHeight.Table => 13f, DustHeight.Chest => 3f, _ => 0f
    };
    internal static float MaxDrop(DustHeight height) => height switch
    {
        DustHeight.Floor => .40f, DustHeight.Low => .22f, _ => .08f
    };
}
