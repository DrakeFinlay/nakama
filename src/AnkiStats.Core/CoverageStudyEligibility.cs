using System.Text.Json;

namespace AnkiStats.Core;

public static class CoverageStudyEligibility
{
    public const string Rules = "Study lists exclude entries with any JMdict interjection (int), onomatopoeia (on-mim), or usually-written-in-kana (uk) sense, plus curated entry 1586730 (粗/荒/アラ). Usually-kana entries are excluded even when a kanji form is marked common. They remain in All entries and dictionary matching. Length alone does not exclude a word.";
    private static readonly Dictionary<string, string> PinnedExclusions = LoadPinned();

    private static Dictionary<string, string> LoadPinned()
    {
        using var stream = typeof(CoverageStudyEligibility).Assembly.GetManifestResourceStream("AnkiStats.Core.coverage-study-exclusions.json")
            ?? throw new InvalidOperationException("Missing pinned study classifications.");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    public static string? PinnedReason(string id) => PinnedExclusions.GetValueOrDefault(id);

    public static string? Classify(JsonElement word)
    {
        if (word.GetProperty("id").GetString() == "1586730") return "Curated exclusion: 粗/荒/アラ (fish remains, flaws, chaff)";
        foreach (var sense in word.GetProperty("sense").EnumerateArray())
        {
            if (sense.TryGetProperty("partOfSpeech", out var pos) && pos.EnumerateArray().Any(t => t.GetString() == "int")) return "Interjection";
            if (sense.TryGetProperty("misc", out var misc) && misc.EnumerateArray().Any(t => t.GetString() == "on-mim")) return "Onomatopoeia";
            if (sense.TryGetProperty("misc", out var kanaMisc) && kanaMisc.EnumerateArray().Any(t => t.GetString() == "uk")) return "Usually written in kana";
        }
        return null;
    }
}
