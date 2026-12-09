using System;
using System.IO;
using Corruption.Core;
using Corruption.Scene;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.ImGuiFileDialog;

namespace Corruption.Windows;

/// The Backup card on the Settings page: export this character's progress to a file, or import one.
public sealed partial class MainWindow
{
    private readonly FileDialogManager fileDialog = new();

    /// The export picked for import, waiting on the confirmation. Null when nothing is pending.
    private ProgressExport? pendingImport;

    private static string DocumentsFolder => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    /// <paramref name="beforeSetup"/>: shown under the setup screen, where only importing makes sense.
    private void DrawBackup(SceneEngine engine, bool beforeSetup = false)
    {
        Theme.CardBox("backup", () =>
        {
            Theme.Heading(FontAwesomeIcon.Save, "Backup");
            if (pendingImport is { } export)
            {
                DrawImportConfirm(engine, export);
                return;
            }

            if (beforeSetup)
            {
                Theme.MutedWrapped("Lost your progress, or moving from another PC? Import an export instead of setting up again.");
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.FileImport, "Import progress")) OpenImportDialog();
                return;
            }

            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.FileExport, "Export progress")) OpenExportDialog();
            ImGui.SameLine();
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.FileImport, "Import progress")) OpenImportDialog();
            Theme.MutedWrapped("A backup of your progress is kept automatically each day, for the last 7 days. Export to keep a copy "
                + "somewhere else, such as before reinstalling or moving to another PC. An import replaces this character's progress.");
        });
    }

    private void OpenExportDialog()
    {
        var name = SceneService.LocalCharacter is { } character ? character.Split('@')[0].Replace(' ', '-') : "Character";
        fileDialog.SaveFileDialog("Export progress", ".json", $"Corruption-{name}-{DateTime.Now:yyyy-MM-dd}", ".json",
            (ok, path) =>
            {
                if (!ok) return;
                if (scene.Export(path, DateTime.UtcNow) is { } error) Notifier.Error(error);
                else Notifier.Info($"Progress exported to {path}.");
            }, DocumentsFolder);
    }

    private void OpenImportDialog()
    {
        if (scene.ImportRefusal() is { } refusal)
        {
            Notifier.Error(refusal);
            return;
        }
        fileDialog.OpenFileDialog("Import progress", ".json",
            (ok, paths) =>
            {
                if (!ok || paths.Count == 0) return;
                string text;
                try { text = File.ReadAllText(paths[0]); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Notifier.Error($"Couldn't read that file: {ex.Message}");
                    return;
                }
                if (ProgressExport.Parse(text, out var error) is { } export) pendingImport = export;
                else Notifier.Error(error!);
            }, 1, DocumentsFolder);
    }

    private void DrawImportConfirm(SceneEngine engine, ProgressExport export)
    {
        var save = export.Save!;
        ImGui.TextColored(Theme.Warning, $"Replace this character's progress? Level {engine.Save.Level} → Level {save.Level}");
        var from = export.Character.Length > 0 ? export.Character : "an unknown character";
        var version = export.PluginVersion.Length > 0 ? $", Corruption {export.PluginVersion}" : "";
        Theme.MutedText($"From {from}, exported {export.ExportedUtc.ToLocalTime():d MMMM yyyy HH:mm}{version}.");
        if (SceneService.LocalCharacter is { } me && export.Character.Length > 0
            && !string.Equals(me, export.Character, StringComparison.OrdinalIgnoreCase))
            ImGui.TextColored(Theme.Warning, $"This came from {export.Character}, not {me}.");
        Theme.MutedText("Your current progress is backed up first. Other characters aren't affected.");

        if (Theme.DangerButton(FontAwesomeIcon.FileImport, "Yes, import"))
        {
            pendingImport = null;
            if (scene.Import(export, DateTime.UtcNow) is { } error) Notifier.Error(error);
            else Notifier.Info($"Progress imported. You're level {save.Level}.");
        }
        ImGui.SameLine();
        if (ImGui.Button("Cancel")) pendingImport = null;
    }
}
