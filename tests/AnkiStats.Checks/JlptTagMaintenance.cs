using System.IO.Compression;
using System.Text.Json;
using AnkiStats.Core;
using Microsoft.Data.Sqlite;

// Explicit, additive maintenance. Uses established cached links; never matches new live notes.
internal static class JlptTagMaintenance
{
    private const string Scope = "deck:\"日本語\"";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    internal sealed record Assignment(long NoteId, string Expression, List<string> EntryIds, List<string> Tags);

    internal static List<Assignment> Assignments(CoverageAnalysis coverage)
    {
        var entries = coverage.Reference.Entries.ToDictionary(e => e.Id);
        return coverage.Matches.Where(m => m.EntryIds.Count > 0)
            .Select(m => new Assignment(m.NoteId, m.Expression, m.EntryIds, JlptTags.ForEntries(m.EntryIds.Select(id => entries[id]))))
            .Where(a => a.Tags.Count > 0).ToList();
    }

    private static async Task<Dictionary<long, LiveAnkiNote>> Read(AnkiConnectClient client, IEnumerable<long> ids)
    {
        var result = new Dictionary<long, LiveAnkiNote>();
        foreach (var batch in ids.Chunk(500))
        {
            var info = await client.Call<JsonElement[]>("notesInfo", new { notes = batch });
            var remaining = batch.ToHashSet();
            foreach (var item in info)
            {
                if (!item.TryGetProperty("noteId", out var id) || !remaining.Remove(id.GetInt64()))
                    throw new InvalidOperationException("A note was removed or changed during JLPT tagging.");
                var fields = item.GetProperty("fields").EnumerateObject().ToDictionary(f => f.Name, f => f.Value.GetProperty("value").GetString() ?? "");
                result.Add(id.GetInt64(), new(id.GetInt64(), item.GetProperty("modelName").GetString()!, fields,
                    item.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToList()));
            }
            if (remaining.Count > 0) throw new InvalidOperationException("Anki returned incomplete notes.");
        }
        return result;
    }

    internal static async Task AddVerified(AnkiConnectClient client, string profile, string tag, List<LiveAnkiNote> expected)
    {
        if (!new[] { "N5", "N4", "N3", "N2", "N1" }.Contains(tag)) throw new ArgumentException("Invalid JLPT tag.");
        await AnkiConnection.VerifyProfile(client, profile);
        var members = (await client.Call<List<long>>("findNotes", new { query = Scope })).ToHashSet();
        if (expected.Any(n => !members.Contains(n.Id))) throw new InvalidOperationException("A note left 日本語; prepare a fresh report.");
        var before = await Read(client, expected.Select(n => n.Id));
        static bool SameFields(LiveAnkiNote a, LiveAnkiNote b) => a.Model == b.Model && a.Fields.Count == b.Fields.Count
            && a.Fields.All(p => b.Fields.GetValueOrDefault(p.Key) == p.Value);
        if (expected.Any(n => !SameFields(n, before[n.Id]))) throw new InvalidOperationException("Note fields changed after preview; prepare a fresh report.");
        await AnkiConnection.VerifyProfile(client, profile);
        // No retry: persist the preview first and inspect a lost acknowledgement before rerunning.
        await client.Call<JsonElement>("addTags", new { notes = expected.Select(n => n.Id).ToArray(), tags = tag });
        var after = await Read(client, expected.Select(n => n.Id));
        await AnkiConnection.VerifyProfile(client, profile);
        if (before.Values.Any(n => !SameFields(n, after[n.Id]) || !after[n.Id].Tags.Contains(tag)
            || !n.Tags.All(after[n.Id].Tags.Contains)))
            throw new IOException("JLPT tag verification failed. Inspect the saved preview and live Anki before rerunning.");
    }

