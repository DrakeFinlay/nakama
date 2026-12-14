using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AnkiStats.Core;

public sealed record UnusedKanjiRow(string Kanji, long NoteId, long CardId, string Examples, string Status);
public sealed class UnusedKanjiResult
{
    public int CheckedNotes { get; set; }
    public int VocabularyNotes { get; set; }
    public int UnusedNotes { get; set; }
    public List<UnusedKanjiRow> Rows { get; } = [];
    public string? Error { get; set; }
    public string ChangedSearch => string.Join(" or ", Rows.Where(r => r.Status == "Unsuspended").Select(r => $"cid:{r.CardId}"));
    public string Summary => $"Checked {CheckedNotes:N0} kanji notes against {VocabularyNotes:N0} vocabulary notes. "
        + $"{Rows.Count(r => r.Status == "Unsuspended"):N0} cards unsuspended; {Rows.Count(r => r.Status == "Already active"):N0} matching cards already active; "
        + $"{UnusedNotes:N0} kanji notes still unused; {Rows.Count(r => r.Status == "Invalid Front"):N0} cards skipped for an invalid Front."
        + (Error is null ? " Complete. Cards remain in 漢字::Unused."
            : $" {Rows.Count(r => r.Status == "Unverified"):N0} unverified; {Rows.Count(r => r.Status == "Still suspended"):N0} still suspended; "
                + $"{Rows.Count(r => r.Status == "Not attempted"):N0} not attempted. Stopped: " + Error);
}

/// <summary>Explicit live maintenance; never writes collection files or moves cards.</summary>
public static class UnusedKanji
{
    public const string SourceDeck = "漢字::Unused";
    private sealed record Card(long Id, long NoteId, string Deck, int Queue);
    private sealed record Note(long Id, string Model, string? Front);

