using Corruption.Core;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;

namespace Corruption.Game;

/// Reads a character's looping pose from its emote state, adapted from PoseKit's PoseIdentifier.
public static unsafe class PoseReader
{
    /// Null unless the character is in a looping emote.
    public static PoseKey? Read(IPlayerCharacter? player)
    {
        if (player is null) return null;
        var character = (Character*)player.Address;
        if (character == null) return null;
        if (character->Mode is not (CharacterModes.InPositionLoop or CharacterModes.EmoteLoop)) return null;
        return PoseKey.Normalized(character->ModeParam, character->EmoteController.CPoseState);
    }

    /// The raw state, for the debug panel.
    public static string Describe(IPlayerCharacter? player)
    {
        if (player is null) return "not loaded";
        var character = (Character*)player.Address;
        return character == null
            ? "no character"
            : $"mode {character->Mode}, param {character->ModeParam}, cpose {character->EmoteController.CPoseState}";
    }

    /// The race of the body on screen, which a glamour plugin can change. Null when none is drawn, or it isn't a person.
    public static byte? DrawnRace(IPlayerCharacter player)
    {
        var character = (Character*)player.Address;
        if (character == null || character->DrawObject == null) return null;
        if (character->DrawObject->GetObjectType() != ObjectType.CharacterBase) return null;
        if (((CharacterBase*)character->DrawObject)->GetModelType() != CharacterBase.ModelType.Human) return null;
        return ((Human*)character->DrawObject)->Customize.Race;
    }

    /// The character's own race, whatever is drawn.
    public static byte OwnRace(IPlayerCharacter player) => player.Customize[(int)CustomizeIndex.Race];

    /// Whether this character is left out of Corruption.
    public static Exclusion ExclusionOf(IPlayerCharacter player) => BodyExclusion.Of(DrawnRace(player), OwnRace(player));

    public static string? RaceCode(IPlayerCharacter? player)
    {
        if (player is null) return null;
        var customize = player.Customize;
        return RaceCodes.Of(customize[(int)CustomizeIndex.Race], customize[(int)CustomizeIndex.Tribe], customize[(int)CustomizeIndex.Gender]);
    }
}
