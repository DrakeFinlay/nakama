using System.Net;
using System.Text.RegularExpressions;

namespace AnkiStats.Core;

public sealed record CreationAttempt(string EntryId, string State, long? NoteId = null, string? Fingerprint = null,
    List<string>? AdditionalEntryIds = null, bool Updated = false, AnkiCorrectionReceipt? UpdateReceipt = null)
{
    public List<string> EntryIds => new[] { EntryId }.Concat(AdditionalEntryIds ?? []).Distinct().ToList();
}
public sealed record NewVocabularyNote(string EntryId, string Tier, string Word, string Reading, string Meaning, string Front,
    string Sentence = "", string Media = "", List<string>? AdditionalEntryIds = null, AnkiCorrectionReceipt? Update = null,
    List<string>? JlptLevels = null)
{
    public List<string> EntryIds => new[] { EntryId }.Concat(AdditionalEntryIds ?? []).Distinct().ToList();
    public string Action => Update is null ? "Create" : "Update existing";
}
public sealed record CreationPlan(string Profile, long ModelId, List<string> Fields, List<NewVocabularyNote> Notes, int Requested, int Pending,
    List<MatchDecision>? MatchDecisions = null, List<string>? DuplicateWords = null);
public sealed record CreationResult(List<CreationAttempt> Added, int Skipped, string? Error);

public static class NoteCreation
{
    private enum BatchMode { CreateOrUpdate, CreateOnly, UpdateOnly }

    public const string Destination = "日本語::勉強してる";
    public const string IdentityTag = "ankistats::jmdict::";
    private static readonly Regex AttributionIdentity = new(@"<!-- JMdict © EDRDG; [^<>]*; entry ([0-9]+) -->", RegexOptions.CultureInvariant);
    public static readonly string[] Tiers = ["N5", "N4", "N3", "N2", "N1", "Common"];
    public static HashSet<string> RecordedEntries(IEnumerable<LiveAnkiNote> notes) => notes.SelectMany(n =>
        // Read old tags for compatibility; new notes keep identity in the existing attribution comment.
        n.Tags.Where(t => t.StartsWith(IdentityTag, StringComparison.Ordinal)).Select(t => t[IdentityTag.Length..])
            .Concat(AttributionIdentity.Matches(n.Fields.GetValueOrDefault("English", "")).Select(m => m.Groups[1].Value))).ToHashSet();

    public static HashSet<string> LiveExclusions(VocabularyMatcher matcher, AnkiInventory inventory, ImportedCollection imported, Settings settings,
        IEnumerable<MatchDecision>? decisions = null)
    {
        var vocabularyTypes = settings.Mappings.Where(m => m.Category is "Vocabulary" or "Grammar").Select(m =>
            (Mapping: m, Type: imported.Metadata.NoteTypes.Find(t => t.Id == m.NoteTypeId))).Where(p => p.Type is not null)
            .ToDictionary(p => p.Type!.Name);
        var source = new ImportedCollection();
        foreach (var note in inventory.Notes)
        {
            if (!vocabularyTypes.TryGetValue(note.Model, out var mapped)) continue;
            string Value(int index) => index < 0 || index >= mapped.Type!.Fields.Count ? "" : note.Fields.GetValueOrDefault(mapped.Type.Fields[index], "");
            source.Notes.Add(new(note.Id, TextNormalizer.Clean(Value(mapped.Mapping.Expression)), TextNormalizer.Clean(Value(mapped.Mapping.Reading)),
                TextNormalizer.Clean(Value(mapped.Mapping.Meaning)), mapped.Mapping.Category, note.Model));
            source.Cards.Add(new(note.Id, note.Id, "Live duplicate check", 0, 0, 0));
        }
        var live = matcher.Analyze(source, decisions);
        // An unresolved compatible entry must be reviewed instead of generating a potential duplicate.
        return live.Database.Concat(live.Matches.SelectMany(m => m.ReviewEntryIds)).Concat(RecordedEntries(inventory.Notes)).ToHashSet();
    }