    public static async Task<UnusedKanjiResult> Run(AnkiConnectClient client, ImportedCollection source, Settings settings,
        IProgress<string>? progress = null)
    {
        if (source.IsSynthetic || File.Exists(Path.Combine(settings.ProfileFolder, ".ankistats-test-data")))
            throw new InvalidOperationException("Anki maintenance is disabled for synthetic collections.");
        if (source.CollectionKey != settings.CollectionKey || source.Signature != settings.Signature)
            throw new InvalidOperationException("Refresh the saved settings before running Anki maintenance.");
        var profile = Path.GetFileName(Path.TrimEndingDirectorySeparator(source.SourceProfileFolder));
        if (await client.Call<int>("version") < 6) throw new InvalidOperationException("AnkiConnect API version 6 or later is required.");
        await AnkiConnection.VerifyProfile(client, profile);
        var decks = await client.Call<Dictionary<string, long>>("deckNamesAndIds");
        if (!decks.TryGetValue(SourceDeck, out var deckId)) throw new InvalidOperationException($"Create or restore the {SourceDeck} deck in Anki first.");
        if (!decks.Keys.Any(SentenceAnalysis.IncludesDeck)) throw new InvalidOperationException("The 日本語 deck tree was not found in Anki.");
        var models = await client.Call<Dictionary<string, long>>("modelNamesAndIds");
        var vocabularyModels = settings.Mappings.Where(m => m.Category == "Vocabulary").Select(m => m.NoteTypeId).ToHashSet();
        var names = source.Metadata.NoteTypes.Where(t => vocabularyModels.Contains(t.Id)).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        if (names.Count == 0) throw new InvalidOperationException("Map at least one note type as Vocabulary in Settings, then save and refresh.");
        foreach (var type in source.Metadata.NoteTypes.Where(t => names.Contains(t.Name)))
            if (!models.TryGetValue(type.Name, out var id) || id != type.Id)
                throw new InvalidOperationException("Vocabulary note types changed. Inspect Settings and refresh first.");

        progress?.Report("Reading live Front fields in 日本語 and 漢字::Unused…");
        var vocabIds = await Find(client, "deck:\"日本語\"");
        var vocabCards = await ReadCards(client, vocabIds);
        var vocabNotes = await ReadNotes(client, vocabCards.Select(c => c.NoteId));
        var vocabulary = vocabNotes.Values.Where(n => names.Contains(n.Model)).ToList();
        if (vocabulary.Any(n => n.Front is null)) throw new InvalidOperationException("A Vocabulary note type in 日本語 has no Front field. No cards were changed.");
        var evidence = new Dictionary<string, List<Note>>(StringComparer.Ordinal);
        foreach (var note in vocabulary)
            foreach (var kanji in FrontKanji(note.Front!))
            {
                if (!evidence.TryGetValue(kanji, out var list)) evidence[kanji] = list = [];
                list.Add(note);
            }
        var sourceIds = await Find(client, $"did:{deckId}");
        var cards = await ReadCards(client, sourceIds);
        // did: includes home-deck matches in filtered decks. Never modify a card outside the physical source deck.
        cards = cards.Where(c => c.Deck == SourceDeck).ToList();
        var notes = await ReadNotes(client, cards.Select(c => c.NoteId));
        await AnkiConnection.VerifyProfile(client, profile);
        var result = new UnusedKanjiResult { CheckedNotes = notes.Count, VocabularyNotes = vocabulary.Count };
        var pending = new List<(Card Card, Note Note, List<Note> Evidence)>();
        foreach (var group in cards.GroupBy(c => c.NoteId))
        {
            var note = notes[group.Key];
            var kanji = Character(note.Front);
            if (kanji is null)
            {
                foreach (var card in group) result.Rows.Add(new(note.Front is null ? "Missing Front" : TextNormalizer.Clean(note.Front), note.Id, card.Id, "", "Invalid Front"));
                continue;
            }
            if (!evidence.TryGetValue(kanji, out var matches)) { result.UnusedNotes++; continue; }
            foreach (var card in group)
            {
                result.Rows.Add(new(kanji, note.Id, card.Id, Examples(matches), card.Queue == -1 ? "Not attempted" : "Already active"));
                if (card.Queue == -1) pending.Add((card, note, matches));
            }
        }

        // Keep partial results if a later batch fails; never retry an uncertain write automatically.
        foreach (var batch in pending.Chunk(200))
        {
            var sent = false;
            try
            {
                progress?.Report($"Unsuspending matching kanji… {result.Rows.Count(r => r.Status == "Unsuspended"):N0} / {pending.Count:N0}");
                await AnkiConnection.VerifyProfile(client, profile);
                var current = (await ReadCards(client, batch.Select(p => p.Card.Id))).ToDictionary(c => c.Id);
                var currentNotes = await ReadNotes(client, batch.Select(p => p.Note.Id));
                var liveVocabIds = (await Find(client, "deck:\"日本語\"")).ToHashSet();
                var supportingCards = vocabCards.Where(c => liveVocabIds.Contains(c.Id)).ToLookup(c => c.NoteId);
                var evidenceNotes = await ReadNotes(client, batch.SelectMany(p => p.Evidence).Select(n => n.Id));
                foreach (var item in batch)
                {
                    if (current[item.Card.Id] != item.Card || currentNotes[item.Note.Id] != item.Note)
                        throw new InvalidOperationException("A kanji card changed during the scan. Run the check again.");
                    if (!item.Evidence.Any(n => evidenceNotes[n.Id] == n && supportingCards[n.Id].Any()))
                        throw new InvalidOperationException("Supporting vocabulary changed during the scan. Run the check again.");
                }
                await AnkiConnection.VerifyProfile(client, profile);
                sent = true;
                Exception? writeError = null;
                try { await client.Call<bool>("unsuspend", new { cards = batch.Select(p => p.Card.Id).ToArray() }); }
                catch (Exception error) { writeError = error; }
                // Read back even after a lost response; the acknowledgement alone cannot prove success.
                await AnkiConnection.VerifyProfile(client, profile);
                var after = (await ReadCards(client, batch.Select(p => p.Card.Id))).ToDictionary(c => c.Id);
                foreach (var item in batch)
                    SetStatus(result, item.Card.Id, after[item.Card.Id].Queue == -1 ? "Still suspended"
                        : after[item.Card.Id].Deck == SourceDeck && after[item.Card.Id].NoteId == item.Note.Id ? "Unsuspended" : "Unverified");
                if (writeError is not null || batch.Any(p => result.Rows.Single(r => r.CardId == p.Card.Id).Status != "Unsuspended"))
                    throw new IOException(writeError?.Message ?? "Some cards did not verify as unsuspended. Review the results in Anki.");
            }
            catch (Exception error)
            {
                if (sent)
                    foreach (var item in batch.Where(p => result.Rows.Single(r => r.CardId == p.Card.Id).Status == "Not attempted"))
                        SetStatus(result, item.Card.Id, "Unverified");
                result.Error = error.Message + (sent ? " No write was retried. Check Unverified cards in Anki before running again." : " Remaining cards were not changed.");
                break;
            }
        }
        return result;
    }

