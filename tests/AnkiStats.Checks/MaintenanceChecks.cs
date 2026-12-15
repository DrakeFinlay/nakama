using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AnkiStats.Core;

internal static class MaintenanceChecks
{
    private sealed record Card(long Id, long Note, string Deck, int Queue, string? Home = null);
    private sealed class MockAnki : HttpMessageHandler
    {
        public string Profile = "MaintenanceFixture";
        public bool DestinationExists = true, NoOp, LoseResponse, FailReadBack, SwitchAfterWrite, ChangeSchedule, DuplicateNotes, LegacyCardsInfo;
        public long EditAtSecondRead, ClassifyAtSecondRead, MoveBeforeWrite;
        public int Writes, CardReads, FailWriteAt;
        public readonly List<string> Actions = [];
        public readonly List<long> NoteReads = [];
        public readonly Dictionary<long, LiveAnkiNote> Notes = new();
        public readonly Dictionary<long, long> Stamps = new();
        public readonly Dictionary<long, Card> Cards = new();
        private readonly Dictionary<long, int> reads = new();
        private static bool Classified(LiveAnkiNote n) => n.Tags.Any(t => Regex.IsMatch(t, "^(Common|N[1-5])$", RegexOptions.IgnoreCase));
        public MockAnki()
        {
            void Note(long id, string front, string meaning, string[] tags, string deck, int queue = -1, string model = "Japanese")
            {
                Notes[id] = new(id, model, new() { ["Front"] = front, ["English"] = meaning }, tags.ToList());
                Stamps[id] = 10;
                Cards[id] = new(id, id, deck, queue);
            }
            Note(1, "wrong text, trusted tag", "", ["Common"], SuspendedPriority.SourceDeck);
            Note(2, "also trusted", "", ["n5"], SuspendedPriority.SourceDeck);
            Note(3, "食べる[たべる]", "eat", ["leech"], SuspendedPriority.SourceDeck);
            Note(4, "稀[まれ]", "rare", [], SuspendedPriority.SourceDeck, 2);
            Note(5, "あつい", "", [], "日本語::Suspended::Child");
            Note(6, "descriptive label", "", [], "日本語::文法", model: "Grammar");
            Note(7, "食べる[たべる]", "eat", [], "Other");
            Note(8, "unmapped label", "", [], SuspendedPriority.DestinationDeck, model: "Ignored");
            Note(10, "ありがとう", "thanks", [], SuspendedPriority.SourceDeck, 0);
            Note(14, "食べる[たべる]", "eat", ["Common::Example"], "日本語::永遠", -2);
            Cards[32] = new(32, 3, SuspendedPriority.SourceDeck, -1);
            Cards[33] = new(33, 3, "Other", 2);
            Cards[61] = new(61, 4, "Filtered", -1, SuspendedPriority.SourceDeck);
        }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var root = doc.RootElement; var action = root.GetProperty("action").GetString()!; var p = root.GetProperty("params");
            Actions.Add(action);
            long[] Ids(string key) => p.GetProperty(key).EnumerateArray().Select(e => e.GetInt64()).ToArray();
            object? result;
            switch (action)
            {
                case "version": result = 6; break;
                case "getActiveProfile": result = SwitchAfterWrite && Writes > 0 ? "Other" : Profile; break;
                case "deckNamesAndIds":
                    var decks = new Dictionary<string, long> { [SuspendedPriority.SourceDeck] = 1, ["日本語"] = 2 };
                    if (DestinationExists) decks.Add(SuspendedPriority.DestinationDeck, 3);
                    result = decks; break;
                case "createDeck": DestinationExists = true; result = 3L; break;
                case "modelNamesAndIds": result = new Dictionary<string, long> { ["Japanese"] = 7, ["Grammar"] = 8, ["Ignored"] = 9 }; break;
                case "modelFieldNames": result = new[] { "Front", "English" }; break;
                case "findCards":
                    if (p.GetProperty("query").GetString() != "did:1") throw new Exception("Sorter searched beyond the exact source deck");
                    result = Cards.Values.Where(c => c.Deck == SuspendedPriority.SourceDeck || c.Home == SuspendedPriority.SourceDeck).Select(c => c.Id).ToArray(); break;
                case "findNotes":
                    var query = p.GetProperty("query").GetString()!;
                    if (!query.StartsWith("deck:\"日本語\" ", StringComparison.Ordinal)) throw new Exception("Unbounded note search");
                    var scoped = Notes.Values.Where(n => Cards.Values.Any(c => c.Note == n.Id && SentenceAnalysis.IncludesDeck(c.Home ?? c.Deck)));
                    if (query.Contains("tag:re:")) scoped = scoped.Where(n => !Classified(n));
                    else
                    {
                        var target = Regex.Matches(query, @"nid:(\d+)").Select(m => long.Parse(m.Groups[1].Value)).ToHashSet();
                        if (target.Count == 0) throw new Exception("Membership search did not restrict note IDs");
                        scoped = scoped.Where(n => target.Contains(n.Id));
                    }
                    result = scoped.Select(n => n.Id).ToArray(); break;
                case "notesModTime": result = Ids("notes").Select(id => new { noteId = id, mod = Stamps[id] }).ToArray(); break;
                case "notesInfo":
                    if (FailReadBack && Writes > 0) throw new HttpRequestException("Synthetic read-back failure");
                    var noteIds = Ids("notes"); NoteReads.AddRange(noteIds);
                    foreach (var id in noteIds)
                    {
                        reads[id] = reads.GetValueOrDefault(id) + 1;
                        if (reads[id] == 2 && id == EditAtSecondRead) Notes[id].Fields["Front"] = "changed";
                        if (reads[id] == 2 && id == ClassifyAtSecondRead) Notes[id].Tags.Add("N1");
                    }
                    var rows = noteIds.Reverse().Select(id => new { noteId = id, modelName = Notes[id].Model, tags = Notes[id].Tags,
                        fields = Notes[id].Fields.ToDictionary(f => f.Key, f => new { value = f.Value }) }).ToArray();
                    result = DuplicateNotes ? rows.Concat(rows.Take(1)).ToArray() : rows; break;
                case "cardsInfo":
                    if (LegacyCardsInfo && p.TryGetProperty("fields", out _)) throw new InvalidOperationException("cardsInfo() got an unexpected keyword argument 'fields'");
                    if (FailReadBack && Writes > 0) throw new HttpRequestException("Synthetic card read-back failure");
                    CardReads++;
                    if (CardReads == 2 && MoveBeforeWrite != 0) Cards[MoveBeforeWrite] = Cards[MoveBeforeWrite] with { Deck = "Other" };
                    result = Ids("cards").Reverse().Select(id => new { cardId = id, note = Cards[id].Note, deckName = Cards[id].Deck,
                        queue = Cards[id].Queue, type = 2, due = 100, interval = 7, factor = 2500, reps = 12, lapses = 3 }).ToArray(); break;
                case "changeDeck":
                    Writes++;
                    if (Writes == FailWriteAt) throw new HttpRequestException("Synthetic move failure");
                    foreach (var id in Ids("cards"))
                    {
                        if (Cards[id].Deck != SuspendedPriority.SourceDeck || Classified(Notes[Cards[id].Note])) throw new Exception("Unsafe move");
                        if (!NoOp) Cards[id] = Cards[id] with { Deck = p.GetProperty("deck").GetString()!, Queue = ChangeSchedule ? 0 : Cards[id].Queue };
                    }
                    if (LoseResponse) throw new HttpRequestException("Synthetic lost move acknowledgement");
                    result = null; break;
                case "addTags":
                    Writes++;
                    if (Writes == FailWriteAt) throw new HttpRequestException("Synthetic tag failure");
                    foreach (var id in Ids("notes"))
                    {
                        if (Classified(Notes[id])) throw new Exception("Already classified note was written");
                        if (!NoOp) Notes[id].Tags.AddRange(p.GetProperty("tags").GetString()!.Split(' '));
                    }
                    if (LoseResponse) throw new HttpRequestException("Synthetic lost tag acknowledgement");
                    result = null; break;
                default: throw new Exception("Unexpected maintenance action: " + action);
            }
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { result, error = (string?)null }), Encoding.UTF8, "application/json") };
        }
    }

    public static void Run(Action<bool, string> check, string sandbox) => RunAsync(check, sandbox).GetAwaiter().GetResult();
    private static async Task RunAsync(Action<bool, string> check, string sandbox)
    {
        var settings = new Settings { ProfileFolder = Path.Combine(sandbox, "MaintenanceFixture"), DeckRules = [new("日本語::永遠", true)],
            Mappings = [new() { NoteTypeId = 7, Category = "Vocabulary", Expression = 0, Meaning = 1 },
                new() { NoteTypeId = 8, Category = "Grammar", Expression = 0, Meaning = 1 }, new() { NoteTypeId = 9, Category = "Ignored" }] };
        var source = new ImportedCollection { CollectionKey = settings.CollectionKey, Signature = settings.Signature, SourceProfileFolder = settings.ProfileFolder,
            Metadata = new(18, [], [new(7, "Japanese", ["Front", "English"]), new(8, "Grammar", ["Front", "English"]), new(9, "Ignored", ["Front", "English"])]) };
        var reference = new CoverageReference(new("synthetic", "2026", "synthetic", 0, ""),
            [new("1", ["食べる"], [new("たべる", ["*"])], "eat", true, ["N5", "N4"], StudyExclusion: "synthetic study exclusion"),
                new("2", ["稀"], [new("まれ", ["*"])], "rare", false, []),
                new("3", ["熱い"], [new("あつい", ["*"])], "hot", true, ["N3"]),
                new("4", ["厚い"], [new("あつい", ["*"])], "thick", false, []),
                new("5", [], [new("ありがとう", ["*"])], "thanks", true, [], StudyExclusion: "interjection")]);
        var matcher = new VocabularyMatcher(reference);
        async Task<MaintenanceResult> Sort(MockAnki mock) { using var client = new AnkiConnectClient(handler: mock); return await SuspendedPriority.Run(client, source, settings); }
        async Task<MaintenanceResult> Tags(MockAnki mock, LocalStore store, List<MatchDecision>? decisions = null, VocabularyMatcher? chosenMatcher = null,
            Action<List<TagCheckState>>? save = null)
        {
            using var client = new AnkiConnectClient(handler: mock);
            return await ClassificationMaintenance.Run(client, source, settings, chosenMatcher ?? matcher, decisions ?? [],
                store.LoadCoverageDecisions<TagCheckState>(source.CollectionKey, "classification-checks"),
                save ?? (states => store.SaveCoverageDecisions(source.CollectionKey, "classification-checks", states)));
        }
        LocalStore Store() => new(Path.Combine(sandbox, "maintenance-" + Guid.NewGuid().ToString("N")));

        var sorter = new MockAnki { DestinationExists = false }; var beforeCards = sorter.Cards.ToDictionary();
        var sorted = await Sort(sorter);
        check(sorted.Error is null && sorted.Rows.Where(r => r.Status == "Moved").Select(r => r.CardId!.Value).Order().SequenceEqual([3L, 4L, 10L, 32L]),
            "sorter uses existing tags only, moves unclassified siblings and all queue states, and creates the destination");
        check(sorter.Cards[1] == beforeCards[1] && sorter.Cards[2] == beforeCards[2] && sorter.Cards[5] == beforeCards[5]
            && sorter.Cards[33] == beforeCards[33] && sorter.Cards[61] == beforeCards[61] && sorted.Filtered == 1,
            "sorter retains Common or any case-insensitive JLPT tag, excludes child decks, outside siblings and filtered cards");
        check(sorter.Cards.All(p => p.Value.Queue == beforeCards[p.Key].Queue) && !sorter.Actions.Contains("addTags") && !sorter.Actions.Contains("notesModTime"),
            "sorting preserves suspension, never tags and never consults dictionary matching");
        var writes = sorter.Writes; var sortAgain = await Sort(sorter);
        check(sortAgain.Error is null && sorter.Writes == writes && sortAgain.Rows.All(r => r.Status == "Kept"), "repeated sorting leaves already moved cards alone");

        var tagger = new MockAnki(); var store = Store(); var tagged = await Tags(tagger, store);
        check(tagged.Error is null && tagger.Notes[3].Tags.ToHashSet().SetEquals(["leech", "Common", "N5", "N4"])
            && tagger.Notes[10].Tags.Contains("Common") && tagger.Notes[14].Tags.Contains("N5"),
            "tagger applies all source Common/JLPT memberships including greetings, study-excluded and nested-tag-only notes");
        check(!tagger.NoteReads.Contains(1) && !tagger.NoteReads.Contains(2) && !tagger.NoteReads.Contains(7)
            && tagged.Rows.Any(r => r.NoteId == 8 && r.Status == "Not mapped") && tagged.Rows.Any(r => r.NoteId == 5 && r.Status == "Needs review"),
            "tagger skips already classified and unrelated notes before fetching fields and reports ignored types and ambiguity");
        check(tagger.Notes[5].Tags.Count == 0 && tagger.Notes[4].Tags.Count == 0 && tagger.Notes[6].Tags.Count == 0,
            "unresolved candidates, noncommon words and unconfirmed grammar do not receive invented tags");
        tagger.NoteReads.Clear(); writes = tagger.Writes;
        var repeated = await Tags(tagger, new LocalStore(store.Root));
        check(repeated.Remembered == 4 && repeated.Rows.Count == 0 && tagger.NoteReads.Count == 0 && tagger.Writes == writes,
            "persistent unchanged checks skip fields and matching on later runs, including ambiguous and nonclassifiable notes");
        var boundaryStates = store.LoadCoverageDecisions<TagCheckState>(source.CollectionKey, "classification-checks");
        boundaryStates = boundaryStates.Select(s => s.NoteId == 4 ? s with { CheckedAt = DateTimeOffset.FromUnixTimeSeconds(s.Modified + 1) } : s).ToList();
        store.SaveCoverageDecisions(source.CollectionKey, "classification-checks", boundaryStates);
        var boundary = await Tags(tagger, store);
        check(boundary.Rows.Single().NoteId == 4 && boundary.Remembered == 3, "checks near second-precision modification boundaries are reread rather than incorrectly trusted");
        tagger.Notes[20] = new(20, "Japanese", new() { ["Front"] = "食べる[たべる]", ["English"] = "eat" }, []);
        tagger.Cards[20] = new(20, 20, SuspendedPriority.DestinationDeck, -1); tagger.Stamps[20] = 10;
        var added = await Tags(tagger, store);
        check(added.Rows.Single().NoteId == 20 && tagger.Notes[20].Tags.Contains("N5"), "a live manual addition absent from the imported cache is tagged even in Low Priority");
        tagger.Stamps[4]++; tagger.Notes[4].Fields["Front"] = "食べる[たべる]"; tagger.Notes[4].Fields["English"] = "eat";
        var changed = await Tags(tagger, store);
        check(changed.Rows.Single().NoteId == 4 && tagger.Notes[4].Tags.Contains("N5"), "an edited unclassified note is matched and tagged next run");
        var grammar = new NoteRecord(6, "descriptive label", "", "", "Grammar", "Grammar", "descriptive label");
        var linked = await Tags(tagger, store, [new(6, VocabularyMatcher.Fingerprint(grammar), "1")]);
        check(linked.Rows.Single().NoteId == 6 && tagger.Notes[6].Tags.Contains("Common"), "a new saved grammar link invalidates only that note's remembered check");
        var newReference = reference with { Metadata = reference.Metadata with { DictionaryVersion = "changed" } };
        var revised = await Tags(tagger, store, chosenMatcher: new VocabularyMatcher(newReference));
        check(revised.Remembered == 0 && revised.Rows.Count == 2, "reference changes invalidate remembered unclassified checks while trusted tags remain skipped");
        settings.Mappings[2].Category = "Vocabulary"; source.Signature = settings.Signature;
        var remapped = await Tags(tagger, store);
        check(remapped.Remembered == 0 && remapped.Rows.Any(r => r.NoteId == 8 && r.Status == "Needs review"), "changed field/type mappings invalidate prior unmapped checks");
        settings.Mappings[2].Category = "Ignored"; source.Signature = settings.Signature;
        var complete = new MockAnki();
        foreach (var id in complete.Notes.Keys.Where(id => id is not (1 or 2 or 7)).ToArray()) complete.Notes.Remove(id);
        var noCandidates = await Tags(complete, Store());
        check(noCandidates.Candidates == 0 && complete.Actions.All(a => a is "version" or "getActiveProfile" or "findNotes"), "a fully classified collection performs only the scoped search and profile checks");

        foreach (var mode in new[] { "wrong profile", "synthetic", "stale settings", "duplicate notes" })
        {
            var mock = new MockAnki { DuplicateNotes = mode == "duplicate notes", Profile = mode == "wrong profile" ? "Other" : "MaintenanceFixture" };
            source.IsSynthetic = mode == "synthetic"; source.Signature = mode == "stale settings" ? "old" : settings.Signature;
            var rejected = false;
            try { await Tags(mock, Store()); } catch (Exception e) when (e is InvalidOperationException or InvalidDataException) { rejected = true; }
            check(rejected && mock.Writes == 0, "tag maintenance rejects " + mode + " before writes");
        }
        source.IsSynthetic = false; source.Signature = settings.Signature;
        foreach (var mode in new[] { "lost response", "no-op", "read-back failure", "switched profile", "edited fields" })
        {
            var mock = new MockAnki { LoseResponse = mode == "lost response", NoOp = mode == "no-op", FailReadBack = mode == "read-back failure",
                SwitchAfterWrite = mode == "switched profile", EditAtSecondRead = mode == "edited fields" ? 3 : 0 };
            var stopped = await Tags(mock, Store());
            check(stopped.Error is not null && mock.Writes == (mode == "edited fields" ? 0 : 1), "tag maintenance stops without retry after " + mode);
            if (mode == "lost response") check(stopped.Rows.Any(r => r.Status == "Tagged"), "lost tag acknowledgement still reads back successful additions");
            if (mode is "read-back failure" or "switched profile" or "no-op") check(stopped.Rows.Any(r => r.Status == "Unverified"), "uncertain tag writes remain visible after " + mode);
        }
        var concurrent = new MockAnki { ClassifyAtSecondRead = 3 }; var concurrentResult = await Tags(concurrent, Store());
        check(concurrentResult.Error is null && concurrentResult.Rows.Single(r => r.NoteId == 3).Status == "Already classified" && !concurrent.Notes[3].Tags.Contains("Common"),
            "a classification added during the run becomes trusted before the write");
        var failedStore = new MockAnki(); var persistenceFailure = await Tags(failedStore, Store(), save: _ => throw new IOException("Synthetic disk failure"));
        check(persistenceFailure.Error is not null && failedStore.Writes == 0, "a failed check-state save stops before tag writes");
        foreach (var mode in new[] { "lost response", "no-op", "read-back failure", "changed schedule", "moved candidate", "new classification" })
        {
            var mock = new MockAnki { LoseResponse = mode == "lost response", NoOp = mode == "no-op", FailReadBack = mode == "read-back failure",
                ChangeSchedule = mode == "changed schedule", MoveBeforeWrite = mode == "moved candidate" ? 3 : 0,
                ClassifyAtSecondRead = mode == "new classification" ? 3 : 0 };
            var stopped = await Sort(mock);
            check(stopped.Error is not null && mock.Writes == (mode is "moved candidate" or "new classification" ? 0 : 1), "sorter stops without retries after " + mode);
            if (mode == "lost response") check(stopped.Rows.Count(r => r.Status == "Moved") == 4, "lost move acknowledgement verifies actual destination and retained scheduling");
        }
        var legacy = await Sort(new MockAnki { LegacyCardsInfo = true });
        check(legacy.Error is null && legacy.Rows.Count(r => r.Status == "Moved") == 4, "sorter supports ordinary cardsInfo on older AnkiConnect versions");
        var many = new MockAnki { FailWriteAt = 2 };
        foreach (var id in Enumerable.Range(1000, 205).Select(i => (long)i)) { many.Cards.Add(id, new(id, 4, SuspendedPriority.SourceDeck, -1)); }
        var partial = await Sort(many);
        check(partial.Error is not null && many.Writes == 2 && partial.Rows.Count(r => r.Status == "Moved") == 200
            && partial.Rows.Any(r => r.Status == "Still in Suspended"), "later batch failure retains earlier verified moves and reports remaining cards");
    }
}
