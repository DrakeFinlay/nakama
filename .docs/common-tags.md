# Common tags in Anki

This one-time maintenance script adds the plain `Common` tag to notes under
**日本語** and every subdeck, including all Suspended decks. It uses the installed
JMdict reference's source **Common** flag. Greetings, usually-kana words,
onomatopoeia, loanwords, and other study-list exclusions are all included when
their confirmed dictionary entry is Common. JLPT membership is not required.

All card states are included: new, learning, review, suspended, and buried.
The scan reads live Anki data and ignores Nakama's statistical deck exclusions
and Active profile selection. Notes added after the last Nakama refresh are
checked too. The command uses the existing matcher and saved manual/generated
links; suggestions and ambiguous candidate IDs never become tags. Confirmed
portions of a partially resolved note can receive Common. Explicit mapping
exclusions remain authoritative. Grammar notes need a confirmed dictionary link.
Unmapped or ignored note types are reported for review.

Tags belong to notes, so every card belonging to a tagged note shares Common,
including any sibling cards outside 日本語. Existing tags remain. The script
does not change fields, decks, suspension, schedules, or review history, remove
tags, or automatically tag future notes. An existing Common tag is left in place
even if the note no longer matches. For everyday incremental tagging, use
**ANKI functions → Apply missing Common / JLPT tags**; see the
[maintenance guide](anki-functions.md#apply-missing-common--jlpt-tags). That button
trusts any existing Common/N1–N5 tag and remembers stable unclassified checks;
this standalone backfill still checks every matched Common note.

## Run a preview, then apply

1. Open Anki on the profile configured in Nakama, with AnkiConnect enabled.
2. In Nakama, install reference data if needed. Confirm your note types and
   expression/reading/meaning field mappings in Settings, save, and refresh.
   Resolve uncertain words in **Mappings** when possible.
3. Open PowerShell in the repository folder and run:

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/tag-common-words.ps1 -OutputDirectory .tools/common-tags/preview
   ```

4. Read the printed counts and the private `preview.json` and `review.json`
   reports in that folder. The preview makes no Anki writes. Review items can
   include already tagged notes with warnings; they are not all skipped notes.
5. To apply, choose a fresh output folder and run:

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/tag-common-words.ps1 -OutputDirectory .tools/common-tags/applied -Apply
   ```

6. In Anki's **Browse** window, search `deck:"日本語" tag:Common`.
   To inspect suspended cards, add `is:suspended`. A deck named Suspended is
   separate from the card's suspended status. Refresh Nakama when finished.

The script needs the project-local or an installed .NET 10 SDK. The default data
directory is `%LOCALAPPDATA%/AnkiStats`; override it with `-DataDirectory` if
needed. Set `ANKICONNECT_API_KEY` in your PowerShell session if your AnkiConnect
configuration requires a key. It is never written into reports.

For direct command-line use, the equivalent preview is:

```powershell
.tools/dotnet/dotnet.exe run --project tests/AnkiStats.Checks -c Release -- --common-tags C:/Users/Drake/AppData/Local/AnkiStats .tools/common-tags/preview
```

Append `--apply` and use a fresh output directory to write tags. Apply performs
a fresh live scan; it does not replay an earlier preview file. Keep Anki idle
during the scan and application, without editing, syncing, or switching profiles.

## Results and interrupted runs

The report records source metadata, confirmed dictionary IDs, original fields
and tags, unresolved notes, and the number of additions versus already tagged
notes. Apply also saves original card modification times, verified batch
receipts, and `verified-summary.json` only after final verification succeeds.
Each batch receipt starts as `Attempting` before the request and becomes
`Verified` after read-back; an interrupted receipt needs live inspection.
Every batch checks the profile, 日本語 membership, and unchanged note fields,
then reads back Common and the retained tags. Final verification checks note
and card membership and unchanged card modification times.

These checks do not lock Anki. If a run stops, keep its reports and inspect live
tags before trying again. A lost write acknowledgement is never retried
automatically. A fresh run skips notes already carrying Common. Existing Common
tags are never removed. Keep the reports in the ignored `.tools/` directory;
they contain private note data and must not be committed. Ordinary imports stay
read-only, and the script never writes to the source collection database file.
Normal Anki sync can sync the tag additions. Synthetic collections are blocked.
