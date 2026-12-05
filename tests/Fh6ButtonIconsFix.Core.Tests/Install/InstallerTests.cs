using System.Text;
using Fh6ButtonIconsFix.Core.Archives;
using Fh6ButtonIconsFix.Core.Install;
using Fh6ButtonIconsFix.Core.StringTables;
using Fh6ButtonIconsFix.Core.Tests.StringTables;
using Fh6ButtonIconsFix.Core.Textures;
using Fh6ButtonIconsFix.Core.Xaml;

namespace Fh6ButtonIconsFix.Core.Tests.Install;

public class InstallerTests : IDisposable
{
    private readonly FakeGame _game = new();

    public void Dispose() => _game.Dispose();

    private static string Text(byte[] zip, string entry) => Encoding.ASCII.GetString(AlignedZip.ReadEntry(zip, entry));

    private static int Count(string text, string value) => text.Split(value).Length - 1;

    [Fact]
    public void FreshInstall_IsOriginal()
    {
        var status = _game.NewInstaller().GetStatus(_game.Install);

        Assert.Equal(InstallStatusKind.Original, status.Kind);
        Assert.True(status.CanApply);
        Assert.False(status.CanRestore);
        Assert.False(status.CanAdopt);
    }

    [Fact]
    public void Apply_PatchesTheThreeFilesAndBacksUpTheOriginals()
    {
        var installer = _game.NewInstaller();
        var originals = _game.Snapshot();
        var profile = _game.MakeProfile("wheel-a", "Wheel A", 1, 2, 20);

        var result = installer.Apply(_game.Install, profile);

        Assert.Empty(result.SkippedLanguages);
        var status = installer.GetStatus(_game.Install);
        Assert.Equal(InstallStatusKind.Patched, status.Kind);
        Assert.Equal("wheel-a", status.ProfileId);
        Assert.Equal("Patched (Wheel A).", status.Message);
        Assert.True(status.CanRestore);

        var backup = _game.OnlyBackupFolder();
        Assert.StartsWith("3.461.691.0-", Path.GetFileName(backup));
        foreach (var (path, bytes) in originals)
            Assert.Equal(bytes, File.ReadAllBytes(GameFiles.ToDiskPath(backup, path)));

        var ui = _game.Read(GameFiles.UiZip);
        AlignedZip.Verify(ui);
        Assert.Equal(AlignedZip.ReadEntryNames(originals[GameFiles.UiZip]), AlignedZip.ReadEntryNames(ui));
        Assert.Equal(AlignedZip.ReadEntry(originals[GameFiles.UiZip], FakeGame.Unrelated), AlignedZip.ReadEntry(ui, FakeGame.Unrelated));
        Assert.True(UiPatcher.HasPatchMarks(Text(ui, UiPatcher.TexturesEntry)));
        Assert.Contains("Button 20", Text(ui, UiPatcher.InputOptionsEntry));

        foreach (var path in new[] { GameFiles.TexturesZip, GameFiles.HiResTexturesZip })
        {
            var zip = _game.Read(path);
            AlignedZip.Verify(zip);
            var originalNames = AlignedZip.ReadEntryNames(originals[path]);
            var names = AlignedZip.ReadEntryNames(zip);
            Assert.Equal(originalNames, names.Take(originalNames.Count));
            Assert.Equal(["Wheel_Controller_20.swatchbin", "Medium/Wheel_Controller_20.swatchbin"], names.Skip(originalNames.Count));

            var root = Swatchbin.ReadInfo(AlignedZip.ReadEntry(zip, "Wheel_Controller_20.swatchbin"));
            var medium = Swatchbin.ReadInfo(AlignedZip.ReadEntry(zip, "Medium/Wheel_Controller_20.swatchbin"));
            Assert.Equal((FakeGame.RootSize, FakeGame.RootSize), (root.Width, root.Height));
            Assert.Equal((FakeGame.MediumSize, FakeGame.MediumSize), (medium.Width, medium.Height));
            Assert.NotEqual(
                AlignedZip.ReadEntry(originals[path], "Wheel_Controller_1.swatchbin"),
                AlignedZip.ReadEntry(zip, "Wheel_Controller_1.swatchbin"));
            Assert.Equal(
                AlignedZip.ReadEntry(originals[path], "Wheel_Controller_3.swatchbin"),
                AlignedZip.ReadEntry(zip, "Wheel_Controller_3.swatchbin"));
        }
    }

