using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Fh6ButtonIconsFix.Core.Archives;
using Fh6ButtonIconsFix.Core.Profiles;
using Fh6ButtonIconsFix.Core.StringTables;
using Fh6ButtonIconsFix.Core.Xaml;

namespace Fh6ButtonIconsFix.Core.Install;

/// <summary>Applies, restores and inspects the patch in a game install, always keeping the originals recoverable.</summary>
public sealed partial class Installer
{
    private const string OldPatchMessage =
        "The game files have changed and still contain an old patch. Verify the game files in the Xbox app or Steam, then try again.";

    private readonly AppStore _store;
    private readonly IGameProcess _process;

    public Installer(AppStore store, IGameProcess process)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(process);
        _store = store;
        _process = process;
    }

    /// <summary>Test seam: copies a built file over a game file. Rollback and restore never use it.</summary>
    internal Action<string, string> CopyFile { get; set; } = (source, target) => File.Copy(source, target, overwrite: true);

    public InstallStatus GetStatus(GameInstall install)
    {
        ArgumentNullException.ThrowIfNull(install);
        return Guard(() =>
        {
            var status = ComputeStatus(install);
            AppLog.Info("status", $"{status.Kind}: {status.Message} (apply={status.CanApply}, restore={status.CanRestore}, adopt={status.CanAdopt}, profile={status.ProfileId ?? "-"})");
            return status;
        });
    }

    public ApplyResult Apply(GameInstall install, WheelProfile profile, IProgress<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(profile);
        AppLog.Info("install", $"Apply started: {install.ContentPath}, game version {install.Version}, profile '{profile.Id}'");
        return Guard(() =>
        {
            var result = ApplyCore(install, profile, progress);
            AppLog.Info("install", $"Apply succeeded for profile '{profile.Id}' (skipped languages: {result.SkippedLanguages.Count})");
            return result;
        }, "install");
    }

    public void Restore(GameInstall install, IProgress<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(install);
        AppLog.Info("restore", $"Restore started: {install.ContentPath}, game version {install.Version}");
        Guard(() =>
        {
            RestoreCore(install, progress);
            AppLog.Info("restore", "Restore succeeded");
            return 0;
        }, "restore");
    }

    /// <summary>Accepts the current files as the new originals (after a game update).</summary>
    public void Adopt(GameInstall install, IProgress<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(install);
        AppLog.Info("adopt", $"Adopt started: {install.ContentPath}, game version {install.Version}");
        Guard(() =>
        {
            AdoptCore(install, progress);
            AppLog.Info("adopt", "Adopt succeeded");
            return 0;
        }, "adopt");
    }

    private ApplyResult ApplyCore(GameInstall install, WheelProfile profile, IProgress<string>? progress)
    {
        RequireClosedGame();
        var status = ComputeStatus(install);
        if (!status.CanApply)
            throw new InstallException(status.Message);

        var state = _store.Load();
        var key = AppStore.InstallKey(install);
        if (!state.Installs.TryGetValue(key, out var record))
        {
            progress?.Report("Backing up the original game files");
            AppLog.Info("install", "No backup recorded for this install; creating one");
            record = BackupCurrentFiles(install, install.Version);
            state.Installs[key] = record;
            _store.Save(state);
        }
        else
        {
            progress?.Report("Checking the backup");
            AppLog.Info("install", $"Reusing backup '{record.BackupId}'");
            VerifyBackup(record);
        }

        var backup = _store.BackupFolder(record.BackupId);
        var work = _store.CreateWorkFolder();
        try
        {
            var stringTables = GameFiles.ToDiskPath(install.ContentPath, GameFiles.StringTablesFolder);
            var steamLanguage = SteamLanguage.Read(install.ContentPath);
            var preferred = GameLanguagePriority.PreferredCodes(steamLanguage, CultureInfo.CurrentUICulture.Name);
            AppLog.Info("install", $"Languages patched first: {(preferred.Count == 0 ? "none known" : string.Join(", ", preferred))} (Steam language {steamLanguage ?? "unknown"}, Windows language {CultureInfo.CurrentUICulture.Name})");
            var result = PatchBuilder.Build(backup, stringTables, profile, progress, preferred);

            progress?.Report("Verifying the patched files");
            AppLog.Info("install", "Verifying the patched files");
            var built = new Dictionary<string, string>();
            foreach (var path in GameFiles.Paths)
            {
                var bytes = result.Files[path];
                VerifyBuilt(path, bytes, File.ReadAllBytes(GameFiles.ToDiskPath(backup, path)));
                var target = GameFiles.ToDiskPath(work, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, bytes);
                built[path] = FileHash.Sha256(target);
                AppLog.Info("install", $"Built {path}: {bytes.Length} bytes, sha256 {built[path]}");
            }

            // Recorded before writing so that an interrupted write is recognised as our own mixed state.
            foreach (var hash in built.Values.Where(h => !record.Written.Contains(h)))
                record.Written.Add(hash);
            _store.Save(state);

            progress?.Report("Installing the patched files");
            try
            {
                foreach (var path in GameFiles.Paths)
                {
                    var target = GameFiles.ToDiskPath(install.ContentPath, path);
                    var before = FileHash.Sha256(target);
                    CopyFile(GameFiles.ToDiskPath(work, path), target);
                    var after = FileHash.Sha256(target);
                    AppLog.Info("install", $"Copied {path}: sha256 before {before}, after {after}, expected {built[path]}");
                    if (after != built[path])
                        throw new IOException($"{path} does not match the patched file after copying.");
                }
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                AppLog.Error("install", "Copying the patched files failed; rolling back", ex);
                var restored = TryRollback(install, record, progress);
                AppLog.Info("install", $"Rollback {(restored ? "succeeded" : "failed")}");
                throw new InstallException(
                    $"Could not install the patched files: {ex.Message} "
                    + (restored ? "The original files were put back." : "Putting the original files back also failed; use Restore."),
                    ex,
                    ex is UnauthorizedAccessException);
            }

            record.Patched.RemoveAll(s => s.ProfileId == profile.Id);
            record.Patched.Add(new PatchedSet { ProfileId = profile.Id, ProfileName = profile.Model, Files = built });
            state.LastGameFolder = install.ContentPath;
            _store.Save(state);
            progress?.Report("Done");
            return new ApplyResult(result.SkippedLanguages);
        }
        finally
        {
            DeleteQuietly(work);
        }
    }

    private void RestoreCore(GameInstall install, IProgress<string>? progress)
    {
        RequireClosedGame();
        var status = ComputeStatus(install);
        if (!status.CanRestore)
            throw new InstallException(status.Message);

        var record = _store.Load().Installs[AppStore.InstallKey(install)];
        progress?.Report("Checking the backup");
        VerifyBackup(record);

        progress?.Report("Restoring the original files");
        AppLog.Info("restore", $"Restoring from backup '{record.BackupId}'");
        CopyBackupToGame(install, record);
        progress?.Report("Done");
    }

    private void AdoptCore(GameInstall install, IProgress<string>? progress)
    {
        RequireClosedGame();
        var status = ComputeStatus(install);
        if (!status.CanAdopt)
            throw new InstallException(status.Message);

        var state = _store.Load();
        var key = AppStore.InstallKey(install);
        var record = state.Installs[key];
        var version = GameLocator.FromFolder(install.ContentPath, install.Store)?.Version ?? install.Version;

        progress?.Report("Backing up the current game files");
        AppLog.Info("adopt", $"Backing up the current files as the new originals (version {version})");
        var fresh = BackupCurrentFiles(install, version, keepExisting: true);
        record.Version = fresh.Version;
        record.BackupId = fresh.BackupId;
        record.Original = fresh.Original;
        record.Patched.Clear();
        _store.Save(state);
        progress?.Report("Done");
    }

    private InstallStatus ComputeStatus(GameInstall install)
    {
        var state = _store.Load();
        state.Installs.TryGetValue(AppStore.InstallKey(install), out var record);
        var current = HashGameFiles(install);
        var written = state.Installs.Values.SelectMany(r => r.Written).ToHashSet(StringComparer.Ordinal);
        foreach (var path in GameFiles.Paths)
            AppLog.Info("status", $"{path}: {DescribeFile(path, current[path], record, written)}");

        if (record is not null)
        {
            if (GameFiles.Paths.All(p => current[p] == record.Original[p]))
                return new InstallStatus(InstallStatusKind.Original, null, null, "Original game files.", true, false, false);

            var set = record.Patched.FirstOrDefault(s => GameFiles.Paths.All(p => s.Files[p] == current[p]));
            if (set is not null)
                return new InstallStatus(InstallStatusKind.Patched, set.ProfileId, set.ProfileName, $"Patched ({set.ProfileName}).", true, true, false);
        }

        var anyWritten = current.Values.Any(written.Contains);
        if (record is null)
        {
            if (!anyWritten && !UiZipHasMarks(install))
                return new InstallStatus(InstallStatusKind.Original, null, null, "Original game files.", true, false, false);
            return Unknown(InstallStatusKind.UnknownWithMarks, OldPatchMessage);
        }

        if (GameFiles.Paths.All(p => current[p] == record.Original[p] || written.Contains(current[p])))
        {
            return new InstallStatus(
                InstallStatusKind.UnknownWithMarks, null, null,
                "The game files are in a mixed state, probably after an interrupted operation. Use Restore to put the originals back.",
                false, true, false);
        }

        if (anyWritten || UiZipHasMarks(install))
            return Unknown(InstallStatusKind.UnknownWithMarks, OldPatchMessage);

        return new InstallStatus(
            InstallStatusKind.UnknownWithoutMarks, null, null,
            "The game files have changed, probably after a game update. Use the current files as originals to continue.",
            false, false, true);
    }

    private static string DescribeFile(string path, string hash, InstallRecord? record, HashSet<string> written)
    {
        if (record is not null && record.Original[path] == hash)
            return "original";
        if (record is not null && record.Patched.FirstOrDefault(s => s.Files[path] == hash) is { } set)
            return $"patched by '{set.ProfileId}'";
        if (written.Contains(hash))
            return "written by this tool (not matching the current record)";
        return $"unknown, sha256 {hash}";
    }

    private static InstallStatus Unknown(InstallStatusKind kind, string message) =>
        new(kind, null, null, message, false, false, false);

    /// <summary>True when UI.zip contains patch marks, or when that cannot be determined.</summary>
    private static bool UiZipHasMarks(GameInstall install)
    {
        var zip = File.ReadAllBytes(GameFiles.ToDiskPath(install.ContentPath, GameFiles.UiZip));
        try
        {
            foreach (var entry in new[] { UiPatcher.TexturesEntry, UiPatcher.DefaultStylesEntry, UiPatcher.InputOptionsEntry })
            {
                if (UiPatcher.HasPatchMarks(Encoding.ASCII.GetString(AlignedZip.ReadEntry(zip, entry))))
                    return true;
            }
            return false;
        }
        catch (Exception ex) when (!IsIo(ex))
        {
            return true;
        }
    }

    private Dictionary<string, string> HashGameFiles(GameInstall install) =>
        GameFiles.Paths.ToDictionary(p => p, p => FileHash.Sha256(GameFiles.ToDiskPath(install.ContentPath, p)));

    /// <summary>Copies the current game files into a new backup folder and checks the copies.</summary>
    private InstallRecord BackupCurrentFiles(GameInstall install, string version, bool keepExisting = false)
    {
        var hashes = HashGameFiles(install);
        var baseId = $"{SanitizeRegex().Replace(version, "_")}-{hashes[GameFiles.UiZip][..12]}";
        var backupId = baseId;
        // Adopting must never overwrite an older backup, even if only the texture files changed.
        for (var n = 2; keepExisting && Directory.Exists(_store.BackupFolder(backupId)); n++)
            backupId = $"{baseId}-{n}";
        var folder = _store.BackupFolder(backupId);
        foreach (var path in GameFiles.Paths)
        {
            var target = GameFiles.ToDiskPath(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(GameFiles.ToDiskPath(install.ContentPath, path), target, overwrite: true);
            AppLog.Info("backup", $"Backed up {path} to '{backupId}': sha256 {hashes[path]}");
            if (FileHash.Sha256(target) != hashes[path])
                throw new InstallException($"The backup copy of {path} does not match the game file; nothing was changed.");
        }
        return new InstallRecord { Version = version, BackupId = backupId, Original = hashes };
    }

    private void VerifyBackup(InstallRecord record)
    {
        var folder = _store.BackupFolder(record.BackupId);
        foreach (var path in GameFiles.Paths)
        {
            var file = GameFiles.ToDiskPath(folder, path);
            if (!File.Exists(file) || FileHash.Sha256(file) != record.Original[path])
                throw new InstallException($"The backup is damaged ({path} is missing or changed): {folder}. Nothing was changed.");
        }
    }

    private void CopyBackupToGame(GameInstall install, InstallRecord record)
    {
        var folder = _store.BackupFolder(record.BackupId);
        foreach (var path in GameFiles.Paths)
        {
            var target = GameFiles.ToDiskPath(install.ContentPath, path);
            var before = FileHash.Sha256(target);
            File.Copy(GameFiles.ToDiskPath(folder, path), target, overwrite: true);
            var after = FileHash.Sha256(target);
            AppLog.Info("restore", $"Copied backup of {path}: sha256 before {before}, after {after}, expected {record.Original[path]}");
            if (after != record.Original[path])
                throw new IOException($"{path} does not match the original after restoring.");
        }
    }

    private bool TryRollback(GameInstall install, InstallRecord record, IProgress<string>? progress)
    {
        progress?.Report("Putting the original files back");
        try
        {
            CopyBackupToGame(install, record);
            return true;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            AppLog.Error("install", "The rollback failed", ex);
            return false;
        }
    }

    private static void VerifyBuilt(string path, byte[] built, byte[] original)
    {
        try
        {
            AlignedZip.Verify(built);
        }
        catch (ZipFormatException ex)
        {
            throw new InstallException($"The patched {path} is not a valid archive: {ex.Message}", ex);
        }

        var originalNames = AlignedZip.ReadEntryNames(original);
        var names = AlignedZip.ReadEntryNames(built);
        var sameStart = names.Count >= originalNames.Count && names.Take(originalNames.Count).SequenceEqual(originalNames);
        if (!sameStart || (path == GameFiles.UiZip && names.Count != originalNames.Count))
            throw new InstallException($"The patched {path} does not keep the original entries in order.");
        // The game does not start when UI.zip changes size or its entries move.
        if (path == GameFiles.UiZip && !AlignedZip.HasSameLayout(original, built))
            throw new InstallException($"The patched {path} does not keep the size and layout of the original.");
    }

    private void RequireClosedGame()
    {
        if (_process.IsRunning())
            throw new InstallException("Forza Horizon 6 is running. Close the game and try again.");
    }

    private static void DeleteQuietly(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (IsIo(ex))
        {
            // Leftover work files are harmless.
        }
    }

    private static bool IsIo(Exception ex) => ex is IOException or UnauthorizedAccessException;

    private static bool IsExpected(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ZipFormatException or InvalidDataException
            or Textures.SwatchbinFormatException or XamlPatchException;

    private static T Guard<T>(Func<T> action, string area = "status")
    {
        try
        {
            return action();
        }
        catch (InstallException ex)
        {
            AppLog.Error(area, "Operation failed", ex);
            throw;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            AppLog.Error(area, "Operation failed", ex);
            throw new InstallException(ex.Message, ex, ex is UnauthorizedAccessException);
        }
    }

    [GeneratedRegex("[^A-Za-z0-9._-]")]
    private static partial Regex SanitizeRegex();
}
