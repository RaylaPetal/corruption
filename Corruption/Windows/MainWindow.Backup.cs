using System;
using System.IO;
using System.Numerics;
using Corruption.Core;
using Corruption.Leaderboard;
using Dalamud.Interface.Utility.Raii;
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
        // A backup fetched by its code goes through the same confirmation as a file.
        if (Leaderboard?.TakeRestored() is { } fetched) (pendingImport, pendingRestore) = (fetched.Export, fetched);
        DrawBackupFile(engine, beforeSetup);
        if (pendingImport is null && Leaderboard is { Available: true } board) DrawBackupCode(board, beforeSetup);
    }

    /// The backup that <see cref="pendingImport"/> came from, when it came from a code and not a file.
    private BoardService.RestoredBackup? pendingRestore;
    private string backupCodeInput = "";
    private bool backupConfirmDelete;

    /// The backup kept on the server under a code: make one, store it now, copy the code, restore from one.
    private void DrawBackupCode(BoardService board, bool beforeSetup)
    {
        Theme.CardBox("backupCode", () =>
        {
            Theme.Heading(FontAwesomeIcon.Cloud, "Backup code");
            var state = board.Backup;
            if (beforeSetup) Theme.MutedWrapped("Have a backup code from another PC? Paste it to bring this character's progress and leaderboard entry back.");
            else if (state is null)
            {
                Theme.MutedWrapped("Keeps a copy of this character's progress on the Corruption server, and hands you a code that brings it back on any PC, "
                    + "together with your leaderboard entry. The copy is encrypted with the code on your PC before it's sent, so the server can't read it. "
                    + "It's stored again once a day while you play, and deleted after a year without one.");
                using (ImRaii.Disabled(board.BackupBusy))
                {
                    if (Theme.PrimaryButton(FontAwesomeIcon.Key, "Create a backup code")) board.CreateBackup();
                }
            }
            else
            {
                ImGui.TextColored(Theme.Good, state.UploadedUtc == default ? "Not stored yet." : $"Last stored {state.UploadedUtc.ToLocalTime():d MMMM HH:mm}.");
                if (scene.Engine is { } engine && state.IsBehind(engine.Save.Prestige, engine.Save.Level))
                {
                    ImGui.PushTextWrapPos();
                    ImGui.TextColored(Theme.Warning, $"Your backup is ahead of this save (prestige {state.UploadedPrestige}, level {state.UploadedLevel}), so it isn't being replaced. "
                        + "Restore it with your code below, or press Back up now to keep this save instead.");
                    ImGui.PopTextWrapPos();
                }
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Copy, "Copy my backup code"))
                {
                    ImGui.SetClipboardText(state.Code);
                    Notifier.Info("Backup code copied. Anyone who has it can read and replace this character's backup, so keep it private.");
                }
                ImGui.SameLine();
                using (ImRaii.Disabled(board.BackupBusy))
                {
                    if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.CloudUploadAlt, "Back up now")) board.BackupNow();
                }
                ImGui.SameLine();
                if (!backupConfirmDelete)
                {
                    if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Trash, "Delete my backup")) backupConfirmDelete = true;
                }
                else
                {
                    if (Theme.DangerButton(FontAwesomeIcon.Trash, "Yes, delete it"))
                    {
                        board.DeleteBackup();
                        backupConfirmDelete = false;
                    }
                    ImGui.SameLine();
                    if (ImGui.Button("Cancel##backupDelete")) backupConfirmDelete = false;
                }
                Theme.MutedWrapped("Stored again once a day while you play. The code is the only way in: nobody can recover it for you, and anyone who has it can read the backup.");
            }

            ImGui.SetNextItemWidth(MathF.Min(300 * Scale, ImGui.GetContentRegionAvail().X - 110 * Scale));
            ImGui.InputTextWithHint("##backupCode", "Paste a backup code", ref backupCodeInput, 64);
            ImGui.SameLine();
            using (ImRaii.Disabled(board.BackupBusy || backupCodeInput.Trim().Length == 0))
            {
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.CloudDownloadAlt, "Restore")) board.FetchBackup(backupCodeInput);
            }
            if (board.BackupBusy) Theme.MutedText("One moment...");
            else if (board.BackupNotice is { } notice)
            {
                ImGui.PushTextWrapPos();
                ImGui.TextColored(board.BackupNoticeOk ? Theme.Good : Theme.Warning, notice);
                ImGui.PopTextWrapPos();
            }
        });
    }

    private void DrawBackupFile(SceneEngine engine, bool beforeSetup)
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
            Theme.MutedWrapped("A backup is kept each day for 7 days. An import replaces this character's progress, and an export edited by hand isn't loaded.");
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
                if (ProgressExport.Parse(text, DateTime.UtcNow, out var error) is { } export) (pendingImport, pendingRestore) = (export, null);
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
            // Importing unloads the character for a frame, so who it is has to be known first.
            var (id, restore) = (scene.CharacterId, pendingRestore);
            (pendingImport, pendingRestore) = (null, null);
            if (scene.Import(export, DateTime.UtcNow) is { } error) Notifier.Error(error);
            else
            {
                Notifier.Info($"Progress imported. You're level {save.Level}.");
                if (restore is not null)
                {
                    Leaderboard?.FinishRestore(restore, id);
                    backupCodeInput = "";
                }
            }
        }
        ImGui.SameLine();
        if (ImGui.Button("Cancel")) (pendingImport, pendingRestore) = (null, null);
    }
}
