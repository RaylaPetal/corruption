using System.Numerics;

namespace Corruption.Core;

/// One body entering another: which opening, how deep as a fraction of the shaft, and how far the opening sits from it.
public readonly record struct Entry(string Opening, float Depth, float Distance);

/// What two scene partners' bodies are doing now. Entering is true when the local character is the one entering.
public readonly record struct Contact(bool Entering, string Opening, double Depth);

/// Where a shaft goes in, from both skeletons' bones. The depth idea, a fraction of the shaft past the opening, is as in
/// Entwine; nothing here moves a bone.
public static class ContactAim
{
    /// The third opening, which Cummy has no name for.
    public const string Mouth = "mouth";

    /// How far the shaft's direction may be from straight into the body, so one lying across the outside doesn't count.
    public const float MaxAngleDegrees = 60;

    /// Less of the shaft than this past the opening is still outside it.
    public const float MinDepth = 0.03f;

    private static readonly string[] Hips = ["j_kosi"];
    private static readonly string[] Head = ["j_kao"];

    /// An opening measured against the shaft: how far it is from it, how much of the shaft is past it, and the angle
    /// between the shaft and the way in (null when the body has no bone to tell by).
    public readonly record struct Reading(string Opening, float Distance, float Depth, float? Angle)
    {
        public bool IsInside => Distance <= ShotAim.InsideRadius && Depth >= MinDepth && Angle is <= MaxAngleDegrees;
    }

    /// Every opening among <paramref name="openings"/> the receiver's bones have, against the giver's shaft. Empty without
    /// a shaft: both its tip and base, far enough apart not to be a collapsed, hidden one.
    public static List<Reading> Readings(ShotAim.BoneLookup giver, ShotAim.BoneLookup receiver, IEnumerable<string> openings)
    {
        var readings = new List<Reading>();
        if (ShotAim.PenisTipPoint(giver) is not { } tip || ShotAim.PenisBasePoint(giver) is not { } root) return readings;
        var shaft = tip - root;
        var length = shaft.Length();
        if (length < ShotAim.MinShaft) return readings;

        foreach (var opening in openings)
        {
            if (PointOf(receiver, opening) is not { } at) continue;
            var along = Math.Clamp(Vector3.Dot(at - root, shaft) / (length * length), 0, 1);
            float? angle = null;
            if (receiver(opening == Mouth ? Head : Hips) is { } inward && (inward - at).Length() is > 1e-4f and var reach)
                angle = MathF.Acos(Math.Clamp(Vector3.Dot(shaft, inward - at) / (length * reach), -1, 1)) * 180 / MathF.PI;
            readings.Add(new Reading(opening, Vector3.Distance(at, root + shaft * along), 1 - along, angle));
        }
        return readings;
    }

    /// The opening the shaft has gone into, the nearest when several qualify, or null.
    public static Entry? Find(ShotAim.BoneLookup giver, ShotAim.BoneLookup receiver, IEnumerable<string> openings)
    {
        Entry? best = null;
        foreach (var reading in Readings(giver, receiver, openings))
            if (reading.IsInside && (best is null || reading.Distance < best.Value.Distance))
                best = new Entry(reading.Opening, reading.Depth, reading.Distance);
        return best;
    }

    /// What a giver can enter on this receiver, by the creampie rules plus the mouth. Empty for a giver without a penis.
    /// With an anatomy left at Not set, the bones have to look like a shown penis: many bodies carry hidden ones.
    public static IReadOnlyList<string> Openings(Anatomy receiver, Anatomy giver, ShotAim.BoneLookup giverBones)
    {
        var shown = ShotAim.PenisTipPoint(giverBones) is not null && ShotAim.PenisLooksShown(giverBones);
        var holes = CreampieAim.Holes(receiver, giver, shown);
        return holes.Count == 0 ? [] : [.. holes, Mouth];
    }

    /// Contact between the local character and their partner, whichever way round. Readable is false when no contact could
    /// be seen at all, because neither body has what it takes to enter or the other has nothing to enter by its bones.
    public static (Contact? Contact, bool Readable) Between(ShotAim.BoneLookup own, Anatomy ownAnatomy, ShotAim.BoneLookup theirs, Anatomy theirAnatomy)
    {
        var out1 = Openings(theirAnatomy, ownAnatomy, own);
        var out2 = Openings(ownAnatomy, theirAnatomy, theirs);
        var readable = CanRead(own, theirs, out1) || CanRead(theirs, own, out2);
        if (!readable) return (null, false);

        var entering = Find(own, theirs, out1);
        var entered = Find(theirs, own, out2);
        if (entering is { } e && (entered is null || e.Distance <= entered.Value.Distance)) return (new Contact(true, e.Opening, e.Depth), true);
        return (entered is { } r ? new Contact(false, r.Opening, r.Depth) : null, true);
    }

    /// The mouth has vanilla bones, so it alone doesn't show that a body is made for this: a hole bone does.
    private static bool CanRead(ShotAim.BoneLookup giver, ShotAim.BoneLookup receiver, IReadOnlyList<string> openings)
        => openings.Any(o => o != Mouth && PointOf(receiver, o) is not null)
           && ShotAim.PenisTipPoint(giver) is not null && ShotAim.PenisBasePoint(giver) is not null;

    private static Vector3? PointOf(ShotAim.BoneLookup bones, string opening)
        => opening == Mouth ? ShotAim.LipsPoint(bones) : ShotAim.HolePoints(bones, [opening]).TryGetValue(opening, out var at) ? at : null;

    /// Every bone any of this reads, for a reader that fetches only these.
    public static readonly IReadOnlyList<string> Bones =
        ["iv_ochinko_f", "iv_ochinko_a", "iv_omanko", "iv_koumon", "j_kosi", "j_kao", "j_f_ulip_01_l", "j_f_ulip_01_r", "j_f_dlip_01_l", "j_f_dlip_01_r"];
}
