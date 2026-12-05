using Fh6ButtonIconsFix.Core.Profiles;
using Fh6ButtonIconsFix.Core.Symbols;

namespace Fh6ButtonIconsFix.Core.Tests.Profiles;

public sealed class ProfileLoaderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fh6-profile-tests-" + Guid.NewGuid().ToString("N"));

    public ProfileLoaderTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private const string ValidJson = """
        {
          "formatVersion": 2,
          "id": "test-wheel",
          "model": "Test Wheel",
          "style": "xbox",
          "authors": ["Someone"],
          "gameVersion": "3.461.691.0",
          "confirmations": 3,
          "issue": "https://github.com/example/repo/issues/1",
          "buttons": {
            "10": "plus",
            "2": "cross",
            "5": "plus"
          },
          "dpad": "none",
          "somethingNew": true
        }
        """;

    private const string MinimalJson = """
        { "formatVersion": 2, "id": "test-wheel", "model": "M", "style": "playstation", "buttons": { "1": "cross" } }
        """;

    private static SymbolSet Symbols { get; } = new(Path.Combine(FindRepoRoot(), SymbolSet.FolderName));

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "fh6-button-icons-fix.slnx")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new InvalidOperationException("Repository root (fh6-button-icons-fix.slnx) not found.");
    }

    private string MakeProfile(string folderName, string? json)
    {
        var folder = Path.Combine(_root, folderName);
        Directory.CreateDirectory(folder);
        if (json is not null)
            File.WriteAllText(Path.Combine(folder, "profile.json"), json);
        return folder;
    }

    private static ProfileLoadResult Load(string folder, ProfileSource source = ProfileSource.Shipped) =>
        ProfileLoader.Load(folder, Symbols, source);

    private ProfileLoadResult Invalid(string json)
    {
        var result = Load(MakeProfile("test-wheel", json));
        Assert.False(result.IsValid);
        Assert.Null(result.Profile);
        Assert.NotEmpty(result.Errors);
        return result;
    }

    private static string Replace(string json, string from, string to)
    {
        Assert.Contains(from, json);
        return json.Replace(from, to);
    }

    private static string Json(string id, string model) =>
        ValidJson.Replace("test-wheel", id).Replace("Test Wheel", model);

    [Fact]
    public void Load_ValidProfile_ReturnsAllFields()
    {
        var folder = MakeProfile("test-wheel", ValidJson);

        var result = Load(folder, ProfileSource.Local);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
        Assert.Empty(result.Errors);
        Assert.Equal(ProfileSource.Local, result.Source);
        var profile = result.Profile!;
        Assert.Equal("test-wheel", profile.Id);
        Assert.Equal("Test Wheel", profile.Model);
        Assert.Equal(SymbolStyle.Xbox, profile.Style);
        Assert.Equal(["Someone"], profile.Authors);
        Assert.Equal("3.461.691.0", profile.GameVersion);
        Assert.Equal(3, profile.Confirmations);
        Assert.Equal("https://github.com/example/repo/issues/1", profile.Issue);
        Assert.Equal(DpadMode.None, profile.Dpad);
        Assert.Equal(ProfileSource.Local, profile.Source);
        Assert.Equal(Path.GetFullPath(folder), profile.FolderPath);
        Assert.Equal([2, 5, 10], profile.Buttons.Select(b => b.Number));
        Assert.Equal(["cross", "plus", "plus"], profile.Buttons.Select(b => b.SymbolId));
    }

    [Fact]
    public void Load_OptionalFieldsAbsent_UseDefaults()
    {
        var profile = Load(MakeProfile("test-wheel", MinimalJson)).Profile!;

        Assert.Empty(profile.Authors);
        Assert.Null(profile.GameVersion);
        Assert.Equal(0, profile.Confirmations);
        Assert.Null(profile.Issue);
        Assert.Equal(DpadMode.Game, profile.Dpad);
    }

    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static string AddIcon(string profileFolder, string fileName, byte[] content)
    {
        var icons = Path.Combine(profileFolder, "icons");
        Directory.CreateDirectory(icons);
        var path = Path.Combine(icons, fileName);
        File.WriteAllBytes(path, content);
        return path;
    }

    [Fact]
    public void Load_CustomIcon_ReplacesTheBuiltInArtOfThatSymbolOnly()
    {
        var folder = MakeProfile("test-wheel", ValidJson);
        var custom = AddIcon(folder, "plus.png", PngHeader);
        AddIcon(folder, "horn.png", PngHeader); // a symbol the profile does not use
        AddIcon(folder, "notes.txt", [1, 2, 3]); // not a PNG file name: ignored

        var profile = Load(folder).Profile!;

        Assert.All(profile.Buttons.Where(b => b.SymbolId == "plus"), b => Assert.Equal(Path.GetFullPath(custom), b.IconPath));
        Assert.Equal(Symbols.PngPath("cross", SymbolStyle.Xbox), profile.Buttons.Single(b => b.SymbolId == "cross").IconPath);
    }

    [Theory]
    [InlineData("lsb.png")]
    [InlineData("Plus.png")]
    [InlineData("plus.PNG")]
    public void Load_CustomIconNotNamedAfterASymbol_IsInvalid(string fileName)
    {
        var folder = MakeProfile("test-wheel", ValidJson);
        AddIcon(folder, fileName, PngHeader);

        var result = Load(folder);

        Assert.False(result.IsValid);
        Assert.Equal($"icons/{fileName}: the file name must be a symbol id followed by .png, such as l3.png", Assert.Single(result.Errors));
    }

    [Fact]
    public void Load_CustomIconThatIsNotAPng_IsInvalid()
    {
        var folder = MakeProfile("test-wheel", ValidJson);
        AddIcon(folder, "plus.png", "<svg/>"u8.ToArray());

        var result = Load(folder);

        Assert.False(result.IsValid);
        Assert.Equal("icons/plus.png: not a PNG image", Assert.Single(result.Errors));
    }

    [Fact]
    public void Load_CustomLabel_ReplacesTheBuiltInLabelOfThatSymbolOnly()
    {
        var json = Replace(ValidJson, "\"dpad\": \"none\"", "\"dpad\": \"none\", \"labels\": { \"plus\": \" Left paddle \" }");

        var profile = Load(MakeProfile("test-wheel", json)).Profile!;

        Assert.All(profile.Buttons.Where(b => b.SymbolId == "plus"), b => Assert.Equal("Left paddle", b.Label));
        Assert.Equal("A", profile.Buttons.Single(b => b.SymbolId == "cross").Label);
    }

    [Theory]
    [InlineData("[]", "labels: must be an object of symbol id to text")]
    [InlineData("{ \"lsb\": \"LSB\" }", "labels.lsb: unknown symbol id 'lsb'")]
    [InlineData("{ \"plus\": \"  \" }", "labels.plus: must be a text of 1 to 24 characters")]
    [InlineData("{ \"plus\": 3 }", "labels.plus: must be a text of 1 to 24 characters")]
    [InlineData("{ \"plus\": \"1234567890123456789012345\" }", "labels.plus: must be a text of 1 to 24 characters")]
    public void Load_BadLabels_AreInvalid(string labels, string error)
    {
        var json = Replace(ValidJson, "\"dpad\": \"none\"", "\"dpad\": \"none\", \"labels\": " + labels);

        Assert.Equal(error, Assert.Single(Invalid(json).Errors));
    }

    [Fact]
    public void Load_EmptyAuthors_IsValid()
    {
        var json = Replace(ValidJson, "\"authors\": [\"Someone\"]", "\"authors\": []");

        Assert.Empty(Load(MakeProfile("test-wheel", json)).Profile!.Authors);
    }

    [Fact]
    public void Load_LabelsAndPathsFollowTheStyle()
    {
        var xbox = Load(MakeProfile("test-wheel", ValidJson)).Profile!;
        var cross = xbox.Buttons.Single(b => b.Number == 2);
        Assert.Equal("A", cross.Label);
        Assert.Equal(Symbols.PngPath("cross", SymbolStyle.Xbox), cross.IconPath);
        Assert.Contains(Path.DirectorySeparatorChar + "xbox" + Path.DirectorySeparatorChar, cross.IconPath);
        var plus = xbox.Buttons.First(b => b.SymbolId == "plus");
        Assert.Equal("Plus", plus.Label);
        Assert.Contains(Path.DirectorySeparatorChar + "common" + Path.DirectorySeparatorChar, plus.IconPath);

        var psJson = Replace(Json("other-wheel", "Other"), "\"xbox\"", "\"playstation\"");
        var ps = Load(MakeProfile("other-wheel", psJson)).Profile!;
        var psCross = ps.Buttons.Single(b => b.Number == 2);
        Assert.Equal("Cross", psCross.Label);
        Assert.Equal(Symbols.PngPath("cross", SymbolStyle.PlayStation), psCross.IconPath);
        Assert.All(xbox.Buttons.Concat(ps.Buttons), b => Assert.True(Path.IsPathRooted(b.IconPath) && File.Exists(b.IconPath)));
    }

    [Fact]
    public void Load_MissingProfileJson_ReportsSingleError()
    {
        var result = Load(MakeProfile("test-wheel", null));

        Assert.False(result.IsValid);
        Assert.StartsWith("profile.json:", Assert.Single(result.Errors));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{ \"formatVersion\": 2, }")]
    [InlineData("[1, 2]")]
    public void Load_BadJsonOrRoot_ReportsSingleError(string json)
    {
        Assert.StartsWith("profile.json:", Assert.Single(Invalid(json).Errors));
    }

    [Fact]
    public void Load_Format1_IsRejectedWithGuidance()
    {
        var json = """
            { "formatVersion": 1, "id": "test-wheel", "name": "N", "authors": ["A"], "buttons": {}, "dpad": "x" }
            """;

        Assert.Equal(
            "formatVersion: format 1 is no longer supported; convert the profile to format 2 (see docs/profile-format.md)",
            Assert.Single(Invalid(json).Errors));
    }

    [Theory]
    [InlineData("\"formatVersion\": 2,", "")]
    [InlineData("\"formatVersion\": 2,", "\"formatVersion\": \"2\",")]
    [InlineData("\"formatVersion\": 2,", "\"formatVersion\": 2.5,")]
    [InlineData("\"formatVersion\": 2,", "\"formatVersion\": 3,")]
    public void Load_BadFormatVersion_StopsWithSingleError(string from, string to)
    {
        var json = Replace(ValidJson, from, to).Replace("\"dpad\": \"none\"", "\"dpad\": \"x\"");

        Assert.StartsWith("formatVersion:", Assert.Single(Invalid(json).Errors));
    }

    [Fact]
    public void Load_UnsupportedVersion_MentionsVersion2()
    {
        var errors = Invalid(Replace(ValidJson, "\"formatVersion\": 2", "\"formatVersion\": 3")).Errors;

        Assert.Contains("unsupported version 3; this app reads version 2", Assert.Single(errors));
    }

    [Theory]
    [InlineData("\"id\": \"test-wheel\"", "\"id\": \"other\"")]
    [InlineData("\"id\": \"test-wheel\"", "\"id\": \"Test-Wheel\"")]
    [InlineData("\"id\": \"test-wheel\"", "\"id\": \"test--wheel\"")]
    [InlineData("\"id\": \"test-wheel\"", "\"id\": 5")]
    [InlineData("\"id\": \"test-wheel\",", "")]
    public void Load_BadId_ReportsIdError(string from, string to)
    {
        Assert.StartsWith("id:", Assert.Single(Invalid(Replace(ValidJson, from, to)).Errors));
    }

    [Theory]
    [InlineData("\"model\": \"Test Wheel\"", "\"model\": \"  \"")]
    [InlineData("\"model\": \"Test Wheel\"", "\"model\": 3")]
    [InlineData("\"model\": \"Test Wheel\",", "")]
    public void Load_BadModel_ReportsModelError(string from, string to)
    {
        Assert.StartsWith("model:", Assert.Single(Invalid(Replace(ValidJson, from, to)).Errors));
    }

    [Fact]
    public void Load_UnknownStyle_ReportsStyleError()
    {
        var errors = Invalid(Replace(ValidJson, "\"xbox\"", "\"x\"")).Errors;

        Assert.Equal("style: unknown style 'x'; use \"playstation\" or \"xbox\"", Assert.Single(errors));
    }

    [Theory]
    [InlineData("\"style\": \"xbox\"", "\"style\": 1")]
    [InlineData("\"style\": \"xbox\",", "")]
    public void Load_MissingOrNonStringStyle_ReportsStyleError(string from, string to)
    {
        Assert.StartsWith("style:", Assert.Single(Invalid(Replace(ValidJson, from, to)).Errors));
    }

    [Theory]
    [InlineData("\"authors\": [\"Someone\"]", "\"authors\": \"Someone\"", "authors:")]
    [InlineData("\"authors\": [\"Someone\"]", "\"authors\": [\"Someone\", \" \"]", "authors.1:")]
    [InlineData("\"authors\": [\"Someone\"]", "\"authors\": [7]", "authors.0:")]
    public void Load_BadAuthors_ReportsAuthorsError(string from, string to, string prefix)
    {
        Assert.StartsWith(prefix, Assert.Single(Invalid(Replace(ValidJson, from, to)).Errors));
    }

    [Theory]
    [InlineData("\"gameVersion\": \"3.461.691.0\"", "\"gameVersion\": \" \"")]
    [InlineData("\"gameVersion\": \"3.461.691.0\"", "\"gameVersion\": 3")]
    public void Load_BadGameVersion_ReportsError(string from, string to)
    {
        Assert.StartsWith("gameVersion:", Assert.Single(Invalid(Replace(ValidJson, from, to)).Errors));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("\"2\"")]
    [InlineData("null")]
    public void Load_BadConfirmations_ReportsError(string value)
    {
        var json = Replace(ValidJson, "\"confirmations\": 3", $"\"confirmations\": {value}");

        Assert.StartsWith("confirmations:", Assert.Single(Invalid(json).Errors));
    }

    [Fact]
    public void Load_ZeroConfirmations_IsValid()
    {
        var json = Replace(ValidJson, "\"confirmations\": 3", "\"confirmations\": 0");

        Assert.Equal(0, Load(MakeProfile("test-wheel", json)).Profile!.Confirmations);
    }

    [Theory]
    [InlineData("\"http://github.com/x\"")]
    [InlineData("\"github.com/x\"")]
    [InlineData("\"\"")]
    [InlineData("5")]
    public void Load_BadIssue_ReportsError(string value)
    {
        var json = Replace(ValidJson, "\"https://github.com/example/repo/issues/1\"", value);

        Assert.StartsWith("issue:", Assert.Single(Invalid(json).Errors));
    }

    [Theory]
    [InlineData("\"dpad\": \"none\"", "\"dpad\": \"maybe\"")]
    [InlineData("\"dpad\": \"none\"", "\"dpad\": true")]
    public void Load_BadDpad_ReportsDpadError(string from, string to)
    {
        Assert.StartsWith("dpad:", Assert.Single(Invalid(Replace(ValidJson, from, to)).Errors));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("129")]
    [InlineData("02")]
    [InlineData("+3")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("1.0")]
    [InlineData("")]
    public void Load_BadButtonKey_ReportsButtonError(string key)
    {
        var errors = Invalid(Replace(ValidJson, "\"10\":", $"\"{key}\":")).Errors;

        Assert.StartsWith($"buttons.{key}:", Assert.Single(errors));
    }

    [Fact]
    public void Load_ButtonKeyBoundaries_Accepted()
    {
        var json = Replace(Replace(ValidJson, "\"10\":", "\"128\":"), "\"2\":", "\"1\":");

        Assert.Equal([1, 5, 128], Load(MakeProfile("test-wheel", json)).Profile!.Buttons.Select(b => b.Number));
    }

    [Fact]
    public void Load_NoButtons_ReportsError()
    {
        var json = Replace(MinimalJson, "{ \"1\": \"cross\" }", "{}");

        Assert.StartsWith("buttons:", Assert.Single(Invalid(json).Errors));
    }

    [Fact]
    public void Load_ButtonsNotObject_ReportsError()
    {
        var json = Replace(MinimalJson, "{ \"1\": \"cross\" }", "[]");

        Assert.StartsWith("buttons:", Assert.Single(Invalid(json).Errors));
    }

    [Fact]
    public void Load_UnknownSymbol_ReportsButtonError()
    {
        var errors = Invalid(Replace(ValidJson, "\"10\": \"plus\"", "\"10\": \"x\"")).Errors;

        Assert.Equal("buttons.10: unknown symbol id 'x'", Assert.Single(errors));
    }

    [Fact]
    public void Load_ButtonValueNotString_ReportsButtonError()
    {
        var errors = Invalid(Replace(ValidJson, "\"10\": \"plus\"", "\"10\": 5")).Errors;

        Assert.StartsWith("buttons.10:", Assert.Single(errors));
    }

    [Fact]
    public void Load_MultipleProblems_CollectsAllErrors()
    {
        var json = """
            {
              "formatVersion": 2,
              "id": "wrong",
              "model": "",
              "style": "gamecube",
              "authors": "me",
              "buttons": { "0": "cross", "3": "nope" },
              "dpad": "sideways"
            }
            """;
        var result = Invalid(json);

        string[] prefixes = ["id:", "model:", "style:", "authors:", "buttons.0:", "buttons.3:", "dpad:"];
        Assert.Equal(prefixes.Length, result.Errors.Count);
        foreach (var prefix in prefixes)
            Assert.Contains(result.Errors, e => e.StartsWith(prefix, StringComparison.Ordinal));
    }

    [Fact]
    public void LoadAll_MissingRoots_ReturnsEmpty()
    {
        Assert.Empty(ProfileLoader.LoadAll(Path.Combine(_root, "none"), null, Symbols));
        Assert.Empty(ProfileLoader.LoadAll(Path.Combine(_root, "none"), Path.Combine(_root, "none-either"), Symbols));
    }

    [Fact]
    public void LoadAll_MissingLocalRoot_StillLoadsShipped()
    {
        MakeProfile(Path.Combine("shipped", "alpha"), Json("alpha", "Alpha"));

        var results = ProfileLoader.LoadAll(Path.Combine(_root, "shipped"), Path.Combine(_root, "no-local"), Symbols);

        Assert.True(Assert.Single(results).IsValid);
    }

    [Fact]
    public void LoadAll_OrdersByModelCaseInsensitive_AndFallsBackToFolderName()
    {
        MakeProfile(Path.Combine("shipped", "zeta"), Json("zeta", "zeta wheel"));
        MakeProfile(Path.Combine("shipped", "alpha"), Json("alpha", "Beta Wheel"));
        MakeProfile(Path.Combine("local", "gamma"), Json("gamma", "Alpha Wheel"));
        MakeProfile(Path.Combine("local", "broken-one"), "{ nope");
        File.WriteAllText(Path.Combine(_root, "local", "stray-file.txt"), "ignored");

        var results = ProfileLoader.LoadAll(Path.Combine(_root, "shipped"), Path.Combine(_root, "local"), Symbols);

        Assert.Equal(["gamma", "alpha", "broken-one", "zeta"], results.Select(r => r.FolderName));
        Assert.False(results[2].IsValid);
        Assert.Equal(ProfileSource.Local, results[0].Source);
        Assert.Equal(ProfileSource.Shipped, results[1].Source);
    }

    [Fact]
    public void LoadAll_LocalWithShippedId_IsInvalid_AndShippedStaysValid()
    {
        var shipped = MakeProfile(Path.Combine("shipped", "same"), Json("same", "Shipped One"));
        MakeProfile(Path.Combine("local", "same"), Json("same", "Local Copy"));

        var results = ProfileLoader.LoadAll(Path.Combine(_root, "shipped"), Path.Combine(_root, "local"), Symbols);

        var shippedResult = results.Single(r => r.Source == ProfileSource.Shipped);
        var localResult = results.Single(r => r.Source == ProfileSource.Local);
        Assert.True(shippedResult.IsValid);
        Assert.False(localResult.IsValid);
        Assert.Null(localResult.Profile);
        Assert.Equal($"id: a profile with id 'same' already exists in {Path.GetFullPath(shipped)}", Assert.Single(localResult.Errors));
    }
}
