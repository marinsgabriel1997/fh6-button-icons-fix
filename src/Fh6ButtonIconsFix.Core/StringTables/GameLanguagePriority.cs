namespace Fh6ButtonIconsFix.Core.StringTables;

/// <summary>
/// Decides which game languages get their Settings texts patched first. The patch must fit in the space the
/// game's UI archive already has, so when every language is installed (the Steam build) not all of them fit.
/// </summary>
public static class GameLanguagePriority
{
    private const string English = "EN";

    private static readonly Dictionary<string, string[]> SteamLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["english"] = [English, "GB"],
        ["brazilian"] = ["BR"],
        ["portuguese"] = ["PT"],
        ["spanish"] = ["ES"],
        ["latam"] = ["MX"],
        ["french"] = ["FR"],
        ["german"] = ["DE"],
        ["italian"] = ["IT"],
        ["dutch"] = ["NL"],
        ["danish"] = ["DK"],
        ["norwegian"] = ["NO"],
        ["swedish"] = ["SV"],
        ["finnish"] = ["FI"],
        ["polish"] = ["PL"],
        ["czech"] = ["CZ"],
        ["hungarian"] = ["HU"],
        ["turkish"] = ["TR"],
        ["greek"] = ["EL"],
        ["russian"] = ["RU"],
        ["japanese"] = ["JP"],
        ["koreana"] = ["KO"],
        ["schinese"] = ["CHS"],
        ["tchinese"] = ["CHT"],
    };

    /// <summary>
    /// The language codes the player most likely plays in, best guess first: the language Steam has for the
    /// game, then the Windows display language. Unknown values are ignored.
    /// </summary>
    public static IReadOnlyList<string> PreferredCodes(string? steamLanguage, string? cultureName)
    {
        var codes = new List<string>();
        if (steamLanguage is not null && SteamLanguages.TryGetValue(steamLanguage.Trim(), out var fromSteam))
            codes.AddRange(fromSteam);
        codes.AddRange(FromCulture(cultureName));
        return codes.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>The preferred languages first, then English, then the others in their given order.</summary>
    public static IReadOnlyList<LanguageTexts> Order(IReadOnlyList<LanguageTexts> languages, IReadOnlyList<string>? preferredCodes)
    {
        ArgumentNullException.ThrowIfNull(languages);
        var rank = (preferredCodes ?? []).Append(English).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        int Rank(LanguageTexts language)
        {
            var index = rank.FindIndex(code => string.Equals(code, language.Code, StringComparison.OrdinalIgnoreCase));
            return index < 0 ? int.MaxValue : index;
        }

        // OrderBy is stable, so languages of the same rank keep their order.
        return languages.OrderBy(Rank).ToList();
    }

    private static string[] FromCulture(string? cultureName)
    {
        if (string.IsNullOrWhiteSpace(cultureName))
            return [];

        var name = cultureName.Trim();
        var language = name.Split('-')[0].ToLowerInvariant();
        bool Is(string other) => string.Equals(name, other, StringComparison.OrdinalIgnoreCase);
        bool Has(string part) => name.Contains(part, StringComparison.OrdinalIgnoreCase);
        return language switch
        {
            "en" => Is("en-US") ? [English] : ["GB", English],
            "pt" => Is("pt-BR") ? ["BR"] : ["PT"],
            "es" => Is("es-ES") || Is("es") ? ["ES"] : ["MX", "ES"],
            "zh" => Has("Hans") || Is("zh-CN") || Is("zh-SG") || Is("zh") ? ["CHS"] : ["CHT"],
            "cs" => ["CZ"],
            "da" => ["DK"],
            "el" => ["EL"],
            "sv" => ["SV"],
            "ja" => ["JP"],
            "ko" => ["KO"],
            "nb" or "nn" or "no" => ["NO"],
            "de" or "fr" or "it" or "nl" or "fi" or "pl" or "hu" or "tr" or "ru" => [language.ToUpperInvariant()],
            _ => [],
        };
    }
}
