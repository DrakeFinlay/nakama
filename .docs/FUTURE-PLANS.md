# Nakama — Future Plans

This roadmap records completed milestones, planned work, and open decisions.
[Current design](DESIGN.md) describes implemented behavior, and the
[README](../README.md) explains setup and use.

## Completed since Phase 1B

- **ANKI functions.** A sidebar page hosts explicit maintenance buttons.
  Check unused Kanji compares Front fields across the full Japanese vocabulary
  tree and unsuspends matches in 漢字::Unused, with per-card results for review.
  Suspended sorting moves cards without existing Common/N1–N5 tags to Low
  Priority. Incremental classification tagging trusts existing tags and remembers
  unchanged unclassified checks, including words that need neither tag.
  [Maintenance guide](anki-functions.md)

- **Nakama branding.** The window, packaged executable, and launcher use Nakama.
  The app continues to load saved profiles and data from its existing app-data
  folder. See [branding and compatibility](branding.md#names-and-compatibility).
- **Fast Refresh and Full Refresh.** Fast Refresh uses a persisted live cache
  and the existing AnkiConnect setup to check changed cards and notes and
  reconcile recent reviews. Startup only attempts a live Fast Refresh and keeps
  the saved results and timestamp when it cannot run. Full Refresh rereads the
  complete available history for the saved deck scopes. Media shares the refresh's
  all-deck vocabulary snapshot without a second review-history import. See
  [refresh modes](anki-connect.md#refresh-modes).
- **Sentence analysis.** The cached Japanese deck tree supplies card and
  character totals and a random sample. An on-demand local Sudachi scan finds
  missing Common/JLPT and other entries and flags uncertain matches.
  [Sentences guide](USER-GUIDE.md#explore-anki-sentences)
- **Media mining.** Import can aggregate all Completed titles or a selected
  subset. The Word list supports single-title batches on any shelf.
  [Media guide](media.md#browse-and-import-missing-words-from-completed)
- **Desktop and reporting.** The coverage table copies as HTML and tab-separated
  text. Settings saves independent font sizes for sidebar, inner tabs, page
  content, and tables. [User's guide](USER-GUIDE.md#customize-font-sizes)

## Refresh performance follow-ups

Measure refresh on representative live collections, including a review session
that changes about 2,000 of 16,000 cards. Separate API enumeration, history
transfer, cache persistence, profile analysis, and media matching when profiling.
In the [synthetic 16,000-card check](../tests/AnkiStats.Checks/FastRefreshChecks.cs),
Fast Refresh with 2,000 changed cards matched Full Refresh while receiving
3.80 MB of simulated AnkiConnect responses versus 17.94 MB for Full Refresh.
An unchanged pass received 1.73 MB. End-to-end timing on a live collection
remains open.

An optional read-only Anki companion add-on is deferred. Revisit it if older
review-history changes need incremental reconciliation. Consider caching derived
matching and analysis by collection, mapping, reference, and rules versions if
the live benchmark shows those stages dominate.

## 1. Remaining mining opportunities in current media

Initial whole-title media support is implemented; see [Media](media.md) for
online/local acquisition, agreed mining criteria, metrics and current limits.
The proposals below retain longer-term context; unread-position tracking and
broader media candidate sources remain unimplemented. The initial corpus is F/SN;
Common ∪ JLPT is eligible subject to the reference study exclusions and at least
the saved minimum word occurrences in the title (default 2, configurable under
Settings → Media preferences). Completed-title selections combine occurrences before
applying this threshold. Presence in any mapped Anki deck counts as mined.

Nakama shows the remaining eligible vocabulary candidates for each title and
provides an inspectable list. The comparison updates after a successful refresh.

Treat “remaining cards” as unique eligible vocabulary candidates; separately
explain how many Anki cards the resulting notes might generate. Repeated word
occurrences and sibling cards must not inflate the candidate count.

The frequency threshold is configurable and applies immediately when saved.
Further criteria could include optional name exclusions.
The implemented default is study-eligible Common ∪ JLPT
with at least two occurrences, and Suspended counts as present. Ambiguous source analyses
and possible unresolved Anki matches remain separate from remaining candidates.

Distinguish whole-title opportunities from words in the unread portion. The
latter needs reading progress and ordered script segments or another reliable
position mapping. Without that information, report whole-title coverage rather
than assuming what remains unread. Manual versus integrated progress tracking
remains an open decision for unread-portion analysis.

### Media Import follow-ups

Extend multi-title aggregation to Currently reading and Planned works. Add
alternative ordering controls and let the user review multiple source sentence
occurrences. Evaluate additional permitted script sources and configurable
destination decks and note types. Preserve unique-entry counting, inspectable
source provenance, live duplicate checks, and interrupted-write recovery.
Note creation continues to require an explicit Create action after preview.

## 2. Extend missing-vocabulary discovery in Anki sentences

The [Sentences page](USER-GUIDE.md#explore-anki-sentences) can scan existing
`Sentence` fields in 日本語 and its subdecks on demand using local Sudachi.
It compares resolved JMdict entries against that deck tree and separates
Common/JLPT, other missing words, and uncertain matches. Bringing
eligible words into the new-note flow remains planned.

Build on the existing local Sudachi/JMdict pipeline. Improve inspection of
supporting notes and individual sentence occurrences, retaining source positions
and parts of speech where needed. Extend the comparison to
show Known, Familiar, and database-only coverage alongside missing and uncertain
entries, with one row per resolved dictionary ID. Incidental sentence vocabulary
continues to contribute no credit to Word Coverage.

Let users prepare eligible batches from sentence results and reuse the
preferred forms, live duplicate checks, preview, explicit Create action, and
interrupted-write recovery. Candidate ordering, whether to include supporting
text in new notes, and how to choose among occurrences remain open. Explore
automatic candidate discovery and batch preparation after the on-demand flow
is in place. Keep analysis and supporting text local.

## 3. Expand sentence statistics

The Sentences overview shows card and character totals for 日本語 and its
subdecks and samples a random Japanese sentence. Extend it with:

- Notes with a nonempty sentence field, empty fields, extracted sentence count,
  and distinct normalized sentences. A field may contain several sentences;
  duplicate notes and sibling cards must not multiply distinct-text totals.
- Total analyzed word occurrences (tokens) and unique vocabulary entries (types).
  Define handling of punctuation, particles, auxiliary verbs, numbers, names,
  and unknown tokens so “total words” has a reproducible meaning.
- Sentence-length distributions, average/median length, repeated sentences,
  analysis failures, and unresolved vocabulary.
- Known/Familiar/database coverage, missing words, and Common/JLPT breakdowns.
  Separate unique-entry coverage from occurrence-weighted text coverage and
  display both denominators.

Support inspection by note type, deck profile, and eventually title where reliable
media provenance exists. Define sentence splitting and normalization first;
record analyzer/dictionary versions so reanalysis can explain changes. Text
coverage must not be presented as a comprehension score.

## 4. A library of consumed media

The Planned, Currently reading, and Completed shelves, cover images, and current
vocabulary summaries are implemented in [Media](media.md). Historical baselines
and richer coverage breakdowns below remain future work.

Show covered/total unique vocabulary and percentages for Known, Familiar,
Combined, and In database. Offer separately labeled token-weighted coverage when
occurrence counts exist. An imported percentage without its word list and
denominator is a historical reported value, not an independently recomputed metric.

Recompute against current Anki data when the word list is available. Distinguish
coverage now from coverage when the work was consumed; the latter requires a
saved baseline or historical snapshot. Show unresolved counts and source versions.

Support user-supplied artwork and a text fallback. Investigate artwork/metadata
providers, acquisition, formats, and permissions when integrating each source.
Identifying a work should not depend on its icon being available.

## 5. Analyze prospective media

The first supported integration is Jiten vocabulary acquisition, with local
text/Sudachi analysis as a fallback. Initial media types are VNs, anime and books.
See [Media](media.md) for current source support and optional local-script
sentences. Broader sources, formats, and media types are still open.

Let the user select future games, anime, novels, manga, or other works. Obtain
available scripts/subtitles/text through supported integrations, perform
morphological analysis, build unique vocabulary lists, and compare them against
the app whenever analysis runs with refreshed Anki data.

Integrated acquisition and analysis is the preferred experience. Evaluate
additional providers, script sources, formats, and permitted use when each
integration begins, including extraction from supported game archives.

Extend the existing local corpus cache with route or episode coverage, source
revision, analyzer configuration, and dictionary versions where available.
Label partial scripts as partial.

Add shared views for comparing prospective titles using the existing missing
lists and Common/JLPT counts, with sample contexts and occurrence-weighted
coverage where available. Reuse the sentence-analysis cohort definitions and
ambiguity rules.

## 6. Other unimplemented product directions

These carry forward the earlier design's longer-term ideas.

| Area | Remaining work and boundaries |
| --- | --- |
| Reference alignment | Further Jisho comparisons when usable permitted data exists; retain the explicit choice of corrected OpenJLPT classifications rather than silently reverting to Jisho tags |
| Stem families | Expand limited curated/manual relationships with explainable evidence; shared kanji or glosses alone are insufficient |
| Grammar | Count distinct explicitly mapped patterns such as passive, causative, and conditional; conjugation practice alone does not establish exhaustive knowledge |
| Kanji | Separate vocabulary-derived kanji from dedicated study; distinguish supported recognition, reading, and writing claims; evaluate data such as KANJIDIC2 when needed |
| Knowledge filters | Add young/mature or history-based filters alongside named-deck cohorts without silently redefining existing statistics |
| Goals and forecasts | User-defined vocabulary/other metric targets and forecasts with visible assumptions; historical progress may need snapshots |
| Review analysis | Broader review views, configurable time buckets and study-day preferences where supported, and interpretation grounded in recorded data |
| Insight library | Grow toward the original approximately 80–150 distinct useful templates; avoid cosmetic duplicates and retain scope/sample explanations and repeat protection |
| Rarity insights | Establish a documented frequency source before ranking rare words; JMdict common status is not a rarity ranking |
| Knowledge snapshots | Optional aggregate baselines with reference/scope changes explained for meaningful historical comparisons |
| Broader knowledge profile | Explore a wider profile or fluency-related estimate only with defined evidence and limits; list/text coverage alone is insufficient |
| Language and packaging | Consider bilingual interface labels and a fuller installer/release process; current deployment is a Windows app folder and shortcut |

A standalone local dictionary app remains a separate future project. Bulk
classification/tag updates on existing Anki notes remain outside the implemented
new-note workflow and need their own explicit scope.

## 7. Suggested sequence and decisions to settle

Sentence-field import, basic statistics, and missing-word inspection are
implemented. Add candidate batch preparation using existing creation safeguards.
Reuse that foundation in the existing Media library for unread-position tracking
and broader source integrations. This is a
dependency-based proposal, and the release order is open.

Before extending the pipeline, settle mining criteria, how to refine sentence
splitting and dictionary matching, reading-progress input, and source-sentence
copying into new notes. Define unique-entry and token
denominators before publishing percentages. Private scripts, sentences, paths,
artwork, and derived personal statistics stay outside the public repository.