    public static async Task Run(string root, string output, bool apply)
    {
        Settings settings; ImportedCollection cache; List<MatchDecision> decisions; List<MappingAlias> aliases;
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = Path.Combine(root, "analysis.sqlite"), Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
        {
            db.Open(); using var cmd = db.CreateCommand(); cmd.CommandText = "SELECT payload FROM settings WHERE id=1";
            settings = JsonSerializer.Deserialize<Settings>((string)cmd.ExecuteScalar()!)!;
            cmd.CommandText = "SELECT payload FROM cache WHERE id=1";
            using var gzip = new GZipStream(new MemoryStream((byte[])cmd.ExecuteScalar()!), CompressionMode.Decompress);
            cache = JsonSerializer.Deserialize<ImportedCollection>(gzip)!;
            List<T> Decisions<T>(string kind)
            {
                cmd.CommandText = "SELECT payload FROM coverage_decisions WHERE collection=$collection AND kind=$kind";
                cmd.Parameters.Clear(); cmd.Parameters.AddWithValue("$collection", settings.CollectionKey); cmd.Parameters.AddWithValue("$kind", kind);
                return cmd.ExecuteScalar() is string json ? JsonSerializer.Deserialize<List<T>>(json)! : [];
            }
            decisions = Decisions<MatchDecision>("matches"); aliases = Decisions<MappingAlias>("mapping-aliases");
        }
        if (cache.IsSynthetic || cache.CollectionKey != settings.CollectionKey || cache.Signature != settings.Signature)
            throw new InvalidOperationException("Use a successfully refreshed real collection with current settings.");
        var reference = new CoverageReferenceStore(Path.Combine(root, "reference")).Load() ?? throw new InvalidOperationException("Install reference data first.");
        var source = MappingReview.JapaneseSource(cache);
        var coverage = new VocabularyMatcher(reference).Analyze(source, decisions, aliases: aliases);
        var assignments = Assignments(coverage);
        var profile = Path.GetFileName(Path.TrimEndingDirectorySeparator(cache.SourceProfileFolder));
        using var client = new AnkiConnectClient(Environment.GetEnvironmentVariable("ANKICONNECT_API_KEY"));
        if (await client.Call<int>("version") < 6) throw new InvalidOperationException("AnkiConnect 6 is required.");
        await AnkiConnection.VerifyProfile(client, profile);
        var ids = await client.Call<List<long>>("findNotes", new { query = Scope });
        var live = await Read(client, ids);
        var models = await client.Call<Dictionary<string, long>>("modelNamesAndIds");
        foreach (var type in source.Metadata.NoteTypes.Where(t => source.Notes.Any(n => n.NoteType == t.Name)))
            if (!models.TryGetValue(type.Name, out var modelId) || modelId != type.Id
                || !(await client.Call<List<string>>("modelFieldNames", new { modelName = type.Name })).SequenceEqual(type.Fields))
                throw new InvalidOperationException("The note schema changed. Refresh Nakama first.");
        var review = new List<object>();
        var ready = new List<Assignment>();
        var cached = source.Notes.ToDictionary(n => n.Id);
        foreach (var assignment in assignments)
        {
            var note = cached[assignment.NoteId];
            if (!live.TryGetValue(note.Id, out var actual)) { review.Add(new { note.Id, note.Expression, Reason = "No longer under 日本語" }); continue; }
            if (actual.Model != note.NoteType) { review.Add(new { note.Id, note.Expression, Reason = "Changed note type" }); continue; }
            var type = source.Metadata.NoteTypes.Single(t => t.Name == note.NoteType);
            var map = settings.Mappings.Single(m => m.NoteTypeId == type.Id);
            string Field(int index, bool strip = false) => index < 0 ? "" : TextNormalizer.Clean(actual.Fields[type.Fields[index]], strip);
            var projected = new NoteRecord(note.Id, Field(map.Expression, map.StripBracketReadings), Field(map.Reading), Field(map.Meaning),
                map.Category, actual.Model, Field(map.Expression));
            if (actual.Model != note.NoteType || VocabularyMatcher.Fingerprint(projected) != VocabularyMatcher.Fingerprint(note))
            { review.Add(new { note.Id, note.Expression, Reason = "Changed since Nakama's established link" }); continue; }
            ready.Add(assignment);
        }
        foreach (var match in coverage.Matches.Where(m => m.HasUnresolved || m.EntryIds.Count == 0 && m.Status != "Excluded"))
            review.Add(new { Id = match.NoteId, match.Expression, match.Reading, match.Status, match.Reason, ConfirmedEntryIds = match.EntryIds,
                UnconfirmedEntryIds = match.ReviewEntryIds });
        foreach (var note in live.Values.Where(n => !cached.ContainsKey(n.Id)))
            review.Add(new { note.Id, Expression = note.Fields.GetValueOrDefault("Front", ""), Reason = "No established Nakama link in the cached 日本語 scope" });
        Directory.CreateDirectory(output);
        var previewPath = Path.Combine(output, apply ? "applied-preview.json" : "preview.json");
        if (File.Exists(previewPath)) throw new InvalidOperationException("Use a fresh output directory so earlier receipts are retained.");
        File.WriteAllText(previewPath, JsonSerializer.Serialize(new { Profile = profile, reference.Metadata, Assignments = ready,
            Before = ready.Select(a => live[a.NoteId]).ToList() }, Json));
        File.WriteAllText(Path.Combine(output, "review.json"), JsonSerializer.Serialize(review, Json));
        var byLevel = new[] { "N5", "N4", "N3", "N2", "N1" }.ToDictionary(t => t,
            t => ready.Where(a => a.Tags.Contains(t) && !live[a.NoteId].Tags.Contains(t)).Select(a => a.NoteId).ToList());
        var summary = new { TaggedNotes = ready.Count, TagAdditions = byLevel.ToDictionary(p => p.Key, p => p.Value.Count),
            AlreadyTagged = ready.Count(a => a.Tags.All(live[a.NoteId].Tags.Contains)), ReviewItems = review.Count,
            EstablishedWithoutJlpt = coverage.Matches.Count(m => m.EntryIds.Count > 0) - assignments.Count };
        Console.WriteLine(JsonSerializer.Serialize(summary, Json));
        if (!apply) return;
        var cardIds = await client.Call<List<long>>("findCards", new { query = Scope });
        async Task<Dictionary<long, long>> CardStamps()
        {
            var stamps = new Dictionary<long, long>();
            foreach (var batch in cardIds.Chunk(500))
                foreach (var stamp in await client.Call<JsonElement[]>("cardsModTime", new { cards = batch }))
                    stamps.Add(stamp.GetProperty("cardId").GetInt64(), stamp.GetProperty("mod").GetInt64());
            return stamps;
        }
        var beforeCards = await CardStamps();
        File.WriteAllText(Path.Combine(output, "cards-before.json"), JsonSerializer.Serialize(beforeCards, Json));
        var completed = new List<object>();
        foreach (var (tag, notes) in byLevel)
            foreach (var batch in notes.Chunk(200))
            {
                await AddVerified(client, profile, tag, batch.Select(id => live[id]).ToList());
                completed.Add(new { Tag = tag, Notes = batch });
                File.WriteAllText(Path.Combine(output, "completed-batches.json"), JsonSerializer.Serialize(completed, Json));
                Console.WriteLine($"Verified {tag}: {batch.Length} notes ({completed.Count} batches complete).");
            }
        // Verify the full target set again, including notes that already had every requested tag.
        var after = await Read(client, ready.Select(a => a.NoteId));
        foreach (var assignment in ready)
        {
            var before = live[assignment.NoteId]; var actual = after[assignment.NoteId];
            if (before.Model != actual.Model || before.Fields.Count != actual.Fields.Count
                || before.Fields.Any(p => actual.Fields.GetValueOrDefault(p.Key) != p.Value)
                || !before.Tags.Concat(assignment.Tags).All(actual.Tags.Contains))
                throw new IOException("Final JLPT verification failed; inspect saved receipts.");
        }
        var afterCards = await CardStamps();
        if (beforeCards.Count != cardIds.Count || afterCards.Count != beforeCards.Count || beforeCards.Any(p => afterCards.GetValueOrDefault(p.Key) != p.Value)
            || !(await client.Call<List<long>>("findCards", new { query = Scope })).ToHashSet().SetEquals(cardIds))
            throw new IOException("Card membership or modification times changed during tagging; inspect Anki.");
        await AnkiConnection.VerifyProfile(client, profile);
        File.WriteAllText(Path.Combine(output, "verified-summary.json"), JsonSerializer.Serialize(new { Summary = summary,
            VerifiedNotes = after.Count, UnchangedCards = beforeCards.Count, CompletedAt = DateTimeOffset.UtcNow }, Json));
        Console.WriteLine($"Verified {after.Count:N0} notes; existing tags and fields retained; {beforeCards.Count:N0} cards unchanged.");
    }
}
