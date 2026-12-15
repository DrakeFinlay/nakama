using AnkiStats.Core;

internal static class MappingMaintenanceChecks
{
    public static void Run(Action<bool, string> check)
    {
        var matcher = new VocabularyMatcher(MappingChecks.Reference());
        var item = new MappingReviewItem("note:1", "Anki", "fingerprint", 1, null, null, "食べる", "", "eat", "", "", 1, ["1000001"], "review");
        var approval = new MappingMaintenance.Approval(1, item.Fingerprint, ["1000001"], .98, "Individually reviewed meaning", "食べる[たべる]", "");
        var plan = new MappingMaintenance.Plan("collection", "dictionary", [approval]);
        var queue = new Dictionary<long, MappingReviewItem> { [1] = item };
        void Validate(MappingMaintenance.Plan value) => MappingMaintenance.Validate(value, "collection", "dictionary", queue, matcher.Entries);
        bool Rejected(Action action) { try { action(); return false; } catch (InvalidOperationException) { return true; } }
        Validate(plan);
        check(Rejected(() => Validate(plan with { Approvals = [approval with { Confidence = .89 }] }))
            && Rejected(() => Validate(plan with { Approvals = [approval with { Confidence = double.NaN }] })),
            "mapping maintenance refuses sub-threshold and non-finite confidence");
        check(Rejected(() => Validate(plan with { CollectionKey = "other" }))
            && Rejected(() => Validate(plan with { DictionaryVersion = "changed" })),
            "mapping maintenance binds approvals to their collection and dictionary");
        check(Rejected(() => Validate(plan with { Approvals = [approval with { Fingerprint = "stale" }] }))
            && Rejected(() => Validate(plan with { Approvals = [approval with { NoteId = 2 }] }))
            && Rejected(() => Validate(plan with { Approvals = [approval, approval] }))
            && Rejected(() => Validate(plan with { Approvals = [approval with { EntryIds = ["missing"] }] })),
            "mapping maintenance rejects stale, resolved/outside, duplicate and absent-identity approvals");
        var note = new NoteRecord(1, "食べる[たべろ]", "", "eat", "Vocabulary", "Word", "食べる[たべろ]");
        MappingMaintenance.ValidateCorrection(note, approval, matcher);
        check(Rejected(() => MappingMaintenance.ValidateCorrection(note, approval with { Expression = "食べる[たべら]" }, matcher)),
            "mapping maintenance corrections require a dictionary-supported expression and reading");
        var grammar = note with { Category = "Grammar", SourceExpression = "Conjugate 食べる[たべる]" };
        check(Rejected(() => MappingMaintenance.ValidateCorrection(grammar, approval, matcher))
            && Rejected(() => MappingMaintenance.ValidateCorrection(grammar with { Category = "Vocabulary" }, approval, matcher)),
            "mapping maintenance protects grammar and descriptive vocabulary labels from field edits");
        MappingMaintenance.ValidateCorrection(grammar, approval with { Expression = grammar.SourceExpression }, matcher);
        check(true, "mapping maintenance permits local-only grammar links with their original labels");
    }
}
