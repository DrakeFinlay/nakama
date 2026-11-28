using System.IO.Compression;
using System.Text.Json;
using AnkiStats.Core;
using Microsoft.Data.Sqlite;

// Explicit maintenance command. Private receipts and previews must use an ignored directory.
internal static class VocabularyConsolidationAudit
{
    public static async Task Run(string referenceRoot, string dataRoot, string output, bool apply)
    {
        Directory.CreateDirectory(output);
        Settings settings;
        ImportedCollection imported;
        List<MatchDecision> matches;
        List<CreationAttempt> journal;
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(dataRoot, "analysis.sqlite"), Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
        {
            db.Open(); using var command = db.CreateCommand();
            command.CommandText = "SELECT payload FROM settings WHERE id=1";
            settings = JsonSerializer.Deserialize<Settings>((string)command.ExecuteScalar()!)!;
            command.CommandText = "SELECT payload FROM cache WHERE id=1";
            using var gzip = new GZipStream(new MemoryStream((byte[])command.ExecuteScalar()!), CompressionMode.Decompress);
            imported = JsonSerializer.Deserialize<ImportedCollection>(gzip)!;
            List<T> Decisions<T>(string kind)
            {
                command.CommandText = "SELECT payload FROM coverage_decisions WHERE collection=$collection AND kind=$kind";
                command.Parameters.Clear(); command.Parameters.AddWithValue("$collection", settings.CollectionKey); command.Parameters.AddWithValue("$kind", kind);
                return command.ExecuteScalar() is string json ? JsonSerializer.Deserialize<List<T>>(json)! : [];
            }
            matches = Decisions<MatchDecision>("matches"); journal = Decisions<CreationAttempt>("creation");
        }
        if (imported.IsSynthetic || imported.CollectionKey != settings.CollectionKey || imported.Signature != settings.Signature)
            throw new InvalidOperationException("Use a successfully refreshed real collection with current settings.");
        var reference = new CoverageReferenceStore(referenceRoot).Load() ?? throw new InvalidOperationException("Install the reference first.");
        if (reference.Metadata.SenseVersion < 1) throw new InvalidOperationException("Rebuild the pinned reference with reading-specific senses first.");
        var matcher = new VocabularyMatcher(reference);
        var coverage = matcher.Analyze(DeckProfiles.Select(imported, settings.Profiles.Find(p => p.Id == settings.ActiveProfileId) ?? new() { DeckRules = settings.DeckRules }), matches);
        using var client = new AnkiConnectClient();
        var plan = await NoteCreation.PrepareConsolidation(client, coverage, imported, settings, journal, matches);
        var file = Path.Combine(output, apply ? "applied-plan.json" : "preview.json");
        File.WriteAllText(file, JsonSerializer.Serialize(plan, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Existing notes requiring expansion: {plan.Notes.Count:N0}; dictionary identities: {plan.Notes.SelectMany(n => n.EntryIds).Distinct().Count():N0}.");
        Console.WriteLine($"Existing duplicate written words left unchanged: {plan.DuplicateWords!.Count:N0}.");
        foreach (var duplicate in plan.DuplicateWords) Console.WriteLine("Duplicate: " + duplicate);
        var example = plan.Notes.FirstOrDefault(n => n.Word == "角");
        Console.WriteLine("角: " + (example is null ? "no expansion needed or no safe target" : example.Front));
        Console.WriteLine("Private field preview/receipts: " + Path.GetFullPath(file));
        if (!apply) return;
        var store = new LocalStore(dataRoot);
        // Persist the exact guarded raw-field receipts before any Anki write.
        store.SaveCoverageDecisions(imported.CollectionKey, "consolidation-preview", plan.Notes.Where(n => n.Update is not null).Select(n => n.Update!).ToList());
        var result = await NoteCreation.Create(client, plan, coverage, imported, settings, journal,
            attempts => store.SaveCoverageDecisions(imported.CollectionKey, "creation", attempts));
        matches = NoteCreation.GeneratedMatches(matches, journal);
        store.SaveCoverageDecisions(imported.CollectionKey, "matches", matches);
        File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Updated {result.Added.Count(a => a.Updated):N0} existing notes; created {result.Added.Count(a => !a.Updated):N0}; skipped {result.Skipped:N0}.");
        if (result.Error is not null) throw new IOException(result.Error);
        new CoverageReferenceStore(Path.Combine(dataRoot, "reference")).Save(reference);
        Console.WriteLine("Refreshing the app cache and dictionary coverage…");
        var refreshed = await new CollectionReader(store.TemporaryRoot, () => new AnkiConnectClient()).Import(settings);
        store.SaveCache(refreshed);
        var selected = DeckProfiles.Select(refreshed, settings.Profiles.Find(p => p.Id == settings.ActiveProfileId) ?? new() { DeckRules = settings.DeckRules });
        var after = matcher.Analyze(selected, matches);
        foreach (var count in after.Counts.Where(c => c.List is "All entries" or "Common" or "N5" or "N4" or "N3" or "N2" or "N1"))
            Console.WriteLine($"{count.List}: {count.DatabaseDisplay} in database");
        var remaining = await NoteCreation.PrepareConsolidation(client, after, refreshed, settings, journal, matches);
        Console.WriteLine($"Remaining safe expansions: {remaining.Notes.Count:N0}; existing cards and review history were retained.");
        if (remaining.Notes.Count != 0) throw new InvalidOperationException("Some expansions remain; inspect the private receipts before rerunning.");
    }
}
