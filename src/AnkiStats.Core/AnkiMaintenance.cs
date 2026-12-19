using System.Text.Json;

namespace AnkiStats.Core;

public sealed record MaintenanceRow(string Word, long NoteId, long? CardId, string Status, string Details);
public sealed class MaintenanceResult(string operation)
{
    public string Operation { get; } = operation;
    public int Candidates { get; set; }
    public int Remembered { get; set; }
    public int Filtered { get; set; }
    public List<MaintenanceRow> Rows { get; } = [];
    public string? Error { get; set; }
    public string ChangedSearch => string.Join(" or ", Rows.Where(r => r.Status is "Moved" or "Tagged")
        .Select(r => r.CardId is { } id ? $"cid:{id}" : $"nid:{r.NoteId}"));
    public string Summary => (Operation == "sort"
        ? $"Checked {Candidates:N0} cards in the exact 日本語::Suspended deck. {Rows.Count(r => r.Status == "Moved"):N0} moved to 日本語::Suspended_Low_Priority; {Rows.Count(r => r.Status == "Kept"):N0} kept with Common/N1–N5. {Filtered:N0} filtered-deck cards skipped."
        : $"Found {Candidates:N0} notes without Common/N1–N5 under 日本語. {Remembered:N0} unchanged checks remembered; {Rows.Count:N0} checked this run; {Rows.Count(r => r.Status == "Tagged"):N0} tagged; {Rows.Count(r => r.Status == "No Common/JLPT"):N0} need neither tag; {Rows.Count(r => r.Status is "Needs review" or "Not mapped" or "Excluded"):N0} need mapping review or are excluded. Already classified notes were skipped.")
        + (Error is null ? " Complete." : $" {Rows.Count(r => r.Status == "Unverified"):N0} unverified; {Rows.Count(r => r.Status == "Not attempted"):N0} not attempted. Stopped: {Error} Inspect the results before running again.");
}

internal static class AnkiMaintenance
{
    internal const string JapaneseScope = "deck:\"日本語\"";
    // Anchors exclude tag descendants such as Common::Example; only the six plain tags count.
    internal const string UntaggedScope = JapaneseScope + " -\"tag:re:^(Common|N[1-5])$\"";
    internal static readonly string[] ClassificationTags = ["Common", "N5", "N4", "N3", "N2", "N1"];
    internal static bool Classified(LiveAnkiNote note) => note.Tags.Any(t => ClassificationTags.Contains(t, StringComparer.OrdinalIgnoreCase));
    internal static bool SameFields(LiveAnkiNote a, LiveAnkiNote b) => a.Model == b.Model && a.Fields.Count == b.Fields.Count
        && a.Fields.All(f => b.Fields.GetValueOrDefault(f.Key) == f.Value);
    internal static bool RetainedTags(LiveAnkiNote before, LiveAnkiNote after) => before.Tags.All(t => after.Tags.Contains(t, StringComparer.OrdinalIgnoreCase));

