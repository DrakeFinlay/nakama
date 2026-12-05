using System.Net;
using System.Text.RegularExpressions;

namespace AnkiStats.Core;

public sealed record ReadingDefinitions(string Reading, List<string> Meanings);
public sealed record VocabularyGroup(string Written, List<DictionaryEntry> Entries, List<ReadingDefinitions> Definitions)
{
    public List<string> EntryIds => Entries.Select(e => e.Id).Distinct().ToList();
    public string Reading => string.Join("・", Definitions.Select(d => d.Reading));
    public string Front => Written == Reading ? Written : Written + "[" + Reading + "]";
    public string Meaning => Definitions.Count == 1 ? string.Join("; ", Definitions[0].Meanings)
        : string.Join("\n\n", Definitions.Select(d => d.Reading + "\n" + Number(d.Meanings)));
    internal static string Number(IEnumerable<string> meanings) => string.Join("\n", meanings.Select((m, i) => $"{i + 1}. {m}"));
}

/// <summary>Exact written words only. Kana homophones and shared individual kanji are not groups.</summary>
public sealed class VocabularyConsolidation
{
    private readonly Dictionary<string, List<DictionaryEntry>> written = new(StringComparer.Ordinal);
    public VocabularyConsolidation(CoverageReference reference)
    {
        foreach (var entry in reference.Entries.Where(e => e.StudyEligible && (e.Common || e.Levels.Count > 0)))
            foreach (var word in new[] { entry.StudyForm?.Written }.OfType<string>().Where(HasKanji))
            {
                if (!written.TryGetValue(word, out var entries)) written[word] = entries = [];
                entries.Add(entry);
            }
    }
    private static bool HasKanji(string word) => word.Any(c => c is >= '一' and <= '龯');
    private static bool Allows(List<string> restrictions, string value) => restrictions.Count == 0 || restrictions.Contains("*") || restrictions.Contains(value);
    public VocabularyGroup? Find(string word) => written.TryGetValue(word, out var entries) ? Build(word, entries) : null;
    public IEnumerable<VocabularyGroup> Groups => written.Select(p => Build(p.Key, p.Value));
    public VocabularyGroup For(DictionaryEntry entry)
    {
        var form = entry.StudyForm ?? throw new InvalidOperationException("Preferred study forms are required.");
        return Build(form.Written, new[] { entry }.Concat(written.GetValueOrDefault(form.Written, [])).DistinctBy(e => e.Id));
    }
    private static VocabularyGroup Build(string word, IEnumerable<DictionaryEntry> entries)
    {
        var included = new List<DictionaryEntry>();
        var definitions = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var applicable = entry.Readings.Where(r => (entry.StudyForm is null || r.Text == entry.StudyForm.Reading)
                && (word == r.Text || entry.Spellings.Contains(word) && Allows(r.AppliesTo, word))).ToList();
            var retained = false;
            foreach (var reading in applicable)
            {
                var meanings = entry.Senses is null ? new List<string> { entry.Meaning }
                    : entry.Senses.Where(s => Allows(s.Spellings, word) && Allows(s.Readings, reading.Text))
                        .Where(s => s.Glosses.Count > 0).Select(s => string.Join("; ", s.Glosses)).Distinct().ToList();
                if (meanings.Count == 0 || meanings.All(string.IsNullOrWhiteSpace)) continue;
                if (!definitions.TryGetValue(reading.Text, out var found)) definitions[reading.Text] = found = [];
                found.AddRange(meanings.Where(m => !found.Contains(m)));
                retained = true;
            }
            if (retained) included.Add(entry);
        }
        return new(word, included, definitions.Select(p => new ReadingDefinitions(p.Key, p.Value)).ToList());
    }
    private static string Evidence(string html) => TextNormalizer.Clean(Regex.Replace(html, @"<(br\b[^>]*|/div|/p)>", "\n", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)));
    private static bool Present(string evidence, string meaning) => DefinitionMatcher.Score(evidence, meaning) > 0
        || Regex.IsMatch(DefinitionMatcher.Fingerprint(evidence), @"(?<![a-z])" + Regex.Escape(DefinitionMatcher.Fingerprint(meaning)) + @"(?![a-z])",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static NewVocabularyNote New(VocabularyGroup group, string tier, string sentence = "", string media = "")
        => new(group.EntryIds[0], tier, group.Written, group.Reading, group.Meaning, group.Front, sentence, media, group.EntryIds.Skip(1).ToList(),
            JlptLevels: JlptTags.ForEntries(group.Entries));

    // All existing HTML, media markers and user definitions remain byte-for-byte in English.
    // Only missing reading/sense blocks are appended; no scheduling or card operations occur.
    public static NewVocabularyNote? Expand(VocabularyGroup group, LiveAnkiNote live, CreationPlanContext context, string tier)
    {
        var readingField = context.ReadingField;
        var original = live.Fields["Front"];
        var before = new NoteRecord(live.Id, TextNormalizer.Clean(original),
            readingField is null ? "" : TextNormalizer.Clean(live.Fields[readingField]), TextNormalizer.Clean(live.Fields["English"]), "Vocabulary", live.Model, TextNormalizer.Clean(original));
        var parsed = VocabularyExpression.Parse(before);
        if (parsed.Error is not null || parsed.Word != group.Written || parsed.Readings.Count == 0
            || !parsed.Readings.Any(r => group.Definitions.Any(d => VocabularyMatcher.Key(d.Reading) == r))) return null;
        var readings = parsed.Readings.Concat(group.Definitions.Select(d => VocabularyMatcher.Key(d.Reading))).Distinct().ToList();
        if (readings.Count > 32) return null;
        var evidence = Evidence(live.Fields["English"]);
        var additions = group.Definitions.Select(d => new ReadingDefinitions(d.Reading,
            d.Meanings.Where(m => !parsed.Readings.Contains(VocabularyMatcher.Key(d.Reading)) || !Present(evidence, m)).ToList()))
            .Where(d => d.Meanings.Count > 0).ToList();
        var expression = group.Written + "[" + string.Join("・", readings) + "]";
        var fields = new Dictionary<string, string>(live.Fields);
        if (readingField is null || original.Contains('[')) fields["Front"] = AnkiNoteCorrection.ReplaceText(original, before.SourceExpression, expression);
        if (readingField is not null) fields[readingField] = AnkiNoteCorrection.ReplaceText(live.Fields[readingField], before.Reading, string.Join("・", readings));
        if (additions.Count > 0)
        {
            var prefix = parsed.Readings.Count == 1 && readings.Count > 1 ? WebUtility.HtmlEncode(parsed.Readings[0]) + "<br>" : "";
            fields["English"] = prefix + live.Fields["English"] + "<br><br>" + string.Join("<br><br>", additions.Select(d =>
                WebUtility.HtmlEncode(d.Reading) + "<br>" + Html(VocabularyGroup.Number(d.Meanings))));
        }
        var changes = fields.Where(p => p.Value != live.Fields[p.Key]).Select(p => new NoteFieldChange(p.Key, live.Fields[p.Key], p.Value)).ToList();
        if (changes.Count == 0) return null;
        var after = before with { Expression = TextNormalizer.Clean(fields["Front"]), SourceExpression = TextNormalizer.Clean(fields["Front"]),
            Reading = readingField is null ? "" : TextNormalizer.Clean(fields[readingField]), Meaning = TextNormalizer.Clean(fields["English"]) };
        var receipt = new AnkiCorrectionReceipt(context.Profile, context.ModelId, context.Fields, before, after, changes, new(live.Fields));
        return new(group.EntryIds[0], tier, group.Written, string.Join("・", readings), Evidence(fields["English"]), expression,
            AdditionalEntryIds: group.EntryIds.Skip(1).ToList(), Update: receipt);
    }
    internal static string Html(string value) => WebUtility.HtmlEncode(value).Replace("\r\n", "\n").Replace("\n", "<br>");
}

public sealed record CreationPlanContext(string Profile, long ModelId, List<string> Fields, string? ReadingField = null);
