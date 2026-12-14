using System.Net;
using System.Text;
using System.Text.Json;
using AnkiStats.Core;

internal static class UnusedKanjiChecks
{
    private sealed record TestNote(long Id, string Model, string? Front, string Sentence = "");
    private sealed record TestCard(long Id, long Note, string Deck, int Queue);
    private sealed class MockAnki : HttpMessageHandler
    {
        public string Profile = "KanjiFixture";
        public int Writes, Searches, FailWriteAt;
        public bool LoseResponse, NoOp, FailVerification, MoveKanji, RemoveVocabulary, DuplicateResponse, ChangeFront, SwitchProfile, MissingDeck, LegacyCardsInfo;
        public Dictionary<long, TestNote> Notes = new()
        {
            [1] = new(1, "Kanji", "<b>食</b>"), [2] = new(2, "Kanji", "語[ご]"), [3] = new(3, "Kanji", "山"),
            [4] = new(4, "Kanji", "日"), [5] = new(5, "Kanji", "漢字"), [6] = new(6, "Kanji", "猫"),
            [7] = new(7, "Kanji", "犬"), [8] = new(8, "Kanji", "魚"), [9] = new(9, "Kanji", "海"),
            [10] = new(10, "Kanji", "火"), [11] = new(11, "Kanji", "水"),
            [101] = new(101, "Words", "<b>食</b>べる[たべる]", "山へ行く"),
            [102] = new(102, "Words", "日本語[にほんご]"), [103] = new(103, "Grammar", "犬"),
            [104] = new(104, "Words", "猫"), [105] = new(105, "Words", "魚"),
            [106] = new(106, "Words", "<img src='海.png'><span title='火'>水</span>")
        };
        public Dictionary<long, TestCard> Cards = new()
        {
            [1] = new(1, 1, UnusedKanji.SourceDeck, -1), [12] = new(12, 1, UnusedKanji.SourceDeck, -1),
            [2] = new(2, 2, UnusedKanji.SourceDeck, -1), [3] = new(3, 3, UnusedKanji.SourceDeck, -1),
            [4] = new(4, 4, UnusedKanji.SourceDeck, 0), [5] = new(5, 5, UnusedKanji.SourceDeck, -1),
            [6] = new(6, 6, UnusedKanji.SourceDeck, -1), [7] = new(7, 7, UnusedKanji.SourceDeck, -1),
            [8] = new(8, 8, UnusedKanji.SourceDeck + "::Child", -1),
            [13] = new(13, 8, "Filtered", -1),
            [9] = new(9, 9, UnusedKanji.SourceDeck, -1), [10] = new(10, 10, UnusedKanji.SourceDeck, -1),
            [11] = new(11, 11, UnusedKanji.SourceDeck, -1),
            [101] = new(101, 101, "日本語", -1), [102] = new(102, 102, "日本語::勉強してる::New", 0),
            [103] = new(103, 103, "日本語::文法", 2), [104] = new(104, 104, "日本語Other", 2),
            [105] = new(105, 105, "日本語::Suspended", -1), [106] = new(106, 106, "日本語::永遠", 2)
        };
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var action = doc.RootElement.GetProperty("action").GetString();
            var args = doc.RootElement.GetProperty("params");
            long[] Ids(string name) => args.GetProperty(name).EnumerateArray().Select(v => v.GetInt64()).ToArray();
            object? result;
            switch (action)
            {
                case "version": result = 6; break;
                case "getActiveProfile": result = SwitchProfile && Searches > 1 ? "Other" : Profile; break;
                case "deckNamesAndIds": result = MissingDeck ? new Dictionary<string, long> { ["日本語"] = 2 }
                    : new Dictionary<string, long> { [UnusedKanji.SourceDeck] = 1, ["日本語"] = 2 }; break;
                case "modelNamesAndIds": result = new Dictionary<string, long> { ["Words"] = 7, ["Kanji"] = 8, ["Grammar"] = 9 }; break;
                case "findCards":
                    var query = args.GetProperty("query").GetString();
                    if (query == "did:1") result = Cards.Values.Where(c => c.Deck == UnusedKanji.SourceDeck || c.Id == 13).Select(c => c.Id).ToArray();
                    else if (query == "deck:\"日本語\"")
                    {
                        Searches++;
                        result = Cards.Values.Where(c => SentenceAnalysis.IncludesDeck(c.Deck) && (!RemoveVocabulary || Searches == 1 || c.Note is not (101 or 102 or 106))).Select(c => c.Id).ToArray();
                    }
                    else throw new Exception("Unexpected scope: " + query);
                    break;
                case "cardsInfo":
                    if (LegacyCardsInfo && args.TryGetProperty("fields", out _)) throw new InvalidOperationException("AnkiConnect: cardsInfo() got an unexpected keyword argument 'fields'");
                    if (Writes > 0 && FailVerification) throw new HttpRequestException("Synthetic read-back failure");
                    var ids = Ids("cards");
                    if (MoveKanji && ids.Contains(1L) && Searches > 0 && ids.Length == 4) Cards[1] = Cards[1] with { Deck = "Other" };
                    var rows = ids.Reverse().Select(id => new { cardId = id, note = Cards[id].Note, deckName = Cards[id].Deck, queue = Cards[id].Queue }).ToArray();
                    result = DuplicateResponse ? rows.Concat(rows.Take(1)).ToArray() : rows; break;
                case "notesInfo":
                    if (ChangeFront && Searches > 1) Notes[101] = Notes[101] with { Front = "changed" };
                    result = Ids("notes").Reverse().Select(id => new { noteId = id, modelName = Notes[id].Model,
                        fields = Notes[id].Front is null ? new Dictionary<string, object> { ["Sentence"] = new { value = Notes[id].Sentence } }
                            : new Dictionary<string, object> { ["Front"] = new { value = Notes[id].Front }, ["Sentence"] = new { value = Notes[id].Sentence } } }).ToArray(); break;
                case "unsuspend":
                    Writes++;
                    if (Writes == FailWriteAt) throw new HttpRequestException("Synthetic batch failure");
                    foreach (var id in Ids("cards"))
                    {
                        if (Cards[id].Deck != UnusedKanji.SourceDeck || Cards[id].Queue != -1) throw new Exception("Unsafe unsuspend");
                        if (!NoOp) Cards[id] = Cards[id] with { Queue = 0 };
                    }
                    if (LoseResponse) throw new HttpRequestException("Synthetic lost acknowledgement");
                    result = !NoOp; break;
                default: throw new Exception("Unexpected Anki action: " + action);
            }
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { result, error = (string?)null }), Encoding.UTF8, "application/json") };
        }
    }
    public static void Run(Action<bool, string> check, string sandbox) => RunAsync(check, sandbox).GetAwaiter().GetResult();
    private static async Task RunAsync(Action<bool, string> check, string sandbox)
    {
        var settings = new Settings { ProfileFolder = Path.Combine(sandbox, "KanjiFixture"), DeckRules = [new("日本語::永遠", true)],
            Mappings = [new() { NoteTypeId = 7, Category = "Vocabulary" }, new() { NoteTypeId = 8, Category = "Kanji" }] };
        var source = new ImportedCollection { CollectionKey = settings.CollectionKey, Signature = settings.Signature, SourceProfileFolder = settings.ProfileFolder,
            Metadata = new(18, [], [new(7, "Words", ["Front", "Sentence"]), new(8, "Kanji", ["Front"])]) };
        async Task<UnusedKanjiResult> Run(MockAnki mock) { using var client = new AnkiConnectClient(handler: mock); return await UnusedKanji.Run(client, source, settings); }
        var normal = new MockAnki(); var result = await Run(normal);
        check(normal.Writes == 1 && result.Error is null && result.Rows.Count(r => r.Status == "Unsuspended") == 4,
            "unused kanji unsuspends only matching suspended cards, including sibling cards");
        check(result.VocabularyNotes == 4 && result.Rows.Any(r => r.Kanji == "語" && r.Status == "Unsuspended") && result.Rows.Any(r => r.Kanji == "日" && r.Status == "Already active"),
            "Front matching includes root, descendant, new and suspended vocabulary independently of active deck selection");
        check(result.UnusedNotes == 5 && normal.Cards[3].Queue == -1 && normal.Cards[6].Queue == -1 && normal.Cards[7].Queue == -1 && normal.Cards[9].Queue == -1 && normal.Cards[10].Queue == -1,
            "sentences, grammar, similarly named outside decks, HTML attributes and media names do not count as kanji usage");
        check(normal.Cards[8].Queue == -1 && normal.Cards[13].Queue == -1 && result.Rows.All(r => r.CardId is not (8 or 13)) && result.Rows.Single(r => r.CardId == 5).Status == "Invalid Front",
            "only the exact Unused deck is changed and malformed multi-kanji Fronts are reported without writes");
        check(result.ChangedSearch.Contains("cid:12") && !result.ChangedSearch.Contains("cid:4") && result.Rows.First(r => r.Kanji == "食").Examples.Contains("nid:101"),
            "summary supplies exact changed-card searches and vocabulary evidence");
        var again = await Run(normal);
        check(again.Rows.All(r => r.Status != "Unsuspended") && normal.Writes == 1, "repeating the check makes no additional changes");
        check(UnusedKanji.Character("<ruby>𠮷<rt>よし</rt></ruby>") == "𠮷" && UnusedKanji.Character("葛\uFE00") == "葛"
            && UnusedKanji.FrontKanji("<img src='山'>食[sound:猫.mp3]").SetEquals(["食"]), "kanji extraction handles supplementary characters, ruby, variation selectors and inert markup");
        foreach (var mode in new[] { "wrong profile", "missing deck", "missing Front", "duplicate data", "synthetic", "stale settings" })
        {
            var mock = new MockAnki();
            if (mode == "wrong profile") mock.Profile = "Other";
            if (mode == "missing deck") mock.MissingDeck = true;
            if (mode == "missing Front") mock.Notes[101] = mock.Notes[101] with { Front = null };
            if (mode == "duplicate data") mock.DuplicateResponse = true;
            source.IsSynthetic = mode == "synthetic";
            source.Signature = mode == "stale settings" ? "old" : settings.Signature;
            var failed = false;
            try { await Run(mock); } catch (Exception e) when (e is InvalidOperationException or InvalidDataException) { failed = true; }
            check(failed && mock.Writes == 0, "unused kanji rejects " + mode + " before writes");
        }
        source.IsSynthetic = false; source.Signature = settings.Signature;
        foreach (var mode in new[] { "moved kanji", "removed vocabulary", "edited vocabulary", "switched profile" })
        {
            var mock = new MockAnki { MoveKanji = mode == "moved kanji", RemoveVocabulary = mode == "removed vocabulary", ChangeFront = mode == "edited vocabulary", SwitchProfile = mode == "switched profile" };
            var stopped = await Run(mock);
            check(stopped.Error is not null && mock.Writes == 0 && stopped.Rows.Any(r => r.Status == "Not attempted"), "unused kanji stops before writing after " + mode);
        }
        var lost = new MockAnki { LoseResponse = true }; var recovered = await Run(lost);
        check(lost.Writes == 1 && recovered.Rows.Count(r => r.Status == "Unsuspended") == 4 && recovered.Error is not null,
            "lost unsuspend acknowledgement is read back and never automatically retried");
        var unverified = new MockAnki { FailVerification = true }; var uncertain = await Run(unverified);
        check(unverified.Writes == 1 && uncertain.Rows.Count(r => r.Status == "Unverified") == 4 && uncertain.ChangedSearch == "",
            "failed read-back keeps uncertain cards visible without claiming success");
        var noOp = new MockAnki { NoOp = true }; var unchanged = await Run(noOp);
        check(noOp.Writes == 1 && unchanged.Rows.Count(r => r.Status == "Still suspended") == 4 && unchanged.Error is not null,
            "no-op unsuspend responses are reported as still suspended");
        var legacy = await Run(new MockAnki { LegacyCardsInfo = true });
        check(legacy.Error is null && legacy.Rows.Count(r => r.Status == "Unsuspended") == 4,
            "older AnkiConnect versions use the standard cardsInfo response without executing card HTML");
        var partial = new MockAnki { FailWriteAt = 2 };
        for (var i = 1000; i < 1401; i++)
        {
            partial.Notes[i] = new(i, "Kanji", "食");
            partial.Cards[i] = new(i, i, UnusedKanji.SourceDeck, -1);
        }
        // Keep source card IDs separate from vocabulary IDs; queries model exact deck membership.
        var partialResult = await Run(partial);
        check(partial.Writes == 2 && partialResult.Rows.Count(r => r.Status == "Unsuspended") == 200
            && partialResult.Rows.Count(r => r.Status == "Still suspended") == 200
            && partialResult.Rows.Count(r => r.Status == "Not attempted") == 5 && partialResult.Error is not null,
            "a later failed batch preserves earlier successful unsuspensions and reports remaining suspended cards");
    }
}
