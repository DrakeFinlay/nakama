using System.Text;
using AnkiStats.Core;

internal static class ConsolidationChecks
{
    public static async Task Run(Action<bool, string> check, string sandbox)
    {
        using var raw = new MemoryStream(Encoding.UTF8.GetBytes("""
            {"dictDate":"2026-11-28","words":[
              {"id":"9100001","kanji":[{"text":"角","common":true}],"kana":[{"text":"かく","common":true,"appliesToKanji":["*"]}],"sense":[{"gloss":[{"lang":"eng","text":"angle"}]},{"gloss":[{"lang":"eng","text":"square"},{"lang":"eng","text":"cube"}]}]},
              {"id":"9100002","kanji":[{"text":"角","common":true}],"kana":[{"text":"つの","common":true,"appliesToKanji":["*"]}],"sense":[{"gloss":[{"lang":"eng","text":"horn"},{"lang":"eng","text":"antler"}]}]},
              {"id":"9100003","kanji":[{"text":"角","common":true}],"kana":[{"text":"かど","common":true,"appliesToKanji":["*"]}],"sense":[{"gloss":[{"lang":"eng","text":"corner"},{"lang":"eng","text":"edge"}]}]},
              {"id":"9100004","kanji":[{"text":"開く","common":true},{"text":"空く","common":true}],"kana":[{"text":"あく","common":true,"appliesToKanji":["*"]},{"text":"ひらく","common":true,"appliesToKanji":["開く"]}],"sense":[{"appliesToKanji":["開く"],"appliesToKana":["あく"],"gloss":[{"lang":"eng","text":"become open"}]},{"appliesToKanji":["空く"],"appliesToKana":["あく"],"gloss":[{"lang":"eng","text":"become vacant"}]},{"appliesToKana":["ひらく"],"gloss":[{"lang":"eng","text":"hold an event"}]}]}
            ]}
            """));
        var reference = CoverageReferenceStore.Build(raw, []);
        var groups = new VocabularyConsolidation(reference);
        var group = groups.Find("角")!;
        var taggedGroup = group with { Entries = group.Entries.Select((e, i) => e with { Levels = i == 1 ? ["N2"] : ["N5"] }).ToList() };
        check(VocabularyConsolidation.New(taggedGroup, "Common / JLPT").JlptLevels!.SequenceEqual(["N5", "N2"]),
            "combined notes union JLPT levels from every retained entry without duplicates");
        check(group.Front == "角[かく・つの・かど]" && group.EntryIds.Count == 3 && group.Meaning.Contains("かく\n1. angle\n2. square; cube")
            && group.Meaning.Contains("つの\n1. horn; antler"), "same written word groups all readings with numbered reading-specific senses");
        var restricted = reference.Entries.Single(e => e.Id == "9100004");
        check(groups.For(restricted with { StudyForm = new("開く", "ひらく") }).Meaning == "hold an event"
            && groups.For(restricted with { StudyForm = new("空く", "あく") }).Meaning == "become vacant",
            "grouping respects both sense and reading restrictions for each exact spelling");
        check(groups.Find("開く")!.Reading == "あく" && groups.Find("空く") is null,
            "only generator-preferred forms and readings are added automatically");
        var referenceStore = new CoverageReferenceStore(Path.Combine(sandbox, "consolidation-reference")); referenceStore.Save(reference);
        check(referenceStore.Load()!.Metadata.SenseVersion == 1 && new VocabularyConsolidation(referenceStore.Load()!).Find("角")!.Meaning == group.Meaning,
            "sense restrictions survive compressed reference storage");
        var settings = new Settings { ProfileFolder = Path.Combine(sandbox, "Synthetic"), Mappings = [new() { NoteTypeId = 7, Category = "Vocabulary", Expression = 0, Meaning = 1 }] };
        var imported = new ImportedCollection { SourceProfileFolder = settings.ProfileFolder, CollectionKey = settings.CollectionKey,
            Metadata = new(18, [], [new(7, "Japanese", ["Front", "English", "Sentence", "Media"])]) };
        var matcher = new VocabularyMatcher(reference);
        var candidates = NoteCreation.Candidates(matcher.Analyze(imported), new HashSet<string>(), new Random(7)).ToList();
        check(candidates.Count(n => n.Word == "角") == 1 && candidates.Single(n => n.Word == "角").EntryIds.Count == 3,
            "random generation makes one note for three dictionary entries");
        var mock = new NoteCreationChecks.MockAnki(); using var client = new AnkiConnectClient(handler: mock);
        var plan = await NoteCreation.Prepare(client, matcher.Analyze(imported), imported, settings, 10, []);
        var journal = new List<CreationAttempt>();
        var result = await NoteCreation.Create(client, plan, matcher.Analyze(imported), imported, settings, journal, _ => { });
        var created = mock.Notes.Single(n => VocabularyExpression.Parse(new(n.Id, n.Fields["Front"], "", "", "Vocabulary", "Japanese")).Word == "角");
        check(NoteCreation.RecordedEntries([created]).SetEquals(group.EntryIds) && created.Fields["English"].Contains("<br>"),
            "new combined notes record all identities and render definition line breaks in HTML");
        check(NoteCreation.LiveExclusions(matcher, new(mock.Notes, mock.Fields.ToList()), imported, settings).IsSupersetOf(group.EntryIds),
            "a combined note prevents regeneration of every individual dictionary item");
        var originalEnglish = "<b>1. angle</b><br>2. square; cube<!-- keep my attribution -->";
        var existing = new NoteCreationChecks.MockAnki(); using var existingClient = new AnkiConnectClient(handler: existing);
        existing.Notes.Add(new(42, "Japanese", new() { ["Front"] = "<b>角[かく]</b>[sound:keep.mp3]", ["English"] = originalEnglish,
            ["Sentence"] = "my sentence", ["Media"] = "my media" }, ["keep-tag"]));
        var partial = new ImportedCollection { Notes = [new(42, "角[かく]", "", "angle; square; cube", "Vocabulary", "Japanese")],
            Cards = [new(42, 42, NoteCreation.Destination, 2, 2, 0)] };
        var generatedUpdate = await NoteCreation.Prepare(existingClient, matcher.Analyze(partial), imported, settings, 10, []);
        check(generatedUpdate.Notes.Count(n => n.Word == "角") == 1 && generatedUpdate.Notes.Single(n => n.Word == "角").Update?.BeforeNote.Id == 42,
            "normal generation expands the existing reading instead of adding sibling dictionary-entry notes");
        var updatePlan = await NoteCreation.PrepareConsolidation(existingClient, matcher.Analyze(imported), imported, settings, []);
        check(updatePlan.Notes.Count == 1 && updatePlan.Notes[0].Update?.BeforeNote.Id == 42 && !existing.Actions.Contains("updateNoteFields"),
            "consolidation preview identifies an existing note without writing");
        var updateJournal = new List<CreationAttempt>();
        var updated = await NoteCreation.Create(existingClient, updatePlan, matcher.Analyze(imported), imported, settings, updateJournal, _ => { });
        check(updated.Error is null && updated.Added.Single().Updated && existing.Notes.Count == 1 && !existing.Actions.Contains("addNote")
            && existing.Notes[0].Fields["Front"] == "<b>角[かく・つの・かど]</b>[sound:keep.mp3]"
            && existing.Notes[0].Fields["English"].Contains(originalEnglish) && existing.Notes[0].Fields["Sentence"] == "my sentence"
            && existing.Notes[0].Fields["Media"] == "my media" && existing.Notes[0].Tags.SequenceEqual(["keep-tag"]),
            "existing notes expand in place while preserving definitions, markup, audio, tags and other fields");
        var repeated = await NoteCreation.PrepareConsolidation(existingClient, matcher.Analyze(imported), imported, settings, updateJournal);
        check(repeated.Notes.Count == 0, "consolidation is idempotent and never appends the same definitions twice");
        var numeral = group with { Written = "一", Definitions = [new("いち", ["one; 1"]), new("ひと", ["one"])] };
        var numeralLive = new LiveAnkiNote(42, "Japanese", new() { ["Front"] = "一[いち]", ["English"] = "One", ["Sentence"] = "", ["Media"] = "" }, []);
        var numeralContext = new CreationPlanContext("Synthetic", 7, mock.Fields.ToList());
        var numeralUpdate = VocabularyConsolidation.Expand(numeral, numeralLive, numeralContext, "Common / JLPT")!;
        foreach (var field in numeralUpdate.Update!.Changes) numeralLive.Fields[field.Field] = field.After;
        check(VocabularyConsolidation.Expand(numeral, numeralLive, numeralContext, "Common / JLPT") is null,
            "literal broad-word definitions such as one remain idempotent despite ambiguity-scoring exclusions");
        imported.Notes = [new(42, group.Front, "", TextNormalizer.Clean(existing.Notes[0].Fields["English"]), "Vocabulary", "Japanese")];
        imported.Cards = [new(42, 42, NoteCreation.Destination, 2, 2, 0)];
        var identities = NoteCreation.GeneratedMatches([], updateJournal);
        var laterExclusion = new MatchDecision(42, updateJournal.Single().Fingerprint!, null, Exclude: true);
        check(NoteCreation.GeneratedMatches([laterExclusion], updateJournal).Single().Exclude,
            "replayed update receipts never overwrite a later manual exclusion");
        var laterLink = new MatchDecision(42, updateJournal.Single().Fingerprint!, "9100002");
        check(NoteCreation.GeneratedMatches([laterLink], updateJournal).Single().EntryIds.SequenceEqual(["9100002"]),
            "replayed update receipts preserve later manual identity choices");
        var earlierLink = new MatchDecision(42, VocabularyMatcher.Fingerprint(updatePlan.Notes[0].Update!.BeforeNote), "9100001");
        check(NoteCreation.GeneratedMatches([earlierLink], updateJournal).Single().EntryIds.Count == 3,
            "an acknowledged expansion updates the matching prior link to every covered identity");
        var coverage = matcher.Analyze(imported, identities);
        check(coverage.Database.IsSupersetOf(group.EntryIds) && coverage.Familiar.IsSupersetOf(group.EntryIds) && imported.Cards.Count == 1
            && identities.Single().EntryIds.Count == 3, "one card receives all three entry credits in its existing cohort");
        var oldGenerated = new MatchDecision(42, VocabularyMatcher.Fingerprint(new(42, "角[かく]", "", "angle", "Vocabulary", "Japanese")), "9100001", Origin: "Generated");
        check(matcher.Analyze(imported, [oldGenerated]).Database.IsSupersetOf(group.EntryIds),
            "manually expanded generated cards are rematched instead of retaining one stale identity");
        var sameReading = reference.Entries.Take(2).Select((e, i) => e with { Id = "920000" + i, Readings = [new("かく", ["*"])],
            StudyForm = new("角", "かく"), Meaning = i == 0 ? "angle" : "horn", Senses = null }).ToList();
        var sameReference = reference with { Entries = sameReading };
        var sameSource = new ImportedCollection { Notes = [new(42, "角[かく]", "", "1. angle 2. horn", "Vocabulary", "Japanese")], Cards = partial.Cards };
        check(new VocabularyMatcher(sameReference).Analyze(sameSource).Database.Count == 2,
            "distinct numbered definitions can satisfy two entries sharing a written word and reading");
        check(new VocabularyMatcher(sameReference with { Entries = sameReading.Select(e => e with { Meaning = "angle" }).ToList() })
            .Analyze(sameSource).Database.Count == 0, "shared definition evidence does not invent multiple confirmed identities");
        var duplicate = existing.Notes[0] with { Id = 43 };
        existing.Notes.Add(duplicate);
        var duplicates = await NoteCreation.PrepareConsolidation(existingClient, matcher.Analyze(imported), imported, settings, []);
        check(duplicates.Notes.Count == 0 && duplicates.DuplicateWords!.Single().Contains("42, 43"), "pre-existing duplicate words are reported and left untouched");
        existing.Notes.Remove(duplicate);
        var stalePlan = updatePlan;
        var staleResult = await NoteCreation.Create(existingClient, stalePlan, matcher.Analyze(imported), imported, settings, [], _ => { });
        check(staleResult.Error is not null && existing.Actions.Count(a => a == "updateNoteFields") == 1,
            "changed existing fields reject a stale update without a second write");
        var noOp = new NoteCreationChecks.MockAnki { NoOpUpdate = true }; using var noOpClient = new AnkiConnectClient(handler: noOp);
        noOp.Notes.Add(new(42, "Japanese", new() { ["Front"] = "角[かく]", ["English"] = "angle; square; cube", ["Sentence"] = "", ["Media"] = "" }, []));
        var noOpPlan = await NoteCreation.PrepareConsolidation(noOpClient, matcher.Analyze(imported), imported, settings, []);
        var noOpJournal = new List<CreationAttempt>();
        var noOpResult = await NoteCreation.Create(noOpClient, noOpPlan, matcher.Analyze(imported), imported, settings, noOpJournal, _ => { });
        check(noOpResult.Error is not null && noOpJournal.Single().State == "Pending", "unverified existing-note updates stay pending");
        await NoteCreation.Reconcile(noOpClient, "Synthetic", 7, noOpJournal, _ => { });
        check(noOpJournal.Count == 0, "a confirmed unapplied update can be released without retrying a write");
        noOp.NoOpUpdate = false; noOp.LoseNextWrite = true;
        var lostResult = await NoteCreation.Create(noOpClient, noOpPlan, matcher.Analyze(imported), imported, settings, noOpJournal, _ => { });
        check(lostResult.Error is null && lostResult.Added.Single().Updated && noOp.Actions.Count(a => a == "updateNoteFields") == 2,
            "a lost update acknowledgement is read back and never sent twice");
    }
}