    public static IEnumerable<NewVocabularyNote> Candidates(CoverageAnalysis coverage, ISet<string> excluded, Random? random = null)
    {
        random ??= Random.Shared;
        var groups = new VocabularyConsolidation(coverage.Reference);
        var blocked = coverage.Database.Concat(coverage.Matches.SelectMany(m => m.ReviewEntryIds)).Concat(excluded).ToHashSet();
        var used = new HashSet<string>();
        foreach (var tier in Tiers)
        {
            var entries = coverage.Reference.Entries.Where(e => e.StudyEligible && !e.Categories.HasFlag(VocabularyCategory.Loanword) && !used.Contains(e.Id)
                && (tier == "Common" ? e.Common : e.Levels.Contains(tier))).ToArray();
            random.Shuffle(entries);
            foreach (var entry in entries)
            {
                if (used.Contains(entry.Id) || entry.StudyForm is null || string.IsNullOrWhiteSpace(entry.Meaning)) continue;
                var group = groups.For(entry);
                if (group.EntryIds.Count == 0 || group.EntryIds.All(blocked.Contains) || group.EntryIds.Any(used.Contains)) continue;
                used.UnionWith(group.EntryIds);
                var parsed = VocabularyExpression.Parse(new(0, group.Front, "", group.Meaning, "Vocabulary", "Japanese"));
                if (parsed.Error is not null || parsed.Readings.Count != group.Definitions.Count) continue;
                yield return VocabularyConsolidation.New(group, tier);
            }
        }
    }
    public static object Payload(NewVocabularyNote note, IEnumerable<string> fieldNames)
    {
        var fields = fieldNames.ToDictionary(f => f, _ => "");
        fields["Front"] = WebUtility.HtmlEncode(note.Front);
        fields["English"] = VocabularyConsolidation.Html(note.Meaning)
            + string.Concat(note.EntryIds.Select(id => "<!-- JMdict © EDRDG; https://www.edrdg.org/jmdict/j_jmdict.html ; CC BY-SA 4.0 https://creativecommons.org/licenses/by-sa/4.0/ ; entry " + id + " -->"));
        if (fields.ContainsKey("Sentence")) fields["Sentence"] = WebUtility.HtmlEncode(note.Sentence);
        if (fields.ContainsKey("Media")) fields["Media"] = WebUtility.HtmlEncode(note.Media);
        return new { deckName = Destination, modelName = "Japanese", fields,
            options = new { allowDuplicate = false, duplicateScope = "collection" }, tags = note.JlptLevels ?? [] };
    }
    public static Task<CreationPlan> Prepare(AnkiConnectClient client, CoverageAnalysis coverage, ImportedCollection imported, Settings settings,
        int requested, List<CreationAttempt> journal, IProgress<string>? progress = null, Random? random = null, List<MatchDecision>? matchingDecisions = null)
    {
        RequireVocabularyTypes(coverage.Reference);
        return PrepareCandidates(client, coverage, imported, settings, requested, journal, Candidates(coverage, new HashSet<string>(), random), progress,
            matchingDecisions: matchingDecisions);
    }

    private static IEnumerable<NewVocabularyNote> LoanwordCandidates(CoverageAnalysis coverage, bool common, Random? random)
    {
        var blocked = coverage.Database.Concat(coverage.Matches.SelectMany(m => m.ReviewEntryIds)).ToHashSet();
        var entries = coverage.Reference.Entries.Where(e => e.Common == common && e.Categories.HasFlag(VocabularyCategory.Loanword)
            && e.StudyForm is not null && !blocked.Contains(e.Id)).ToArray();
        (random ?? Random.Shared).Shuffle(entries);
        var tier = common ? "Common loanword" : "Non-common loanword";
        var groups = new VocabularyConsolidation(coverage.Reference);
        foreach (var entry in entries)
        {
            var group = groups.For(entry);
            if (group.EntryIds.Count == 0) continue;
            var parsed = VocabularyExpression.Parse(new(0, group.Front, "", group.Meaning, "Vocabulary", "Japanese"));
            if (parsed.Error is null && (group.Front == group.Written || parsed.Readings.Count == group.Definitions.Count))
                yield return VocabularyConsolidation.New(group, tier) with { Word = parsed.Word };
        }
    }

    public static Task<CreationPlan> PrepareLoanwords(AnkiConnectClient client, CoverageAnalysis coverage, ImportedCollection imported, Settings settings,
        bool common, int requested, List<CreationAttempt> journal, IProgress<string>? progress = null, Random? random = null, List<MatchDecision>? matchingDecisions = null)
    {
        RequireVocabularyTypes(coverage.Reference);
        return PrepareCandidates(client, coverage, imported, settings, requested, journal, LoanwordCandidates(coverage, common, random), progress,
            matchingDecisions: matchingDecisions, mode: BatchMode.CreateOnly);
    }

