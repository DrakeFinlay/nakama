# AnkiConnect integration

This guide describes live importing and the new-note workflow. [The user's guide](USER-GUIDE.md#create-missing-vocabulary-notes)
explains the controls. AnkiConnect is used when the running Anki holds an exclusive
database lock, for note creation, and for explicitly confirmed expression/reading
corrections. Closed-file imports and cached analysis work without it.
The separate [ANKI functions page](anki-functions.md) runs explicit deck maintenance.

## Live importing

[CollectionReader.cs](../src/AnkiStats.Core/CollectionReader.cs) first attempts a
read-only file snapshot. If the source is unavailable, it uses
[LiveCollectionImporter.cs](../src/AnkiStats.Core/LiveCollectionImporter.cs) to read
through AnkiConnect. Isolated and synthetic UI sessions never fall back to the
user's running Anki. Inspection, settings preview/save, manual refresh, and
automatic refresh after creation use this file-first path. Startup attempts only
a live incremental read and keeps the saved results when that is unavailable.

The live reader verifies API version and active profile before and after reads.
It reads deck/model IDs and ordered field names, searches exact `did:` membership,
and uses `getDecks` when a filtered card appears in both its current and home deck.
Cards stay assigned to their home decks, preserving import scope and counts.
Selective `cardsInfo` fields avoid unnecessary card rendering where supported.
Older add-ons that reject that parameter use the standard response, which is read
as data and never executed.

### Refresh modes

**Full Refresh** fetches current card details and note fields, then reads and
verifies all available review history for cards in the saved mapped scopes. It
replaces the live change index and the projected statistics together in local
SQLite. The **Fast Refresh** button can also build a full baseline when the
index is missing, settings or note types changed, or more than 28 days passed
since the last live read. With Anki closed, clicking either button reads a
complete private file snapshot.

**Fast Refresh** uses AnkiConnect's current deck membership, card and note
modification times, and buried-card search to decide which details to fetch.
Timestamps have second resolution, so it rereads rows near the last read boundary.
It checks histories for changed or newly included cards, cards from Anki's recent
answer search, and cards with cached reviews from the previous read's overlap
window. This last group catches recent reviews removed by undo. The search covers
the time since the previous read plus two Anki study days of overlap. Each fetched
history replaces the prior history for its card. Older review-only edits or
syncs can require **Full Refresh**.

Metadata, membership, modification times, and the fetched histories are checked again
before acceptance. Detected changes reject the import and retain the prior cache;
these checks are not a transaction spanning all HTTP requests. Live and file
imports share mapping validation and text extraction. When Media is in use it
gets all-deck notes and cards from the same read without a second history pass.
Manual Media comparison reads vocabulary only. Source schema version is unknown
(metadata value 0) through the API.

AnkiConnect cannot enumerate orphaned review rows whose cards were deleted. Live
imports explicitly mark that count unavailable; ordinary card review history is
not truncated. The flag and import method survive caching and profile selection.
No sync, export, deck creation, repair, or scheduling actions are used for imports.
The optional API key is entered in Settings and stays in memory for the session.

## Components and transport

[MainWindow.Creation.cs](../src/AnkiStats.App/MainWindow.Creation.cs) handles input,
preview, explicit confirmation, progress, and persistence. [NoteCreation.cs](../src/AnkiStats.Core/NoteCreation.cs)
selects candidates, builds payloads, creates notes, and reconciles uncertain
attempts. [AnkiConnectClient.cs](../src/AnkiStats.Core/AnkiConnectClient.cs) implements
HTTP and profile/model/deck/inventory verification. The separately installed
AnkiConnect add-on is not bundled or copied into this repository.

The client posts JSON with action, version 6, params, and optional key to the fixed
endpoint `http://127.0.0.1:8765/`. Proxy use and redirects are disabled; each request
has a 90-second timeout. The optional key stays in memory. This native client
does not use browser CORS or send collection content to an internet service.

UTF-8 JSON is buffered into StringContent before sending so Content-Length is
known. The installed add-on rejected chunked PostAsJsonAsync requests with HTTP
400; buffering fixed that incompatibility. Responses must contain result/error.
API errors, HTTP rejection, timeout, and unreachable-service failures are reported
separately. There are no automatic request retries.

## API actions

| Action | Role |
| --- | --- |
| version | Require API 6 or later |
| getActiveProfile | Match the running profile to the imported folder's basename |
| modelNamesAndIds | Verify the Japanese model ID matches imported metadata |
| deckNamesAndIds | Enumerate stable deck IDs for live imports |
| findCards, exact did:, rated:, is:buried | Enumerate deck membership and identify recent reviews and bury state |
| getDecks | Read current physical membership to resolve filtered cards' home decks |
| cardsInfo, batches of 200 | Read current card IDs, note IDs, queue, type, lapses and modification time |
| getReviewsOfCards, batches of 200 | Read and verify histories for the cards refreshed in this pass |
| cardsModTime, notesModTime | Compare to cached stamps and detect edits during a live import |
| deckNames | Require 日本語::勉強してる |
| modelFieldNames | Require Front/English and retain all field names |
| findNotes, query empty | Enumerate the running collection's notes across all decks |
| findNotes, scoped exact-tag regex / note IDs | Find unclassified 日本語 notes without fetching already classified fields; recheck candidate membership before tagging |
| notesInfo, batches of 500 | Read current model names, fields, and tags |
| canAddNotes | Validate each candidate with Anki's duplicate protection |
| addNote | Add one explicitly confirmed note |
| unsuspend | Explicit Check unused Kanji action; batches of at most 200 matching suspended cards in the exact 漢字::Unused deck, followed by cardsInfo read-back |
| createDeck, changeDeck | Explicit Suspended sorting creates 日本語::Suspended_Low_Priority if needed and moves batches of at most 200 cards from the exact source deck, with scheduling/state read-back |
| updateNoteFields | Apply/undo displayed expression/reading corrections, or expand a vocabulary note with missing readings and definitions |
| addTags | Explicit Common/JLPT maintenance adds source Common and reference N5–N1 memberships to confirmed 日本語 links; the app button trusts existing classification and checks only new/changed unclassified notes |

Normal imports leave tags and scheduling state unchanged. The explicit
unused-kanji action updates card suspension; Suspended sorting changes deck
placement with existing scheduling retained, and classification maintenance adds
missing tags. See [ANKI functions](anki-functions.md)
for scope and interrupted-run handling. The separate [JLPT maintenance command](jlpt-tags.md)
and [Common maintenance command](common-tags.md) use additive `addTags` with profile, scope, field, and read-back checks.
Existing-note field edits use the explicit Mappings correction flow or a reviewed
vocabulary expansion.
Checks reduce stale-preview risks; they do not lock Anki against every concurrent
edit. The app rereads inventory before creation and skips/rejects detected changes.

## Prepare and preview

The UI requires a real session, successful import, current collection/settings
signature, and reference data. Japanese must map Front as expression and English
as meaning. Old reference bundles lacking preferred forms are upgraded from the
pinned public snapshot. Isolated/synthetic sessions cannot create notes.

ReadInventory verifies profile/model/deck, reads batches, checks response sizes,
and checks the profile again. LiveExclusions extracts note types mapped as
Vocabulary using imported field metadata, runs dictionary matching, and excludes
confirmed entries, possible candidates, and recorded generated identities across
all decks. Unmapped types do not become semantic matches; Anki's own validation
adds a further duplicate check.

Candidates also excludes cached confirmed/possible matches and Pending/Added
journal IDs. It shuffles within N5, N4, N3, N2, N1, then Common, deduplicates IDs
across lists, and requires a usable preferred form/gloss. Candidates are
limited to study-eligible entries: interjections (including greetings),
onomatopoeia, entries with any usually-kana sense (even with common kanji), and
curated entry 1586730 remain in the full dictionary but are
excluded from Common/JLPT study lists, totals, reports, and automatic generation.
The database policy also covers older installed reference bundles without a download.
Entries with the same preferred written word are grouped before selection; Front
lists their preferred readings and English groups numbered senses by reading.
An exact written-word match to one existing Japanese vocabulary note produces an
update, preserving its English HTML and appending missing definitions. Existing
duplicate written words are reported without edits. Generated Front text is
checked by the vocabulary parser. Prepare deduplicates written words
and calls canAddNotes until it reaches the requested count or runs out.

Preview shows concrete Front/English fields and any shortage before Create.
The Action column distinguishes Create from Update existing; the button counts
both actions. Updates retain their current decks and all unrelated fields. Exact
raw fields, profile, model and Japanese deck membership are rechecked before an
update and read back afterward. Update receipts are journaled before sending;
pending reconciliation reads their actual fields without resending a write.
All grouped entry IDs persist in receipts and matching decisions; new notes also
carry an attribution comment for each ID. A lost response never causes automatic
creation of another reading card.
Both Word Coverage and Media previews support selecting multiple rows and choosing
**Remove selected** or pressing Delete. Counts and media sentence totals update;
Create is disabled for an empty batch. Removed words are not replaced or saved as
permanent exclusions. The writer receives a snapshot of only the remaining rows,
and removal/selection controls are disabled while sending.
Cancel never adds notes. Zero eligible entries produces an exhaustion error.

## Payload and write sequence

The fixed Japanese model and 日本語::勉強してる deck are used. Every field starts
empty. HTML-encoded Front and English glosses are filled; English also receives a
hidden JMdict attribution/license/entry-ID comment. Tags contains the distinct
N5–N1 memberships of all entries retained in the new note, in N5-to-N1 order.
This is independent of the display priority (for example, Media's Common / JLPT
label). Common-only and non-JLPT notes have an empty tags array. Existing-note
field expansions retain their tags; existing-note backfill is an explicit,
separate [maintenance command](jlpt-tags.md).
Media Import reuses this writer with a ranked Completed-media candidate list,
including entries outside Common/JLPT. Available local-script sentences and source
titles are HTML-encoded into Sentence/Media when those fields exist. The preview
shows blank sentences explicitly; reference-list batches retain blank extra fields.
allowDuplicate is false and duplicateScope is collection. Existing templates
generate cards; no daily limits or schedules are adjusted.

Creation rereads inventory and verifies the field list still matches preview.
For each eligible note it checks the profile and canAddNotes again, persists
Pending, sends addNote, and persists Added with the returned ID. Requests are
sequential. The UI blocks repeated submission while sending. An error stops
further writes; successfully added notes remain and no rollback is claimed.

```mermaid
flowchart LR
    A[Preview item] --> B[Persist Pending]
    B --> C[Send addNote]
    C -->|Positive ID| D[Persist Added]
    C -->|Uncertain response| E[Stop; retain Pending]
    E --> F[Check pending additions]
    F -->|Identity found once| D
    F -->|Absent| G[Release pending entry]
```

## Recovery and matching identity

The creation records in coverage_decisions store entry ID, state, optional note
ID, and matching fingerprint. Pending and Added entries stay excluded across
restarts. Acknowledged IDs are not automatically released if notes are later deleted.

Reconcile reads live inventory and searches the existing English attribution
comment for dictionary identity. Legacy ankistats::jmdict::<ID> tags are readable,
but new notes only receive their JLPT level tags. Exactly one result becomes Added; none releases the
attempt; multiple results require inspection. This check never creates/deletes
notes. Removing old tags is supported because older generated notes also have
attribution comments. Removing both identity sources before reconciliation
weakens recovery; uncertain notes then need manual inspection.

SaveGeneratedMatches creates app-owned MatchDecision records with Origin Generated
for every grouped identity and refreshes their fingerprints after an acknowledged
expansion. Explicit prior links are retained when expanding that note. Fingerprints bind identity to expression,
readings, and normalized definition. Refresh recovers acknowledged identities
from the journal if the app closed before separately saving them. Later target
edits can make a decision stale. After a completed or partial creation batch,
the UI automatically imports a fresh snapshot with Anki still open. If that
refresh fails, it retains the creation result and reports how to retry Fast Refresh;
successful notes remain in Anki. File imports do not require AnkiConnect.

## Confirmed grammar links

Confirmed per-note grammar links from [Mappings](mappings.md) are included in live
duplicate checks across configured vocabulary and grammar note types. Current
fields must still match the saved fingerprint. Mapping review itself writes only
app-owned local decisions unless its displayed Anki correction checkbox is enabled.

## Existing-note corrections

`AnkiNoteCorrection.cs` prepares mapped expression/reading changes against the
current note and model schema, checks profile and 日本語 membership, guards raw
field values, and calls `updateNoteFields` once. The exact payload changes only
those fields; user meanings, sentence/media fields and tags are not replaced.
The operation uses the existing note ID and does not invoke card/scheduling APIs.
Simple formatting and sound markers survive targeted text replacement; ambiguous
fragmented markup is rejected. All sibling cards use the edited note fields.

The [AnkiConnect API documentation](https://github.com/FooSoft/anki-connect/blob/5b6fe5766c0e1ee476c78a9de1c085b37d817cd7/README.md#updatenotefields)
describes field updates and notes an editor-related no-op case. A fresh `notesInfo`
read verifies the intended values rather than trusting an error-free response.
Lost acknowledgements are read back without automatically repeating the write.
Receipts persist before sending; uncertain results remain Pending verification.
The dashboard's status check is read-only. Popup Undo applies an inverse receipt
only if the note's guarded fields still match. Isolated/synthetic UI sessions
cannot reach the live edit path. See [Mappings](mappings.md) for controls and
the distinction between local link buckets and actual field-edit receipts.

## Validation

`ConsolidationChecks.cs` covers grouped identities, reading-specific senses and
restrictions, existing-note preservation, duplicate reporting, stale guards,
idempotence and lost/no-op update recovery. For explicit local maintenance:

```powershell
dotnet run --project tests/AnkiStats.Checks -c Release -- --consolidate-vocabulary <reference-root> <app-data-root> local-data/consolidation
```

This reads the live collection and saves a private field preview without edits.
Append `--apply` to prepare fresh guarded receipts, expand existing notes, save
matching identities and the reference, and refresh app statistics. It creates no
new notes. Keep output under ignored `local-data/`; receipts contain personal
fields. Apply only to the user's explicitly requested collection, with Anki open.
Existing duplicate words are printed and retained. Exact raw-field receipts are
saved before writes and remain available for inspection or guarded reversal.

[NoteCreationChecks.cs](../tests/AnkiStats.Checks/NoteCreationChecks.cs) simulates
selection, spillover, exhaustion, payloads, profile changes, stale previews,
pre-write journal failure, lost responses, and attribution-based recovery independent of tags.
[AnkiTransportChecks.cs](../tests/AnkiStats.Checks/AnkiTransportChecks.cs) exercises
wire framing against a temporary loopback HTTP listener and checks HTTP rejection
diagnostics. These checks do not add real notes.
[LiveImportChecks.cs](../tests/AnkiStats.Checks/LiveImportChecks.cs) covers live
mapping/extraction, home-deck membership, changed records, cache provenance,
exclusive-lock fallback, wrong-profile rejection, and isolated-session protection.
It verifies that startup reuses a compatible live cache and skips a full import
when AnkiConnect is offline or the cache is missing, stale, or incompatible.
[FastRefreshChecks.cs](../tests/AnkiStats.Checks/FastRefreshChecks.cs) covers recent
review undo, deck moves, cache persistence, and parity with a full rebuild. Its
16,000-card scenario measures simulated AnkiConnect response sizes and importer
timing for unchanged data and 2,000 changed cards.
The check runner's `--inspect-live <profile-folder>` command performs read-only
discovery and a full live import without saving settings or creating notes.