    [Fact]
    public void Apply_LeavesNothingExtraInTheGameFolderOrWorkFolder()
    {
        var before = Directory.GetFileSystemEntries(_game.Content, "*", SearchOption.AllDirectories).Order().ToList();

        _game.NewInstaller().Apply(_game.Install, _game.MakeProfile("wheel-a", "Wheel A", 1, 20));

        Assert.Equal(before, Directory.GetFileSystemEntries(_game.Content, "*", SearchOption.AllDirectories).Order());
        Assert.Empty(Directory.GetDirectories(Path.Combine(_game.StoreFolder, "work")));
        Assert.True(File.Exists(Path.Combine(_game.StoreFolder, "state.json")));
    }

    [Fact]
    public void Restore_PutsTheOriginalsBackByteForByte()
    {
        var installer = _game.NewInstaller();
        var originals = _game.Snapshot();
        installer.Apply(_game.Install, _game.MakeProfile("wheel-a", "Wheel A", 1, 2, 20));

        installer.Restore(_game.Install);

        Assert.Equal(InstallStatusKind.Original, installer.GetStatus(_game.Install).Kind);
        _game.AssertUnchanged(originals);
    }

    [Fact]
    public void SwitchingProfile_BuildsFromTheOriginals()
    {
        var installer = _game.NewInstaller();
        var originals = _game.Snapshot();
        installer.Apply(_game.Install, _game.MakeProfile("wheel-a", "Wheel A", 1, 2, 20));

        installer.Apply(_game.Install, _game.MakeProfile("wheel-b", "Wheel B", 1, 3));

        var status = installer.GetStatus(_game.Install);
        Assert.Equal(InstallStatusKind.Patched, status.Kind);
        Assert.Equal("wheel-b", status.ProfileId);
        var ui = _game.Read(GameFiles.UiZip);
        Assert.Equal(1, Count(Text(ui, UiPatcher.TexturesEntry), "FH6WI_Button1\""));
        Assert.DoesNotContain("FH6WI_Button2\"", Text(ui, UiPatcher.TexturesEntry));
        Assert.Equal(
            AlignedZip.ReadEntryNames(originals[GameFiles.TexturesZip]),
            AlignedZip.ReadEntryNames(_game.Read(GameFiles.TexturesZip)));

        installer.Restore(_game.Install);
        _game.AssertUnchanged(originals);
    }

    [Fact]
    public void ReapplyingTheSameProfile_KeepsASingleRecordAndSameFiles()
    {
        var installer = _game.NewInstaller();
        var profile = _game.MakeProfile("wheel-a", "Wheel A", 1, 2);
        installer.Apply(_game.Install, profile);
        var first = _game.Snapshot();

        installer.Apply(_game.Install, profile);

        _game.AssertUnchanged(first);
        var record = new AppStore(_game.StoreFolder).Load().Installs.Values.Single();
        Assert.Single(record.Patched);
        Assert.Equal(2, record.Written.Count); // the two synthetic texture zips are identical
    }

    [Fact]
    public void RunningGame_RefusesEveryOperationAndTouchesNothing()
    {
        var installer = _game.NewInstaller();
        var profile = _game.MakeProfile("wheel-a", "Wheel A", 1);
        _game.Process.Running = true;
        var originals = _game.Snapshot();

        Assert.Throws<InstallException>(() => installer.Apply(_game.Install, profile));
        _game.AssertUnchanged(originals);
        Assert.False(Directory.Exists(Path.Combine(_game.StoreFolder, "backups")));

        _game.Process.Running = false;
        installer.Apply(_game.Install, profile);
        var patched = _game.Snapshot();
        _game.Process.Running = true;

        Assert.Throws<InstallException>(() => installer.Restore(_game.Install));
        Assert.Throws<InstallException>(() => installer.Adopt(_game.Install));
        Assert.Throws<InstallException>(() => installer.Apply(_game.Install, _game.MakeProfile("wheel-b", "Wheel B", 2)));
        _game.AssertUnchanged(patched);
    }

    [Fact]
    public void UnknownFile_IsReportedAndOnlyAdoptIsAllowed()
    {
        var installer = _game.NewInstaller();
        var profile = _game.MakeProfile("wheel-a", "Wheel A", 1);
        installer.Apply(_game.Install, profile);
        installer.Restore(_game.Install);
        _game.Write(GameFiles.TexturesZip, [1, 2, 3, 4, 5]);
        var changed = _game.Snapshot();

        var status = installer.GetStatus(_game.Install);

        Assert.Equal(InstallStatusKind.UnknownWithoutMarks, status.Kind);
        Assert.False(status.CanApply);
        Assert.False(status.CanRestore);
        Assert.True(status.CanAdopt);
        Assert.Throws<InstallException>(() => installer.Apply(_game.Install, profile));
        Assert.Throws<InstallException>(() => installer.Restore(_game.Install));
        _game.AssertUnchanged(changed);
    }

