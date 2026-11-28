using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using AnkiStats.Core;
using Microsoft.Data.Sqlite;

// Explicit maintenance of individually reviewed notes; no automatic confidence inference.
internal static class MappingMaintenance
{
    internal sealed record Approval(long NoteId, string Fingerprint, List<string> EntryIds, double Confidence,
        string Reason, string Expression, string Reading);
    internal sealed record Plan(string CollectionKey, string DictionaryVersion, List<Approval> Approvals);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private sealed record Snapshot(Settings Settings, ImportedCollection Cache, List<MatchDecision> Decisions,
        List<MappingAlias> Aliases, List<MappingDeferred> Deferred, CoverageReference Reference);

    private static Snapshot Read(string root, CoverageReference? reference = null)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = Path.Combine(root, "analysis.sqlite"), Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        db.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT payload FROM settings WHERE id=1";
        var settings = JsonSerializer.Deserialize<Settings>((string)cmd.ExecuteScalar()!)!;
        cmd.CommandText = "SELECT payload FROM cache WHERE id=1";
        using var gzip = new GZipStream(new MemoryStream((byte[])cmd.ExecuteScalar()!), CompressionMode.Decompress);
        var cache = JsonSerializer.Deserialize<ImportedCollection>(gzip)!;
        if (cache.IsSynthetic || cache.CollectionKey != settings.CollectionKey || cache.Signature != settings.Signature)
            throw new InvalidOperationException("Refresh the real collection with the current settings first.");
        List<T> Decisions<T>(string kind)
        {
            cmd.CommandText = "SELECT payload FROM coverage_decisions WHERE collection=$collection AND kind=$kind";
            cmd.Parameters.Clear(); cmd.Parameters.AddWithValue("$collection", settings.CollectionKey); cmd.Parameters.AddWithValue("$kind", kind);
            return cmd.ExecuteScalar() is string json ? JsonSerializer.Deserialize<List<T>>(json)! : [];
        }
        return new(settings, cache, Decisions<MatchDecision>("matches"), Decisions<MappingAlias>("mapping-aliases"),
            Decisions<MappingDeferred>("mapping-cleanup"), reference ?? new CoverageReferenceStore(Path.Combine(root, "reference")).Load()
                ?? throw new InvalidOperationException("Install the dictionary first."));
    }
    private static List<MappingReviewItem> Queue(Snapshot snapshot, VocabularyMatcher matcher, long? onlyNote = null)
    {
        var cache = snapshot.Cache;
        if (onlyNote is {} id) cache = new ImportedCollection { CollectionKey = cache.CollectionKey,
            Notes = cache.Notes.Where(n => n.Id == id).ToList(), Cards = cache.Cards.Where(c => c.NoteId == id).ToList() };
        var source = MappingReview.JapaneseSource(cache);
        return MappingReview.Items(source, matcher.Analyze(source, snapshot.Decisions, aliases: snapshot.Aliases),
            [], [], matcher, snapshot.Aliases).Where(i => !i.Resolved).ToList();
    }
    public static void ValidateFile(string root, string planFile)
    {
        var snapshot = Read(root); var matcher = new VocabularyMatcher(snapshot.Reference);
        var plan = JsonSerializer.Deserialize<Plan>(File.ReadAllText(planFile))!;
        Validate(plan, snapshot.Cache.CollectionKey, snapshot.Reference.Metadata.DictionaryVersion,
            Queue(snapshot, matcher).ToDictionary(i => i.NoteId!.Value), matcher.Entries);
        foreach (var approval in plan.Approvals)
            ValidateCorrection(snapshot.Cache.Notes.Single(n => n.Id == approval.NoteId), approval, matcher);
        Console.WriteLine($"Validated {plan.Approvals.Count} individually reviewed approvals against the unresolved Japanese queue and dictionary. No writes performed.");
    }
    public static void Export(string root, string output)
    {
        var snapshot = Read(root); var matcher = new VocabularyMatcher(snapshot.Reference);
        var queue = Queue(snapshot, matcher);
        Directory.CreateDirectory(output);
        var entries = new Dictionary<string, DictionaryEntry>();
        var rows = queue.Select(item =>
        {
            var note = snapshot.Cache.Notes.Single(n => n.Id == item.NoteId);
            var type = snapshot.Cache.Metadata.NoteTypes.Single(t => t.Name == note.NoteType);
            var separate = snapshot.Settings.Mappings.Single(m => m.NoteTypeId == type.Id).Reading >= 0;
            foreach (var id in item.CandidateIds) entries[id] = matcher.Entries[id];
            return new { Item = item, Note = note, Parsed = VocabularyExpression.Parse(note),
                Deferred = snapshot.Deferred.Any(d => d.Key == item.Key && d.Fingerprint == item.Fingerprint),
                Proposals = item.CandidateIds.ToDictionary(id => id, id => AnkiNoteCorrection.Suggest(note, matcher.Entries[id], separate)) };
        }).ToList();
        File.WriteAllText(Path.Combine(output, "queue.json"), JsonSerializer.Serialize(rows, Json));
        File.WriteAllText(Path.Combine(output, "candidates.json"), JsonSerializer.Serialize(entries, Json));
        File.WriteAllText(Path.Combine(output, "plan.json"), JsonSerializer.Serialize(new Plan(snapshot.Cache.CollectionKey,
            snapshot.Reference.Metadata.DictionaryVersion, []), Json));
        Console.WriteLine($"Exported {queue.Count} unresolved notes, including {rows.Count(r => r.Deferred)} cleanup items. Private files: {Path.GetFullPath(output)}");
    }
    internal static void Validate(Plan plan, string collection, string dictionary, IReadOnlyDictionary<long, MappingReviewItem> queue,
        IReadOnlyDictionary<string, DictionaryEntry> entries)
    {
        if (plan.CollectionKey != collection || plan.DictionaryVersion != dictionary)
            throw new InvalidOperationException("The collection or dictionary differs from the reviewed plan.");
        if (plan.Approvals.Select(a => a.NoteId).Distinct().Count() != plan.Approvals.Count)
            throw new InvalidOperationException("Each note can appear only once.");
        foreach (var approval in plan.Approvals)
        {
            if (!double.IsFinite(approval.Confidence) || approval.Confidence < .9 || approval.Confidence > 1
                || string.IsNullOrWhiteSpace(approval.Reason) || string.IsNullOrWhiteSpace(approval.Expression)
                || approval.EntryIds.Count == 0 || approval.EntryIds.Distinct().Count() != approval.EntryIds.Count
                || approval.EntryIds.Any(id => !entries.ContainsKey(id)))
                throw new InvalidOperationException($"Incomplete or low-confidence approval for {approval.NoteId}.");
            if (!queue.TryGetValue(approval.NoteId, out var item) || item.Fingerprint != approval.Fingerprint)
                throw new InvalidOperationException($"Note {approval.NoteId} is changed, already resolved, or outside the unresolved Japanese queue.");
        }
    }
    internal static void ValidateCorrection(NoteRecord note, Approval approval, VocabularyMatcher matcher)
    {
        var original = note.SourceExpression.Length > 0 ? note.SourceExpression : note.Expression;
        if (approval.Expression == original && approval.Reading == note.Reading) return;
        if (note.Category != "Vocabulary" || !Regex.IsMatch(System.Net.WebUtility.HtmlDecode(original), @"^[一-龯々〆ぁ-ゖァ-ヺー０-９0-9\[\]・／/\s]+$"))
            throw new InvalidOperationException($"Descriptive and grammar labels must keep their expression and reading (note {note.Id}: {original}).");
        var parsed = VocabularyExpression.Parse(note with { Expression = approval.Expression, SourceExpression = approval.Expression, Reading = approval.Reading });
        if (parsed.Error is not null) throw new InvalidOperationException($"The corrected vocabulary must parse successfully (note {note.Id}).");
        var word = parsed.Word;
        // Suru forms keep their verb ending while linking to the dictionary's verbal noun.
        var suru = word.EndsWith("する", StringComparison.Ordinal) && matcher.Find(word, "").Count == 0;
        if (suru) word = word[..^2];
        var readings = parsed.Readings.Count > 0 ? parsed.Readings : new List<string> { "" };
        foreach (var reading in readings)
        {
            var lookupReading = suru && reading.EndsWith("する", StringComparison.Ordinal) ? reading[..^2] : reading;
            if (!matcher.Find(word, lookupReading).Any(e => approval.EntryIds.Contains(e.Id)))
                throw new InvalidOperationException($"The corrected expression and reading must match an approved dictionary entry (note {note.Id}: {approval.Expression}).");
        }
    }
    public static async Task Apply(string root, string planFile, string output)
    {
        var snapshot = Read(root); var matcher = new VocabularyMatcher(snapshot.Reference);
        var plan = JsonSerializer.Deserialize<Plan>(File.ReadAllText(planFile))!;
        Validate(plan, snapshot.Cache.CollectionKey, snapshot.Reference.Metadata.DictionaryVersion,
            Queue(snapshot, matcher).ToDictionary(i => i.NoteId!.Value), matcher.Entries);
        if (plan.Approvals.Count == 0) throw new InvalidOperationException("The plan has no reviewed approvals.");
        foreach (var approval in plan.Approvals)
            ValidateCorrection(snapshot.Cache.Notes.Single(n => n.Id == approval.NoteId), approval, matcher);
        Directory.CreateDirectory(output);
        var backup = Path.Combine(output, "before.sqlite");
        if (File.Exists(backup)) throw new InvalidOperationException("Use a fresh receipts directory for each application.");
        using (var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(root, "analysis.sqlite"), Mode = SqliteOpenMode.ReadOnly }.ToString()))
        using (var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backup }.ToString()))
        { source.Open(); target.Open(); source.BackupDatabase(target); }
        File.Copy(planFile, Path.Combine(output, "reviewed-plan.json"));
        var store = new LocalStore(root);
        using var client = new AnkiConnectClient(Environment.GetEnvironmentVariable("ANKICONNECT_API_KEY"));
        var sourceNotes = MappingReview.JapaneseSource(snapshot.Cache);
        var referenceFile = Path.Combine(root, "reference", "coverage-reference-v1.json.gz");
        var referenceStamp = File.GetLastWriteTimeUtc(referenceFile);
        var prepared = new Dictionary<long, AnkiCorrectionReceipt>();
        var existingLogs = store.LoadCoverageDecisions<AnkiCorrectionLog>(snapshot.Cache.CollectionKey, "note-corrections");
        foreach (var approval in plan.Approvals)
        {
            if (existingLogs.Any(l => l.NoteId == approval.NoteId && l.State == "Pending verification"))
                throw new InvalidOperationException("Resolve the pending correction receipt before continuing.");
            var note = sourceNotes.Notes.Single(n => n.Id == approval.NoteId);
            var receipt = await AnkiNoteCorrection.Prepare(client, sourceNotes, snapshot.Settings, note, approval.Expression, approval.Reading);
            prepared.Add(note.Id, receipt);
            File.WriteAllText(Path.Combine(output, note.Id + ".json"), JsonSerializer.Serialize(receipt, Json));
            if (prepared.Count % 100 == 0) Console.WriteLine($"Preflight checked {prepared.Count} live notes; no Anki writes yet.");
        }
        Console.WriteLine($"Preflight complete: {prepared.Count} live notes; {prepared.Values.Count(r => r.Changes.Count > 0)} field corrections.");
        var applied = new List<long>(); var edited = 0;
        foreach (var approval in plan.Approvals)
        {
            // Reload decisions per note so unrelated decisions made during the pass are retained.
            if (File.GetLastWriteTimeUtc(referenceFile) != referenceStamp) throw new InvalidOperationException("The dictionary changed during application.");
            var current = Read(root, snapshot.Reference);
            if (current.Settings.Signature != snapshot.Settings.Signature) throw new InvalidOperationException("Settings changed during application.");
            Validate(plan with { Approvals = [approval] }, current.Cache.CollectionKey, current.Reference.Metadata.DictionaryVersion,
                Queue(current, matcher, approval.NoteId).ToDictionary(i => i.NoteId!.Value), matcher.Entries);
            var note = sourceNotes.Notes.Single(n => n.Id == approval.NoteId);
            var logs = store.LoadCoverageDecisions<AnkiCorrectionLog>(snapshot.Cache.CollectionKey, "note-corrections");
            if (logs.Any(l => l.NoteId == note.Id && l.State == "Pending verification"))
                throw new InvalidOperationException("Resolve the pending correction receipt before continuing.");
            // Even local-only approvals verify live profile, model, membership and fingerprint.
            var receipt = prepared[note.Id];
            if (receipt.Changes.Count == 0)
                receipt = await AnkiNoteCorrection.Prepare(client, sourceNotes, snapshot.Settings, note, approval.Expression, approval.Reading);
            if (receipt.Changes.Count > 0)
            {
                var log = new AnkiCorrectionLog(Guid.NewGuid().ToString("N"), receipt, "Pending verification", DateTimeOffset.UtcNow);
                logs.Add(log); store.SaveCoverageDecisions(snapshot.Cache.CollectionKey, "note-corrections", logs);
                await AnkiNoteCorrection.Apply(client, receipt);
                logs[^1] = log with { State = "Applied" }; store.SaveCoverageDecisions(snapshot.Cache.CollectionKey, "note-corrections", logs);
                var cache = store.LoadCache(snapshot.Cache.CollectionKey)!;
                var index = cache.Notes.FindIndex(n => n.Id == note.Id); cache.Notes[index] = receipt.AfterNote;
                cache.LiveIndex?.Notes.Remove(note.Id); store.SaveCache(cache); edited++;
            }
            var matches = store.LoadCoverageDecisions<MatchDecision>(snapshot.Cache.CollectionKey, "matches");
            var media = store.LoadCoverageDecisions<MediaMappingDecision>(snapshot.Cache.CollectionKey, "media-mappings");
            var deferred = store.LoadCoverageDecisions<MappingDeferred>(snapshot.Cache.CollectionKey, "mapping-cleanup");
            matches.RemoveAll(d => d.NoteId == note.Id);
            matches.Add(new(note.Id, VocabularyMatcher.Fingerprint(receipt.AfterNote), approval.EntryIds[0], AdditionalEntryIds: approval.EntryIds.Skip(1).ToList()));
            deferred.RemoveAll(d => d.Key == "note:" + note.Id);
            store.SaveMappingState(snapshot.Cache.CollectionKey, matches, media, deferred);
            applied.Add(note.Id);
            File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(new { Applied = applied, Edited = edited }, Json));
            if (applied.Count % 25 == 0) Console.WriteLine($"Verified {applied.Count} approvals; corrected {edited} Anki notes.");
        }
        var after = Read(root); var remaining = Queue(after, matcher);
        if (remaining.Any(i => applied.Contains(i.NoteId!.Value))) throw new InvalidOperationException("An approved note still needs review.");
        Console.WriteLine($"Verified {applied.Count} approved links; corrected {edited} Anki notes; {remaining.Count} unresolved notes remain. Private backup and receipts: {Path.GetFullPath(output)}");
    }

    public static async Task Verify(string root, string output)
    {
        var snapshot = Read(root); var matcher = new VocabularyMatcher(snapshot.Reference);
        var plan = JsonSerializer.Deserialize<Plan>(File.ReadAllText(Path.Combine(output, "reviewed-plan.json")))!;
        if (plan.CollectionKey != snapshot.Cache.CollectionKey || plan.DictionaryVersion != snapshot.Reference.Metadata.DictionaryVersion)
            throw new InvalidOperationException("Verification requires the original collection and dictionary.");
        var ids = plan.Approvals.Select(a => a.NoteId).ToHashSet();
        var receipts = ids.ToDictionary(id => id, id => JsonSerializer.Deserialize<AnkiCorrectionReceipt>(File.ReadAllText(Path.Combine(output, id + ".json")))!);
        var pending = Queue(snapshot, matcher).Select(i => i.NoteId!.Value).ToHashSet();
        foreach (var approval in plan.Approvals)
        {
            var note = snapshot.Cache.Notes.Single(n => n.Id == approval.NoteId);
            var decision = snapshot.Decisions.Single(d => d.NoteId == note.Id);
            if (pending.Contains(note.Id) || decision.Fingerprint != VocabularyMatcher.Fingerprint(note)
                || !decision.EntryIds.ToHashSet().SetEquals(approval.EntryIds) || snapshot.Deferred.Any(d => d.Key == "note:" + note.Id))
                throw new InvalidOperationException($"Saved mapping verification failed for {note.Id}.");
        }
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(output, "before.sqlite"), Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
        {
            db.Open(); using var cmd = db.CreateCommand(); cmd.CommandText = "SELECT payload FROM cache WHERE id=1";
            using var gzip = new GZipStream(new MemoryStream((byte[])cmd.ExecuteScalar()!), CompressionMode.Decompress);
            var before = JsonSerializer.Deserialize<ImportedCollection>(gzip)!;
            if (!before.Cards.SequenceEqual(snapshot.Cache.Cards) || !before.Reviews.SequenceEqual(snapshot.Cache.Reviews)
                || !before.Notes.Where(n => !ids.Contains(n.Id)).SequenceEqual(snapshot.Cache.Notes.Where(n => !ids.Contains(n.Id))))
                throw new InvalidOperationException("Unselected cached notes, cards or review history changed.");
            cmd.CommandText = "SELECT payload FROM coverage_decisions WHERE collection=$collection AND kind=$kind";
            cmd.Parameters.AddWithValue("$collection", plan.CollectionKey); cmd.Parameters.AddWithValue("$kind", "matches");
            var oldMatches = cmd.ExecuteScalar() is string json ? JsonSerializer.Deserialize<List<MatchDecision>>(json)! : [];
            if (JsonSerializer.Serialize(oldMatches.Where(d => !ids.Contains(d.NoteId)))
                != JsonSerializer.Serialize(snapshot.Decisions.Where(d => !ids.Contains(d.NoteId))))
                throw new InvalidOperationException("An unselected mapping changed.");
            cmd.Parameters["$kind"].Value = "mapping-cleanup";
            var oldCleanup = cmd.ExecuteScalar() is string cleanup ? JsonSerializer.Deserialize<List<MappingDeferred>>(cleanup)! : [];
            if (!oldCleanup.Where(d => !ids.Any(id => d.Key == "note:" + id)).SequenceEqual(snapshot.Deferred))
                throw new InvalidOperationException("Unselected cleanup records changed.");
        }
        using var client = new AnkiConnectClient(Environment.GetEnvironmentVariable("ANKICONNECT_API_KEY"));
        var profile = Path.GetFileName(Path.TrimEndingDirectorySeparator(snapshot.Cache.SourceProfileFolder));
        await AnkiConnection.VerifyProfile(client, profile);
        foreach (var batch in ids.Chunk(300))
        {
            var info = await client.Call<JsonElement[]>("notesInfo", new { notes = batch });
            if (info.Length != batch.Length || !info.Select(n => n.GetProperty("noteId").GetInt64()).ToHashSet().SetEquals(batch))
                throw new InvalidOperationException("Anki returned an incomplete verification batch.");
            foreach (var live in info)
            {
                var receipt = receipts[live.GetProperty("noteId").GetInt64()];
                var expected = new Dictionary<string, string>(receipt.GuardFields);
                foreach (var change in receipt.Changes) expected[change.Field] = change.After;
                var fields = live.GetProperty("fields").EnumerateObject().ToDictionary(f => f.Name, f => f.Value.GetProperty("value").GetString() ?? "");
                if (live.GetProperty("modelName").GetString() != receipt.BeforeNote.NoteType || fields.Count != expected.Count
                    || expected.Any(p => fields.GetValueOrDefault(p.Key) != p.Value))
                    throw new InvalidOperationException($"Live fields differ from the verified receipt for {receipt.BeforeNote.Id}.");
            }
        }
        await AnkiConnection.VerifyProfile(client, profile);
        var edited = receipts.Values.Count(r => r.Changes.Count > 0);
        File.WriteAllText(Path.Combine(output, "verification.json"), JsonSerializer.Serialize(new { Verified = ids.Count, Edited = edited,
            Remaining = pending.Count, Time = DateTimeOffset.UtcNow }, Json));
        Console.WriteLine($"Verified all {ids.Count} live notes and saved mappings, including {edited} field corrections. Unselected mappings/cleanup and cached notes/cards/reviews are unchanged. Remaining unresolved: {pending.Count}.");
    }
}
