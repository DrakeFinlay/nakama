# ANKI functions

Open **ANKI functions** in Nakama's sidebar for the list of deck-maintenance
buttons. Each function runs only when you click its button. Keep Anki open on the
same profile connected in Nakama, with AnkiConnect enabled. If your add-on needs
an API key, enter it in Nakama's **Settings** for the current session.

## Check unused Kanji

This function checks notes in the exact `漢字::Unused` deck against vocabulary in
`日本語` and every subdeck. It reads live Anki data, so cards added since your last
refresh are included. The **Active profile** selection and analysis exclusions do
not restrict this scan. Note types must be mapped as **Vocabulary** in Settings;
Grammar, Kanji, and Ignored types are not vocabulary evidence. Save and refresh
after changing mappings. No dictionary download or additional Anki add-on is needed.

1. Confirm both the kanji and vocabulary note types use a field named **Front**.
   Each kanji Front should contain one character, optionally formatted with HTML,
   ruby furigana, or a bracketed kana reading such as `語[ご]`.
2. Open **ANKI functions** and click **Check unused Kanji**. Clicking runs the scan
   and unsuspends matching suspended cards immediately.
3. Read the summary and results table. It distinguishes **Unsuspended** cards,
   matching cards **Already active**, and **Invalid Front** cards that were skipped.
   Counts distinguish notes from cards: a single kanji note may have multiple cards.
4. Choose **Copy unsuspended cards search**, open Anki's **Browse** window, and
   paste the search into its search bar. Inspect these cards and move them yourself
   after double-checking. **Copy results** copies the summary, IDs, and up to five
   matching vocabulary examples per kanji for saving or further review.
5. Use **Fast Refresh** in Nakama when you want its statistics to reflect the changes.

Only the stored **Front** field is compared on each side. Suspended, unstudied,
learning, review, and buried vocabulary all count. Sentences, meanings, media
filenames, HTML attributes, and rendered card templates do not count. For example,
`食べる[たべる]` makes `食` used; `食` appearing only in a Sentence field does not.
Matching compares the actual written characters without guessing equivalent
spellings. HTML is treated as data, never executed. Fronts missing a character or
containing multiple characters are skipped and listed.

Matching cards are unsuspended only within `漢字::Unused`; they stay in that deck.
Child decks of `漢字::Unused` are outside the maintenance scope. Cards physically
in a filtered deck are left alone. Unused cards and already-active cards retain
their existing state. The function does not move cards, edit notes or tags, reset
progress, or suspend anything. Unsuspending can make a card available for study
before you move it. Results remain on the page during this app session; copy them
before closing the app or starting another run.

## Move Suspended to Low Priority

Click **Move Suspended to Low Priority** to immediately check cards physically
in the exact **日本語::Suspended** deck. A card stays there when its note has
the plain **Common**, **N5**, **N4**, **N3**, **N2**, or **N1** tag. Otherwise it
moves to **日本語::Suspended_Low_Priority**, which Nakama creates if needed.
Other tags, including leech and nested tags such as Common::Example, do not
protect a card. Tag names are compared without regard to letter case.

This button uses existing tags only. It does not run the tagging function or
consult the dictionary first. If you want newly added words classified before
sorting, click **Apply missing Common / JLPT tags** separately first.

Child decks of 日本語::Suspended, cards physically in filtered decks, and sibling
cards in other decks are left alone. All card states in the exact source deck
are checked; a deck named Suspended is separate from Anki's suspension status.
Moved cards retain their suspension, queue, due value, interval, ease, review
counts, fields, and note tags. The destination's own deck options apply to future
study. Moving active cards does not suspend them.

Read the summary and results table after clicking. **Moved** confirms the new
deck with the checked scheduling values retained; **Kept** means the note already
had a classification tag. **Copy changed cards / notes search** gives an Anki
Browse search for the moved cards. Repeating the function leaves cards already
in Low Priority alone; it does not move anything back automatically.

## Apply missing Common / JLPT tags

