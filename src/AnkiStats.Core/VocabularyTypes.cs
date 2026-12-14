using System.Text;
using System.Text.Json;

namespace AnkiStats.Core;

[Flags]
public enum VocabularyCategory { None = 0, Onomatopoeia = 1, Loanword = 2 }

public sealed record VocabularyTypeCount(string Name, int CommonInAnki, int CommonTotal, int InAnki, int Total, int DictionaryTotal)
{
    public string CommonCoverage => Coverage(CommonInAnki, CommonTotal);
    public string OverallCoverage => Coverage(InAnki, Total);
    public string DictionaryShare => DictionaryTotal == 0 ? "—" : $"{100.0 * Total / DictionaryTotal:F1}%";

    private static string Coverage(int count, int total) => total == 0 ? "0 / 0 · —" : $"{count:N0} / {total:N0} · {100.0 * count / total:F1}%";
}

public static class VocabularyTypes
{
    public const int CurrentVersion = 1;

    internal static VocabularyCategory Classify(JsonElement word, string preferredForm)
    {
        var senses = word.GetProperty("sense").EnumerateArray().ToList();
        var onomatopoeia = senses.Any(s => HasTag(s, "misc", "on-mim"));
        var category = onomatopoeia ? VocabularyCategory.Onomatopoeia : VocabularyCategory.None;
        if (!IsKatakana(preferredForm)) return category;

        var origins = senses.Where(s => s.TryGetProperty("languageSource", out _))
            .SelectMany(s => s.GetProperty("languageSource").EnumerateArray())
            .Select(source => source.TryGetProperty("lang", out var language) ? language.GetString() : null)
            .Where(lang => !string.IsNullOrEmpty(lang)).ToList();
        if (origins.Count > 0)
            return origins.Any(lang => lang != "jpn") ? category | VocabularyCategory.Loanword : category;

        // The source omits origins even for entries such as コンピューター. Require katakana across
        // all listed forms for the fallback, and omit tagged mimetics, interjections, and proper names.
        var katakanaOnly = word.GetProperty("kanji").EnumerateArray().Concat(word.GetProperty("kana").EnumerateArray())
            .All(form => IsKatakana(form.GetProperty("text").GetString()!));
        return katakanaOnly && !onomatopoeia && !senses.Any(s => HasTag(s, "partOfSpeech", "int") || HasTag(s, "partOfSpeech", "n-pr"))
            ? category | VocabularyCategory.Loanword : category;
    }

    private static bool HasTag(JsonElement sense, string field, string tag) =>
        sense.TryGetProperty(field, out var tags) && tags.EnumerateArray().Any(t => t.GetString() == tag);

    private static bool IsKatakana(string form)
    {
        var normalized = form.Normalize(NormalizationForm.FormKC);
        return normalized.Any(IsKatakanaLetter) && normalized.All(c => IsKatakanaLetter(c) || c is 'ー' or '・' or ' ' or '=');
    }

    private static bool IsKatakanaLetter(char c) => c is >= 'ァ' and <= 'ヺ' or 'ヽ' or 'ヾ' or >= 'ㇰ' and <= 'ㇿ';

    public static bool Available(CoverageReference reference) => reference.Metadata.VocabularyCategoryVersion >= CurrentVersion;

    public static IReadOnlyList<VocabularyTypeCount> Count(CoverageAnalysis coverage)
    {
        if (!Available(coverage.Reference)) return [];
        return [Count(VocabularyCategory.Loanword, "Loanwords"), Count(VocabularyCategory.Onomatopoeia, "Onomatopoeia")];

        VocabularyTypeCount Count(VocabularyCategory category, string name)
        {
            var entries = coverage.Reference.Entries.Where(e => e.Categories.HasFlag(category)).ToList();
            var inAnki = entries.Where(e => coverage.Database.Contains(e.Id)).ToList();
            return new(name, inAnki.Count(e => e.Common), entries.Count(e => e.Common), inAnki.Count, entries.Count, coverage.Reference.Entries.Count);
        }
    }
}
