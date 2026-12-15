using System.IO;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using AnkiStats.Core;

namespace AnkiStats.App;

public partial class MainWindow
{
    private void ValidateCreationSession()
    {
        if (store.IsIsolated || data?.IsSynthetic == true) throw new InvalidOperationException("Note creation is disabled in isolated/synthetic sessions. Use the normal app with your real profile.");
        if (settings is null || data is null || importedData is null || coverage is null) throw new InvalidOperationException("Connect a collection and install vocabulary reference data first.");
        if (settings.CollectionKey != importedData.CollectionKey || settings.Signature != importedData.Signature)
            throw new InvalidOperationException("Refresh the current settings successfully before creating notes.");
    }
    private async void PreviewJlptCommonNotes(object sender, RoutedEventArgs e) => await PreviewNewNotes(null);
    private async void PreviewLoanwordNotes(object sender, RoutedEventArgs e) => await PreviewNewNotes(LoanwordList.SelectedIndex == 0);

    private Task PreviewNewNotes(bool? commonLoanwords) => Guard(async () =>
    {
        try
        {
            ValidateCreationSession();
            if (!int.TryParse(NewWordCount.Text, out var count) || count <= 0) throw new InvalidOperationException("Enter a positive whole number of words, for example 10.");
            using var client = new AnkiConnectClient(AnkiApiKey.Password);
            var imported = importedData!; var selectedCoverage = coverage!; var chosenSettings = settings!;
            var model = imported.Metadata.NoteTypes.Find(t => t.Name == "Japanese") ?? throw new InvalidOperationException("The imported profile has no Japanese note type.");
            var profile = Path.GetFileName(Path.TrimEndingDirectorySeparator(imported.SourceProfileFolder));
            var progress = new Progress<string>(message => CreationStatus.Text = message);
            await AnkiConnection.Verify(client, profile, model.Id);
            if (selectedCoverage.Reference.Metadata.FormSelectionVersion < 1 || selectedCoverage.Reference.Metadata.SenseVersion < 1
                || !VocabularyTypes.Available(selectedCoverage.Reference))
            {
                CreationStatus.Text = "Updating study forms and vocabulary types from the pinned dictionary snapshot…";
                var reference = await Task.Run(() => ReferenceStore.Download(progress));
                vocabularyMatcher = await Task.Run(() => new VocabularyMatcher(reference));
                await UpdateCoverage();
                selectedCoverage = coverage ?? throw new InvalidOperationException("Coverage could not be loaded after the reference update.");
            }
            var journal = await Task.Run(() => store.LoadCoverageDecisions<CreationAttempt>(imported.CollectionKey, "creation"));
            SaveGeneratedMatches(imported.CollectionKey, journal);
            var plan = await Task.Run(() =>
            {
                var decisions = store.LoadCoverageDecisions<MatchDecision>(imported.CollectionKey, "matches");
                return commonLoanwords is bool common
                    ? NoteCreation.PrepareLoanwords(client, selectedCoverage, imported, chosenSettings, common, count, journal, progress, matchingDecisions: decisions)
                    : NoteCreation.Prepare(client, selectedCoverage, imported, chosenSettings, count, journal, progress, matchingDecisions: decisions);
            });
            CreationStatus.Text = $"Prepared {plan.Notes.Count:N0} of {count:N0} requested words. "
                + (commonLoanwords.HasValue ? "Review new loanwords." : "Review additions and existing-note updates.");
            await ReviewNewNotes(client, plan, selectedCoverage, imported, chosenSettings, journal, commonLoanwords);
        }
        catch (Exception error) { CreationStatus.Text = error.Message; SetStatus(error.Message, true); }
    });
    private async Task ReviewNewNotes(AnkiConnectClient client, CreationPlan plan, CoverageAnalysis selectedCoverage, ImportedCollection imported,
        Settings chosenSettings, List<CreationAttempt> journal, bool? commonLoanwords = null)
    {
        var previewNotes = new ObservableCollection<NewVocabularyNote>(plan.Notes);
        var mediaBatch = plan.Notes.Any(n => n.Media.Length > 0 || n.Tier is "Other" or "Common / JLPT");
        var loanwordBatch = commonLoanwords.HasValue;
        var requestedWords = commonLoanwords switch { true => "common loanwords", false => "non-common loanwords", null => "words" };
        var window = new Window { Owner = this, Title = "Preview Anki vocabulary changes", Width = mediaBatch ? 1200 : 1050, Height = 700, MinWidth = 700, MinHeight = 500, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var layout = new DockPanel { Margin = new Thickness(20) }; window.Content = layout;
        string HeaderText() => $"{previewNotes.Count:N0} / {plan.Requested:N0} requested {requestedWords} · profile {plan.Profile}\nNew-note destination: {NoteCreation.Destination} · Japanese note type.\n"
            + (loanwordBatch ? "New notes fill Front and English.\n" : "Updates keep their current decks. Identical written words share one note, with definitions under each reading. Existing notes retain their definitions and review history.\n")
            + (loanwordBatch ? "" : mediaBatch ? $"Source titles use the Media field when available. Sentence is populated only where shown below: {previewNotes.Count(n => n.Sentence.Length > 0):N0} with a source sentence, {previewNotes.Count(n => n.Sentence.Length == 0):N0} blank. Other fields remain blank.\n"
                : "New notes leave other fields blank. Updates preserve existing fields.\n")
            + (plan.Notes.Count < plan.Requested ? "Only this many eligible words remain after duplicate and possible-match checks.\n" : "")
            + (plan.Pending > 0 ? $"{plan.Pending:N0} pending attempts are excluded; use Check pending additions to reconcile them.\n" : "")
            + (plan.DuplicateWords?.Count > 0 ? $"{plan.DuplicateWords.Count:N0} existing duplicate written words will be left unchanged; expand their list below.\n" : "")
            + "Select words and choose Remove selected (or press Delete) to leave them out of this batch. This does not permanently exclude them.";
        var header = new TextBlock { Text = HeaderText(), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(header, Dock.Top); layout.Children.Add(header);
        if (plan.DuplicateWords?.Count > 0)
        {
            var duplicateDetails = new Expander { Header = $"Existing duplicate written words ({plan.DuplicateWords.Count:N0})", Margin = new Thickness(0, 0, 0, 10),
                Content = new TextBox { Text = string.Join("\n", plan.DuplicateWords), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 110, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
            DockPanel.SetDock(duplicateDetails, Dock.Top); layout.Children.Add(duplicateDetails);
        }
        var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) }; DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) }; footer.Children.Add(status);
        var buttons = new WrapPanel(); footer.Children.Add(buttons);
        string ApplyLabel() => loanwordBatch ? $"Create {previewNotes.Count:N0}" : $"Create {previewNotes.Count(n => n.Update is null):N0} · Update {previewNotes.Count(n => n.Update is not null):N0}";
        var create = new Button { Content = ApplyLabel() }; buttons.Children.Add(create);
        var remove = new Button { Content = "Remove selected", IsEnabled = false }; buttons.Children.Add(remove);
        var cancel = new Button { Content = "Cancel" }; buttons.Children.Add(cancel);
        var details = new TextBox { IsReadOnly = true, Height = 110, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(details, Dock.Bottom); layout.Children.Add(details);
        var grid = new DataGrid { ItemsSource = previewNotes, SelectionMode = DataGridSelectionMode.Extended,
            SelectionUnit = DataGridSelectionUnit.FullRow, IsReadOnly = true, CanUserDeleteRows = false };
        foreach (var (label, path, width) in new[] { ("Action", "Action", 115), ("Priority", "Tier", loanwordBatch ? 158 : 90), ("Front", "Front", 220), ("English", "Meaning", 400) })
            grid.Columns.Add(new DataGridTextColumn { Header = label, Binding = new Binding(path), Width = width });
        if (mediaBatch)
            foreach (var (label, path, width) in new[] { ("Source sentence (blank when unavailable)", "Sentence", 380), ("Media / sentence source", "Media", 220) })
                grid.Columns.Add(new DataGridTextColumn { Header = label, Binding = new Binding(path), Width = width });
        grid.SelectionChanged += (_, _) =>
        {
            remove.IsEnabled = grid.IsEnabled && grid.SelectedItems.Count > 0;
            details.Text = grid.SelectedItem is NewVocabularyNote note ? note.Action + (note.Update is {} update ? $" · note {update.BeforeNote.Id}\nBefore: {update.BeforeNote.SourceExpression}" : "")
                + "\n" + note.Front + "\n" + note.Meaning + "\nJMdict " + string.Join(", ", note.EntryIds)
                + (mediaBatch ? "\nSentence: " + (note.Sentence.Length == 0 ? "[blank]" : note.Sentence) + "\nMedia: " + note.Media : "") : "";
        };
        grid.SelectedIndex = 0; layout.Children.Add(grid);
        var sending = false;
        void RemoveSelected()
        {
            if (sending || !grid.IsEnabled) return;
            var selected = grid.SelectedItems.Cast<NewVocabularyNote>().ToList();
            if (selected.Count == 0) return;
            var nextIndex = grid.SelectedIndex;
            foreach (var note in selected) previewNotes.Remove(note);
            header.Text = HeaderText();
            create.Content = ApplyLabel();
            create.IsEnabled = previewNotes.Count > 0;
            grid.SelectedIndex = Math.Min(nextIndex, previewNotes.Count - 1);
            status.Text = $"Words removed from this batch: {plan.Notes.Count - previewNotes.Count:N0}. Removed words may appear in future previews.";
        }
        remove.Click += (_, _) => RemoveSelected();
        grid.PreviewKeyDown += (_, args) => { if (args.Key == Key.Delete) { RemoveSelected(); args.Handled = true; } };
        create.IsEnabled = previewNotes.Count > 0;
        window.Closing += (_, args) => { if (sending) args.Cancel = true; };
        cancel.Click += (_, _) => window.Close();
        TaskCompletionSource<CreationResult?> completion = new();
        window.Closed += (_, _) => completion.TrySetResult(null);
        create.Click += async (_, _) =>
        {
            if (sending || previewNotes.Count == 0) return;
            var selectedPlan = plan with { Notes = previewNotes.ToList() };
            sending = true; create.IsEnabled = cancel.IsEnabled = remove.IsEnabled = grid.IsEnabled = false;
            try
            {
                var progress = new Progress<string>(message => status.Text = message);
                var result = await Task.Run(() => NoteCreation.Create(client, selectedPlan, selectedCoverage, imported, chosenSettings, journal,
                    attempts => store.SaveCoverageDecisions(imported.CollectionKey, "creation", attempts), progress));
                completion.TrySetResult(result); sending = false; window.Close();
            }
            catch (Exception error) { sending = false; create.IsEnabled = false; cancel.IsEnabled = true; status.Text = "Creation stopped. " + error.Message + " Check pending additions before retrying."; }
        };
        window.ShowDialog();
        var outcome = await completion.Task;
        if (outcome is null) return;
        CreationStatus.Text = $"Created {outcome.Added.Count(a => !a.Updated):N0} notes; updated {outcome.Added.Count(a => a.Updated):N0} existing notes; {outcome.Skipped:N0} skipped after rechecking. "
            + (outcome.Error ?? "Daily limits were not changed.");
        var identityError = false;
        try { SaveGeneratedMatches(imported.CollectionKey, journal); }
        catch (Exception error) { identityError = true; CreationStatus.Text += " Local match identities could not be saved: " + error.Message + " Notes already created remain in Anki. Use Check pending additions to recover their identities."; }
        // Refresh even after a partial/uncertain batch: an interrupted response may have
        // reached Anki. Keep creation receipts and errors distinct from refresh failures.
        var refreshError = false;
        try
        {
            await RefreshInternal();
            CreationStatus.Text += " Statistics and coverage refreshed.";
        }
        catch (Exception error)
        {
            refreshError = true;
            CreationStatus.Text += " Automatic refresh failed: " + error.Message
                + " Created notes remain in Anki. Previous statistics are retained. Use Fast Refresh to retry.";
        }
        SetStatus(CreationStatus.Text, outcome.Error is not null || identityError || refreshError);
    }
    private async void CheckPendingAdditions(object sender, RoutedEventArgs e) => await Guard(async () =>
    {
        try
        {
            ValidateCreationSession(); var imported = importedData!;
            var model = imported.Metadata.NoteTypes.Single(t => t.Name == "Japanese");
            var journal = store.LoadCoverageDecisions<CreationAttempt>(imported.CollectionKey, "creation");
            using var client = new AnkiConnectClient(AnkiApiKey.Password);
            await Task.Run(() => NoteCreation.Reconcile(client, Path.GetFileName(Path.TrimEndingDirectorySeparator(imported.SourceProfileFolder)), model.Id, journal,
                attempts => store.SaveCoverageDecisions(imported.CollectionKey, "creation", attempts)));
            SaveGeneratedMatches(imported.CollectionKey, journal);
            CreationStatus.Text = "Pending additions checked against live Anki. Existing notes with recorded dictionary identities are acknowledged; entries not found can be requested again. No notes were added or deleted.";
        }
        catch (Exception error) { CreationStatus.Text = error.Message; SetStatus(error.Message, true); }
    });
    private void SaveGeneratedMatches(string collection, List<CreationAttempt> journal)
    {
        var matches = store.LoadCoverageDecisions<MatchDecision>(collection, "matches");
        var updated = NoteCreation.GeneratedMatches(matches, journal);
        store.SaveCoverageDecisions(collection, "matches", updated);
    }
}
