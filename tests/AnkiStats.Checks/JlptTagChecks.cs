using AnkiStats.Core;

internal static class JlptTagChecks
{
    public static void Run(Action<bool, string> check) => RunAsync(check).GetAwaiter().GetResult();
    private static async Task RunAsync(Action<bool, string> check)
    {
        var entries = new List<DictionaryEntry>
        {
            new("1", ["熱い"], [new("あつい", ["*"])], "hot", true, ["N5"], StudyExclusion: "synthetic exclusion"),
            new("2", ["厚い"], [new("あつい", ["*"])], "thick", true, ["N4", "N5", "Common"])
        };
        check(JlptTags.ForEntries(entries).SequenceEqual(["N5", "N4"]), "JLPT tags are unique ordered actual memberships even for study-excluded entries");
        var reference = new CoverageReference(new("test", "", "test", 0, ""), entries);
        var source = new ImportedCollection { Notes = [new(1, "熱い[あつい]", "", "hot", "Vocabulary", "Japanese"),
            new(2, "あつい", "", "", "Vocabulary", "Japanese"), new(3, "未確定", "", "", "Vocabulary", "Japanese")],
            Cards = [new(11, 1, "日本語::Suspended", -1, 2, 0), new(12, 2, "日本語", 0, 0, 0), new(13, 3, "日本語", 0, 0, 0)] };
        var coverage = new VocabularyMatcher(reference).Analyze(source);
        var plan = JlptTagMaintenance.Assignments(coverage);
        check(plan.Count == 1 && plan[0].NoteId == 1 && plan[0].Tags.SequenceEqual(["N5"]),
            "backfill includes confirmed suspended notes and excludes ambiguous candidates and unlinked notes");
        var linked = new VocabularyMatcher(reference).Analyze(source, [new(2, VocabularyMatcher.Fingerprint(source.Notes[1]), "2")]);
        check(JlptTagMaintenance.Assignments(linked).Single(a => a.NoteId == 2).Tags.SequenceEqual(["N5", "N4"]),
            "saved manual Nakama links retain every linked level");
        var mock = new NoteCreationChecks.MockAnki(); using var client = new AnkiConnectClient(handler: mock);
        var original = new LiveAnkiNote(1, "Japanese", new() { ["Front"] = "熱い[あつい]", ["English"] = "hot" }, ["leech", "Yojijukugo", "ankistats::generated"]);
        mock.Notes.Add(original);
        await JlptTagMaintenance.AddVerified(client, "Synthetic", "N5", [original]);
        check(mock.Notes[0].Tags.ToHashSet().SetEquals(["leech", "Yojijukugo", "ankistats::generated", "N5"]), "backfill adds its tag and retains unrelated tags");
        mock.Profile = "Other";
        var writes = mock.Actions.Count(a => a == "addTags");
        try { await JlptTagMaintenance.AddVerified(client, "Synthetic", "N4", [original]); throw new Exception("Expected profile rejection"); }
        catch (InvalidOperationException) { }
        check(mock.Actions.Count(a => a == "addTags") == writes, "wrong profile is rejected before tag writes");
        mock.Profile = "Synthetic";
        try { await JlptTagMaintenance.AddVerified(client, "Synthetic", "N4", [original with { Fields = new() { ["Front"] = "changed" } }]); throw new Exception("Expected stale fields rejection"); }
        catch (InvalidOperationException) { }
        check(mock.Actions.Count(a => a == "addTags") == writes, "changed note fields are rejected before tag writes");
        mock.NoOpUpdate = true;
        var noOpRejected = false;
        try { await JlptTagMaintenance.AddVerified(client, "Synthetic", "N4", [original]); }
        catch (IOException) { noOpRejected = true; }
        check(noOpRejected, "no-op tag response fails read-back verification");
        mock.NoOpUpdate = false; mock.LoseNextWrite = true;
        writes = mock.Actions.Count(a => a == "addTags");
        try { await JlptTagMaintenance.AddVerified(client, "Synthetic", "N4", [original]); }
        catch (IOException) { }
        check(mock.Actions.Count(a => a == "addTags") == writes + 1 && mock.Notes[0].Tags.Contains("N4"), "lost tag acknowledgement is never blindly retried");
    }
}
