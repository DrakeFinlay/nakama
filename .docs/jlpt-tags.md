# JLPT tags in Anki

Existing notes under **日本語**, including all descendants and Suspended, can
receive plain `N5`, `N4`, `N3`, `N2`, and `N1` tags from their established Nakama
dictionary links. This is additive: leech, Yojijukugo, old ankistats tags, and any
other existing tags remain. Tags belong to notes, so all cards from a note share
them. Fields, deck placement, suspension, and review schedules are unchanged.

New notes created through **Word Coverage → Add missing words to Anki** receive
these tags automatically. The same applies to **Media** batch and selected-word
creation. No setting is required. Tags use the actual reference memberships of
all entries included in a note, rather than the batch's display priority. Existing
notes expanded with more readings retain their current tags; use the explicit
backfill below when their confirmed linked entries need additional tags.

## Find words to relearn

1. Open **Browse** in Anki.
2. To see N5 words in your Suspended deck, enter
   `deck:"日本語::Suspended" tag:N5` in the search box.
3. To find cards with Anki's suspended status anywhere under 日本語, use
   `deck:"日本語" is:suspended tag:N5` instead. A deck named Suspended and the
   card's suspension status are separate things.
4. Replace `N5` with `N4`, `N3`, `N2`, or `N1` to work through other levels.

Tagging does not unsuspend cards. Choose which cards to relearn in Anki yourself.
If a note's confirmed dictionary links have several memberships, it receives all
applicable level tags. These are Nakama's installed OpenJLPT classifications,
not an official exam syllabus. A confirmed entry without a JLPT membership gets
no level tag. Existing linked words excluded from automatic word generation can
still receive their reference level tags.

## Backfill existing notes (maintenance)

For routine manual additions, use **ANKI functions → Apply missing Common / JLPT
tags**. It skips notes already carrying any Common or N1–N5 tag and remembers
unchanged unclassified notes; see the [maintenance guide](anki-functions.md).
Use the command below when you explicitly want to backfill additional JLPT
memberships on notes that already carry a classification tag.

This is an explicit maintenance command, separate from normal imports and
refreshes. Keep Anki open on the profile configured in Nakama with AnkiConnect
enabled. Refresh Nakama first if fields or mappings have changed. Run from the
repository root, replacing the data-directory path if necessary:

```powershell
.tools/dotnet/dotnet.exe run --project tests/AnkiStats.Checks -c Release -- --jlpt-tags C:/Users/Drake/AppData/Local/AnkiStats .tools/jlpt-tags/preview
.tools/dotnet/dotnet.exe run --project tests/AnkiStats.Checks -c Release -- --jlpt-tags C:/Users/Drake/AppData/Local/AnkiStats .tools/jlpt-tags/applied --apply
```

The first command previews without writing to Anki. The second adds the tags and
reads them back. Use fresh output directories for later runs to preserve earlier
receipts. An optional AnkiConnect API key comes from `ANKICONNECT_API_KEY`.

Only confirmed entry IDs from the cached 日本語 analysis are used, including
current saved manual/generated links and explicitly confirmed grammar links.
Suggestions and unresolved candidate IDs never become tags. If part of a note is
confirmed, only those confirmed entries contribute tags; its unresolved part
remains in the review report. Live fields must still match the established link.
Live-only notes without a cached mapping are left unchanged and reported.

The output contains a private preview with original fields/tags, `review.json`
for unresolved or changed notes, completed batch receipts, original card
modification times, and `verified-summary.json` on successful application. Keep
these files in the ignored `.tools/` directory; do not commit personal data.
The command never opens the source Anki database for writing. Each batch checks
the active profile, 日本語 membership, unchanged fields, retained tags, and added
tags. Final verification also checks card membership and modification times.
If a request fails, inspect live tags and receipts before rerunning; completed
tags are additive and a new pass skips memberships already present. There are no
automatic write retries or tag removals. Normal Anki sync can sync these changes.

Review unmatched items in Nakama's **Mappings** popup. Establish a link there,
refresh as needed, and run a fresh preview to tag newly resolved notes.
