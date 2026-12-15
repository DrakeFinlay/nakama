using System.Net;
using System.Text;
using System.Text.Json;
using AnkiStats.Core;

internal static class CommonTagChecks
{
    public static void Run(Action<bool, string> check) => RunAsync(check).GetAwaiter().GetResult();

    private static async Task RunAsync(Action<bool, string> check)
    {
        var entries = new List<DictionaryEntry>
        {
            new("1", ["熱い"], [new("あつい", ["*"])], "hot", true, [], StudyExclusion: "usually kana / greeting / mimetic"),
            new("2", ["厚い"], [new("あつい", ["*"])], "thick", false, ["N5", "Common"]),
            new("3", [], [new("ありがとう", ["*"])], "thanks", true, [], StudyExclusion: "interjection"),
            new("4", [], [new("きらきら", ["*"])], "glitter", true, [], StudyExclusion: "onomatopoeia")
        };
        check(CommonTags.ForEntries(entries.Take(1)).SequenceEqual(["Common"]), "Common source flag ignores study eligibility and requires no JLPT level");
        check(CommonTags.ForEntries(entries.Skip(1).Take(1)).Count == 0, "a Common level label cannot replace the source Common flag");
        check(CommonTags.ForEntries(entries).SequenceEqual(["Common"]), "several common entries yield one note tag");
        var reference = new CoverageReference(new("synthetic", "", "synthetic", 0, ""), entries);
        var source = new ImportedCollection
        {
            Notes = [new(1, "熱い[あつい]", "", "hot", "Vocabulary", "Japanese"),
                new(2, "あつい", "", "", "Vocabulary", "Japanese"), new(3, "厚い", "あつい", "thick", "Vocabulary", "Japanese"),
                new(4, "ありがとう", "", "thanks", "Vocabulary", "Japanese"), new(5, "きらきら", "", "glitter", "Vocabulary", "Japanese"),
                new(6, "熱い", "あつい", "hot", "Vocabulary", "Japanese"), new(7, "descriptive label", "", "", "Grammar", "Japanese")],
            Cards = [new(11, 1, "日本語::Suspended::Nested", -1, 2, 0), new(12, 1, "日本語", 2, 2, 0),
                new(21, 2, "日本語", 0, 0, 0), new(31, 3, "日本語", -2, 2, 0),
                new(41, 4, "日本語::New", 0, 0, 0), new(51, 5, "日本語::Learning", 1, 1, 0),
                new(61, 6, "Other", 2, 2, 0), new(71, 7, "日本語", -3, 2, 0)]
        };
        source = MappingReview.JapaneseSource(source);
        var matcher = new VocabularyMatcher(reference);
        var plan = CommonTagMaintenance.Assignments(matcher.Analyze(source));
        check(plan.Select(a => a.NoteId).Order().SequenceEqual([1L, 4L, 5L]),
            "Common plan includes suspended descendants, greetings and mimetics, deduplicates siblings and skips ambiguous, noncommon and unrelated-deck notes");
        var links = new List<MatchDecision> { new(2, VocabularyMatcher.Fingerprint(source.Notes.Single(n => n.Id == 2)), "1"),
            new(7, VocabularyMatcher.Fingerprint(source.Notes.Single(n => n.Id == 7)), "1") };
        var linked = CommonTagMaintenance.Assignments(matcher.Analyze(source, links));
        check(linked.Any(a => a.NoteId == 2) && linked.Any(a => a.NoteId == 7), "confirmed saved links include manually approved grammar");
        var excluded = matcher.Analyze(source, [new(1, VocabularyMatcher.Fingerprint(source.Notes.Single(n => n.Id == 1)), null, Exclude: true)]);
        check(CommonTagMaintenance.Assignments(excluded).All(a => a.NoteId != 1), "explicit mapping exclusions remain authoritative");

        var mock = new MockAnki(); using var client = new AnkiConnectClient(handler: mock);
        var original = new LiveAnkiNote(1, "Japanese", new() { ["Front"] = "熱い[あつい]", ["English"] = "hot" }, ["leech", "N5", "personal"]);
        mock.Note = original;
        await CommonTagMaintenance.AddVerified(client, "Synthetic", "Common", [original]);
        check(mock.Note.Tags.ToHashSet().SetEquals(["leech", "N5", "personal", "Common"]), "Common write retains every unrelated tag");
        var writes = mock.Writes;
        async Task Rejected<T>(Func<Task> action, string message) where T : Exception
        {
            var rejected = false;
            try { await action(); } catch (T) { rejected = true; }
            check(rejected && mock.Writes == writes, message);
        }
        mock.Profile = "Other";
        await Rejected<InvalidOperationException>(() => CommonTagMaintenance.AddVerified(client, "Synthetic", "Common", [original]), "wrong profile blocks Common writes");
        mock.Profile = "Synthetic"; mock.Member = false;
        await Rejected<InvalidOperationException>(() => CommonTagMaintenance.AddVerified(client, "Synthetic", "Common", [original]), "a note outside 日本語 blocks writes");
        mock.Member = true;
        await Rejected<InvalidOperationException>(() => CommonTagMaintenance.AddVerified(client, "Synthetic", "Common", [original with { Fields = new() { ["Front"] = "changed" } }]), "changed fields block writes");
        await Rejected<ArgumentException>(() => CommonTagMaintenance.AddVerified(client, "Synthetic", "Other", [original]), "the maintenance command can add only Common");
        mock.Note = original with { Tags = ["leech"] }; mock.NoOp = true;
        var noOpRejected = false;
        try { await CommonTagMaintenance.AddVerified(client, "Synthetic", "Common", [mock.Note]); } catch (IOException) { noOpRejected = true; }
        check(noOpRejected, "a no-op write fails Common read-back verification");
        mock.NoOp = false; mock.LoseAcknowledgement = true; writes = mock.Writes;
        try { await CommonTagMaintenance.AddVerified(client, "Synthetic", "Common", [mock.Note]); } catch (IOException) { }
        check(mock.Writes == writes + 1 && mock.Note.Tags.Contains("Common"), "a lost Common acknowledgement is never retried automatically");
    }

    private sealed class MockAnki : HttpMessageHandler
    {
        public string Profile = "Synthetic";
        public bool Member = true, NoOp, LoseAcknowledgement;
        public int Writes;
        public LiveAnkiNote Note = new(1, "Japanese", [], []);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var root = body.RootElement;
            var action = root.GetProperty("action").GetString();
            object? result = action switch
            {
                "getActiveProfile" => Profile,
                "findNotes" => root.GetProperty("params").GetProperty("query").GetString() == "deck:\"日本語\"" && Member ? new[] { Note.Id } : [],
                "notesInfo" => new[] { new { noteId = Note.Id, modelName = Note.Model, tags = Note.Tags,
                    fields = Note.Fields.ToDictionary(p => p.Key, p => new { value = p.Value }) } },
                "addTags" => Add(root.GetProperty("params")),
                _ => throw new Exception("Unexpected tagging action: " + action)
            };
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { result, error = (string?)null }), Encoding.UTF8, "application/json") };
        }

        private object? Add(JsonElement parameters)
        {
            Writes++;
            if (!NoOp && !Note.Tags.Contains(parameters.GetProperty("tags").GetString()!)) Note.Tags.Add(parameters.GetProperty("tags").GetString()!);
            if (LoseAcknowledgement) { LoseAcknowledgement = false; throw new HttpRequestException("Synthetic lost acknowledgement"); }
            return null;
        }
    }
}