    private static void RequireVocabularyTypes(CoverageReference reference)
    {
        if (!VocabularyTypes.Available(reference))
            throw new InvalidOperationException("Download / reinstall reference data in Word Coverage to preview vocabulary batches.");
    }

    public static Task<CreationPlan> PrepareMedia(AnkiConnectClient client, CoverageAnalysis coverage, ImportedCollection imported, Settings settings,
        IEnumerable<MediaMiningWord> words, int requested, List<CreationAttempt> journal, IProgress<string>? progress = null, CancellationToken token = default,
        List<MatchDecision>? matchingDecisions = null)
    {
        var entries = coverage.Reference.Entries.ToDictionary(e => e.Id);
        var groups = new VocabularyConsolidation(coverage.Reference);
        IEnumerable<NewVocabularyNote> Notes()
        {
            foreach (var word in words.DistinctBy(w => w.EntryId))
            {
                if (!entries.TryGetValue(word.EntryId, out var entry) || entry.StudyForm is null || string.IsNullOrWhiteSpace(entry.Meaning)) continue;
                var group = groups.For(entry);
                var parsed = VocabularyExpression.Parse(new(0, group.Front, "", group.Meaning, "Vocabulary", "Japanese"));
                if (group.EntryIds.Count == 0 || parsed.Error is not null || parsed.Readings.Count != group.Definitions.Count) continue;
                yield return VocabularyConsolidation.New(group, word.Eligible ? "Common / JLPT" : "Other",
                    word.Sentence, word.Sentence.Length > 0 ? word.SentenceSource : word.Titles);
            }
        }
        return PrepareCandidates(client, coverage, imported, settings, requested, journal, Notes(), progress, token, matchingDecisions);
    }

