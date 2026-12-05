using Fh6ButtonIconsFix.Core.Install;
using Fh6ButtonIconsFix.Core.StringTables;

namespace Fh6ButtonIconsFix.Core.Tests.StringTables;

public class GameLanguagePriorityTests
{
    private static LanguageTexts Lang(string code) => new(code, new Dictionary<string, string>());

    [Theory]
    [InlineData("english", "en-US", "EN,GB")]
    [InlineData("brazilian", "en-US", "BR,EN")]
    [InlineData(null, "pt-BR", "BR")]
    [InlineData(null, "pt-PT", "PT")]
    [InlineData(null, "es-AR", "MX,ES")]
    [InlineData(null, "en-AU", "GB,EN")]
    [InlineData(null, "zh-Hant-TW", "CHT")]
    [InlineData(null, "zh-CN", "CHS")]
    [InlineData("koreana", "nb-NO", "KO,NO")]
    [InlineData("klingon", "xx-XX", "")]
    [InlineData(null, null, "")]
    public void PreferredCodes_ComeFromSteamThenWindows(string? steam, string? culture, string expected)
    {
        Assert.Equal(expected, string.Join(",", GameLanguagePriority.PreferredCodes(steam, culture)));
    }

    [Fact]
    public void Order_PutsPreferredFirst_ThenEnglish_ThenTheRestAsGiven()
    {
        LanguageTexts[] languages = [Lang("BR"), Lang("CZ"), Lang("DE"), Lang("EN"), Lang("FR")];

        Assert.Equal(["FR", "BR", "EN", "CZ", "DE"], GameLanguagePriority.Order(languages, ["FR", "BR", "XX"]).Select(l => l.Code));
        Assert.Equal(["EN", "BR", "CZ", "DE", "FR"], GameLanguagePriority.Order(languages, null).Select(l => l.Code));
    }

    [Fact]
    public void SteamLanguage_IsReadFromTheManifestOfTheGameFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "fh6-steam-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var game = Path.Combine(root, "steamapps", "common", "ForzaHorizon6");
            Directory.CreateDirectory(game);
            File.WriteAllText(Path.Combine(root, "steamapps", "appmanifest_1.acf"),
                "\"AppState\"\n{\n\t\"installdir\"\t\t\"OtherGame\"\n\t\"UserConfig\"\n\t{\n\t\t\"language\"\t\t\"german\"\n\t}\n}\n");
            File.WriteAllText(Path.Combine(root, "steamapps", "appmanifest_2.acf"),
                "\"AppState\"\n{\n\t\"installdir\"\t\t\"ForzaHorizon6\"\n\t\"UserConfig\"\n\t{\n\t\t\"language\"\t\t\"brazilian\"\n\t}\n}\n");

            Assert.Equal("brazilian", SteamLanguage.Read(game));
            Assert.Null(SteamLanguage.Read(Path.Combine(root, "steamapps", "common", "Missing")));
            Assert.Null(SteamLanguage.Read(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
