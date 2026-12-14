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

The function is blocked in isolated development sessions and for marked synthetic
collections. Ordinary imports remain read-only. Keep your usual Anki backups;
Nakama's analysis cache is not an Anki backup.
