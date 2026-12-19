using System.Security.Cryptography;
using System.Text.Json;

namespace AnkiStats.Core;

public sealed record TagCheckState(long NoteId, long Modified, string Context, DateTimeOffset CheckedAt);

/// <summary>Matches only new or changed unclassified notes. Existing classification tags are trusted.</summary>
public static class ClassificationMaintenance
{
    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    public static async Task<MaintenanceResult> Run(AnkiConnectClient client, ImportedCollection source, Settings settings,
        VocabularyMatcher matcher, List<MatchDecision> decisions, List<TagCheckState> previous,
        Action<List<TagCheckState>> saveChecks, List<MappingAlias>? aliases = null, IProgress<string>? progress = null)
    {
        var profile = await AnkiMaintenance.Verify(client, source, settings);
        progress?.Report("Finding notes without Common or N1–N5 tags…");
        var ids = (await client.Call<long[]>("findNotes", new { query = AnkiMaintenance.UntaggedScope })).Distinct().Order().ToArray();
        var result = new MaintenanceResult("tags") { Candidates = ids.Length };
        if (ids.Length == 0) return result;
        var stamps = await AnkiMaintenance.NoteStamps(client, ids);
        var context = Hash(new { Policy = "common-jlpt-maintenance-v1", matcher.Reference.Metadata,
            VocabularyMatcher.MatchingRules, VocabularyMatcher.DefinitionRules, settings.Mappings, source.Metadata.NoteTypes });
        var saved = decisions.ToDictionary(d => d.NoteId);
        string Context(long id) => context + Hash(saved.GetValueOrDefault(id));
        var checks = previous.ToDictionary(c => c.NoteId);
        // Anki modification times have second precision. Recheck notes near a prior read boundary.
        var pending = ids.Where(id => !checks.TryGetValue(id, out var old) || old.Modified != stamps[id]
            || old.Context != Context(id) || old.Modified >= old.CheckedAt.AddSeconds(-2).ToUnixTimeSeconds()).ToArray();
        result.Remembered = ids.Length - pending.Length;
        if (pending.Length == 0) { await AnkiConnection.VerifyProfile(client, profile); return result; }
        progress?.Report($"Matching {pending.Length:N0} new or changed unclassified notes; {result.Remembered:N0} checks remembered…");
        var notes = await AnkiMaintenance.Notes(client, pending);
        var models = await client.Call<Dictionary<string, long>>("modelNamesAndIds");
        var types = source.Metadata.NoteTypes.ToDictionary(t => t.Name);
        var mappings = settings.Mappings.ToDictionary(m => m.NoteTypeId);
        foreach (var name in notes.Values.Select(n => n.Model).Distinct())
            if (types.TryGetValue(name, out var type) && mappings.TryGetValue(type.Id, out var mapping) && mapping.Category != "Ignored")
            {
                if (!models.TryGetValue(name, out var id) || id != type.Id
                    || !(await client.Call<List<string>>("modelFieldNames", new { modelName = name })).SequenceEqual(type.Fields))
                    throw new InvalidOperationException("A mapped note type changed. Inspect Settings and refresh before tagging.");
                foreach (var (index, fieldName) in new[] { (mapping.Expression, mapping.ExpressionName), (mapping.Reading, mapping.ReadingName), (mapping.Meaning, mapping.MeaningName) })
                    if (index < -1 || index >= type.Fields.Count || index >= 0 && fieldName.Length > 0 && fieldName != type.Fields[index])
                        throw new InvalidOperationException("A mapped field changed. Inspect Settings and refresh before tagging.");
                if (mapping.Expression < 0) throw new InvalidOperationException("Map an expression field before tagging.");
            }
        var projected = new ImportedCollection { Metadata = source.Metadata };
        foreach (var note in notes.Values.Where(n => !AnkiMaintenance.Classified(n)))
        {
            if (!types.TryGetValue(note.Model, out var type) || !mappings.TryGetValue(type.Id, out var map) || map.Category is not ("Vocabulary" or "Grammar")) continue;
            string Field(int index, bool strip = false) => index < 0 ? "" : TextNormalizer.Clean(note.Fields[type.Fields[index]], strip);
            projected.Notes.Add(new(note.Id, Field(map.Expression, map.StripBracketReadings), Field(map.Reading), Field(map.Meaning), map.Category, note.Model, Field(map.Expression)));
            // The scoped live search established membership. Only note presence matters for classification.
            projected.Cards.Add(new(note.Id, note.Id, "日本語", 0, 0, 0));
        }
        var matches = matcher.Analyze(projected, decisions, aliases: aliases).Matches.ToDictionary(m => m.NoteId);
        var tags = new Dictionary<long, List<string>>();
        foreach (var note in notes.Values)
        {
            var match = matches.GetValueOrDefault(note.Id);
            var entries = match?.EntryIds.Select(id => matcher.Entries[id]).ToList() ?? [];
            var wanted = CommonTags.ForEntries(entries).Concat(JlptTags.ForEntries(entries)).ToList();
            tags.Add(note.Id, wanted);
            var status = AnkiMaintenance.Classified(note) ? "Already classified" : wanted.Count > 0 ? "Not attempted"
                : match is null ? "Not mapped" : match.Status == "Excluded" ? "Excluded"
                : match.NeedsReview || match.EntryIds.Count == 0 ? "Needs review" : "No Common/JLPT";
            var details = wanted.Count > 0 ? string.Join(" ", wanted) + $" · JMdict: {string.Join(", ", match!.EntryIds)}"
                : match?.Reason ?? "Map this note type as Vocabulary, or explicitly confirm a Grammar link in Mappings.";
            if (match?.NeedsReview == true && wanted.Count > 0) details += " · " + match.Reason;
            result.Rows.Add(new(match?.Expression ?? TextNormalizer.Clean(note.Fields.GetValueOrDefault("Front", "")), note.Id, null, status, details));
        }
        try
        {
            // Persist only stable checks with no assigned classification. Tagged notes are excluded by Anki next run.
            var unclassified = notes.Values.Where(n => !AnkiMaintenance.Classified(n) && tags[n.Id].Count == 0).ToArray();
            if (unclassified.Length > 0)
            {
                await AnkiConnection.VerifyProfile(client, profile);
                var current = await AnkiMaintenance.Notes(client, unclassified.Select(n => n.Id));
                var currentStamps = await AnkiMaintenance.NoteStamps(client, unclassified.Select(n => n.Id));
                var members = await AnkiMaintenance.Members(client, unclassified.Select(n => n.Id));
                await AnkiConnection.VerifyProfile(client, profile);
                foreach (var note in unclassified)
                    if (members.Contains(note.Id) && stamps[note.Id] == currentStamps[note.Id]
                        && AnkiMaintenance.SameFields(note, current[note.Id]) && !AnkiMaintenance.Classified(current[note.Id]))
                        checks[note.Id] = new(note.Id, currentStamps[note.Id], Context(note.Id), DateTimeOffset.UtcNow);
                    else AnkiMaintenance.Status(result, note.Id, null, "Needs review", "Changed during the check; left unchanged and will be checked next run.");
                saveChecks(checks.Values.OrderBy(c => c.NoteId).ToList());
            }
            foreach (var group in notes.Values.Where(n => !AnkiMaintenance.Classified(n) && tags[n.Id].Count > 0).GroupBy(n => string.Join(" ", tags[n.Id])))
                foreach (var batch in group.Chunk(200))
                {
                    var sent = false;
                    var targets = batch;
                    try
                    {
                        progress?.Report($"Applying missing classification tags… {result.Rows.Count(r => r.Status == "Tagged"):N0} notes verified");
                        await AnkiConnection.VerifyProfile(client, profile);
                        var before = await AnkiMaintenance.Notes(client, batch.Select(n => n.Id));
                        var members = await AnkiMaintenance.Members(client, batch.Select(n => n.Id));
                        foreach (var note in batch)
                            if (!members.Contains(note.Id) || !AnkiMaintenance.SameFields(note, before[note.Id]))
                                throw new InvalidOperationException("A note changed or left 日本語 during tagging. Run a fresh check.");
                        targets = batch.Where(n => !AnkiMaintenance.Classified(before[n.Id])).ToArray();
                        foreach (var note in batch.Except(targets)) AnkiMaintenance.Status(result, note.Id, null, "Already classified");
                        if (targets.Length == 0) continue;
                        await AnkiConnection.VerifyProfile(client, profile);
                        sent = true;
                        Exception? writeError = null;
                        try { await client.Call<JsonElement>("addTags", new { notes = targets.Select(n => n.Id).ToArray(), tags = group.Key }); }
                        catch (Exception e) { writeError = e; }
                        await AnkiConnection.VerifyProfile(client, profile);
                        var after = await AnkiMaintenance.Notes(client, targets.Select(n => n.Id));
                        foreach (var note in targets)
                        {
                            var actual = after[note.Id];
                            var verified = AnkiMaintenance.SameFields(before[note.Id], actual) && AnkiMaintenance.RetainedTags(before[note.Id], actual)
                                && tags[note.Id].All(t => actual.Tags.Contains(t, StringComparer.OrdinalIgnoreCase));
                            AnkiMaintenance.Status(result, note.Id, null, verified ? "Tagged" : "Unverified");
                        }
                        if (writeError is not null || targets.Any(n => result.Rows.Single(r => r.NoteId == n.Id).Status != "Tagged"))
                            throw new IOException(writeError?.Message ?? "Some added tags could not be verified.");
                    }
                    catch (Exception e)
                    {
                        if (sent)
                            foreach (var note in targets.Where(n => result.Rows.Single(r => r.NoteId == n.Id).Status == "Not attempted"))
                                AnkiMaintenance.Status(result, note.Id, null, "Unverified");
                        result.Error = e.Message + " No tag write was retried automatically.";
                        return result;
                    }
                }
            await AnkiConnection.VerifyProfile(client, profile);
        }
        catch (Exception e) { result.Error = e.Message; }
        return result;
    }
}
