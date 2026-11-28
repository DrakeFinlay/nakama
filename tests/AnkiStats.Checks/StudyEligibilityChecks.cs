using System.Text;
using AnkiStats.Core;

internal static class StudyEligibilityChecks
{
    public static void Run(Action<bool, string> check, string sandbox)
    {
        // Include secondary senses and avoid treating all short words or phrases as reactions.
        var senses = new[] {
            """[{"partOfSpeech":["int"],"gloss":[{"lang":"eng","text":"ah"}]}]""",
            """[{"misc":["on-mim"],"gloss":[{"lang":"eng","text":"rustle"}]}]""",
            """[{"partOfSpeech":["n"],"gloss":[{"lang":"eng","text":"fish remains"}]}]""",
            """[{"partOfSpeech":["n"],"gloss":[{"lang":"eng","text":"picture"}]}]""",
            """[{"partOfSpeech":["exp"],"gloss":[{"lang":"eng","text":"phrase"}]}]""",
            """[{"partOfSpeech":["n"],"gloss":[{"lang":"eng","text":"noun"}]},{"partOfSpeech":["int"],"gloss":[{"lang":"eng","text":"reaction"}]}]"""
        };
        string[] ids = ["90001", "90002", "1586730", "90004", "90005", "90006"];
        string[] forms = ["あ", "さらさら", "あら", "え", "ということ", "おや"];
        var words = ids.Select((id, i) => $$"""
            {"id":"{{id}}","kanji":[],"kana":[{"text":"{{forms[i]}}","common":true,"appliesToKanji":["*"]}],"sense":{{senses[i]}}}
            """);
        using var raw = new MemoryStream(Encoding.UTF8.GetBytes("{\"dictDate\":\"synthetic\",\"words\":[" + string.Join(",", words) + "]}"));
        var reference = CoverageReferenceStore.Build(raw,
            [Encoding.UTF8.GetBytes("[" + string.Join(",", ids.Select(id => $$"""{"jmdict_id":{{id}},"level":"N3"}""")) + "]")]);
        check(reference.Entries.Where(e => e.StudyEligible).Select(e => e.Id).SequenceEqual(["90004", "90005"]),
            "study policy excludes interjections, mimetics, secondary interjection senses and curated ara; keeps short nouns and ordinary phrases");
        check(reference.Entries.All(e => e.Common && e.Levels.Contains("N3")), "study exclusions preserve source memberships and full dictionary entries");
        var source = new ImportedCollection
        {
            Notes = [new(1, "あら", "", "fish remains", "Vocabulary", "Japanese")],
            Cards = [new(1, 1, "日本語::永遠", 2, 2, 0)]
        };
        var coverage = new VocabularyMatcher(reference).Analyze(source);
        check(coverage.Database.Contains("1586730") && coverage.Counts.Single(c => c.List == "All entries") is { Total: 6, Database: 1, Known: 1 },
            "excluded entries still match and count in overall dictionary and imported database totals");
        check(new[] { "Common", "N3", "Through N3" }.All(list => coverage.Counts.Single(c => c.List == list) is { Total: 2, Database: 0, Known: 0 }),
            "coverage table excludes non-study entries from both numerators and denominators");
        check(NoteCreation.Candidates(coverage, new HashSet<string>()).Select(n => n.EntryId).ToHashSet().SetEquals(["90004", "90005"]),
            "Word Coverage candidates share the database study policy");
        var empty = new VocabularyMatcher(reference).Analyze(new());
        var corpus = new MediaCorpus("study-policy", "Synthetic", 1, "", "Synthetic", "", "Synthetic", "", "Synthetic", "synthetic",
            DateTimeOffset.UtcNow, null, ids.Select((id, i) => new MediaWord(id, forms[i], forms[i], 1, "Resolved")).ToList(), MediaShelves.Completed);
        check(MediaAnalysis.Compare(corpus, empty) is { Eligible: 2, Other: 4 }
            && MediaMining.Missing([corpus], empty, 1, true).Count == 2
            && MediaMining.Missing([corpus], empty, 1, false).Count == 4,
            "media Common/JLPT groups share study eligibility and retain excluded entries as Other");
        check(!CoverageReport.Markdown(empty, "N3", true).Contains("| 1586730 |") && CoverageReport.Markdown(empty, "All entries", true).Contains("| 1586730 |"),
            "study reports exclude ara while full dictionary reports retain it");
        var store = new CoverageReferenceStore(Path.Combine(sandbox, "study-policy"));
        store.Save(reference);
        check(store.Load()!.Entries.Count(e => !e.StudyEligible) == 4, "study classifications survive compressed database roundtrip");
        // Old bundles had no sense metadata. Real pinned IDs must work without reinstalling.
        var legacy = reference with { Entries = [
            new("1565440", [], [new("ああ", ["*"])], "ah", true, ["N5"], new("ああ", "ああ")),
            new("1586730", ["粗"], [new("あら", ["*"])], "fish remains", true, ["N3"], new("あら", "あら"))
        ] };
        store.Save(legacy);
        check(store.Load()!.Entries.All(e => !e.StudyEligible), "existing installed reference bundles receive pinned classifications without a download");

        using var kanaRaw = new MemoryStream(Encoding.UTF8.GetBytes("""
            {"dictDate":"synthetic","words":[
              {"id":"99001","kanji":[{"text":"止す","common":true}],"kana":[{"text":"よす","common":true,"appliesToKanji":["*"]}],"sense":[{"misc":["uk"],"gloss":[{"lang":"eng","text":"stop"}]}]},
              {"id":"99002","kanji":[],"kana":[{"text":"かなだけ","common":true,"appliesToKanji":["*"]}],"sense":[{"gloss":[{"lang":"eng","text":"ordinary kana spelling"}]}]},
              {"id":"99003","kanji":[{"text":"仮名","common":true}],"kana":[{"text":"かな","common":true,"appliesToKanji":["*"]}],"sense":[{"gloss":[{"lang":"eng","text":"first sense"}]},{"misc":["uk"],"gloss":[{"lang":"eng","text":"secondary kana sense"}]}]}
            ]}
            """));
        var kanaReference = CoverageReferenceStore.Build(kanaRaw, []);
        check(!kanaReference.Entries[0].StudyEligible && kanaReference.Entries[0].StudyExclusion == "Usually written in kana"
            && !kanaReference.Entries[2].StudyEligible && kanaReference.Entries[1].StudyEligible,
            "any usually-kana sense excludes an entry even with common kanji; kana script alone does not exclude untagged words");
        string[] reportedIds = ["1310600", "2831360", "1013140", "1267830", "1208240", "1559090"];
        var reported = reference with { Entries = reportedIds.Select((id, i) =>
            new DictionaryEntry(id, [], [new("かな" + new string('あ', i), ["*"])], "synthetic meaning", true, ["N3"], new("かな", "かな"))).ToList() };
        store.Save(reported);
        var reportedCoverage = new VocabularyMatcher(store.Load()!).Analyze(new());
        check(reportedCoverage.Reference.Entries.All(e => e.StudyExclusionReason == "Usually written in kana")
            && reportedCoverage.Counts.Single(c => c.List == "All entries").Total == 6
            && reportedCoverage.Counts.Single(c => c.List == "N3").Total == 0
            && !NoteCreation.Candidates(reportedCoverage, new HashSet<string>()).Any(),
            "all six reported usually-kana entries are retained in legacy databases but excluded from study totals and generation");
    }
}
