# Nakama — User's Guide

## Welcome

Nakama helps you explore your Japanese vocabulary and study history. It shows
what is in your collection, how it overlaps common-word and JLPT lists, and how
you have been reviewing. You can also preview and create notes for missing words.
The app is for Windows and stores its analysis locally.

It measures recorded activity and vocabulary coverage, not fluency. The initial [Media library](media.md)
supports online vocabulary lists and optional local text analysis.

## Install and open the app

If you have a packaged build, put the complete app folder somewhere convenient
and open `Nakama.exe`. Keep its accompanying files, third-party notices, and
`LICENSES` folder together. There is no separate installer or automatic updater.
A self-contained build includes its .NET runtime; no terminal or SDK is needed
for everyday use. Close the app before replacing it with a newer packaged build.
Your saved settings live separately from the executable.

If you have the source repository rather than a packaged app, a developer can
build it on Windows with a .NET 10 SDK by running `scripts/publish.ps1` from
PowerShell at the repository root. This produces `artifacts/Nakama` and
shortcuts. See [build instructions](../README.md#build-and-validate). During ongoing
development, the root **Nakama.lnk** rebuilds the current checkout before it
opens, so it can take longer than launching a packaged executable.

You need an existing local Anki collection for analysis. Install AnkiConnect to
read it while Anki is running and to create notes. Closed-file imports and cached
statistics work without the add-on.

## Get started

1. Anki may be open or closed during setup and refresh.
2. Open Nakama and go to **Settings**.
3. Use **Browse…** to select your Anki profile folder containing `collection.anki2`,
   then select **Inspect profile**. On a standard Windows installation, profiles
   are under `%APPDATA%\Anki2`; choose your profile's subfolder. Custom Anki
   installations may use another location. See [Anki's file-location guide](https://docs.ankiweb.net/manual/files).
4. Include the deck trees you want to analyze. Selecting a parent includes its
   children; exclude a child tree if you do not want it counted.
5. Check each note type's category and field mappings. Use **Vocabulary** for
   word notes and map the expression, reading if separate, and English meaning.
   Kanji/Grammar notes can contribute review activity without adding vocabulary
   inventory. Confirmed Grammar dictionary links can count in Word Coverage;
   see [Mappings](mappings.md).
   **Ignored** types are excluded.
6. Check the review time zone. Use **Preview selection** and inspect the extracted
   examples. The bracket-reading option affects how inventory expressions are
   displayed; confirm that the preview matches your field format.
7. Select **Save and refresh**.

The app remembers your settings and shows the saved import at startup. It runs
**Fast Refresh** automatically when AnkiConnect and a compatible live cache are
available. Otherwise, the previous results and timestamp stay in place. Use
**Full Refresh** with Anki open to prepare a live cache. A **TEST SESSION** banner
means you are looking at isolated development data.

## The everyday workflow

| What you want to do | Should Anki be open? |
| --- | --- |
| Inspect your profile, save import settings, or refresh | Either — keep AnkiConnect enabled for live access while Anki is open |
| Explore already imported stats, switch deck profiles, or export | Either — these use cached data |
| Preview/Create new notes or Check pending additions | Yes — open the same profile with AnkiConnect enabled |
| Run ANKI functions | Yes — open the same profile with AnkiConnect enabled |

- **Fast Refresh** is for everyday study. With Anki open, it reuses the local
  cache and checks for card and note changes, new reviews, and recent undos. The
  button can build a full baseline when the live cache is missing or too old.
- **Full Refresh** rereads all available history. Use it after a restore, bulk
  history edit, or a sync that brought in older reviews. AnkiConnect can miss
  older review-only changes during Fast Refresh.

With Anki closed, clicking either button reads a complete private copy. To pick up reviews
from another device, synchronize through Anki before refreshing Nakama.

Choose **Active profile** to switch between named deck selections, such as
日本語, 漢字, and 日本語 + 漢字. These are selections within one connected Anki
collection. Manage their names, enabled states, and include/exclude rules in
Settings. Switching saved selections uses cached data; changing rules requires
previewing and saving a refreshed import.

## Find your way around

| Page | What to use it for |
| --- | --- |
| Overview | Vocabulary inventory, total answers, ordinary-review Again rate, recorded hours, coverage summary, daily discovery, and review-rhythm charts |
| Vocabulary | Search/sort entries, inspect supporting note/card IDs by double-clicking, inspect skipped expressions, and export the current table |
| Word Coverage | Overall JMdict, Common/JLPT and vocabulary-type coverage, table copy, missing-word reports, match review, stem families, and new vocabulary notes |
| Sentences | Card and character totals, a random sentence, and an optional scan for missing words |
| Media | Title shelves, Jiten search, local text analysis, and mining by individual title or selected Completed titles. [Media guide](media.md) |
| Mappings | Review uncertain Anki/media matches, confirm grammar links, configure label aliases, and manage manual cleanup; see [Mappings guide](mappings.md) |
| ANKI functions | Check unused Kanji, move unclassified Suspended cards to Low Priority, and incrementally apply missing Common/JLPT tags. Buttons apply immediately and show results; see [maintenance guide](anki-functions.md) |
| Reviews | Daily/weekly volume, time-of-day breakdowns, Again rates, response times, and ordinary-review card rankings |
| Insights | Explore the supported discoveries and their explanations |
| Calendar | Select a current/historical streak, inspect daily answer counts, and scroll down through wrapped week sections |
| Time Analysis | Explore recorded study hours, ranges, daily/weekly charts, averages, and weekday/hour breakdowns |
| Learning Patterns | Inspect difficulty candidates, recovery groups, shared patterns, and Japanese/Kanji cross-deck evidence |
| Settings | Connect the source, edit mappings, profiles, and time zone, adjust font sizes and media eligibility, and open the app-data folder |

Overview's total answers includes learning, review, relearning, and filtered
answers. Reviews defaults to ordinary reviews, so choose the appropriate event
filter before comparing totals. Recorded time can be capped by Anki and does not
include all elapsed time spent studying. Small samples are labeled limited data.

Calendar and Time Analysis use a fixed 4 AM study-day boundary. Reviews and daily
discoveries use midnight-based dates. Custom Anki cutoffs are not imported.

In **Calendar**, choose a **Streak range** to see its daily answers. When the weeks
fill the available width, the next Sunday starts another Sunday–Saturday section
below, with its own weekday and month labels. Scroll down for later dates; there
is no sideways calendar scrollbar. Widen or narrow the window to change how many
weeks fit in each section. Hover over or click a day to see its date and count.
With the calendar focused, use arrow keys to select nearby days (left/right move
one week; up/down move one day), or Home/End to reach the first/last day. Keyboard
navigation brings the selected day into view across sections.

Learning Patterns findings are connections to inspect, not proof of why a card
was difficult; cross-deck comparisons use both imported Japanese/Kanji trees even
when another active selection scopes the card list.

## Change media word eligibility

Open **Settings → Media preferences** and enter **Minimum word occurrences**.
Select **Save media preferences** to apply it immediately and keep it for future
launches. The default is 2; use 1 to include single-use Common/JLPT words, or 3
or 5 to require more repetition. No restart or Anki refresh is needed. Each title
uses its own count; the Completed Import list combines uses across the selected
titles. **Minimum titles** is a separate filter. See [Media counting](media.md#counting)
for eligibility exclusions and manual selection behavior.

## Customize font sizes

Open **Settings → Font sizes** to adjust **Sidebar**, **Inner tabs**, **Page
content**, and **Tables** independently. Each slider previews changes live from
75% to 150% in 1% steps. **Save font sizes** keeps the current sizes for future
sessions without refreshing Anki. To restore the original sizes, choose **Reset
to defaults** and save. Chart and calendar labels drawn inside the graphics
retain their own sizing.

## Use Word Coverage

Select **Download / reinstall reference data** once. This installs public
dictionary/classification data; matching and reports then work offline. **Reference
sources and rules** explains the versions and counting rules.

| Label | Meaning |
| --- | --- |
| Known | Matched vocabulary in 日本語::永遠 and its children |
| Familiar | Matched vocabulary in 日本語::勉強してる and its children |
| Combined | Known or Familiar, with overlap counted once |
| In database | Matched vocabulary anywhere in the active imported selection, including Suspended |

These labels follow deck placement. Unstudied/suspended queue states do not
override those deck rules. A reference row counts dictionary entries, not cards.
N5–N1 are independent lists; Through N3 is the union of N5, N4, and N3. JLPT labels
come from corrected OpenJLPT lists and can differ from Jisho.

The acceptable learning-word dataset excludes all dictionary interjections
(including greetings), onomatopoeia, all entries with a usually-kana (`uk`) sense,
and JMdict 1586730, the 粗／荒／アラ entry
for fish remains, flaws, and chaff. These entries do not contribute to Common/JLPT
table numerators, denominators, cumulative rows, missing-word reports, or automatic
default Word Coverage generation. Usually-kana entries are excluded even if a kanji form
is marked common. Kana spelling alone and word length are not exclusion tests.
Excluded entries remain in **All entries**, overall database totals, and matching
for existing notes. Older installed references receive this policy automatically;
reinstalling reference data is unnecessary. See [the dataset rules](dictionary-and-coverage.md).

**All entries** covers the entire installed English JMdict snapshot, including
entries outside Common and JLPT lists. Its **In database** column is the running
total of distinct confirmed dictionary entries in the active profile, including
Suspended. The denominator comes from that snapshot, not an estimated dictionary
size. Duplicate notes/cards and alternative spellings do not multiply entries;
unresolved possible matches do not count as confirmed. Overview repeats this
overall count. These totals reuse existing matching results, with no extra Anki
queries or matching pass. They update with ordinary refresh and profile changes.

### Track loanwords and onomatopoeia

Open **Word Coverage → Vocabulary types**. **Common in Anki** shows the number and
percentage of each category’s common words you have. **All in Anki** includes
uncommon entries too. Both count distinct confirmed dictionary matches in the
active deck profile, including suspended cards. **Share of JMdict** shows the
category as a percentage of the installed English dictionary’s entries. It
measures dictionary entries rather than how often words occur in Japanese. Here,
Common uses JMdict’s common flag before the general study-list filters.

Select **Browse vocabulary types** to switch categories, choose common, non-common, or all
entries, and filter by Anki status. Unresolved possible matches are marked in
the list. The loanword classification includes katakana coinages like
サラリーマン and skips mixed forms like 消しゴム. Where the dictionary has no
origin, the app uses spelling and tags to estimate the category. If the section
asks you to update, select **Download / reinstall reference data** once.

To add loanwords, open Anki and go to **Word Coverage → Add missing words to Anki**.
Enter the number you want, choose **Common** or **Non-common** next to **Preview
Loanwords**, and select that button. Nakama picks a random batch from the chosen
list. Review it, remove any words you want to skip, and select **Create** to add
the remaining notes to `日本語::勉強してる`. The preview checks the live collection,
skips duplicates and possible matches, and can return fewer words if your list
has too few remaining. This batch only creates new notes and can include
usually-katakana entries.

Use **Preview JLPT / Common** for the general study list. It skips loanwords at
every tier, including those that have JLPT levels.

Choose **Copy coverage table**, then paste into Google Docs or Sheets. The copy
includes the column headings and every reference-list row in the table's current
order.

Select a reference-list row, then choose **Export not covered (.md)** for words
outside Known/Familiar, or **Export absent from database (.md)** for words without
a confirmed match in the imported selection. Choose where to save the Markdown
file and open it in a text/Markdown editor. Possible matches appear separately
from entries with no supporting vocabulary.

If a word seems missing despite having a card, search **Inspect Anki matches**
and check its reason. Select it and use **Review selected match** to choose a
candidate, enter a verified JMdict ID, exclude it, or reset a correction. The
dialog previews entries before confirmation. Corrections stay in Nakama and
do not edit Anki. The separate [Mappings popup](mappings.md) can also apply a
displayed expression/reading correction when its checkbox is enabled. Grammar
labels default to local links; your meaning is preserved. Changes to a note can
make an old mapping need review.

One valid spelling/reading is enough; you do not need every alternative. Reading
and Definition warnings can retain coverage while asking you to inspect the
evidence. Partial matches count only their confirmed portion. Stem families are
separate conservative groupings and do not change common/JLPT percentages.

If your card covers several readings, keep them together in brackets, for example
`白馬[しろうま・はくま]`. Nakama tracks both independently matched readings as
present and follows the card's deck for Known/Familiar status. They do not need
separate cards. Even a saved mapping to one entry retains the other independently
matched explicit readings. Readings of the same dictionary entry count once.
After changing a card, use **Fast Refresh**, then inspect its readings in **Word
Coverage**. New-note preview and **Create** also check live Anki, so a card added
after your last refresh or preview blocks new cards for either reading. Unknown
or ambiguous readings still need review in **Mappings**.

## Explore Anki sentences

Open **Sentences** to see how many cards in **日本語** and its subdecks have
Japanese text in a field named exactly `Sentence`. The character total counts
visible text per card, including punctuation, and excludes whitespace, markup,
furigana, and audio markers. Sibling cards each count toward both totals.
The page picks a random distinct Japanese sentence each time it opens. A field
with multiple sentences can supply several samples. Refresh older saved results
to load the Japanese deck tree.

Turn on **Find missing words** to scan Japanese text and compare with mapped
vocabulary in that same deck tree, including suspended cards and confirmed
grammar links. The scan ignores English-only sentences and removes Latin
letters from mixed text before tokenization. It keeps kana loanwords and shows
the original sentence as context. It skips recognized proper names and elongated
particles, checks the exact dictionary form and its reading, and keeps adjacent
kanji or katakana noun fragments together for compound lookup. This runs only
when you turn the option on. It
needs the dictionary data from **Word Coverage** and a Python environment with
[SudachiPy and SudachiDict-core](media.md#local-analyzer-setup). Use the **Python**
box to select the same executable as Media if needed.

**Missing Common / JLPT** shows resolved missing entries tagged Common or JLPT.
**Other missing words** shows resolved entries outside those lists. Both show
occurrence counts and an example where available. Each note's sentence text
contributes once to the scan, even if several cards share it. **Needs review** shows
possible names, ambiguous forms, unresolved compounds, forms without an exact
dictionary match, and possible matches to existing Anki notes. Turning off the option stops an in-progress scan or hides
the results. Sentences and the analysis stay local.

## Create missing vocabulary notes

### One-time setup

Install [AnkiConnect](https://ankiweb.net/shared/info/2055492159) in Anki. Use
**Tools → Add-ons → Get Add-ons**, enter `2055492159`, and restart Anki. This follows
Anki's [add-on installation workflow](https://docs.ankiweb.net/manual/addons).
The app expects the local service at `127.0.0.1:8765`.

Creation currently requires an existing **Japanese** note type with **Front** and
**English** fields, mapped as vocabulary expression and meaning, and an existing
**日本語::勉強してる** deck. These creation choices are fixed even if your analysis
uses other note types or decks. Import the configuration with Anki open or closed.
If AnkiConnect has an API key configured, enter it in the optional panel in
**Settings**; otherwise leave that panel alone. The key is shared by live imports
and note creation. The app does not save it: after restarting, enter it again and
Refresh if live access requires it. Previous cached statistics remain available.

### Add a batch

1. Open Anki on the same profile that Nakama imported.
2. In **Word Coverage → Add missing words to Anki**, enter a positive whole number.
3. Select **Preview JLPT / Common** and review the proposed Front/English fields.
4. To skip words, select one or more rows (Ctrl/Shift selects multiple), then choose
   **Remove selected** or press **Delete**. The preview and Create count update.
   Removal affects this batch only; it does not permanently exclude the word or
   replace it with another candidate. Removing every word disables Create.
5. Select **Create … · Update …**, or Cancel to leave Anki unchanged. Only remaining rows are sent.
6. Inspect the notes in Anki. Adjust your new-card limits manually if desired.
7. Statistics and coverage refresh automatically. If that fails, use **Fast Refresh**
   to retry; Anki can stay open. Successful notes remain in Anki even if refresh fails.

Selection is random without repeats within N5 → N4 → N3 → N2 → N1 → Common.
For example, requesting ten with six eligible N5 words selects six N5 and four
N4 words. A smaller remainder is offered if necessary; an empty eligible pool
produces an exhaustion message. Possible matches and pending attempts are excluded.
Live checks cover mapped vocabulary throughout the running collection, including
decks outside the active statistics selection, so a preview may offer fewer words
than a missing-word report suggests.

Notes use preferred dictionary forms such as `食べる[たべる]`,
with English glosses. Sentence, Media, and other fields are blank. New notes
automatically receive plain `N5`–`N1` tags for the included entries' actual JLPT
memberships. A combined note can receive several levels; Common-only and non-JLPT
words receive no level tag. Media creation uses the same rule. See
[JLPT tags](jlpt-tags.md) to find suspended words by level or backfill existing
notes. Hidden attribution in English retains the dictionary identity. Anki's
templates control how many cards each note generates. The app does not change
daily limits or scheduling settings. Entries with the same preferred written word
share a note such as `角[かく・つの・かど]`, with definitions grouped by reading.
The preview's Action column identifies an existing note that will gain missing
readings/definitions. Its current definitions, other fields, decks, tags and
review history are preserved. Existing duplicate written words are listed and
left unchanged. Each covered dictionary entry receives statistical credit once;
one expanded note remains one note and retains its existing cards.

If creation stops with an uncertain response, keep/open Anki and use **Check
pending additions** before requesting another batch. It checks what was actually
created and does not add or delete notes. Successful additions stay in Anki even
if the rest of a batch fails. Edit/delete unwanted notes in Anki itself.

## Troubleshooting and your data

| Problem | What to check |
| --- | --- |
| Startup shows saved results | Open Anki on the matching profile with AnkiConnect enabled, then click **Fast Refresh**. Use **Full Refresh** to rebuild a missing or stale live cache |
| Refresh cannot acquire a snapshot | Let Anki finish any busy operation, check profile access and disk space, then retry. If Anki needs recovery, let Anki recover the collection first |
| Missing or unexpected statistics | Check source, timestamp, active profile, deck rules, categories, and field mappings before comparing metrics |
| Cannot reach AnkiConnect | Keep Anki open with the add-on enabled on the correct profile; confirm its configured address/port |
| HTTP rejection, timeout, or API error | Read the specific error; confirm the add-on is compatible and Anki is responsive. Use Check pending additions if creation had started |
| Wrong profile/model/fields/deck | Fix the named configuration in Anki, then inspect, preview, save, and refresh the mappings with Anki still open |
| Missing words have possible matches | Review those notes before treating the words as absent or creating duplicates |
| App opens an older version | Use the root development shortcut for current source changes; packaged builds stay unchanged until replaced |

Settings, cached imports, dictionary data, corrections, and creation history live
under `%LOCALAPPDATA%\AnkiStats`, accessible with **Open app data folder**. Exports
go where you choose. There is no telemetry. Analysis never changes the source
collection. Explicit Create adds notes through AnkiConnect; the Mappings popup
can update displayed expression/reading fields when its correction checkbox is enabled.
**ANKI functions → Check unused Kanji** can also unsuspend matching cards in
`漢字::Unused`; it leaves them there for your review and manual move.
Keep ordinary Anki backups; the stats cache is not an Anki backup.

For implementation details, read the [program guide](program-guide.md).
