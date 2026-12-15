namespace AnkiStats.Core;

/// <summary>Moves only cards physically in the exact source deck, using existing tags alone.</summary>
public static class SuspendedPriority
{
    public const string SourceDeck = "日本語::Suspended";
    public const string DestinationDeck = "日本語::Suspended_Low_Priority";

    public static async Task<MaintenanceResult> Run(AnkiConnectClient client, ImportedCollection source, Settings settings,
        IProgress<string>? progress = null)
    {
        var profile = await AnkiMaintenance.Verify(client, source, settings);
        var decks = await client.Call<Dictionary<string, long>>("deckNamesAndIds");
        if (!decks.TryGetValue(SourceDeck, out var deckId)) throw new InvalidOperationException($"The {SourceDeck} deck was not found.");
        progress?.Report("Reading existing tags in the exact Suspended deck…");
        var ids = await client.Call<long[]>("findCards", new { query = $"did:{deckId}" });
        var all = await AnkiMaintenance.Cards(client, ids);
        var cards = all.Values.Where(c => c.Deck == SourceDeck).ToList();
        var notes = await AnkiMaintenance.Notes(client, cards.Select(c => c.NoteId));
        await AnkiConnection.VerifyProfile(client, profile);
        var result = new MaintenanceResult("sort") { Candidates = cards.Count, Filtered = all.Count - cards.Count };
        foreach (var card in cards)
        {
            var note = notes[card.NoteId];
            result.Rows.Add(new(TextNormalizer.Clean(note.Fields.GetValueOrDefault("Front", "")), card.NoteId, card.Id,
                AnkiMaintenance.Classified(note) ? "Kept" : "Not attempted", string.Join(" ", note.Tags)));
        }
        var pending = cards.Where(c => !AnkiMaintenance.Classified(notes[c.NoteId])).ToArray();
        if (pending.Length == 0) return result;
        try
        {
            if (!decks.ContainsKey(DestinationDeck))
            {
                await AnkiConnection.VerifyProfile(client, profile);
                await client.Call<long>("createDeck", new { deck = DestinationDeck });
                if (!(await client.Call<Dictionary<string, long>>("deckNamesAndIds")).ContainsKey(DestinationDeck))
                    throw new IOException("The Low Priority deck could not be verified. No moves were attempted.");
            }
            foreach (var batch in pending.Chunk(200))
            {
                var sent = false;
                try
                {
                    progress?.Report($"Moving low priority cards… {result.Rows.Count(r => r.Status == "Moved"):N0} / {pending.Length:N0}");
                    await AnkiConnection.VerifyProfile(client, profile);
                    var current = await AnkiMaintenance.Cards(client, batch.Select(c => c.Id));
                    var currentNotes = await AnkiMaintenance.Notes(client, batch.Select(c => c.NoteId));
                    foreach (var card in batch)
                        if (current[card.Id] != card || !AnkiMaintenance.SameFields(notes[card.NoteId], currentNotes[card.NoteId])
                            || AnkiMaintenance.Classified(currentNotes[card.NoteId]))
                            throw new InvalidOperationException("A candidate card, field or classification tag changed. Run a fresh check.");
                    await AnkiConnection.VerifyProfile(client, profile);
                    sent = true;
                    Exception? writeError = null;
                    try { await client.Call<System.Text.Json.JsonElement>("changeDeck", new { cards = batch.Select(c => c.Id).ToArray(), deck = DestinationDeck }); }
                    catch (Exception e) { writeError = e; }
                    await AnkiConnection.VerifyProfile(client, profile);
                    var after = await AnkiMaintenance.Cards(client, batch.Select(c => c.Id));
                    var afterNotes = await AnkiMaintenance.Notes(client, batch.Select(c => c.NoteId));
                    foreach (var card in batch)
                    {
                        var actual = after[card.Id];
                        var unchangedNote = AnkiMaintenance.SameFields(currentNotes[card.NoteId], afterNotes[card.NoteId])
                            && currentNotes[card.NoteId].Tags.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(afterNotes[card.NoteId].Tags);
                        var status = actual == (card with { Deck = DestinationDeck }) && unchangedNote ? "Moved"
                            : actual == card && unchangedNote ? "Still in Suspended" : "Unverified";
                        AnkiMaintenance.Status(result, card.NoteId, card.Id, status);
                    }
                    if (writeError is not null || batch.Any(c => result.Rows.Single(r => r.CardId == c.Id).Status != "Moved"))
                        throw new IOException(writeError?.Message ?? "Some card moves could not be verified with scheduling and suspension retained.");
                }
                catch (Exception e)
                {
                    if (sent)
                        foreach (var card in batch.Where(c => result.Rows.Single(r => r.CardId == c.Id).Status == "Not attempted"))
                            AnkiMaintenance.Status(result, card.NoteId, card.Id, "Unverified");
                    result.Error = e.Message + " No move was retried automatically.";
                    break;
                }
            }
        }
        catch (Exception e) { result.Error = e.Message; }
        return result;
    }
}
