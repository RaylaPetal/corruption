using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Corruption.Core;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;

namespace Corruption.Game;

/// What the models the local character wears are made for: a belly bone, a penis, a pussy. A skeleton can have a bone
/// while nothing worn is weighted to it, so the skeleton alone says little. The idea of asking the worn models follows
/// Slappy and Grabby (GPL-3.0); this only looks for the bones' names in each model file, which is enough to tell a
/// body made for them from one that isn't. Files are read off the framework thread, once each.
public sealed unsafe class WornBodyCheck
{
    [Flags]
    private enum Seen { None = 0, Read = 1, Unreadable = 2, Belly = 4, Penis = 8, Pussy = 16 }

    /// Model files already looked at, and what they name. None while one is still being read.
    private readonly ConcurrentDictionary<string, Seen> files = new(StringComparer.OrdinalIgnoreCase);

    /// A name in a model file ends in a zero, which keeps "iv_fukubu_phys" apart from "iv_fukubu_phys_l".
    private static readonly byte[][] BellyNames = [.. BellyGrowth.BellyBones.Select(b => Encoding.ASCII.GetBytes(b + "\0"))];

    /// The IVCS bones of a penis, erect or soft, and of a pussy: the start of the names, since each has several.
    private static readonly byte[][] PenisNames = [Encoding.ASCII.GetBytes("iv_ochinko_"), Encoding.ASCII.GetBytes("iv_funyachin_")];
    private static readonly byte[][] PussyNames = [Encoding.ASCII.GetBytes("iv_omanko"), Encoding.ASCII.GetBytes("iv_kuritto")];

    /// True when something worn names a belly bone, false when nothing does, null while that isn't known yet.
    /// Framework thread.
    public bool? FollowsBelly(IPlayerCharacter me)
        => Worn(me) is not var (seen, complete) ? null : seen.HasFlag(Seen.Belly) ? true : complete ? false : null;

    /// What the worn models show the character has. Null when nothing worn is made for either, as in clothes or on a
    /// body without them, or while files are still being read: then what was known before stands. Framework thread.
    public Anatomy? Anatomy(IPlayerCharacter me)
    {
        if (Worn(me) is not var (seen, complete) || !complete) return null;
        var (penis, pussy) = (seen.HasFlag(Seen.Penis), seen.HasFlag(Seen.Pussy));
        return penis && pussy ? Core.Anatomy.Both : penis ? Core.Anatomy.Penis : pussy ? Core.Anatomy.Vagina : null;
    }

    /// Each worn model and what was found in it, for the Debug page. Framework thread.
    public System.Collections.Generic.List<string> Describe(IPlayerCharacter me)
    {
        var lines = new System.Collections.Generic.List<string>();
        try
        {
            var draw = ((Character*)me.Address)->GameObject.DrawObject;
            if (draw == null || draw->GetObjectType() != ObjectType.CharacterBase) return lines;
            var body = (CharacterBase*)draw;
            if (body->Models == null) return lines;
            for (var i = 0; i < body->SlotCount; i++)
            {
                var model = body->Models[i];
                if (model == null || model->ModelResourceHandle == null) continue;
                var raw = model->ModelResourceHandle->ResourceHandle.FileName.ToString();
                var path = PathOf(raw);
                var state = files.TryGetValue(path, out var seen) ? seen == Seen.None ? "reading" : seen.ToString() : "not looked at";
                lines.Add($"{i}: {state}  {(path.Length > 70 ? "…" + path[^70..] : path)}");
            }
        }
        catch (Exception ex) { lines.Add($"failed: {ex.Message}"); }
        return lines;
    }

    /// Everything the worn models name together, and whether every one of them has been read.
    private (Seen Seen, bool Complete)? Worn(IPlayerCharacter me)
    {
        try
        {
            var draw = ((Character*)me.Address)->GameObject.DrawObject;
            if (draw == null || draw->GetObjectType() != ObjectType.CharacterBase) return null;
            var body = (CharacterBase*)draw;
            if (body->GetModelType() != CharacterBase.ModelType.Human || body->Models == null) return null;
            var all = Seen.None;
            var complete = true;
            for (var i = 0; i < body->SlotCount; i++)
            {
                var model = body->Models[i];
                if (model == null || model->ModelResourceHandle == null) continue;
                var path = PathOf(model->ModelResourceHandle->ResourceHandle.FileName.ToString());
                if (path.Length == 0) continue;
                if (!files.TryGetValue(path, out var seen))
                {
                    if (files.Count > 512) files.Clear();
                    files[path] = Seen.None;
                    Task.Run(() => Read(path));
                }
                // A file that can't be read proves nothing either way.
                if (!seen.HasFlag(Seen.Read)) complete = false;
                all |= seen;
            }
            return (all, complete);
        }
        catch (Exception ex)
        {
            Plugin.Log.Debug($"Worn body check failed: {ex.Message}");
            return null;
        }
    }

    /// A redirected file is named "|something|C:/mods/file.mdl": the real path is what follows the last bar.
    private static string PathOf(string name)
    {
        var bar = name.LastIndexOf('|');
        return (bar >= 0 ? name[(bar + 1)..] : name).Trim();
    }

    private void Read(string path)
    {
        try
        {
            var data = Path.IsPathRooted(path) ? File.ReadAllBytes(path) : Plugin.DataManager.GetFile(path)?.Data;
            if (data is null)
            {
                files[path] = Seen.Unreadable;
                return;
            }
            var seen = Seen.Read;
            if (Names(data, BellyNames)) seen |= Seen.Belly;
            if (Names(data, PenisNames)) seen |= Seen.Penis;
            if (Names(data, PussyNames)) seen |= Seen.Pussy;
            files[path] = seen;
        }
        catch (Exception ex)
        {
            Plugin.Log.Debug($"Worn body check couldn't read {path}: {ex.Message}");
            files[path] = Seen.Unreadable;
        }
    }

    private static bool Names(byte[] data, byte[][] names)
    {
        foreach (var name in names)
            if (data.AsSpan().IndexOf(name) >= 0) return true;
        return false;
    }
}
