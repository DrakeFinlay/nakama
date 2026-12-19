namespace AnkiStats.Core;

/// <summary>Source Common membership, including entries excluded from study batches.</summary>
public static class CommonTags
{
    public static List<string> ForEntries(IEnumerable<DictionaryEntry> entries) =>
        entries.Any(e => e.Common) ? ["Common"] : [];
}
