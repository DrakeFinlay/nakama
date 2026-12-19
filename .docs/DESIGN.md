# Nakama — Current Design

This document describes the current application and its rules. The
[roadmap](FUTURE-PLANS.md) tracks remaining work and open design decisions.
The [README](../README.md) explains setup and use.

For step-by-step operation, see the [user's guide](USER-GUIDE.md). For implementation
walkthroughs, see [how the program works](program-guide.md),
[dictionary and coverage](dictionary-and-coverage.md), and
[AnkiConnect integration](anki-connect.md).

## 1. Product and completed scope

Nakama is a local Windows desktop application for exploring a Japanese Anki
collection. Anki remains the source of truth. The app measures vocabulary
inventory, dictionary coverage, and recorded study activity, and can explicitly
create new notes for missing vocabulary.

| Area | Implemented behavior |
| --- | --- |
| Desktop | Dark WPF interface, independent font scaling for sidebar, inner tabs, page content, and tables, and a development shortcut that builds the current checkout |
| Media | Jiten vocabulary search/download, local Sudachi text analysis, Planned/Currently reading/Completed shelves, whole-collection comparison, and a title filter for the Completed mining pool |
| Setup and import | Remembered Anki profile, editable deck selections and field mappings, safe snapshots with Anki open or closed, cached recovery after failure |
| Deck profiles | Named selections, Japanese/Kanji/combined presets when available, shared mappings and time zone, synchronized active-profile selectors |
| Vocabulary | Distinct expression/reading inventory, search, sorting, supporting note/card IDs, CSV export |
| Sentences | Card and character totals, a random Japanese sentence, and an optional scan for missing words in 日本語 and its subdecks |
| Word Coverage | Overall JMdict and Common/JLPT coverage, loanword and onomatopoeia coverage, cumulative unions, clipboard table copy, Markdown reports, match corrections, and conservative stem families |
| Mappings | Review uncertain Anki and media forms, confirm grammar links, manage aliases and cleanup, and apply guarded expression/reading corrections to Anki |
| Common tagging | Explicit preview/apply maintenance script; live 日本語 and descendants, source Common membership including study exclusions, additive note tags and verified receipts |

| ANKI functions | Explicit live maintenance buttons; verified unused-kanji unsuspension, exact Suspended-to-Low-Priority sorting by existing Common/N1–N5 tags, incremental classification tagging with persistent unchanged checks, and copyable results/search |
| Note creation | Previewed batches from missing reference entries, Completed media pools, or selected words from a title on any shelf; fixed study deck, live duplicate checks, JLPT-tagged new notes, interrupted-attempt recovery through AnkiConnect |

| Reviews | Daily/weekly answer volume, Again rates and recorded response times by time bucket, card rankings |
| Calendar | Current/historical review streaks and heatmaps using a fixed 4 AM study-day cutoff |
| Time Analysis | Recorded hours, daily/weekly charts, calendar-day averages, mean/median answer time, weekday/hour tables |
| Learning Patterns | History-backed difficulty candidates, recovery groups, cross-deck comparisons, inspectable reading/form/meaning associations |
| Insights | A small library of daily discoveries, stable daily selection, seven-day repeat protection, explicit scope and calculation |

Note previews allow removing selected rows with **Remove selected** or Delete
before creation. Batch counts update and an empty batch cannot be created.
Removal is temporary and does not alter database-wide study eligibility.

Phase 1A delivered the desktop/import/inventory/review foundation. Phase 1B added
reference coverage, matching and reports, and the explicitly requested new-note
workflow. Calendar, deck profiles, time analysis, and learning patterns are also
implemented. The [roadmap](FUTURE-PLANS.md) retains the broader product directions.

## 2. Collection selection and user experience

Setup selects a local Anki profile folder containing `collection.anki2`, inspects
its metadata, maps note types as Vocabulary, Kanji, Grammar, or Ignored, and maps
expression, reading, and meaning fields. Preview precedes saving and refresh.
New, learning, review, suspended, and buried cards are included when their decks
are selected. Grammar/Kanji notes can contribute review activity without inflating
vocabulary inventory.

The [Mappings workflow](mappings.md) can explicitly link a Grammar note to one or
several dictionary entries for Word Coverage and media duplicate prevention.
Descriptive-label suggestions alone receive no credit. This does not change
inventory or learning-pattern category rules.

Selecting a parent deck includes descendants unless a more specific rule excludes
them. New descendants inherit those rules. Unrelated deck trees are not silently
included. Named deck profiles have stable IDs, names, enabled states, and their
own include/exclude rules. Field mappings and review time zone are shared.

The importer acquires the union of saved profiles once, including disabled
profiles. Disabled profiles are absent from analysis pickers and overview charts.
Switching the active profile filters the cached import without rereading Anki.
Overlapping membership never duplicates a record within one selection. Japanese,
Kanji, and combined presets are created when the corresponding trees exist;
previous selection rules are retained. Settings changes take effect with a
successful import, and a failed refresh retains the previous cache's scope.

Navigation contains Overview, Vocabulary, Word Coverage, Sentences, Media,
Mappings, ANKI functions, Reviews, Insights, Calendar, Time Analysis, Learning Patterns, and
Settings. Overview links to details and displays a review-rhythm chart for
each enabled deck profile. The
header and Calendar profile selectors stay synchronized. Daily discovery history
is separate per collection and deck-profile ID.

Startup shows cached results and attempts Fast Refresh when AnkiConnect and a
compatible live cache are available. Otherwise, it keeps the last successful
scope and timestamp. Inspection, settings preview/save, and manual refresh work
with Anki open or closed. The source profile is visible, and isolated or
synthetic sessions display a warning and a distinct window title.

Settings previews font scaling from 75% to 150% in 1% steps for the sidebar,
inner tabs, page content, and tables. Saving writes app-wide appearance
preferences to the local store independently of collection settings. Chart and
calendar graphics use their own label sizes.

## 3. Vocabulary inventory and reference coverage

### Counting units

Cards, notes, normalized vocabulary forms, dictionary entries, and stem families
are different units. A vocabulary note needs at least one included card and a
mapped nonempty expression. Multiple sibling cards do not multiply vocabulary.
Repeated notes with the same normalized expression and reading form one inventory
entry with supporting IDs. Normalization removes presentation markup, surrounding
whitespace, and conservative Unicode differences; it does not silently merge
kana/kanji variants or different dictionary entries in the inventory.

Dictionary coverage uses unique JMdict entry IDs. Accepted spelling/reading
variants can support the same entry once. Reference coverage is separate from
inventory totals and from the limited stem-family grouping.

The **All entries** coverage row uses every entry in the installed English JMdict
snapshot as its denominator. Its Known/Familiar/Combined/In database numerators
reuse existing distinct matched-ID sets for the active profile, with no extra
Anki reads or matching pass. Overview repeats the In database fraction. Entries
outside Common/JLPT membership remain part of this overall denominator.

**Copy coverage table** writes all summary rows in their current order, with
visible columns in display order, to the Windows clipboard as HTML and
tab-separated Unicode text.

| Cohort | Current definition |
| --- | --- |
| Known | Supported by vocabulary cards or confirmed grammar links in 日本語::永遠 and descendants |
| Familiar | Supported by vocabulary cards or confirmed grammar links in 日本語::勉強してる and descendants |
| Combined | Union of Known and Familiar, deduplicated by dictionary entry |
| In database | Matched vocabulary or confirmed grammar links in the active imported selection, including 日本語::Suspended and other database-only decks |

These cohorts follow deck membership regardless of queue state. Known and
Familiar can overlap; Suspended establishes neither. Excluded decks are outside
coverage statistics. The separate card/note database totals include unresolved
vocabulary too. Presence in Anki and entry coverage are not proof of mastery of
every sense, comprehension, or fluency.

### Reference sources

The app downloads pinned, checksum-verified full English JMdict data through
jmdict-simplified and corrected OpenJLPT vocabulary memberships. Common status
uses JMdict priority markers `news1`, `ichi1`, `spec1`, `spec2`, and `gai1`.
OpenJLPT's corrected classifications were explicitly chosen over exact live
Jisho tags where they differ. Exact Jisho parity is not claimed. Source versions,
attribution, rules, and unlinked source-row counts are inspectable.

Each Common/N5–N1 denominator counts unique available linked dictionary entries.
Study eligibility excludes interjections (including greetings), onomatopoeia,
entries with any usually-kana sense (even with common kanji), and
curated JMdict entry 1586730 from Common/JLPT numerators, denominators, reports,
and the default Word Coverage batch. All entries and overall database totals retain them.
See [eligibility and legacy reference support](dictionary-and-coverage.md).
An entry may have multiple memberships. Cumulative rows use unions: Through N3
means N5 ∪ N4 ∪ N3. Unlinked JLPT rows are disclosed and excluded rather than
assigned guessed identities. Reinstall reuses pinned snapshots; newer pins
require an app update. Failed downloads preserve the previous reference.

Vocabulary-type coverage uses those same confirmed database IDs against raw
JMdict common flags and full-dictionary category totals. The dedicated loanword
batch uses that category and the live creation checks. See
[classification and batch rules](dictionary-and-coverage.md#vocabulary-types).

### Matching and correction

Vocabulary cards use dictionary forms. The parser supports whole-word and segment
furigana, whitespace before annotations, numeric headwords, and explicit alternative
readings such as `昨夜[ゆうべ・さくや]`. Written script is preserved before kana-folded
fallback. Dictionary spelling/reading restrictions apply. Separated phonetic
segments join only when no alternative matches separately and a unique exact-form
dictionary reading supports the joined result. Incidental words in example
sentences do not contribute vocabulary coverage.

Any one compatible spelling/reading and one supported sense suffice. `ありがとう`
and `有難う` are alternatives, as are the readings of an entry such as `はい`;
all permutations and all glosses are not required. Explicit alternatives can
support multiple entries; repeated readings of one entry count once.
For vocabulary notes with explicit alternatives, valid saved manual/generated
links retain independently confirmed exact reading matches. A single saved ID
therefore cannot hide another declared reading from tracking or duplicate checks.
Exclusions, stale decisions, and unresolved/near matches retain their review rules.

English-definition evidence resolves Japanese-compatible homophones using
normalized phrases and limited short-phrase containment. It preserves negation,
rejects generic or tied evidence, and never matches a Japanese-incompatible entry
on English alone. A unique Japanese match with unverified English wording retains
coverage with a Definition warning. Paraphrases are not presumed incorrect.

A unique exact kanji spelling can retain coverage with a Reading warning for one
reading edit when readings have at least four characters. Supported edits are
substitution, insertion, deletion, and adjacent transposition. Headwords are never
fuzzy-matched, and equally close candidates remain unresolved. Partial matches
credit only resolved reading alternatives. Warnings remain inspectable in Needs
review; ambiguity does not silently increase coverage.

Match review supports choosing candidates, entering verified JMdict IDs,
explicitly linking multiple studied alternatives, excluding a note, and resetting
a correction. Decisions are collection/note-specific and app-owned. Current
fingerprints include expression, readings, and English definition; changes or
removed dictionary IDs require review. Older fingerprints remain readable.
Created notes retain their recorded dictionary identity with the same staleness
checks. Local link corrections do not modify Anki. The Mappings popup also supports
explicit expression/reading edits via AnkiConnect, defaulted on only for changed
ordinary vocabulary proposals. Grammar/descriptive labels keep local-only defaults.
Original values are checked, edits are journaled and read back, meaning is retained,
and the saved link uses the corrected fingerprint. See [Mappings](mappings.md) for
the confirmation, Undo and bucket definitions.

Stem families cover confirmed Combined entries. 報う／報いる／報われる form one
curated family while remaining separate dictionary/inventory entries. Other
entries stay separate unless explicitly assigned a shared family label. No broad
family inference is made from shared kanji, glosses, or morphology. Family labels
never alter reference coverage, and unresolved relationships limit family totals.

Markdown reports are generated on request to a chosen file. They distinguish
Not covered by Known/Familiar from Absent from imported database, and possible
matches from entries with no supporting vocabulary. Reports include lookup forms,
optional spelling/reading alternatives, glosses, IDs, source versions, and scope.
Unresolved candidates are not presented as proven absent.

### Sentence statistics and missing words

The file and live importers collect cleaned text from fields named exactly
`Sentence` on any note type in 日本語 and its subdecks. That scope is independent
of the active profile. The cached overview counts cards whose field contains
Japanese text. Character totals count visible text elements per card, including
punctuation, and exclude whitespace, markup, and furigana. Sibling cards each
contribute to the totals. The random sample draws from distinct Japanese
sentences. Older caches need a refresh to supply these fields.

**Find missing words** reads the Japanese deck tree and its mapped vocabulary
on demand, without fetching review histories. It tokenizes locally using
SudachiPy and SudachiDict-core, with one contribution per note. Comparison uses
exact JMdict forms and readings, saved matching decisions, and confirmed grammar
links. Confirmed existing entries, including suspended vocabulary, are excluded.
The results show Common/JLPT and other missing entries, and a review list for
unresolved forms or possible Anki matches. Rows show occurrence counts and an
example when available. Incidental sentence tokens contribute no Word Coverage
credit. The scan and its results stay local.

### Media coverage and title scope

Media caches Jiten vocabulary or local Sudachi analysis by corpus. The
whole-collection comparison uses mapped Anki notes across all decks, including
suspended vocabulary. The Import tab ranks resolved missing entries by title
count, then occurrence count, within the Common/JLPT pool or the pool outside
both lists. The title picker defaults to all Completed titles and can narrow
the aggregate to a subset for the current session. The minimum title count
defaults to 1 and applies within that selection. Common/JLPT candidates require
the saved minimum occurrences across selected Completed corpora (default 2);
filtering happens after aggregation so two single uses in separate works qualify
at the default. Individual title eligibility and mining percentages apply the same
minimum within that title. Settings → Media preferences saves the positive whole
number independently of collection import settings. Saving recalculates Media
immediately from cached counts without a restart, refresh, or download. Manual
Word list selection and the explicit Uncommon pool retain their existing rules.
Both use the reference study exclusions. Possible Anki matches stay out of the missing
pool. A single title's Word list supports selection on any shelf.
[Media guide](media.md)

## 4. Explicit new-note creation

A positive requested number selects random unique missing entries. JLPT / Common
uses N5 → N4 → N3 → N2 → N1 → Common, skips loanwords at every tier, and
deduplicates overlapping memberships while spilling into subsequent tiers. The
loanword batch shuffles only the selected common or non-common pool and creates
new notes. Confirmed database entries, unresolved
possible matches, live duplicates, and pending/acknowledged creation identities
are excluded. A smaller remainder is offered when necessary; no eligible entries
produces an explicit exhaustion error.

Preview displays the concrete batch before an explicit Create action. New notes
always use the existing Japanese note type in 日本語::勉強してる. Front uses a
JMdict common written form with a compatible reading, or kana for usually-kana
entries/common kana alternatives: `食べる[たべる]`, but `ありがとう`. These are
dictionary preferences, not a measured frequency ranking. English contains
condensed glosses and a hidden attribution/entry-identity comment. Entries with
identical preferred written words share one note with explicit reading alternatives
and numbered senses under each reading, respecting sense restrictions. Every
covered dictionary ID receives credit once. A unique existing Japanese note is
expanded in place, preserving its English content and appending missing
reading/definition blocks. Preview distinguishes updates from additions; exact
field guards, journaling and read-back verification protect updates. Existing
duplicate words are reported without edits. Word Coverage
batches leave other fields, including Sentence and Media, blank. Media Import
batches can include a genuine locally analyzed source sentence and source titles
in the corresponding fields; unavailable sentences remain blank and visible in
preview. See [Media](media.md) for Completed-title filtering and selection-based
imports from an individual title on any shelf. New notes receive the union of
their retained entries' plain N5–N1 reference tags; Common-only and non-JLPT words
receive no level tags. This also applies to Media creation. Anki's templates
determine the number of generated cards; daily limits and schedules are unchanged.

Anki must be open on the imported profile with AnkiConnect enabled. Requests use
API v6 at `127.0.0.1:8765` with buffered JSON and Content-Length. An optional API
key stays in memory. The app checks profile, imported Japanese model ID, fields,
and destination deck, reads all live notes for mapped-vocabulary duplicate
analysis across the entire collection, and rechecks before creation. This live
scope is broader than the active profile's coverage statistics.

Each attempt is journaled locally before sending. Acknowledged IDs and matching
fingerprints persist. Uncertain responses stop the batch without automatic write
retries. Check pending additions reads live identities to acknowledge existing
notes or release absent attempts; it creates/deletes nothing. Hidden attribution
supports recovery without tags; legacy identity tags remain readable and may be
removed from old notes. Refresh recovers acknowledged matching identities from
the journal if the app closed before saving them separately.

Creation automatically refreshes the import after a completed or partial batch,
with Anki still open. Refresh failure preserves the creation outcome and offers
manual Refresh recovery; coverage comes from imported records. Existing-note
expansions preserve tags, decks, schedules, other fields and review history.
Isolated/synthetic sessions cannot write notes. The first preview can upgrade
the pinned reference data to include preferred study forms and restricted senses.

## 5. Review and study-time measurements

All scoped review metrics join historical events to included, currently existing
cards. Deck attribution reflects current membership, not historical deck placement.
Unresolvable deleted-card events are excluded from scoped results; collection-wide
orphan counts are disclosed. Learning, ordinary review, relearning, filtered/cram,
and administrative records remain distinct. Unknown, invalid, and future records
do not silently enter eligible measures.

| Measure | Definition |
| --- | --- |
| Overview total answers | All eligible rated-answer kinds, with learning/review/relearning/filtered breakdown |
| Overview Again rate | Again ÷ ordinary-review answers |
| Review volume | Daily/weekly counts in the selected rated-answer scope and date range |
| Review time buckets | Again rate and median positive recorded answer duration for the selected scope, with sample counts |
| Card rankings | Ordinary-review-event totals and Again answers, separately from Anki's current lapse counter |

Reviews offers All history, Last 30 days, and Last 90 days. Local time buckets
are 00:00–05:59, 06:00–11:59, 12:00–17:59, and 18:00–23:59. The configured time
zone handles daylight saving; historical travel time zones are unavailable.
Fewer than 30 eligible answers is labeled limited data. Empty denominators show
No data. Differences are descriptive and do not establish causal study advice.

Calendar uses consecutive rated-answer study days with a fixed 4 AM cutoff in the
selected time zone. A complete empty day breaks a streak; the current day remains
open until its next cutoff. Historical streak ranges span years and wrap at
whole-week boundaries into vertically stacked Sunday–Saturday sections. Available
width determines the number of weeks per section; resizing reflows the calendar.
Each section repeats weekday and month labels. One drawing surface shares its
layout geometry with pointer selection and keyboard scrolling to the selected
day. Heat colors use five shades within blue
(1–499), purple (500–999), and gold (1,000+) bands; gold scales to the selected
streak's maximum. Custom Anki cutoffs are not imported. Reviews and existing daily
insights retain midnight-based calendar dates.

Time Analysis sums positive recorded durations in 64-bit milliseconds across all
eligible rated kinds. Ranges are All history, Last 30 days, Last 90 days, and Last
6 months; six months starts on the current study date minus six calendar months,
inclusive. Daily/weekly charts include averages and exact tables. Weekdays use
4 AM study dates; hour buckets use local clock hours and combine repeated DST
hours. Weeks run Monday–Sunday. Mean/median use positive-duration answers only;
missing durations retain their activity counts.

Calendar-day averages include zero-review days from the later of the selected
start or first available answer through today. Weekly averages equal seven times
the daily average. Today and edge weeks can be partial. No positive durations
means No data. Durations are Anki's recorded, potentially capped answer times,
not uncapped wall-clock study time.

Learning Patterns flags at least three historical Again answers during ordinary
reviews. It distinguishes reconstructed all-history/six-month counts from current
Anki lapse counters. 永遠 is known context and excluded from difficulty rankings;
Seen in Immersion is ignored. 日本語::Suspended and 漢字::Relearn are recovery
cohorts even without enough history; 漢字::Unused and Grammar are excluded.
Recovery placement alone is not evidence of repeated failure.

Cross-deck analysis uses imported Japanese and Kanji trees regardless of the
active card-list scope. It compares explicit readings, reliably aligned
single-kanji furigana, one-character written-form differences, and normalized
English gloss overlap. Generic glosses and kana endings are suppressed. Findings
require distinct history-flagged words, with up to 150 ranked groups per type.
Below-threshold meaning cards need at least ten ordinary answers for a
vocabulary-only comparison. Ambiguous compound readings remain unresolved.
Supporting IDs, reasons, counters, and recent answers are inspectable. These
associations cannot identify which component caused a failed answer.

## 6. Daily discoveries

The implemented small insight library uses available vocabulary/review facts,
including card rankings, busiest dates and weekdays, midnight-based streaks,
time-bucket shares, consistency, and repeated vocabulary notes. Each observation
explains its calculation, scope, date range, time zone, and answer kinds.
Consistency includes inactive dates in its stated first-to-last-answer span.

A topic stays stable for the local calendar date while refresh updates its values.
Persisted history prevents repetition within seven calendar days, separately per
collection/deck-profile ID. A timer checks day changes. Insufficient data or an
exhausted eligible pool produces an explanation instead of fabricated findings.
The larger insight library and frequency-backed rarity findings remain roadmap
items rather than completed features.

## 7. Import safety, persistence, and networking

[ANKI functions](anki-functions.md) is a separate explicit write path through
AnkiConnect. Check unused Kanji reads Front fields throughout 日本語 and
unsuspends matches physically in the exact 漢字::Unused deck. Suspended sorting
moves only cards physically in 日本語::Suspended that lack an existing plain
Common/N1–N5 tag; child and filtered decks are excluded. The destination is
日本語::Suspended_Low_Priority, created if necessary. It does not classify notes
first, and verifies deck changes with queue/scheduling and note content retained.

Classification maintenance searches the full 日本語 tree for notes without any
of the six plain classification tags. Existing classification is trusted. Only
new/changed candidates fetch fields and use the standard matcher and saved
links. Source Common/JLPT flags bypass study-list exclusions. Nonclassifiable,
unresolved and unmapped checks persist by collection/note, Anki modification
time, reference/mapping context and saved-link decision. Nearby timestamp
boundaries are rechecked. Tagged notes are omitted by Anki on future runs.
No bookkeeping tags are written. These actions ignore statistical deck-profile
exclusions, verify live profile/fields/scope before writes and read back outcomes.
Failures retain partial results without automatic retries. Isolated/synthetic
sessions are blocked. Copyable run results last for the app session; only the
classification-check history persists in app-owned SQLite.

The file importer copies idle collections under an exclusive read-only handle
and refuses nonempty journals. SQLite opens only the private copy, never the
original collection or source sidecars. When Anki holds the file or has an active
journal, CollectionReader falls back to read-only AnkiConnect enumeration. Live
imports verify the running profile, preserve home-deck membership, and reject
detected record changes before replacing the cache. The file and live readers
share mapping validation and text extraction. API reads span multiple
requests, so they are not a database transaction. Orphaned review counts are
unavailable via that API and explicitly labeled. Isolated/synthetic sessions
cannot fall back to the user's Anki. Supported file collection
schemas are 11 and 18. The compatibility adapter handles required metadata and
collations without launching Anki's collection API. Successful imports replace
the app cache transactionally; failures retain previous results. Temporary copies
and sidecars are cleaned up. Source files are never repaired, migrated,
checkpointed, or written directly.

Fast Refresh reuses a versioned live index of card and note details and
modification times stored with the last successful projection. It checks current
membership and replaces complete histories for changed cards and recent review
candidates, including recently reviewed cards from the previous cache that no
longer appear in Anki's recent search. Full Refresh rebuilds the baseline and
reads all scoped review history. Media uses all-deck note/card data from the same
refresh and needs no review history. See [live refresh modes](anki-connect.md#refresh-modes).

Settings, the latest imported data, reference bundles, personal matching/family
decisions, creation journals, and insight history live in per-user AnkiStats app
data. Historical knowledge snapshots are not stored. User paths, note content,
collections, settings, exports, and generated analysis do not belong in this
public repository. Tests use marked synthetic data; real-data audit output stays
local and private.

CSV exports use current filters, UTF-8, quoting, and spreadsheet-formula protection.
Markdown exports carry reference attribution. Neither path executes note HTML or
JavaScript, imports media, or follows remote content in fields.

There is no telemetry or cloud account. Internet requests download explicit public
reference snapshots and selected media vocabulary/metadata/artwork without collection content; live importing and note creation
talk to loopback AnkiConnect. Cached analysis and matching work offline after reference installation.
Reference data and derived lists retain source/version and CC BY-SA attribution;
see [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md). Newly created notes can sync
normally when Anki itself synchronizes.

## 8. Implementation and validation

The implementation uses C#, .NET 10, WPF/XAML, and Microsoft.Data.Sqlite. WPF draws
charts directly. Code-behind partials coordinate the desktop UI; the Core library
contains import, analysis, matching, persistence, and AnkiConnect behavior. The
check runner exercises Core without requiring real Anki. There is no web backend.
Optional local sentence and media analysis uses a separate Python/Sudachi
installation. Online media vocabulary comes from Jiten. Reference data is a
compressed local JSON index. App-owned settings and cached imports use SQLite.

Long operations run off the UI thread and tables use virtualization. The normal
development shortcut rebuilds/publishes the current checkout before opening;
standalone packaged builds are snapshots. Self-contained Windows builds include
the runtime and accompanying notices. Performance must be measured before making
startup/refresh timing promises; no benchmark guarantee is claimed.

Validation covers metric scopes, dictionary variants and definitions, corrections,
preferred forms, tier spillover, duplicate prevention, interrupted writes,
HTTP request framing, source integrity, locking/WAL failures, schema rejection,
time boundaries, exports, cache isolation, sentence projection and matching, and
completed-title filtering. UI checks use isolated sessions.
Live AnkiConnect preview was verified, and the user tested actual creation.
The combined application changes passed a Release build, 488 repository checks,
and three optional Sudachi tokenizer checks on November 17, 2026.

Follow the [development workflow](development-workflow.md) for branch,
validation, commit, and PR steps. Full installation infrastructure, hosted CI,
and automated releases are not configured. See the [repository structure](repository-structure.md)
and [tools guide](tools-used.md) for code responsibilities and commands.