    private static async Task<CreationPlan> PrepareCandidates(AnkiConnectClient client, CoverageAnalysis coverage, ImportedCollection imported, Settings settings,
        int requested, List<CreationAttempt> journal, IEnumerable<NewVocabularyNote> candidates, IProgress<string>? progress, CancellationToken token = default,
        List<MatchDecision>? matchingDecisions = null, BatchMode mode = BatchMode.CreateOrUpdate)
    {
        token.ThrowIfCancellationRequested();
        if (requested <= 0) throw new ArgumentOutOfRangeException(nameof(requested), "Enter a positive number of words.");
        if (imported.IsSynthetic) throw new InvalidOperationException("Anki writes are disabled for synthetic collections.");
        if (coverage.Reference.Metadata.FormSelectionVersion < 1) throw new InvalidOperationException("Update reference data to retain preferred study forms before creating notes.");
        var model = imported.Metadata.NoteTypes.Find(t => t.Name == "Japanese") ?? throw new InvalidOperationException("The imported collection has no Japanese note type.");
        var mapping = settings.Mappings.Find(m => m.NoteTypeId == model.Id && m.Category == "Vocabulary");
        if (mapping is null || model.Fields.ElementAtOrDefault(mapping.Expression) != "Front" || model.Fields.ElementAtOrDefault(mapping.Meaning) != "English")
            throw new InvalidOperationException("Map Japanese Front and English as vocabulary fields before creating notes.");
        var profile = Path.GetFileName(Path.TrimEndingDirectorySeparator(imported.SourceProfileFolder));
        var inventory = await AnkiConnection.ReadInventory(client, profile, model.Id, progress);
        token.ThrowIfCancellationRequested();
        matchingDecisions ??= coverage.Matches.Where(m => m.Status is "Corrected" or "Generated").Select(m =>
            new MatchDecision(m.NoteId, m.Fingerprint, m.EntryIds.FirstOrDefault(), AdditionalEntryIds: m.EntryIds.Skip(1).ToList())).ToList();
        var excluded = LiveExclusions(new VocabularyMatcher(coverage.Reference), inventory, imported, settings, matchingDecisions);
        excluded.UnionWith(coverage.Database.Concat(coverage.Matches.SelectMany(m => m.ReviewEntryIds)));
        var pending = journal.Where(a => a.State == "Pending").SelectMany(a => a.EntryIds).ToHashSet();
        excluded.UnionWith(journal.Where(a => a.State is "Added" or "Pending").SelectMany(a => a.EntryIds));
        var liveWords = MappedVocabulary(inventory, imported, settings).GroupBy(n => VocabularyExpression.Parse(n.Note).Word)
            .ToDictionary(g => g.Key, g => g.ToList());
        var duplicates = liveWords.Where(p => p.Value.Count > 1 && p.Key.Any(c => c is >= '一' and <= '龯'))
            .Select(p => p.Key + ": " + string.Join(", ", p.Value.Select(n => n.Note.Id))).ToList();
        var context = new CreationPlanContext(profile, model.Id, inventory.ModelFields,
            mapping.Reading >= 0 ? model.Fields[mapping.Reading] : null);
        var groups = new VocabularyConsolidation(coverage.Reference);
        var selected = new List<NewVocabularyNote>(); var fronts = new HashSet<string>(); var ids = new HashSet<string>();
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (candidate.EntryIds.Any(pending.Contains) || mode != BatchMode.UpdateOnly && candidate.EntryIds.Any(ids.Contains) || !fronts.Add(candidate.Word)) continue;
            if (liveWords.TryGetValue(candidate.Word, out var existing))
            {
                if (mode == BatchMode.CreateOnly || existing.Count > 1)
                {
                    continue;
                }
                var target = existing[0];
                if (target.Live.Model != "Japanese" || matchingDecisions.Any(d => d.NoteId == target.Note.Id && (d.Exclude || d.Origin == "Deferred"))) continue;
                var group = groups.Find(candidate.Word) ?? groups.For(coverage.Reference.Entries.Single(e => e.Id == candidate.EntryId));
                NewVocabularyNote? update;
                try { update = VocabularyConsolidation.Expand(group, target.Live, context, candidate.Tier); }
                catch (InvalidOperationException) { continue; } // Complex markup needs manual editing; never create a second note.
                if (update is null) continue;
                selected.Add(update); ids.UnionWith(update.EntryIds);
                if (selected.Count == requested) break;
                continue;
            }
            if (mode == BatchMode.UpdateOnly || candidate.EntryIds.Any(excluded.Contains)) continue;
            progress?.Report($"Preparing missing vocabulary… {selected.Count:N0} / {requested:N0} ready; checking {candidate.Front}");
            var allowed = await client.Call<bool[]>("canAddNotes", new { notes = new[] { Payload(candidate, inventory.ModelFields) } });
            token.ThrowIfCancellationRequested();
            if (allowed.Length != 1) throw new InvalidDataException("Anki returned an invalid duplicate-check response.");
            if (!allowed[0]) continue;
            ids.UnionWith(candidate.EntryIds);
            selected.Add(candidate with { Sentence = inventory.ModelFields.Contains("Sentence") ? candidate.Sentence : "",
                Media = inventory.ModelFields.Contains("Media") ? candidate.Media : "" });
            if (selected.Count == requested) break;
        }
        if (selected.Count == 0 && mode != BatchMode.UpdateOnly) throw new InvalidOperationException("No eligible missing words remain in this batch after live duplicate, possible-match and pending-attempt checks. Check pending additions or review uncertain matches if needed."
            + (duplicates.Count > 0 ? " Existing duplicate words left unchanged: " + string.Join("; ", duplicates) : ""));
        return new(profile, model.Id, inventory.ModelFields, selected, mode == BatchMode.UpdateOnly ? selected.Count : requested,
            journal.Count(a => a.State == "Pending"), matchingDecisions, duplicates.Distinct().ToList());
    }

    private static IEnumerable<(LiveAnkiNote Live, NoteRecord Note)> MappedVocabulary(AnkiInventory inventory, ImportedCollection imported, Settings settings)
    {
        foreach (var live in inventory.Notes)
        {
            var type = imported.Metadata.NoteTypes.Find(t => t.Name == live.Model);
            var map = settings.Mappings.Find(m => m.NoteTypeId == type?.Id && m.Category == "Vocabulary");
            if (type is null || map is null) continue;
            string Field(int index) => index < 0 || index >= type.Fields.Count ? "" : TextNormalizer.Clean(live.Fields.GetValueOrDefault(type.Fields[index], ""));
            yield return (live, new(live.Id, Field(map.Expression), Field(map.Reading), Field(map.Meaning), "Vocabulary", live.Model, Field(map.Expression)));
        }
    }

    public static Task<CreationPlan> PrepareConsolidation(AnkiConnectClient client, CoverageAnalysis coverage, ImportedCollection imported, Settings settings,
        List<CreationAttempt> journal, List<MatchDecision>? matchingDecisions = null, IProgress<string>? progress = null)
    {
        var groups = new VocabularyConsolidation(coverage.Reference);
        var candidates = groups.Groups.Where(g => g.EntryIds.Count > 1 || g.Definitions.Count > 1)
            .Select(g => VocabularyConsolidation.New(g, "Common / JLPT"));
        return PrepareCandidates(client, coverage, imported, settings, int.MaxValue, journal, candidates, progress,
            matchingDecisions: matchingDecisions, mode: BatchMode.UpdateOnly);
    }
    public static async Task<CreationResult> Create(AnkiConnectClient client, CreationPlan plan, CoverageAnalysis coverage, ImportedCollection imported, Settings settings,
        List<CreationAttempt> journal, Action<List<CreationAttempt>> persist, IProgress<string>? progress = null)
    {
        var added = new List<CreationAttempt>(); var skipped = 0;
        try
        {
            var inventory = await AnkiConnection.ReadInventory(client, plan.Profile, plan.ModelId, progress);
            if (!inventory.ModelFields.SequenceEqual(plan.Fields)) throw new InvalidOperationException("Japanese fields changed after preview. Prepare a new batch.");
            var blocked = LiveExclusions(new VocabularyMatcher(coverage.Reference), inventory, imported, settings, plan.MatchDecisions);
            blocked.UnionWith(journal.Where(a => a.State is "Pending" or "Added").SelectMany(a => a.EntryIds));
            foreach (var note in plan.Notes)
            {
                if (note.Update is {} update)
                {
                    if (MappedVocabulary(inventory, imported, settings).Count(n => VocabularyExpression.Parse(n.Note).Word == note.Word) != 1)
                    { skipped++; continue; }
                    if (journal.Any(a => a.State == "Pending" && a.EntryIds.Intersect(note.EntryIds).Any())) { skipped++; continue; }
                    var updatedFingerprint = VocabularyMatcher.Fingerprint(update.AfterNote);
                    journal.RemoveAll(a => a.NoteId == update.BeforeNote.Id);
                    journal.Add(new(note.EntryId, "Pending", update.BeforeNote.Id, updatedFingerprint, note.AdditionalEntryIds, true, update));
                    persist(journal);
                    progress?.Report($"Updating {note.Front}…");
                    await AnkiNoteCorrection.Apply(client, update);
                    var updatedReceipt = new CreationAttempt(note.EntryId, "Added", update.BeforeNote.Id, updatedFingerprint, note.AdditionalEntryIds, true, update);
                    added.Add(updatedReceipt); journal.RemoveAll(a => a.NoteId == update.BeforeNote.Id); journal.Add(updatedReceipt); persist(journal);
                    blocked.UnionWith(note.EntryIds);
                    continue;
                }
                if (note.EntryIds.Any(blocked.Contains)) { skipped++; continue; }
                // Another reading of this exact written word may have appeared since preview.
                if (MappedVocabulary(inventory, imported, settings).Any(n => VocabularyExpression.Parse(n.Note).Word == note.Word)) { skipped++; continue; }
                await AnkiConnection.VerifyProfile(client, plan.Profile);
                var payload = Payload(note, plan.Fields);
                var allowed = await client.Call<bool[]>("canAddNotes", new { notes = new[] { payload } });
                if (allowed.Length != 1) throw new InvalidDataException("Anki returned an invalid duplicate-check response.");
                if (!allowed[0]) { skipped++; continue; }
                journal.RemoveAll(a => a.EntryId == note.EntryId);
                var fingerprint = VocabularyMatcher.Fingerprint(new(0, note.Front, "", note.Meaning, "Vocabulary", "Japanese"));
                journal.Add(new(note.EntryId, "Pending", Fingerprint: fingerprint, AdditionalEntryIds: note.AdditionalEntryIds));
                persist(journal); // Persist before sending: never blindly retry a write whose response was lost.
                progress?.Report($"Creating note {added.Count + 1:N0} / {plan.Notes.Count:N0}…");
                var id = await client.Call<long?>("addNote", new { note = payload });
                if (id is null) { journal.RemoveAll(a => a.EntryId == note.EntryId); persist(journal); skipped++; continue; }
                if (id <= 0) throw new InvalidDataException("Anki returned an invalid created-note ID.");
                var receipt = new CreationAttempt(note.EntryId, "Added", id, fingerprint, note.AdditionalEntryIds);
                added.Add(receipt); journal.RemoveAll(a => a.EntryId == note.EntryId); journal.Add(receipt); persist(journal);
                blocked.UnionWith(note.EntryIds);
            }
            return new(added, skipped, null);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return new(added, skipped, e.Message + " Creation stopped; successful notes remain in Anki. Use Check pending additions before retrying uncertain attempts.");
        }
    }
    public static async Task Reconcile(AnkiConnectClient client, string profile, long modelId, List<CreationAttempt> journal, Action<List<CreationAttempt>> persist)
    {
        // The live read runs through Anki after its earlier writes; no deletion or rollback is attempted.
        var inventory = await AnkiConnection.ReadInventory(client, profile, modelId);
        foreach (var attempt in journal.Where(a => a.State == "Pending").ToList())
        {
            if (attempt.Updated)
            {
                if (attempt.UpdateReceipt is {} update)
                {
                    var state = await AnkiNoteCorrection.Inspect(client, update);
                    if (state == "Not applied") { journal.Remove(attempt); persist(journal); continue; }
                    if (state != "Applied") throw new InvalidOperationException("An existing-note update changed after preview. Inspect it in Anki before retrying.");
                    journal.Remove(attempt); journal.Add(attempt with { State = "Added" }); persist(journal); continue;
                }
                var live = inventory.Notes.SingleOrDefault(n => n.Id == attempt.NoteId);
                if (live is null) throw new InvalidOperationException("An updated note was removed. Inspect it in Anki before releasing its pending identities.");
                // The exact field receipt remains available in the update journal/preview.
                // A fingerprint match verifies success; uncertainty is never blindly retried.
                var projected = new NoteRecord(live.Id, TextNormalizer.Clean(live.Fields["Front"]), "", TextNormalizer.Clean(live.Fields["English"]), "Vocabulary", live.Model);
                if (VocabularyMatcher.Fingerprint(projected) != attempt.Fingerprint)
                    throw new InvalidOperationException("An existing-note update is still unverified. Inspect its fields in Anki before retrying.");
                journal.Remove(attempt); journal.Add(attempt with { State = "Added" }); persist(journal);
                continue;
            }
            var found = inventory.Notes.Where(n => RecordedEntries([n]).Contains(attempt.EntryId)).ToList();
            if (found.Count > 1) throw new InvalidOperationException("More than one note has a pending dictionary identity. Inspect it in Anki.");
            journal.Remove(attempt);
            if (found.Count == 1 && attempt.EntryIds.All(RecordedEntries([found[0]]).Contains)) journal.Add(attempt with { State = "Added", NoteId = found[0].Id });
        }
        persist(journal);
    }

    public static List<MatchDecision> GeneratedMatches(IEnumerable<MatchDecision> existing, IEnumerable<CreationAttempt> journal)
    {
        var matches = existing.ToDictionary(m => m.NoteId);
        foreach (var attempt in journal.Where(a => a.State == "Added" && a.NoteId is not null && a.Fingerprint is not null))
        {
            matches.TryGetValue(attempt.NoteId!.Value, out var prior);
            if (prior is not null)
            {
                // Replaying an old receipt must never overwrite a later manual link or exclusion.
                if (prior.Exclude || prior.Origin == "Deferred") continue;
                if (prior.Fingerprint == attempt.Fingerprint)
                {
                    if (prior.Origin != "Generated" || prior.EntryIds.ToHashSet().IsSupersetOf(attempt.EntryIds)) continue;
                }
                else if (!attempt.Updated || attempt.UpdateReceipt is null
                    || prior.Fingerprint != VocabularyMatcher.Fingerprint(attempt.UpdateReceipt.BeforeNote)) continue;
            }
            // Keep a user-confirmed link when explicitly expanding that note.
            var ids = attempt.EntryIds.Concat(attempt.Updated && prior is { Exclude: false } ? prior.EntryIds : []).Distinct().ToList();
            matches[attempt.NoteId.Value] = new(attempt.NoteId.Value, attempt.Fingerprint!, ids[0], AdditionalEntryIds: ids.Skip(1).ToList(),
                Origin: prior?.Origin ?? "Generated");
        }
        return matches.Values.ToList();
    }
}
