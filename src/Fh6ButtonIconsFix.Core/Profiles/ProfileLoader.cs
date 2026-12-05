using System.Text.Json;
using System.Text.RegularExpressions;
using Fh6ButtonIconsFix.Core.Symbols;

namespace Fh6ButtonIconsFix.Core.Profiles;

/// <summary>Loads and validates wheel profiles as described in docs/profile-format.md.</summary>
public static partial class ProfileLoader
{
    public const int FormatVersion = 2;
    public const int MaxButton = 128;
    public const string ProfileFileName = "profile.json";

    /// <summary>Optional subfolder of a profile with its own art: <c>&lt;symbol-id&gt;.png</c> replaces that symbol's built-in art.</summary>
    public const string IconsFolderName = "icons";

    /// <summary>The longest custom label a profile may give a symbol.</summary>
    public const int MaxLabelLength = 24;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[1-9][0-9]*$")]
    private static partial Regex ButtonKeyPattern();

    /// <summary>
    /// Loads every profile of the shipped root, then of the local root (which may be null or missing).
    /// A local profile whose id is already taken by a valid earlier one is reported as invalid.
    /// Ordered by model, then folder name.
    /// </summary>
    public static IReadOnlyList<ProfileLoadResult> LoadAll(string shippedRoot, string? localRoot, SymbolSet symbols)
    {
        var results = new List<ProfileLoadResult>();
        var idFolders = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (root, source) in new[] { (shippedRoot, ProfileSource.Shipped), (localRoot, ProfileSource.Local) })
        {
            if (root is null || !Directory.Exists(root))
                continue;

            foreach (var folder in Directory.EnumerateDirectories(root).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var result = Load(folder, symbols, source);
                if (result.Profile is { } profile)
                {
                    if (idFolders.TryGetValue(profile.Id, out var existing))
                    {
                        result = result with
                        {
                            Profile = null,
                            Errors = [$"id: a profile with id '{profile.Id}' already exists in {existing}"],
                        };
                    }
                    else
                    {
                        idFolders[profile.Id] = result.FolderPath;
                    }
                }

                if (result.Profile is { } loaded)
                    AppLog.Info("profiles", $"Loaded profile '{loaded.Id}' ({loaded.Model}) from {result.Source}: {result.FolderPath}");
                else
                    AppLog.Warn("profiles", $"Invalid profile in {result.FolderPath} ({result.Source}): {string.Join(" | ", result.Errors)}");
                results.Add(result);
            }
        }

        AppLog.Info("profiles", $"Loaded {results.Count(r => r.IsValid)} valid and {results.Count(r => !r.IsValid)} invalid profiles");
        return results
            .OrderBy(r => r.Profile?.Model ?? r.FolderName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.FolderName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Loads one profile folder. Bad content never throws; it is reported in <see cref="ProfileLoadResult.Errors"/>.</summary>
    public static ProfileLoadResult Load(string profileFolder, SymbolSet symbols, ProfileSource source)
    {
        var folderPath = Path.GetFullPath(profileFolder);
        var folderName = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var errors = new List<string>();
        var profile = TryLoad(folderPath, folderName, symbols, source, errors);
        return new ProfileLoadResult(folderPath, folderName, errors.Count == 0 ? profile : null, errors, source);
    }

    private static WheelProfile? TryLoad(string folderPath, string folderName, SymbolSet symbols, ProfileSource source, List<string> errors)
    {
        JsonDocument document;
        try
        {
            var bytes = File.ReadAllBytes(Path.Combine(folderPath, ProfileFileName));
            document = JsonDocument.Parse(bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            errors.Add($"{ProfileFileName}: cannot read a valid JSON file ({ex.Message})");
            return null;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{ProfileFileName}: the root must be a JSON object");
                return null;
            }

            if (!root.TryGetProperty("formatVersion", out var version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out var versionNumber))
            {
                errors.Add("formatVersion: required integer");
                return null;
            }

            if (versionNumber == 1)
            {
                errors.Add("formatVersion: format 1 is no longer supported; convert the profile to format 2 (see docs/profile-format.md)");
                return null;
            }

            if (versionNumber != FormatVersion)
            {
                errors.Add($"formatVersion: unsupported version {versionNumber}; this app reads version {FormatVersion}");
                return null;
            }

            var id = ReadId(root, folderName, errors);
            var model = ReadRequiredString(root, "model", errors);
            var style = ReadStyle(root, errors);
            var authors = ReadAuthors(root, errors);
            var gameVersion = ReadOptionalString(root, "gameVersion", errors);
            var confirmations = ReadConfirmations(root, errors);
            var issue = ReadIssue(root, errors);
            var customIcons = ReadCustomIcons(folderPath, errors);
            var customLabels = ReadLabels(root, errors);
            var buttons = ReadButtons(root, style, symbols, customIcons, customLabels, errors);
            var dpad = ReadDpad(root, errors);

            if (errors.Count > 0)
                return null;

            return new WheelProfile(id!, model!, style!.Value, authors!, gameVersion, confirmations, issue, buttons!, dpad!.Value, folderPath, source);
        }
    }

    private static string? ReadRequiredString(JsonElement parent, string key, List<string> errors, string? path = null)
    {
        path ??= key;
        if (!parent.TryGetProperty(key, out var element) || element.ValueKind != JsonValueKind.String)
        {
            errors.Add($"{path}: required string");
            return null;
        }

        var value = element.GetString()!;
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"{path}: must not be blank");
            return null;
        }