    [Fact]
    public void Adopt_UsesTheCurrentFilesAsNewOriginalsWithANewBackup()
    {
        var installer = _game.NewInstaller();
        var profile = _game.MakeProfile("wheel-a", "Wheel A", 1, 20);
        installer.Apply(_game.Install, profile);
        installer.Restore(_game.Install);
        var oldBackup = _game.OnlyBackupFolder();
        var oldBackupFile = File.ReadAllBytes(GameFiles.ToDiskPath(oldBackup, GameFiles.TexturesZip));

        // A "game update": a different but valid texture archive.
        var updated = FakeGame.TextureZip(fill: 7);
        _game.Write(GameFiles.TexturesZip, updated);
        Assert.Equal(InstallStatusKind.UnknownWithoutMarks, installer.GetStatus(_game.Install).Kind);

        installer.Adopt(_game.Install);

        Assert.Equal(InstallStatusKind.Original, installer.GetStatus(_game.Install).Kind);
        Assert.Equal(2, Directory.GetDirectories(Path.Combine(_game.StoreFolder, "backups")).Length);
        Assert.Equal(oldBackupFile, File.ReadAllBytes(GameFiles.ToDiskPath(oldBackup, GameFiles.TexturesZip)));
        var record = new AppStore(_game.StoreFolder).Load().Installs.Values.Single();
        Assert.Empty(record.Patched);
        Assert.Equal(2, record.Written.Count); // the two synthetic texture zips are identical

        var adopted = _game.Snapshot();
        installer.Apply(_game.Install, profile);
        Assert.Equal(InstallStatusKind.Patched, installer.GetStatus(_game.Install).Kind);
        installer.Restore(_game.Install);
        _game.AssertUnchanged(adopted);
    }

    [Fact]
    public void FilesWithPatchMarksAndNoRecord_AreUnknownWithMarks()
    {
        var other = Path.Combine(_game.Root, "other-store");
        _game.NewInstaller().Apply(_game.Install, _game.MakeProfile("wheel-a", "Wheel A", 1));

        var status = _game.NewInstaller(other).GetStatus(_game.Install);

        Assert.Equal(InstallStatusKind.UnknownWithMarks, status.Kind);
        Assert.Contains("old patch", status.Message);
        Assert.False(status.CanApply);
        Assert.False(status.CanRestore);
        Assert.False(status.CanAdopt);
    }

    [Fact]
    public void MixedState_CanBeRestored()
    {
        var installer = _game.NewInstaller();
        var originals = _game.Snapshot();
        installer.Apply(_game.Install, _game.MakeProfile("wheel-a", "Wheel A", 1, 20));
        _game.Write(GameFiles.HiResTexturesZip, originals[GameFiles.HiResTexturesZip]);

        var status = installer.GetStatus(_game.Install);

        Assert.Equal(InstallStatusKind.UnknownWithMarks, status.Kind);
        Assert.True(status.CanRestore);
        Assert.False(status.CanApply);

        installer.Restore(_game.Install);

        Assert.Equal(InstallStatusKind.Original, installer.GetStatus(_game.Install).Kind);
        _game.AssertUnchanged(originals);
    }

    [Fact]
    public void FailureWhileInstalling_RollsBackToTheOriginals()
    {
        var installer = _game.NewInstaller();
        var originals = _game.Snapshot();
        var calls = 0;
        installer.CopyFile = (source, target) =>
        {
            if (++calls == 2)
                throw new IOException("disk full");
            File.Copy(source, target, overwrite: true);
        };

        var ex = Assert.Throws<InstallException>(() => installer.Apply(_game.Install, _game.MakeProfile("wheel-a", "Wheel A", 1, 20)));

        Assert.Contains("disk full", ex.Message);
        Assert.Contains("original files were put back", ex.Message);
        Assert.False(ex.AccessDenied);
        _game.AssertUnchanged(originals);
        Assert.Equal(InstallStatusKind.Original, installer.GetStatus(_game.Install).Kind);
        Assert.Empty(Directory.GetDirectories(Path.Combine(_game.StoreFolder, "work")));
    }

    [Fact]
    public void AccessDeniedWhileInstalling_IsFlagged()
    {
        var installer = _game.NewInstaller();
        var originals = _game.Snapshot();
        installer.CopyFile = (_, _) => throw new UnauthorizedAccessException("denied");

        var ex = Assert.Throws<InstallException>(() => installer.Apply(_game.Install, _game.MakeProfile("wheel-a", "Wheel A", 1)));

        Assert.True(ex.AccessDenied);
        _game.AssertUnchanged(originals);
    }

