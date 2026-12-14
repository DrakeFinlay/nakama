namespace AnkiStats.Core;

/// <summary>Actual reference memberships, independent of study-list eligibility or batch priority.</summary>
public static class JlptTags
{
    public static List<string> ForEntries(IEnumerable<DictionaryEntry> entries)
    {
        var levels = entries.SelectMany(e => e.Levels).ToHashSet(StringComparer.Ordinal);
        return new[] { "N5", "N4", "N3", "N2", "N1" }.Where(levels.Contains).ToList();
    }
}
