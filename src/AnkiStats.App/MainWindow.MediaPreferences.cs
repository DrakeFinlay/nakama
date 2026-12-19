using System.IO;
using System.Windows;
using AnkiStats.Core;

namespace AnkiStats.App;

public partial class MainWindow
{
    private MediaPreferences mediaPreferences = new();

    private void LoadMediaPreferences()
    {
        try { mediaPreferences = store.LoadMediaPreferences(); }
        catch (Exception error) when (error is IOException or System.Text.Json.JsonException or Microsoft.Data.Sqlite.SqliteException or ArgumentOutOfRangeException)
        {
            MediaPreferencesStatus.Text = "Saved media preferences could not be loaded. The default minimum of 2 is in use. " + error.Message;
        }
        MediaMinimumOccurrences.Text = mediaPreferences.MinimumOccurrences.ToString();
        UpdateMediaEligibilityText();
    }

    private void UpdateMediaEligibilityText()
    {
        MediaMiningExplanation.Text = $"Common or JLPT words need at least {mediaPreferences.MinimumOccurrences:N0} total uses across the selected completed titles (Settings → Media preferences). Ranked by number of titles, then total uses. Existing Anki vocabulary and possible matches are excluded. Counts use unique JMdict entries.";
        MediaMiningMinimum.ToolTip = $"Optional title-count filter. Common or JLPT words also need at least {mediaPreferences.MinimumOccurrences:N0} total uses across the selected titles.";
    }

    private void SaveMediaPreferences(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(MediaMinimumOccurrences.Text, out var minimum) || minimum < 1)
        {
            MediaPreferencesStatus.Text = "Minimum word occurrences must be a positive whole number (1 or more).";
            return;
        }
        var next = new MediaPreferences(minimum);
        try { store.SaveMediaPreferences(next); }
        catch (Exception error) when (error is IOException or Microsoft.Data.Sqlite.SqliteException)
        {
            MediaPreferencesStatus.Text = "Media preferences could not be saved. " + error.Message;
            return;
        }
        mediaPreferences = next;
        UpdateMediaEligibilityText();
        DrawMedia();
        MediaPreferencesStatus.Text = $"Saved. Minimum word occurrences: {minimum:N0}. Media counts and lists have updated; no restart or re-download is needed.";
    }
}