    [Fact]
    public void DamagedBackup_RefusesApplyAndRestoreWithoutTouchingTheGame()
    {
        var installer = _game.NewInstaller();
        var profile = _game.MakeProfile("wheel-a", "Wheel A", 1);
        installer.Apply(_game.Install, profile);
        File.WriteAllBytes(GameFiles.ToDiskPath(_game.OnlyBackupFolder(), GameFiles.TexturesZip), [9, 9, 9]);
        var patched = _game.Snapshot();

        var ex = Assert.Throws<InstallException>(() => installer.Apply(_game.Install, _game.MakeProfile("wheel-b", "Wheel B", 2)));
        Assert.Contains("backup is damaged", ex.Message);
        Assert.Throws<InstallException>(() => installer.Restore(_game.Install));

        _game.AssertUnchanged(patched);
    }

    [Fact]
    public void NoReadableLanguage_FailsBeforeTouchingTheGame()
    {
        File.Delete(Path.Combine(GameFiles.ToDiskPath(_game.Content, GameFiles.StringTablesFolder), "EN.zip"));
        var originals = _game.Snapshot();

        var ex = Assert.Throws<InstallException>(() =>
            _game.NewInstaller().Apply(_game.Install, _game.MakeProfile("wheel-a", "Wheel A", 1)));

        Assert.Contains("language", ex.Message);
        _game.AssertUnchanged(originals);
    }

    [Fact]
    public void MissingGameFile_IsReportedAsInstallException()
    {
        File.Delete(_game.Path_(GameFiles.UiZip));

        Assert.Throws<InstallException>(() => _game.NewInstaller().GetStatus(_game.Install));
    }

    // Each language gets a long text that does not compress, so only a few fit in the entry's block.
    private void AddBulkyLanguages(int count)
    {
        var tables = GameFiles.ToDiskPath(_game.Content, GameFiles.StringTablesFolder);
        var random = new Random(1);
        for (var i = 1; i <= count; i++)
        {
            var strings = StringTableTestData.English();
            strings["IDS_Device"] = Convert.ToHexString(random.GetItems(Enumerable.Range(0, 256).Select(b => (byte)b).ToArray(), 300)) + " {0}: {1}";
            File.WriteAllBytes(
                Path.Combine(tables, $"L{i:00}.zip"),
                StringTableTestData.Zip(GameLanguages.TableEntry, StringTableTestData.Build(strings)));
        }
    }

    [Fact]
    public void PatchBuilder_KeepsTheUiArchiveLayout_AndLeavesOutLanguagesThatDoNotFit()
    {
        AddBulkyLanguages(30);
        var profile = _game.MakeProfile("wheel-a", "Wheel A", 1, 2, 3);
        var original = _game.Read(GameFiles.UiZip);

        var result = PatchBuilder.Build(
            _game.Content, GameFiles.ToDiskPath(_game.Content, GameFiles.StringTablesFolder), profile, null, ["L30"]);

        var patched = result.Files[GameFiles.UiZip];
        Assert.True(AlignedZip.HasSameLayout(original, patched));
        var xaml = Encoding.ASCII.GetString(AlignedZip.ReadEntry(patched, UiPatcher.InputOptionsEntry));
        Assert.Contains("Device 1: Button 1", xaml); // English always comes right after the preferred languages
        var skipped = Assert.Single(result.SkippedLanguages);
        Assert.EndsWith(": no room left in the game's UI archive", skipped);
        Assert.DoesNotContain("L30", skipped); // the preferred language got in first
        Assert.DoesNotContain("EN", skipped.Split(':')[0].Split(", "));
        Assert.Contains("L29", skipped);
    }

    [Fact]
    public void Apply_WithMoreLanguagesThanFit_InstallsAndReportsTheOnesLeftOut()
    {
        AddBulkyLanguages(30);
        var original = _game.Read(GameFiles.UiZip);

        var result = _game.NewInstaller().Apply(_game.Install, _game.MakeProfile("wheel-a", "Wheel A", 1, 2, 3));

        Assert.Single(result.SkippedLanguages);
        Assert.True(AlignedZip.HasSameLayout(original, _game.Read(GameFiles.UiZip)));
        Assert.Equal(InstallStatusKind.Patched, _game.NewInstaller().GetStatus(_game.Install).Kind);
    }

    [Fact]
    public void PatchBuilder_ReturnsTheThreeFilesAndSkippedLanguages()
    {
        var profile = _game.MakeProfile("wheel-a", "Wheel A", 1, 20);

        var result = PatchBuilder.Build(
            _game.Content,
            GameFiles.ToDiskPath(_game.Content, GameFiles.StringTablesFolder),
            profile);

        Assert.Equal(GameFiles.Paths.Order(), result.Files.Keys.Order());
        Assert.Empty(result.SkippedLanguages);
    }
}
