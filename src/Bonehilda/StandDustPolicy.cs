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
    internal const float Settle = .50f, Recover = .45f;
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
                var face = mount == DustMount.Horizontal ? DustFace.Top : DustFace.Front;
                var spots = face == DustFace.Top
                    ? new[] { -.55f, .55f, .40f, .10f, -.15f, -.45f, .55f, .65f }
                    : new[] { -.50f, .45f, .45f, .58f, -.22f, -.32f, .36f, -.18f };
                keys.Add(new DustKey(0, face, spots[0] * s, spots[1], 1));
                var reach = narrow ? .22f : .30f;
                for (var i = 0; i < spots.Length / 2; i++)
                {
                    float a = spots[2 * i], b = spots[2 * i + 1];
                    var dir = a < 0 ? -1f : 1f;
                    if (i > 0) Add(i == 2 ? .28f : .24f, face, a, b, 1);
                    Add(.12f, face, a, b, 0);
                    Add(i == 1 ? .30f : .26f, face, a + dir * reach, b + (face == DustFace.Top ? .10f : .06f), 0);
                    Add(.12f, face, a + dir * (reach + .10f), b + .08f, .9f);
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

    // Smooth between authored keys. Face changes only happen while lifted.
    internal static DustKey Sample(DustKey[] keys, float time)
    {
        if (keys.Length == 0) return default;
        if (time <= keys[0].Time) return keys[0];
        for (var i = 1; i < keys.Length; i++)
        {
            if (time > keys[i].Time) continue;
            var a = keys[i - 1]; var b = keys[i];
            var u = (time - a.Time) / Math.Max(.0001f, b.Time - a.Time);
            u = u * u * (3 - 2 * u);
            return new DustKey(time, a.Face == b.Face ? a.Face : u < .5f ? a.Face : b.Face,
                a.A + (b.A - a.A) * u, a.B + (b.B - a.B) * u, a.Lift + (b.Lift - a.Lift) * u);
        }
        return keys[keys.Length - 1];
    }

    // Standoff from the near face, by band. Closer overhead lets the arm rise
    // without the duster tipping back over her head.
    internal static float Standoff(DustHeight height) => height switch
    {
        DustHeight.Floor => .50f, DustHeight.Low => .52f, DustHeight.Table => .64f,
        DustHeight.Chest => .76f, _ => .56f
    };

    // Torso lean in degrees (negative leans back) and the knee drop as a fraction of leg length.
    internal static float Lean(DustHeight height) => height switch
    {
        DustHeight.Floor => 34f, DustHeight.Low => 24f, DustHeight.Table => 13f, DustHeight.Chest => 3f, _ => -7f
    };
    internal static float MaxDrop(DustHeight height) => height switch
    {
        DustHeight.Floor => .40f, DustHeight.Low => .22f, _ => .08f
    };
}
