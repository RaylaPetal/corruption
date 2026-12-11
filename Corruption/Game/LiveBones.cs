using System;
using System.Collections.Generic;
using System.Numerics;
using Corruption.Core;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace Corruption.Game;

/// The few bones contact needs from one character, cheap enough to read many times a second: it remembers where each one
/// is in the skeleton instead of listing every bone as <see cref="BoneReader"/> does. Framework thread.
public sealed unsafe class LiveBones
{
    /// Places are looked up again this often as well, in case a new skeleton lands at an old one's address.
    private static readonly TimeSpan Recheck = TimeSpan.FromSeconds(1);

    private readonly Dictionary<string, Vector3> positions = new(StringComparer.Ordinal);
    private readonly List<(string Name, int Partial, int Bone, nint Rig)> places = [];
    private nint skeletonAt;
    private DateTime placedAt;

    public ShotAim.BoneLookup Lookup { get; }

    public LiveBones() => Lookup = names => BoneReader.Average(positions, names);

    /// Reads the bones where they are now. False, with nothing to look up, when the character isn't drawn as a person.
    public bool Read(IPlayerCharacter character, DateTime now)
    {
        positions.Clear();
        var native = (Character*)character.Address;
        if (native == null || native->DrawObject == null) return false;
        if (native->DrawObject->GetObjectType() != ObjectType.CharacterBase) return false;
        var body = (CharacterBase*)native->DrawObject;
        if (body->GetModelType() != CharacterBase.ModelType.Human) return false;
        var skeleton = body->Skeleton;
        if (skeleton == null) return false;

        if ((nint)skeleton != skeletonAt || now - placedAt > Recheck) Place(skeleton, now);

        var transform = skeleton->Transform;
        var position = new Vector3(transform.Position.X, transform.Position.Y, transform.Position.Z);
        var rotation = new Quaternion(transform.Rotation.X, transform.Rotation.Y, transform.Rotation.Z, transform.Rotation.W);
        var scale = new Vector3(transform.Scale.X, transform.Scale.Y, transform.Scale.Z);
        foreach (var (name, partial, bone, rig) in places)
        {
            if (partial >= skeleton->PartialSkeletonCount) continue;
            var pose = skeleton->PartialSkeletons[partial].GetHavokPose(0);
            if (pose == null || (nint)pose->Skeleton != rig || bone >= pose->Skeleton->Bones.Length) continue;
            var model = pose->AccessBoneModelSpace(bone, hkaPose.PropagateOrNot.DontPropagate);
            if (model == null) continue;
            var local = new Vector3(model->Translation.X, model->Translation.Y, model->Translation.Z);
            positions[name] = position + Vector3.Transform(local * scale, rotation);
        }
        return positions.Count > 0;
    }

    private void Place(Skeleton* skeleton, DateTime now)
    {
        skeletonAt = (nint)skeleton;
        placedAt = now;
        places.Clear();
        var wanted = new HashSet<string>(ContactAim.Bones, StringComparer.Ordinal);
        for (var p = 0; p < skeleton->PartialSkeletonCount && wanted.Count > 0; p++)
        {
            var pose = skeleton->PartialSkeletons[p].GetHavokPose(0);
            if (pose == null || pose->Skeleton == null) continue;
            var list = pose->Skeleton->Bones;
            for (var i = 0; i < list.Length; i++)
                if (list[i].Name.String is { } name && wanted.Remove(name))
                    places.Add((name, p, i, (nint)pose->Skeleton));
        }
    }
}