        return value;
    }

    private static string? ReadId(JsonElement root, string folderName, List<string> errors)
    {
        if (!root.TryGetProperty("id", out var element) || element.ValueKind != JsonValueKind.String)
        {
            errors.Add("id: required string");
            return null;
        }

        var id = element.GetString()!;
        if (!IdPattern().IsMatch(id))
        {
            errors.Add($"id: \"{id}\" must use only lowercase letters, digits and single hyphens");
            return null;
        }

        if (!string.Equals(id, folderName, StringComparison.Ordinal))
        {
            errors.Add($"id: \"{id}\" must equal the folder name \"{folderName}\"");
            return null;
        }

        return id;
    }

    private static List<string>? ReadAuthors(JsonElement root, List<string> errors)
    {
        if (!root.TryGetProperty("authors", out var element))
            return [];

        if (element.ValueKind != JsonValueKind.Array)
        {
            errors.Add("authors: must be an array of names");
            return null;
        }

        var authors = new List<string>();
        var ok = true;
        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            var value = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            if (string.IsNullOrWhiteSpace(value))
            {
                errors.Add($"authors.{index}: must be a non-blank string");
                ok = false;
            }
            else
            {
                authors.Add(value);
            }

            index++;
        }

        return ok ? authors : null;
    }

    private static DpadMode? ReadDpad(JsonElement root, List<string> errors)
    {
        if (!root.TryGetProperty("dpad", out var element))
            return DpadMode.Game;

        if (element.ValueKind != JsonValueKind.String)
        {
            errors.Add("dpad: must be \"game\" or \"none\"");
            return null;
        }

        switch (element.GetString())
        {
            case "game":
                return DpadMode.Game;
            case "none":
                return DpadMode.None;
            default:
                errors.Add($"dpad: \"{element.GetString()}\" is not valid; use \"game\" or \"none\"");
                return null;
        }
    }

    private static SymbolStyle? ReadStyle(JsonElement root, List<string> errors)
    {
        if (!root.TryGetProperty("style", out var element) || element.ValueKind != JsonValueKind.String)
        {
            errors.Add("style: required string, \"playstation\" or \"xbox\"");
            return null;
        }

        var value = element.GetString();
        if (!SymbolStyles.TryParse(value, out var style))
        {
            errors.Add($"style: unknown style '{value}'; use \"playstation\" or \"xbox\"");
            return null;
        }

        return style;
    }

    private static string? ReadOptionalString(JsonElement root, string key, List<string> errors)
    {
        if (!root.TryGetProperty(key, out var element))
            return null;

        if (element.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(element.GetString()))
        {
            errors.Add($"{key}: must be a non-blank string");
            return null;
        }

        return element.GetString();
    }

    private static int ReadConfirmations(JsonElement root, List<string> errors)
    {
        if (!root.TryGetProperty("confirmations", out var element))
            return 0;

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var value) || value < 0)
        {
            errors.Add("confirmations: must be an integer of 0 or more");
            return 0;
        }

        return value;
    }

    private static string? ReadIssue(JsonElement root, List<string> errors)
    {
        if (!root.TryGetProperty("issue", out var element))
            return null;

        var value = element.ValueKind == JsonValueKind.String ? element.GetString() : null;
        if (value is null
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps)
        {
            errors.Add("issue: must be an absolute https URL");
            return null;
        }

        return value;
    }

    /// <summary>
    /// The profile's own art, symbol id to PNG path. Only <c>.png</c> files are looked at; one that is not named
    /// after a symbol id, or is not a PNG, is an error so a typo does not silently fall back to the built-in art.
    /// </summary>
    private static Dictionary<string, string> ReadCustomIcons(string folderPath, List<string> errors)
    {
        var icons = new Dictionary<string, string>(StringComparer.Ordinal);
        var folder = Path.Combine(folderPath, IconsFolderName);
        try
        {
            if (!Directory.Exists(folder))
                return icons;

            foreach (var file in Directory.EnumerateFiles(folder).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(file);
                if (!name.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    continue;

                var path = $"{IconsFolderName}/{name}";
                var id = name[..^4];
                if (!name.EndsWith(".png", StringComparison.Ordinal) || !SymbolSet.TryGet(id, out _))
                {
                    errors.Add($"{path}: the file name must be a symbol id followed by .png, such as l3.png");
                    continue;
                }

                if (!HasPngSignature(file))
                {
                    errors.Add($"{path}: not a PNG image");
                    continue;
                }

                icons[id] = file;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add($"{IconsFolderName}: cannot read the folder ({ex.Message})");
        }

        return icons;
    }

    /// <summary>The profile's own names for its symbols (the optional <c>labels</c> object), symbol id to text.</summary>
    private static Dictionary<string, string> ReadLabels(JsonElement root, List<string> errors)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!root.TryGetProperty("labels", out var element))
            return labels;

        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add("labels: must be an object of symbol id to text");
            return labels;
        }

        foreach (var property in element.EnumerateObject())
        {
            var path = $"labels.{property.Name}";
            if (!SymbolSet.TryGet(property.Name, out _))
            {
                errors.Add($"{path}: unknown symbol id '{property.Name}'");
                continue;
            }

            var value = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()!.Trim() : "";
            if (value.Length == 0 || value.Length > MaxLabelLength || value.Any(char.IsControl))
            {
                errors.Add($"{path}: must be a text of 1 to {MaxLabelLength} characters");
                continue;
            }

            labels[property.Name] = value;
        }

        return labels;
    }

    private static bool HasPngSignature(string file)
    {
        using var stream = File.OpenRead(file);
        Span<byte> header = stackalloc byte[8];
        return stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length
            && header.SequenceEqual(PngSignature);
    }

    private static List<ProfileButton>? ReadButtons(
        JsonElement root, SymbolStyle? style, SymbolSet symbols,
        Dictionary<string, string> customIcons, Dictionary<string, string> customLabels, List<string> errors)
    {
        if (!root.TryGetProperty("buttons", out var element) || element.ValueKind != JsonValueKind.Object)
        {
            errors.Add("buttons: required object");
            return null;
        }

        var buttons = new List<ProfileButton>();
        var ok = true;
        var count = 0;
        foreach (var property in element.EnumerateObject())
        {
            count++;
            var key = property.Name;
            var path = $"buttons.{key}";
            if (!ButtonKeyPattern().IsMatch(key) || !int.TryParse(key, out var number) || number > MaxButton)
            {
                errors.Add($"{path}: the key must be a button number from 1 to {MaxButton}");
                ok = false;
                continue;
            }

            if (property.Value.ValueKind != JsonValueKind.String)
            {
                errors.Add($"{path}: must be a symbol id string");
                ok = false;
                continue;
            }

            var symbolId = property.Value.GetString()!;
            if (!SymbolSet.TryGet(symbolId, out var symbol))
            {
                errors.Add($"{path}: unknown symbol id '{symbolId}'");
                ok = false;
                continue;
            }

            // Without a valid style the profile is already invalid; the style error was reported.
            if (style is null)
                continue;

            var iconPath = customIcons.TryGetValue(symbolId, out var custom) ? custom : symbols.PngPath(symbolId, style.Value);
            var label = customLabels.TryGetValue(symbolId, out var customLabel) ? customLabel : symbol.Label(style.Value);
            buttons.Add(new ProfileButton(number, symbolId, label, iconPath));
        }

        if (count == 0)
        {
            errors.Add("buttons: needs at least one entry");
            return null;
        }

        if (!ok)
            return null;

        buttons.Sort((a, b) => a.Number.CompareTo(b.Number));
        return buttons;
    }
}
