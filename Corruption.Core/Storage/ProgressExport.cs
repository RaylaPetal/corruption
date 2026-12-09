using System.Text.Json;

namespace Corruption.Core;

/// One character's progress as a file the player keeps: written by Export, read by Import.
public sealed class ProgressExport
{
    /// Raised only when the wrapper itself changes so older plugins can't read it. New save fields don't need it.
    public const int CurrentFormat = 1;

    public int Format { get; set; }

    /// The plugin version that wrote it. For display only.
    public string PluginVersion { get; set; } = "";

    public DateTime ExportedUtc { get; set; }

    /// `Name@World` of the character it came from. For display only: an import goes into whoever is logged in.
    public string Character { get; set; } = "";

    public CharacterSave? Save { get; set; }

    public static ProgressExport Create(CharacterSave save, string character, string pluginVersion, DateTime now)
        => new() { Format = CurrentFormat, PluginVersion = pluginVersion, ExportedUtc = now, Character = character, Save = save };

    public string Serialize() => JsonStore.Serialize(this);

    /// The export in <paramref name="text"/>, or null with <paramref name="error"/> saying why it can't be imported.
    public static ProgressExport? Parse(string text, out string? error)
    {
        ProgressExport? export;
        try
        {
            export = JsonStore.Deserialize<ProgressExport>(text);
        }
        catch (JsonException)
        {
            error = "That file isn't a Corruption progress export.";
            return null;
        }

        if (export is null || export.Format <= 0 || export.Save is null)
        {
            error = "That file isn't a Corruption progress export.";
            return null;
        }
        if (export.Format > CurrentFormat)
        {
            error = "That export was made by a newer version of Corruption. Update the plugin to import it.";
            return null;
        }
        error = null;
        return export;
    }

    /// The save as it should go in: time between export and import isn't time away, so nothing fades for it.
    public static CharacterSave PrepareForImport(CharacterSave save, DateTime now)
    {
        save.LastVerifiedUtc = now;
        save.FadedThroughUtc = now;
        return save;
    }
}
