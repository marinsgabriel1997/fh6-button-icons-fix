using Fh6ButtonIconsFix.Core.Profiles;
using Fh6ButtonIconsFix.Core.Symbols;
using Fh6ButtonIconsFix.Core.Tests.Textures;

namespace Fh6ButtonIconsFix.Core.Tests.Profiles;

public sealed class ProfileCustomizerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fh6-customizer-tests-" + Guid.NewGuid().ToString("N"));
    private readonly SymbolSet _symbols;
    private readonly string _folder;
    private readonly string _png;

    private const string Json = """
        {
          "formatVersion": 2,
          "id": "my-wheel",
          "model": "My Wheel",
          "style": "xbox",
          "authors": ["me"],
          "buttons": { "1": "cross", "2": "l3" },
          "somethingNew": true
        }
        """;

    public ProfileCustomizerTests()
    {
        _symbols = new SymbolSet(Path.Combine(_root, "symbols"));
        _folder = Path.Combine(_root, "profiles", "my-wheel");
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "profile.json"), Json);
        _png = Path.Combine(_root, "art.png");
        File.WriteAllBytes(_png, TextureTestData.EncodePng(TextureTestData.Disc(16, 10, 20, 30)));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private WheelProfile Load(ProfileSource source = ProfileSource.Local)
    {
        var result = ProfileLoader.Load(_folder, _symbols, source);
        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
        return result.Profile!;
    }

    [Fact]
    public void SetIcon_ThenClearIcon_SwitchesTheArtOfThatSymbol()
    {
        ProfileCustomizer.SetIcon(Load(), "l3", _png);

        var custom = Path.Combine(_folder, "icons", "l3.png");
        Assert.Equal(File.ReadAllBytes(_png), File.ReadAllBytes(custom));
        Assert.Equal(custom, Load().Buttons.Single(b => b.SymbolId == "l3").IconPath);
        Assert.Equal(custom, ProfileCustomizer.CustomIconPath(Load(), "l3"));
        Assert.Null(ProfileCustomizer.CustomIconPath(Load(), "cross"));

        ProfileCustomizer.ClearIcon(Load(), "l3");

        Assert.False(File.Exists(custom));
        Assert.Equal(_symbols.PngPath("l3", SymbolStyle.Xbox), Load().Buttons.Single(b => b.SymbolId == "l3").IconPath);
    }

    [Fact]
    public void SetIcon_RejectsAFileThatIsNotAPng_AndLeavesTheProfileAlone()
    {
        var text = Path.Combine(_root, "not-art.png");
        File.WriteAllText(text, "<svg/>");

        Assert.Throws<InvalidDataException>(() => ProfileCustomizer.SetIcon(Load(), "l3", text));

        Assert.False(Directory.Exists(Path.Combine(_folder, "icons")));
    }

    [Fact]
    public void SetIcon_RejectsSymbolsTheProfileDoesNotUse()
    {
        Assert.Throws<ArgumentException>(() => ProfileCustomizer.SetIcon(Load(), "horn", _png));
        Assert.Throws<ArgumentException>(() => ProfileCustomizer.SetIcon(Load(), "..\\evil", _png));
    }

    [Fact]
    public void ShippedProfiles_CannotBeCustomized()
    {
        var shipped = Load(ProfileSource.Shipped);

        Assert.Throws<InvalidOperationException>(() => ProfileCustomizer.SetIcon(shipped, "l3", _png));
        Assert.Throws<InvalidOperationException>(() => ProfileCustomizer.ClearIcon(shipped, "l3"));
        Assert.Throws<InvalidOperationException>(() => ProfileCustomizer.SetLabels(shipped, new Dictionary<string, string>()));
    }

    [Fact]
    public void SetLabels_WritesTheLabels_AndKeepsEveryOtherField()
    {
        ProfileCustomizer.SetLabels(Load(), new Dictionary<string, string> { ["l3"] = " LSB ", ["cross"] = "  " });

        var profile = Load();
        Assert.Equal("LSB", profile.Buttons.Single(b => b.SymbolId == "l3").Label);
        Assert.Equal("A", profile.Buttons.Single(b => b.SymbolId == "cross").Label);
        Assert.Equal(["me"], profile.Authors);
        var text = File.ReadAllText(Path.Combine(_folder, "profile.json"));
        Assert.Contains("\"somethingNew\": true", text);
        Assert.DoesNotContain("\r", text);

        ProfileCustomizer.SetLabels(Load(), new Dictionary<string, string>());

        Assert.Equal("LS", Load().Buttons.Single(b => b.SymbolId == "l3").Label);
        Assert.DoesNotContain("labels", File.ReadAllText(Path.Combine(_folder, "profile.json")));
    }

    [Fact]
    public void SetLabels_RejectsUnknownSymbolsAndLongTexts()
    {
        Assert.Throws<ArgumentException>(() => ProfileCustomizer.SetLabels(Load(), new Dictionary<string, string> { ["lsb"] = "LSB" }));
        Assert.Throws<ArgumentException>(() => ProfileCustomizer.SetLabels(Load(), new Dictionary<string, string> { ["l3"] = new string('x', 25) }));
    }
}
