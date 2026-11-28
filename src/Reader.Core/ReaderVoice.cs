using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Reader.Core;

/// <summary>A Piper voice Reader can read with.</summary>
/// <param name="Id">The Piper voice id, e.g. en_US-ryan-medium.</param>
/// <param name="Language">The language the voice speaks.</param>
/// <param name="DisplayName">A name that tells the voice apart in the picker, e.g. "Ryan – US, medium (63 MB)".</param>
public sealed record ReaderVoice(string Id, ReaderLanguage Language, string DisplayName);

/// <summary>
/// The voices Reader offers: every voice in the Piper voice list snapshot (Voices/piper-voices.json,
/// refreshed by tools/update-voices.mjs). Within a language, voices are ordered by country, name and
/// quality; languages are ordered by English name.
/// </summary>
public static class VoiceCatalog
{
    private const string SnapshotResource = "Reader.Core.Voices.piper-voices.json";

    private static readonly string[] QualityOrder = ["x_low", "low", "medium", "high"];

    private static readonly Catalog Voices = Load();

    /// <summary>Every language that has at least one voice, sorted by English name.</summary>
    public static IReadOnlyList<ReaderLanguage> Languages => Voices.Languages;

    /// <summary>The voices of a language, or an empty list when Piper has none.</summary>
    public static IReadOnlyList<ReaderVoice> For(ReaderLanguage language)
    {
        ArgumentNullException.ThrowIfNull(language);
        return Voices.ByLanguage.TryGetValue(language.Code, out var voices) ? voices : [];
    }

    /// <summary>
    /// The default voice of a language: en_US-ryan-medium for English, sv_SE-nst-medium for Swedish,
    /// otherwise the first medium-quality voice, otherwise the first voice.
    /// </summary>
    /// <exception cref="ArgumentException">Piper has no voice for the language.</exception>
    public static ReaderVoice Default(ReaderLanguage language)
    {
        ArgumentNullException.ThrowIfNull(language);
        return Voices.Defaults.TryGetValue(language.Code, out var voice)
            ? voice
            : throw new ArgumentException($"There is no Piper voice for {language.EnglishName}.", nameof(language));
    }

    /// <summary>The voice with the given id, or null when Reader does not offer it.</summary>
    public static ReaderVoice? Find(string id)
        => Voices.ById.TryGetValue(id, out var voice) ? voice : null;

    /// <summary>The language with the given code (e.g. "sv"), or null when Piper has no voice for it.</summary>
    public static ReaderLanguage? FindLanguage(string code)
        => Voices.Languages.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.Ordinal));

    private static Catalog Load()
    {
        using var stream = typeof(VoiceCatalog).Assembly.GetManifestResourceStream(SnapshotResource)
            ?? throw new InvalidOperationException($"The embedded resource {SnapshotResource} is missing.");
        var entries = JsonSerializer.Deserialize(stream, VoiceSnapshotJsonContext.Default.SnapshotVoiceArray)
            ?? throw new InvalidOperationException($"The embedded resource {SnapshotResource} is empty.");

        var byLanguage = new Dictionary<string, IReadOnlyList<ReaderVoice>>(StringComparer.Ordinal);
        var defaults = new Dictionary<string, ReaderVoice>(StringComparer.Ordinal);
        var languages = new List<ReaderLanguage>();
        foreach (var family in entries.GroupBy(e => e.LanguageFamily, StringComparer.Ordinal))
        {
            var language = KnownLanguage(family.Key) ?? new ReaderLanguage(family.Key, family.First().LanguageName);
            var ordered = family
                .OrderBy(e => e.CountryName, StringComparer.Ordinal)
                .ThenBy(e => e.Name, StringComparer.Ordinal)
                .ThenBy(e => Array.IndexOf(QualityOrder, e.Quality))
                .ToArray();
            var voices = ordered.Select(e => new ReaderVoice(e.Key, language, DisplayName(e))).ToArray();

            languages.Add(language);
            byLanguage[language.Code] = voices;
            defaults[language.Code] = PreferredDefault(language, voices, ordered);
        }

        languages.Sort((a, b) => StringComparer.Ordinal.Compare(a.EnglishName, b.EnglishName));
        var byId = byLanguage.Values.SelectMany(v => v).ToDictionary(v => v.Id, StringComparer.Ordinal);
        return new Catalog(languages, byLanguage, defaults, byId);
    }

    private static ReaderLanguage? KnownLanguage(string code)
        => code == ReaderLanguage.English.Code ? ReaderLanguage.English
            : code == ReaderLanguage.Swedish.Code ? ReaderLanguage.Swedish
            : null;

    private static ReaderVoice PreferredDefault(ReaderLanguage language, ReaderVoice[] voices, SnapshotVoice[] entries)
    {
        var fixedId = language == ReaderLanguage.English ? "en_US-ryan-medium"
            : language == ReaderLanguage.Swedish ? "sv_SE-nst-medium"
            : null;
        var fixedVoice = voices.FirstOrDefault(v => v.Id == fixedId);
        if (fixedVoice is not null)
        {
            return fixedVoice;
        }

        var medium = Array.FindIndex(entries, e => e.Quality == "medium");
        return voices[medium >= 0 ? medium : 0];
    }

    private static string DisplayName(SnapshotVoice entry)
    {
        var name = entry.Name.Replace('_', ' ');
        name = char.ToUpperInvariant(name[0]) + name[1..];
        var region = entry.LanguageCode.Split('_') is [_, var r] ? r : entry.CountryName;
        var quality = entry.Quality.Replace('_', '-');
        var megabytes = Math.Round(entry.OnnxBytes / 1_000_000.0).ToString(CultureInfo.InvariantCulture);
        return $"{name} – {region}, {quality} ({megabytes} MB)";
    }

    private sealed record Catalog(
        IReadOnlyList<ReaderLanguage> Languages,
        IReadOnlyDictionary<string, IReadOnlyList<ReaderVoice>> ByLanguage,
        IReadOnlyDictionary<string, ReaderVoice> Defaults,
        IReadOnlyDictionary<string, ReaderVoice> ById);
}

/// <summary>One voice in Voices/piper-voices.json, as written by tools/update-voices.mjs.</summary>
internal sealed record SnapshotVoice(
    string Key,
    string LanguageFamily,
    string LanguageCode,
    string LanguageName,
    string CountryName,
    string Name,
    string Quality,
    int Speakers,
    long OnnxBytes);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SnapshotVoice[]))]
internal sealed partial class VoiceSnapshotJsonContext : JsonSerializerContext;
