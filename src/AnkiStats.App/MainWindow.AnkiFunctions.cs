using System.Windows;
using AnkiStats.Core;

namespace AnkiStats.App;

public partial class MainWindow
{
    private UnusedKanjiResult? kanjiFunctionResult;

    private async void CheckUnusedKanji(object sender, RoutedEventArgs e) => await Guard(async () =>
    {
        try
        {
            if (store.IsIsolated || importedData?.IsSynthetic == true)
                throw new InvalidOperationException("Anki maintenance is disabled in isolated/synthetic sessions. Open the normal app to use your real profile.");
            if (settings is null || importedData is null)
                throw new InvalidOperationException("Connect your Anki profile in Settings and refresh first.");
            kanjiFunctionResult = null;
            KanjiFunctionGrid.ItemsSource = null;
            CopyKanjiSearchButton.IsEnabled = CopyKanjiResultsButton.IsEnabled = false;
            AnkiFunctionStatus.Text = "Checking live Anki…";
            using var client = new AnkiConnectClient(AnkiApiKey.Password);
            var progress = new Progress<string>(message => AnkiFunctionStatus.Text = message);
            var source = importedData;
            var chosenSettings = settings;
            kanjiFunctionResult = await Task.Run(() => UnusedKanji.Run(client, source, chosenSettings, progress));
            KanjiFunctionGrid.ItemsSource = kanjiFunctionResult.Rows;
            AnkiFunctionStatus.Text = kanjiFunctionResult.Summary;
            CopyKanjiSearchButton.IsEnabled = kanjiFunctionResult.ChangedSearch.Length > 0;
            CopyKanjiResultsButton.IsEnabled = true;
            SetStatus(kanjiFunctionResult.Error is null ? "Unused kanji check complete. Review the results below; refresh statistics when ready."
                : "Unused kanji check stopped. Review partial results below before running again.", kanjiFunctionResult.Error is not null);
        }
        catch (Exception error) { AnkiFunctionStatus.Text = error.Message; SetStatus(error.Message, true); }
    });

    private void CopyKanjiSearch(object sender, RoutedEventArgs e)
    {
        if (kanjiFunctionResult?.ChangedSearch is { Length: > 0 } search)
        {
            Clipboard.SetText(search);
            SetStatus("Copied. Paste into Anki's Browse search to inspect the unsuspended cards and move them when ready.");
        }
    }
    private void CopyKanjiResults(object sender, RoutedEventArgs e)
    {
        if (kanjiFunctionResult is not { } result) return;
        Clipboard.SetText(result.Summary + "\nKanji / Front\tResult\tNote ID\tCard ID\tVocabulary examples\n"
            + string.Join("\n", result.Rows.Select(r => string.Join("\t", r.Kanji.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '),
                r.Status, r.NoteId.ToString(), r.CardId.ToString(), r.Examples.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ')))));
        SetStatus("Copied the unused kanji summary and results.");
    }
}