1. Install reference data in **Word Coverage** if needed. Confirm the note-type
   categories and expression/reading/meaning fields in **Settings**, save, and
   refresh. Resolve uncertain words through **Mappings** when possible.
2. Keep Anki open on the connected profile and click **Apply missing Common /
   JLPT tags**. Changes apply immediately; no preview or confirmation is shown.
3. Read the summary and table. **Tagged** notes received all supported source
   Common and N1–N5 memberships. **No Common/JLPT** means a confirmed dictionary
   entry needs neither tag. **Needs review**, **Not mapped**, and **Excluded**
   explain words that could not receive automatic classification. Confirmed
   portions of a partial match can still receive tags; its warning is in Details.
4. Use **Copy results** to retain the report, or **Copy changed cards / notes
   search** to inspect tagged notes in Anki Browse. Refresh Nakama when finished.

The scope is **日本語 and every subdeck**, including Suspended and Low Priority,
regardless of the active deck-profile selection or statistical exclusions.
All card states count. Tags belong to notes, so sibling cards share added tags,
even if a sibling is in another deck. Existing unrelated tags remain. Fields,
decks, suspension, schedules, and review history are not edited by this function.

Any one existing plain Common or N1–N5 tag is trusted as complete classification.
Such notes are skipped before fetching their fields or matching the dictionary,
even if another membership could be added or their word has since changed.
For example, a note with N5 alone does not receive an additional Common tag.
The button does not audit, remove, or repair existing classification tags.

The first run matches only notes without those six tags. Nakama then remembers
stable checks in its own local analysis data, including noncommon/non-JLPT,
unresolved, excluded, and unmapped notes. Later runs ask Anki for unclassified
note IDs and modification times, fetching fields and matching only new or
changed candidates. This avoids matching the entire collection every time.
Changes to reference versions or field mappings invalidate remembered checks;
a changed saved dictionary-link decision invalidates that note's check. Notes
edited near a scan boundary may be checked once more because Anki timestamps
have second precision. Losing Nakama's local analysis data also loses this history.

Classification uses confirmed dictionary IDs, including current manual/generated
links and explicitly approved Grammar links. Ambiguous candidates are not tags.
Source Common and JLPT memberships include greetings, usually-kana entries,
onomatopoeia, loanwords and other study-list exclusions. No JLPT membership is
required for Common. No new Anki bookkeeping tag is added. The standalone
[Common script](common-tags.md) and [JLPT command](jlpt-tags.md) remain available
for explicit backfills that do not use this incremental skip policy.

The candidate search uses Anki's [exact-tag regular expression search](https://docs.ankiweb.net/manual/searching#regular-expressions),
available in Anki 2.1.50 and later, to distinguish plain classification tags
from child tags.

## If a run stops

Nakama verifies the running Anki profile, candidate cards, Front fields, and
supporting vocabulary before writes, then reads the resulting card states back.
Avoid editing, moving cards, syncing, or switching Anki profiles during a run;
these API checks are not a transaction that locks Anki.

An error after a batch has started retains partial results. **Not attempted**
means the run stopped before sending that card; **Still suspended** means the
read-back found it suspended; **Unverified** means its final state could not be
confirmed. Use the displayed card or note IDs to inspect uncertain cards in Anki
(`cid:123` or `nid:123`) before running again. Uncertain writes are never retried
automatically. Repeating the check leaves already-active cards alone.

The new functions also retain partial results if a batch stops. **Not attempted**
means no request was sent for that row; **Unverified** needs inspection in Anki.
**Still in Suspended** means the move read-back found the original state. A lost
acknowledgement is read back when possible, and the run stops without retrying
the write. Successful earlier batches remain applied. Use `cid:123` or `nid:123`
to inspect uncertain rows before repeating a run. Results and copy actions refer
to the latest function run and remain available only during this app session.

All functions are blocked in isolated development sessions and for marked synthetic
collections. Ordinary imports remain read-only. Keep your usual Anki backups;
Nakama's analysis cache is not an Anki backup.
