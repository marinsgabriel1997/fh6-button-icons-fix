using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fh6ButtonIconsFix.Core.Symbols;
using Fh6ButtonIconsFix.Core.Textures;

namespace Fh6ButtonIconsFix.Core.Profiles;

/// <summary>
/// Gives a profile made on this PC its own art and names: PNG files in its <c>icons</c> folder and the
/// <c>labels</c> object of its profile.json. Shipped profiles are never touched.
/// </summary>
public static class ProfileCustomizer
{
    /// <summary>The custom icon of a symbol, or null when the profile uses the built-in art for it.</summary>
    public static string? CustomIconPath(WheelProfile profile, string symbolId)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var path = IconPath(profile, symbolId);
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// Copies <paramref name="sourcePng"/> into the profile as the art of <paramref name="symbolId"/>.
    /// Throws <see cref="InvalidDataException"/> when the file is not a PNG image the app can read.
    /// </summary>
    public static void SetIcon(WheelProfile profile, string symbolId, string sourcePng)
    {
        RequireLocalSymbol(profile, symbolId);
        var bytes = File.ReadAllBytes(sourcePng);
        if (!bytes.AsSpan().StartsWith(PngSignature))
            throw new InvalidDataException("The file is not a PNG image.");
        PngImage.Decode(bytes);

        var target = IconPath(profile, symbolId);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, bytes);
        AppLog.Info("profiles", $"Custom icon for '{symbolId}' in profile '{profile.Id}': {bytes.Length} bytes from {sourcePng}");
    }

    /// <summary>Removes the custom art of a symbol, so the built-in art is used again.</summary>
    public static void ClearIcon(WheelProfile profile, string symbolId)
    {
        RequireLocalSymbol(profile, symbolId);
        var path = IconPath(profile, symbolId);
        if (File.Exists(path))
        {
            File.Delete(path);
            AppLog.Info("profiles", $"Custom icon for '{symbolId}' removed from profile '{profile.Id}'");
        }
    }

    /// <summary>
    /// Replaces the profile's custom labels (symbol id to text). Blank texts are dropped, so the built-in
    /// label is used again; every other field of profile.json is kept.
    /// </summary>
    public static void SetLabels(WheelProfile profile, IReadOnlyDictionary<string, string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        RequireLocal(profile);

        var kept = new JsonObject();
        foreach (var (symbolId, text) in labels.OrderBy(l => l.Key, StringComparer.Ordinal))
        {
            if (!SymbolSet.TryGet(symbolId, out _))
                throw new ArgumentException($"Unknown symbol id '{symbolId}'.", nameof(labels));
            var value = (text ?? "").Trim();
            if (value.Length == 0)
                continue;
            if (value.Length > ProfileLoader.MaxLabelLength || value.Any(char.IsControl))
                throw new ArgumentException($"The label of '{symbolId}' must have at most {ProfileLoader.MaxLabelLength} characters.", nameof(labels));
            kept[symbolId] = value;
        }

        var file = Path.Combine(profile.FolderPath, ProfileLoader.ProfileFileName);
        var root = JsonNode.Parse(File.ReadAllBytes(file)) as JsonObject
            ?? throw new InvalidDataException($"{ProfileLoader.ProfileFileName} is not a JSON object.");
        root.Remove("labels");
        if (kept.Count > 0)
            root["labels"] = kept;

        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            IndentSize = 2,
            NewLine = "\n",
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        var temp = file + ".tmp";
        File.WriteAllText(temp, root.ToJsonString(options) + "\n", new UTF8Encoding(false));
        File.Move(temp, file, overwrite: true);
        AppLog.Info("profiles", $"Custom labels of profile '{profile.Id}' saved: {kept.Count}");
    }

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static string IconPath(WheelProfile profile, string symbolId)
    {
        // Only ids of the built-in set become file names, so the path cannot leave the icons folder.
        if (!SymbolSet.TryGet(symbolId, out _))
            throw new ArgumentException($"Unknown symbol id '{symbolId}'.", nameof(symbolId));
        return Path.Combine(profile.FolderPath, ProfileLoader.IconsFolderName, symbolId + ".png");
    }

    private static void RequireLocal(WheelProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Source != ProfileSource.Local)
            throw new InvalidOperationException("Only profiles made on this PC can be customized.");
    }

    private static void RequireLocalSymbol(WheelProfile profile, string symbolId)
    {
        RequireLocal(profile);
        if (profile.Buttons.All(b => b.SymbolId != symbolId))
            throw new ArgumentException($"The profile has no button with the symbol '{symbolId}'.", nameof(symbolId));
    }
}