    private static void SetStatus(UnusedKanjiResult result, long cardId, string status)
    {
        var index = result.Rows.FindIndex(r => r.CardId == cardId);
        result.Rows[index] = result.Rows[index] with { Status = status };
    }
    private static string Examples(List<Note> notes) => string.Join(" · ", notes.Take(5).Select(n => $"{TextNormalizer.Clean(n.Front!)} (nid:{n.Id})"));
    public static HashSet<string> FrontKanji(string front) => TextNormalizer.Clean(front, true).EnumerateRunes().Where(IsKanji).Select(r => r.ToString()).ToHashSet(StringComparer.Ordinal);
    public static string? Character(string? front)
    {
        if (front is null) return null;
        var runes = TextNormalizer.Clean(front, true).EnumerateRunes()
            .Where(r => !Rune.IsWhiteSpace(r) && Rune.GetUnicodeCategory(r) != UnicodeCategory.NonSpacingMark).ToArray();
        return runes.Length == 1 && IsKanji(runes[0]) ? runes[0].ToString() : null;
    }
    private static bool IsKanji(Rune r) => r.Value is >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF
        or >= 0xF900 and <= 0xFAFF or >= 0x20000 and <= 0x2EE5F or >= 0x2F800 and <= 0x2FA1F or >= 0x30000 and <= 0x323AF or 0x3007;
    private static async Task<long[]> Find(AnkiConnectClient client, string query) => (await client.Call<long[]>("findCards", new { query })).Distinct().Order().ToArray();
    private static async Task<List<Card>> ReadCards(AnkiConnectClient client, IEnumerable<long> ids)
    {
        var result = new List<Card>();
        foreach (var batch in ids.Distinct().Chunk(200))
        {
            var remaining = batch.ToHashSet();
            // Selective fields avoid asking Anki to render card HTML. Older add-ons use the ordinary response.
            JsonElement[] info;
            try { info = await client.Call<JsonElement[]>("cardsInfo", new { cards = batch, fields = new[] { "cardId", "note", "deckName", "queue" } }); }
            catch (InvalidOperationException e) when (e.Message.Contains("unexpected keyword argument") && e.Message.Contains("fields"))
            { info = await client.Call<JsonElement[]>("cardsInfo", new { cards = batch }); }
            foreach (var item in info)
            {
                if (!item.TryGetProperty("cardId", out var id) || !remaining.Remove(id.GetInt64())) throw new InvalidDataException("Anki card data changed or was incomplete. Run the check again.");
                result.Add(new(id.GetInt64(), item.GetProperty("note").GetInt64(), item.GetProperty("deckName").GetString()!, item.GetProperty("queue").GetInt32()));
            }
            if (remaining.Count != 0) throw new InvalidDataException("Anki cards disappeared during the check.");
        }
        return result;
    }
    private static async Task<Dictionary<long, Note>> ReadNotes(AnkiConnectClient client, IEnumerable<long> ids)
    {
        var result = new Dictionary<long, Note>();
        foreach (var batch in ids.Distinct().Chunk(500))
        {
            var remaining = batch.ToHashSet();
            foreach (var item in await client.Call<JsonElement[]>("notesInfo", new { notes = batch }))
            {
                if (!item.TryGetProperty("noteId", out var key) || !remaining.Remove(key.GetInt64())) throw new InvalidDataException("Anki note data changed or was incomplete. Run the check again.");
                var front = item.GetProperty("fields").TryGetProperty("Front", out var field) ? field.GetProperty("value").GetString() : null;
                result.Add(key.GetInt64(), new(key.GetInt64(), item.GetProperty("modelName").GetString()!, front));
            }
            if (remaining.Count != 0) throw new InvalidDataException("Anki notes disappeared during the check.");
        }
        return result;
    }
}
