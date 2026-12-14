using System.Text;
using AnkiStats.Core;

internal static class VocabularyTypeChecks
{
    public static async Task Run(Action<bool, string> check, string sandbox)
    {
        using var raw = new MemoryStream(Encoding.UTF8.GetBytes("""
            {"dictDate":"2026-11-02","words":[
              {"id":"9200001","kanji":[],"kana":[{"text":"サラリーマン","common":true,"appliesToKanji":["*"]}],"sense":[{"languageSource":[{"lang":"eng","wasei":true}],"gloss":[{"lang":"eng","text":"salaried worker"}]}]},
              {"id":"9200002","kanji":[],"kana":[{"text":"コンピューター","common":true,"appliesToKanji":["*"]}],"sense":[{"languageSource":[],"gloss":[{"lang":"eng","text":"computer"}]}]},
              {"id":"9200003","kanji":[],"kana":[{"text":"ラジオ","common":true,"appliesToKanji":["*"]}],"sense":[{"misc":["uk"],"gloss":[{"lang":"eng","text":"radio"}]}]},
              {"id":"9200004","kanji":[],"kana":[{"text":"ドキドキ","common":true,"appliesToKanji":["*"]}],"sense":[{"misc":["uk"],"gloss":[{"lang":"eng","text":"pounding heart"}]},{"misc":["on-mim"],"gloss":[{"lang":"eng","text":"thump thump"}]}]},
              {"id":"9200005","kanji":[{"text":"消しゴム","common":true}],"kana":[{"text":"けしゴム","common":true,"appliesToKanji":["*"]},{"text":"ケシゴム","common":false,"appliesToKanji":["*"]}],"sense":[{"languageSource":[{"lang":"dut","full":false}],"gloss":[{"lang":"eng","text":"eraser"}]}]},
              {"id":"9200006","kanji":[],"kana":[{"text":"オシロスコープ","common":false,"appliesToKanji":["*"]}],"sense":[{"gloss":[{"lang":"eng","text":"oscilloscope"}]}]},
              {"id":"9200007","kanji":[],"kana":[{"text":"レンズ","common":true,"appliesToKanji":["*"]}],"sense":[{"gloss":[{"lang":"eng","text":"lens"}]}]},
              {"id":"9200008","kanji":[],"kana":[{"text":"ぱたぱた","common":false,"appliesToKanji":["*"]}],"sense":[{"misc":["on-mim"],"gloss":[{"lang":"eng","text":"flutter"}]}]}
            ]}
            """));
        var reference = CoverageReferenceStore.Build(raw, []);
        var store = new CoverageReferenceStore(Path.Combine(sandbox, "type-reference"));
        store.Save(reference);
        var matcher = new VocabularyMatcher(store.Load()!);
        var imported = new ImportedCollection { SourceProfileFolder = Path.Combine(sandbox, "Synthetic"),
            Metadata = new(18, [], [new(7, "Japanese", ["Front", "English", "Sentence", "Media"])]),
            Notes = [new(1, "サラリーマン", "", "salaried worker", "Vocabulary", "Japanese"),
                new(2, "ドキドキ", "", "pounding heart", "Vocabulary", "Japanese"),
                new(3, "オシロスコープ", "", "oscilloscope", "Vocabulary", "Japanese")],
            Cards = [new(1, 1, "日本語::Suspended", -1, 0, 0), new(2, 1, "日本語::Suspended", -1, 0, 0),
                new(3, 2, "日本語::永遠", 2, 2, 0), new(4, 3, "日本語::永遠", 2, 2, 0)] };
        var coverage = matcher.Analyze(imported);
        var counts = VocabularyTypes.Count(coverage);
        check(counts.SequenceEqual([new("Loanwords", 1, 4, 2, 5, 8), new("Onomatopoeia", 1, 1, 1, 2, 8)]),
            "type coverage uses unique confirmed IDs, includes suspended cards, and has independent common, category, and dictionary denominators");
        check(matcher.Entries["9200001"].Categories == VocabularyCategory.Loanword && matcher.Entries["9200002"].Categories == VocabularyCategory.Loanword
            && matcher.Entries["9200005"].Categories == VocabularyCategory.None, "type classification includes katakana coinages and untagged loanwords but excludes mixed forms");
        check(matcher.Entries["9200004"].Categories == VocabularyCategory.Onomatopoeia
            && coverage.Counts.Single(c => c.List == "Common").Total == 4, "mimetic tags on later senses count in type coverage without affecting default study eligibility");
        var narrower = DeckProfiles.Select(imported, new() { Name = "Known", DeckRules = [new("日本語::永遠", true)] });
        check(VocabularyTypes.Count(matcher.Analyze(narrower))[0] == new VocabularyTypeCount("Loanwords", 0, 4, 1, 5, 8),
            "type denominators stay fixed when switching deck profiles");
        var legacy = new VocabularyMatcher(reference with { Metadata = reference.Metadata with { VocabularyCategoryVersion = 0 } }).Analyze(imported);
        check(VocabularyTypes.Count(legacy).Count == 0 && legacy.Counts.Count == coverage.Counts.Count,
            "legacy reference bundles keep ordinary coverage and do not show false zero type counts");

        var settings = new Settings { ProfileFolder = imported.SourceProfileFolder,
            Mappings = [new() { NoteTypeId = 7, Category = "Vocabulary", Expression = 0, Meaning = 1 }] };
        var mock = new NoteCreationChecks.MockAnki();
        mock.Notes.Add(new(999, "Japanese", new() { ["Front"] = "コンピューター", ["English"] = "personal definition" }, []));
        using var client = new AnkiConnectClient(handler: mock);
        var plan = await NoteCreation.PrepareCommonLoanwords(client, coverage, imported, settings, 10, [], random: new Random(7));
        check(plan.Notes.Select(n => n.EntryId).ToHashSet().SetEquals(["9200003", "9200007"]) && plan.Notes.All(n => n.Update is null)
            && !mock.Actions.Contains("addNote"), "loanword preview skips existing entries and includes common usually-kana words without changing Anki");
        mock.Notes.Add(new(1000, "Japanese", new() { ["Front"] = "レンズ", ["English"] = "lens" }, []));
        var result = await NoteCreation.Create(client, plan, coverage, imported, settings, [], _ => { });
        check(result.Error is null && result.Skipped == 1 && result.Added.Single().EntryId == "9200003"
            && mock.Notes[0].Fields["English"] == "personal definition" && !mock.Actions.Contains("updateNoteFields"),
            "loanword creation rechecks live duplicates and writes only the remaining new notes");
    }
}
