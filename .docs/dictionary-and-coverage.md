# Dictionary matching and Word Coverage

Word Coverage matches intended vocabulary fields to dictionary identities. It is
not a standalone dictionary browser or sentence tokenizer. See [the user's guide](USER-GUIDE.md#use-word-coverage)
for controls and [DESIGN.md](DESIGN.md) for metric definitions.

The [Mappings dashboard](mappings.md) also reviews descriptive grammar fronts and
unresolved media forms. Grammar requires per-note approval; confirmed links use
the same dictionary-entry and deck-cohort rules. Exact label aliases produce
review suggestions only. Deferred notes retain possible-match protection without
receiving confirmed coverage.

The **All entries** row uses the installed reference's entry count as its
denominator and the existing distinct Known/Familiar/Combined/Database sets as
numerators. It includes non-common, non-JLPT entries and follows the active deck
profile. No additional dictionary matching pass or Anki access is needed. Exports
for that row include all reference entries that meet the chosen missing-word
criterion; this potentially large report is generated only when requested.

Common/JLPT rows, their cumulative unions, missing-word reports, and the default
Word Coverage batch share a database-wide study eligibility rule.
Entries with any JMdict interjection (`int`), onomatopoeia (`on-mim`), or
usually-written-in-kana (`uk`) sense are
excluded, including greetings and entries with another non-interjection sense.
JMdict **1586730**, 粗／荒／アラ (fish remains, flaws, chaff), is also explicitly
excluded. Usually-kana entries are excluded even when a kanji form is marked
common. This covers よす (1310600), くるむ (2831360), よこす (1013140),
またぐ (1267830), かっこ (1208240), and れんが (1559090), as well as other
usually-kana entries such as りんご. Kana script alone, length, and English
gloss wording are not exclusion tests.

The note preview also lets you select one or more rows and choose **Remove
selected** (or press Delete). This trims only the current batch, updates its
counts, and disables Create if no words remain. It does not change the global
acceptable learning-word dataset; removed words can appear in another preview.

Excluded entries remain searchable/matchable dictionary identities and contribute
to **All entries**, overall database totals, and existing-note tracking. Their
source Common/JLPT memberships are preserved, but they contribute to neither
numerators nor denominators of the study-list table. The same eligibility
classification is used by Media's Common/JLPT grouping; explicit Media creation
from the Other group remains available. Existing Anki notes are retained.

New bundles retain a study exclusion reason. An embedded ID/reason index from the
pinned, checksum-verified snapshot applies the rule to older installed bundles
without a download. Regenerate it when changing source pins or the policy with
`pwsh -File scripts/build-coverage-study-exclusions.ps1 -DictionaryZip <pinned-archive>`
(PowerShell 7 or newer).
The index is derived JMdict data under the attribution and CC BY-SA terms below;
`CoverageStudyEligibility.Classify` and the generator use the same sense-tag rule.

## Vocabulary types

Vocabulary types uses the full installed reference and the active profile’s
confirmed **In database** IDs. **Common in Anki** restricts both counts to the
source common flag, before applying the default Common/JLPT study rules.
**All in Anki** uses the whole category. **Share of JMdict** divides the whole
category by the size of the installed English JMdict snapshot.

An entry with any `on-mim` sense counts as onomatopoeia or a mimetic word.
Loanwords require a katakana preferred form. Recorded foreign sources include
Japanese coinages made with foreign words. Where origin is absent, the app uses
entries with only katakana forms, excluding tagged mimetics, interjections, and
proper names from this spelling rule. These counts are estimates because the
dictionary does not record every origin and katakana has several uses.
See [JMdict field definitions](https://www.edrdg.org/jmdict/jmdict_dtd_h.html).

Reference downloads store the derived categories and a classification version.
Older bundles continue to support the regular coverage and matching views. Select
**Download / reinstall reference data** to enable the new counts, word browser,
and loanword batches. Nakama also updates older reference data when you preview a
batch. **Preview JLPT / Common** skips classified loanwords at every tier. **Preview
Loanwords** shuffles the selected common or non-common pool of loanwords with
usable study forms, including usually-kana entries. It uses the existing live
duplicate checks and journal, and only creates new notes.

## Source acquisition and storage

[CoverageReferenceStore.cs](../src/AnkiStats.Core/CoverageReferenceStore.cs) pins
jmdict-simplified English release 3.6.2+20261026175559 and OpenJLPT revision
0d1d3410bec90bd4098a7c72de820543cb4f707c. Download retrieves fixed public URLs and
verifies SHA-256 for the dictionary archive and five level lists. Requests contain
no note text, personal paths, or collection statistics.

Build retains JMdict IDs, spellings, readings with spelling restrictions,
distinct English glosses condensed into a string, English sense groups with their
spelling/reading restrictions, common flags, linked JLPT memberships, and preferred
study forms. Sense groups format study notes; they do not provide exhaustive
semantic analysis. Common status follows the selected news1/ichi1/spec1/spec2/gai1 priority
rule. OpenJLPT links by JMdict ID; missing/unavailable links are counted and
excluded rather than guessed. Corrected classifications intentionally take
precedence over exact live Jisho tags.

Save validates IDs, readings, and levels, writes compressed JSON to a temporary
file, then replaces reference/coverage-reference-v1.json.gz under app data. A
failed download preserves the prior bundle and personal corrections. Reinstall
reuses pinned sources. New snapshots require updating pins/hashes and reviewing
classification/matching changes. Metadata retains source versions, dictionary
date, excluded source-row counts, attribution, rules, and preferred-form version.
See [third-party notices](../THIRD-PARTY-NOTICES.md) for derived-data license terms.

## Parsing and Japanese candidate selection

[VocabularyExpression.cs](../src/AnkiStats.Core/VocabularyExpression.cs) parses
mapped expression/reading fields and preserved source expression text. It supports
word[reading], segment furigana, whitespace before annotations, numeric headwords,
and alternative readings such as 昨夜[ゆうべ・さくや]. It does not tokenize Sentence.

[VocabularyMatcher](../src/AnkiStats.Core/VocabularyCoverage.cs) builds an in-memory
reference-form index. Lookup preserves written script before kana-folded fallback,
so a katakana loanword does not automatically become a hiragana homophone.
Dictionary restrictions determine whether a reading applies to a written form.
Explicit alternatives are resolved separately: several readings may support one
entry once or different entries independently. Phonetic segments join only when
none match separately and a unique exact-form dictionary reading verifies the join.

A bracket-only card such as `白馬[しろうま・はくま]` supplies both readings for
tracking and new-note exclusion. Valid saved manual or generated single-entry
links retain other independently confirmed exact matches from explicit vocabulary
reading alternatives. They do not infer unlisted readings or credit ambiguous or
near matches. Explicit exclusions and stale-decision handling still apply. Live
duplicate checks use the same matching rule at preview and creation, including
when the imported snapshot predates the multi-reading card.

## English evidence and uncertainty

[DefinitionMatcher.cs](../src/AnkiStats.Core/DefinitionMatcher.cs) compares normalized
English phrases: exact phrases outrank limited containment of short phrases,
negation is retained, and generic/tied evidence is suppressed. This is local
matching logic, with no model/API or guessed synonyms. Meaning cannot select a
Japanese-incompatible entry. はい with “yes” can identify the yes entry without
crediting 灰 or 肺.

A unique Japanese match with unverified English wording retains coverage with a
Definition warning. An exact kanji spelling can retain coverage with a Reading
warning when one uniquely supported reading differs by one edit and readings
have at least four characters. Edits include insertion, deletion, substitution,
and adjacent transposition. This is not fuzzy headword matching; ties and larger
discrepancies remain unresolved.

| Result | Effect |
| --- | --- |
| Matched / Corrected / Generated | Confirmed dictionary IDs contribute to their supported cohorts |
| Reading / Definition warning | Confirmed portions can contribute while remaining visible for review |
| Partial | Only confirmed alternatives contribute |
| Ambiguous / Unmatched / Stale decision | Unresolved portions receive no invented coverage |
| Excluded | A personal decision suppresses coverage for the note |

Any accepted form and supported sense is enough. ありがとう and 有難う are
alternatives, not required separate cards. All glosses need not match. Reports
lead with a kana lookup and label other forms as optional alternatives.

## Cohorts, counting, and reports

Analyze groups included cards by note. 日本語::永遠 establishes Known and
日本語::勉強してる establishes Familiar, including descendants. Combined is their
union. In database includes all matched vocabulary in the active selection;
Suspended/other selected decks are database-only. Queue state does not redefine
these cohorts. Excluded decks remain outside statistical coverage.

Each metric uses sets of confirmed IDs: intersect a cohort with the reference
list for the numerator and count unique linked entries for the denominator.
Cumulative levels use unions. Sibling cards, duplicate notes, alternative forms,
and list overlap never multiply an entry. Inventory expression/reading totals
and raw card/note counts remain different units.

CoverageReport creates requested Markdown files for entries outside Combined
or outside Database. Possible-match IDs are separated from entries without
support. Missing confirmation is not proof of absence. Reports retain scope,
versions, alternatives, glosses, IDs, and source attribution. These source-defined
study-list percentages are neither an official JLPT syllabus nor text comprehension.

## Decisions and families

MatchDecision objects live by collection/note in app-owned SQLite. They can link
one or several verified IDs or exclude a note. Current fingerprints include
parsed expression, readings, and normalized definition. Target changes or removed
IDs make a decision stale. Older fingerprints remain readable. Corrections never
edit Anki fields or tags. Generated notes use the same fingerprint validation.

FamilyDecision records are separate. Confirmed Combined entries form conservative
families: 報う／報いる／報われる is the initial curated group; other entries stay
separate unless manually grouped. Shared kanji/glosses do not justify inferred
relationships. Families never alter Common/JLPT entry coverage.

## Preferred study forms and verification

Build uses the first sense's usually-kana marker, common kana/written flags, and
reading restrictions to choose StudyForm. Usually-kana entries use preferred
kana; other entries prefer a common written form with compatible reading, with a
kana fallback when needed. This yields ありがとう and 食べる[たべる], not a
corpus-based guarantee of the most frequent form. FormSelectionVersion identifies
old bundles: coverage can read them, but creation requires preferred-form metadata.
The [AnkiConnect guide](anki-connect.md) explains how creation reuses this engine.

## Multiple readings on one study note

Common/JLPT entries with the same exact preferred written word share a study note,
including compounds. Each entry supplies its preferred compatible reading; rare
dictionary alternatives and alternate spellings are not automatically added.
Kana homophones and words that merely share individual kanji stay separate.
`角[かく・つの・かど]` has numbered definitions under each reading, filtered by
JMdict's sense restrictions. One note retains every covered dictionary ID; entry
coverage credits each ID once while actual note/card counts retain their own units.
Independent definitions can also confirm multiple entries with the same exact
written word and reading; shared or generic gloss evidence alone remains ambiguous.

If one existing Japanese vocabulary note has that written word, generation
previews an update instead of another note. Its current readings and raw English
content are preserved, missing reading/definition blocks are appended, and its
cards, decks, tags, scheduling, Sentence, Media and review history are retained.
Existing duplicate written words are reported and left unchanged. Complex fronts,
unsupported readings, exclusions and pending writes prevent automatic expansion.
Manually expanded generated notes are matched from their current explicit readings
when those still support the original identity, rather than losing all coverage
to an old generated fingerprint. Manual correction staleness rules still apply.

New bundles use `SenseVersion = 1`. Word Coverage and Media creation upgrade older
bundles from the pinned source before preparing notes.

CoverageChecks, CoverageMatchingChecks, and DefinitionChecks exercise identity,
restrictions, alternatives, warnings, homophones, definitions, decisions, families,
and report semantics using synthetic entries. Creation tests separately cover
preferred forms and duplicate exclusions. Real-data audits remain private.
There is no runtime AI, morphology runtime, incidental sentence credit, exhaustive
sense knowledge, or automatic broad stem inference; those extensions belong to
[future work](FUTURE-PLANS.md).
