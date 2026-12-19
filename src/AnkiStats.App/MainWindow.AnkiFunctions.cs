using System.Windows;
using AnkiStats.Core;

namespace AnkiStats.App;

public partial class MainWindow
{
    private UnusedKanjiResult? kanjiFunctionResult;
    private MaintenanceResult? maintenanceFunctionResult;

    private void RequireMaintenanceSession()
    {
        if (store.IsIsolated || importedData?.IsSynthetic == true)
            throw new InvalidOperationException("Anki maintenance is disabled in isolated/synthetic sessions. Open the normal app to use your real profile.");
        if (settings is null || importedData is null)
            throw new InvalidOperationException("Connect your Anki profile in Settings and refresh first.");
    }

    private async void SortSuspendedPriority(object sender, RoutedEventArgs e) => await RunVocabularyMaintenance(false);
    private async void ApplyMissingClassificationTags(object sender, RoutedEventArgs e) => await RunVocabularyMaintenance(true);

    private async Task RunVocabularyMaintenance(bool tagging) => await Guard(async () =>
    {
        try
        {
            RequireMaintenanceSession();
            maintenanceFunctionResult = null;
            MaintenanceFunctionGrid.ItemsSource = null;
            KanjiFunctionGrid.Visibility = Visibility.Collapsed;
            MaintenanceFunctionGrid.Visibility = Visibility.Visible;
            CopyKanjiSearchButton.Content = "Copy changed cards / notes search";
            CopyKanjiSearchButton.IsEnabled = CopyKanjiResultsButton.IsEnabled = false;
            AnkiFunctionStatus.Text = tagging ? "Finding missing classification tags…" : "Checking Suspended card tags…";
            using var client = new AnkiConnectClient(AnkiApiKey.Password);
            var source = importedData!;
            var chosenSettings = settings!;
            var progress = new Progress<string>(message => AnkiFunctionStatus.Text = message);
            maintenanceFunctionResult = await Task.Run(async () =>
            {
                if (!tagging) return await SuspendedPriority.Run(client, source, chosenSettings, progress);
                var matcher = vocabularyMatcher ?? new VocabularyMatcher(ReferenceStore.Load()
                    ?? throw new InvalidOperationException("Download reference data in Word Coverage before applying classification tags."));
                return await ClassificationMaintenance.Run(client, source, chosenSettings, matcher,
                    store.LoadCoverageDecisions<MatchDecision>(source.CollectionKey, "matches"),
                    store.LoadCoverageDecisions<TagCheckState>(source.CollectionKey, "classification-checks"),
                    checks => store.SaveCoverageDecisions(source.CollectionKey, "classification-checks", checks),
                    LoadMappingAliases(source.CollectionKey), progress);
            });
            MaintenanceFunctionGrid.ItemsSource = maintenanceFunctionResult.Rows;
            AnkiFunctionStatus.Text = maintenanceFunctionResult.Summary;
            CopyKanjiSearchButton.IsEnabled = maintenanceFunctionResult.ChangedSearch.Length > 0;
            CopyKanjiResultsButton.IsEnabled = true;
            SetStatus(maintenanceFunctionResult.Error is null ? "Maintenance complete. Review the summary; refresh statistics when ready."
                : "Maintenance stopped. Review the partial results before running again.", maintenanceFunctionResult.Error is not null);
        }
        catch (Exception error) { AnkiFunctionStatus.Text = error.Message; SetStatus(error.Message, true); }
    });

    private async void CheckUnusedKanji(object sender, RoutedEventArgs e) => await Guard(async () =>
    {
        try
        {
            RequireMaintenanceSession();
            maintenanceFunctionResult = null;
            KanjiFunctionGrid.Visibility = Visibility.Visible;
            MaintenanceFunctionGrid.Visibility = Visibility.Collapsed;
            CopyKanjiSearchButton.Content = "Copy unsuspended cards search";
            kanjiFunctionResult = null;
            KanjiFunctionGrid.ItemsSource = null;
            CopyKanjiSearchButton.IsEnabled = CopyKanjiResultsButton.IsEnabled = false;
            AnkiFunctionStatus.Text = "Checking live Anki…";
            using var client = new AnkiConnectClient(AnkiApiKey.Password);
            var progress = new Progress<string>(message => AnkiFunctionStatus.Text = message);
            var source = importedData!;
            var chosenSettings = settings!;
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
        if (maintenanceFunctionResult?.ChangedSearch is { Length: > 0 } changed)
        {
            Clipboard.SetText(changed);
            SetStatus("Copied. Paste into Anki's Browse search to inspect the changed cards or notes.");
            return;
        }
        if (kanjiFunctionResult?.ChangedSearch is { Length: > 0 } search)
        {
            Clipboard.SetText(search);
            SetStatus("Copied. Paste into Anki's Browse search to inspect the unsuspended cards and move them when ready.");
        }
    }
    private void CopyKanjiResults(object sender, RoutedEventArgs e)
    {
        if (maintenanceFunctionResult is { } maintenance)
        {
            static string Cell(string value) => value.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
            Clipboard.SetText(maintenance.Summary + "\nWord / Front\tResult\tNote ID\tCard ID\tDetails\n"
                + string.Join("\n", maintenance.Rows.Select(r => string.Join("\t", Cell(r.Word), r.Status, r.NoteId.ToString(), r.CardId?.ToString() ?? "", Cell(r.Details)))));
            SetStatus("Copied the maintenance summary and results.");
            return;
        }
        if (kanjiFunctionResult is not { } result) return;
        Clipboard.SetText(result.Summary + "\nKanji / Front\tResult\tNote ID\tCard ID\tVocabulary examples\n"
            + string.Join("\n", result.Rows.Select(r => string.Join("\t", r.Kanji.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '),
                r.Status, r.NoteId.ToString(), r.CardId.ToString(), r.Examples.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ')))));
        SetStatus("Copied the unused kanji summary and results.");
    }
}