    internal static async Task<string> Verify(AnkiConnectClient client, ImportedCollection source, Settings settings)
    {
        if (source.IsSynthetic || File.Exists(Path.Combine(settings.ProfileFolder, ".ankistats-test-data")))
            throw new InvalidOperationException("Anki maintenance is disabled for synthetic collections.");
        if (source.CollectionKey != settings.CollectionKey || source.Signature != settings.Signature
            || !Path.GetFullPath(source.SourceProfileFolder).Equals(Path.GetFullPath(settings.ProfileFolder), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Save Settings and refresh before running Anki maintenance.");
        var profile = Path.GetFileName(Path.TrimEndingDirectorySeparator(settings.ProfileFolder));
        if (await client.Call<int>("version") < 6) throw new InvalidOperationException("AnkiConnect API version 6 or later is required.");
        await AnkiConnection.VerifyProfile(client, profile);
        return profile;
    }

    internal static async Task<Dictionary<long, LiveAnkiNote>> Notes(AnkiConnectClient client, IEnumerable<long> ids)
    {
        var result = new Dictionary<long, LiveAnkiNote>();
        foreach (var batch in ids.Distinct().Chunk(500))
        {
            var remaining = batch.ToHashSet();
            foreach (var item in await client.Call<JsonElement[]>("notesInfo", new { notes = batch }))
            {
                if (!item.TryGetProperty("noteId", out var id) || !remaining.Remove(id.GetInt64()))
                    throw new InvalidDataException("Anki returned incomplete or changed note data.");
                result.Add(id.GetInt64(), new(id.GetInt64(), item.GetProperty("modelName").GetString()!,
                    item.GetProperty("fields").EnumerateObject().ToDictionary(f => f.Name, f => f.Value.GetProperty("value").GetString() ?? ""),
                    item.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToList()));
            }
            if (remaining.Count > 0) throw new InvalidDataException("Anki notes disappeared during maintenance.");
        }
        return result;
    }

    internal static async Task<Dictionary<long, long>> NoteStamps(AnkiConnectClient client, IEnumerable<long> ids)
    {
        var result = new Dictionary<long, long>();
        foreach (var batch in ids.Distinct().Chunk(500))
        {
            var remaining = batch.ToHashSet();
            foreach (var item in await client.Call<JsonElement[]>("notesModTime", new { notes = batch }))
            {
                var id = item.GetProperty("noteId").GetInt64();
                if (!remaining.Remove(id)) throw new InvalidDataException("Anki returned unexpected note modification times.");
                result.Add(id, item.GetProperty("mod").GetInt64());
            }
            if (remaining.Count > 0) throw new InvalidDataException("Anki returned incomplete note modification times.");
        }
        return result;
    }

    internal static async Task<HashSet<long>> Members(AnkiConnectClient client, IEnumerable<long> ids)
    {
        var result = new HashSet<long>();
        foreach (var batch in ids.Distinct().Chunk(200))
        {
            var query = JapaneseScope + " (" + string.Join(" or ", batch.Select(id => $"nid:{id}")) + ")";
            var found = await client.Call<long[]>("findNotes", new { query });
            if (found.Any(id => !batch.Contains(id))) throw new InvalidDataException("Anki returned unexpected scoped notes.");
            result.UnionWith(found);
        }
        return result;
    }

    internal sealed record Card(long Id, long NoteId, string Deck, string Schedule);
    internal static async Task<Dictionary<long, Card>> Cards(AnkiConnectClient client, IEnumerable<long> ids)
    {
        string[] scheduleFields = ["queue", "type", "due", "interval", "factor", "reps", "lapses"];
        var result = new Dictionary<long, Card>();
        foreach (var batch in ids.Distinct().Chunk(200))
        {
            JsonElement[] info;
            try { info = await client.Call<JsonElement[]>("cardsInfo", new { cards = batch, fields = new[] { "cardId", "note", "deckName" }.Concat(scheduleFields).ToArray() }); }
            catch (InvalidOperationException e) when (e.Message.Contains("unexpected keyword argument") && e.Message.Contains("fields"))
            { info = await client.Call<JsonElement[]>("cardsInfo", new { cards = batch }); }
            var remaining = batch.ToHashSet();
            foreach (var item in info)
            {
                var id = item.GetProperty("cardId").GetInt64();
                if (!remaining.Remove(id)) throw new InvalidDataException("Anki returned changed or duplicate cards.");
                result.Add(id, new(id, item.GetProperty("note").GetInt64(), item.GetProperty("deckName").GetString()!,
                    string.Join("|", scheduleFields.Select(f => item.GetProperty(f).GetRawText()))));
            }
            if (remaining.Count > 0) throw new InvalidDataException("Anki cards disappeared during maintenance.");
        }
        return result;
    }

    internal static void Status(MaintenanceResult result, long noteId, long? cardId, string status, string? details = null)
    {
        var index = result.Rows.FindIndex(r => r.NoteId == noteId && r.CardId == cardId);
        result.Rows[index] = result.Rows[index] with { Status = status, Details = details ?? result.Rows[index].Details };
    }
}
