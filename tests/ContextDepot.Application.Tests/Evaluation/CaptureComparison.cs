namespace ContextDepot.Application.Tests.Evaluation;

/// <summary>Offline synthetic identifiers only. Inputs are reconciled by logical turn before scoring.</summary>
internal static class CaptureComparison
{
    internal record Scope(string Host, string Mode, string Language, string Target);
    internal record Case(string Id, Scope Group, IReadOnlyDictionary<string, string> Expected);
    internal record ItemKey(string Turn, string Item);

    // An unexpected write has its own item key. Additional copies are always errors.
    internal record Item(string Action, string? FirstDifference = null, bool? SearchHit = null,
        bool WrongSpace = false, int ExtraCopies = 0, string? Reason = null);

    internal record Stage(string Name, string Unit, int Passed, int Stopped = 0, int Pending = 0, int Unknown = 0)
    {
        public int Entered => checked(Passed + Stopped + Pending + Unknown);
    }

    // Delivery is observed independently of the final processing state.
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<Delivery>))]
    internal enum Delivery { Unknown, NotSent, Partial, Confirmed, Pending, NotApplicable }

    internal record Observation(string Id, string Stage, IReadOnlyDictionary<string, Item> Items,
        int? Slots = null, int? Calls = null, int? WaitMs = null, Delivery Admission = Delivery.Unknown,
        Stage[]? Stages = null, string Evidence = "synthetic");

    internal record Score(ItemKey Id, string Expected, Item Actual)
    {
        public bool Unknown => Actual.Action is "unknown" or "pending";
        public bool Correct => Expected == Actual.Action && !Actual.WrongSpace &&
            Actual.FirstDifference is null or "retrieval";
        public bool Clean => Correct && Actual.ExtraCopies == 0;
        public bool WriteError => !Correct && Actual.Action is "created" or "reused";
        public bool Searchable => Correct && Actual.Action is "created" or "reused";
    }

    internal record Report(Scope Group, string Trial, Observation[] Observations, Stage[] Funnel, Score[] Items)
    {
        public int Turns => Observations.Length;
        public int UnknownTurns => Observations.Count(t => t.Stage == "unknown");
        public int DeliveryNotApplicable => Observations.Count(t => t.Admission == Delivery.NotApplicable);
        public int PendingTurns => Observations.Count(t => t.Stage == "pending");
        public int? Calls => Sum(t => t.Calls);
        public int? WaitMs => Sum(t => t.WaitMs);
        public int? Slots => Sum(t => t.Slots);
        public int Expired => Observations.Count(t => t.Stage == "expired");
        public int ExpectedReuses => Items.Count(i => i.Expected == "reused");
        public int ExpectedCreates => Items.Count(i => i.Expected == "created");
        public int CorrectCreates => Items.Count(i => i.Correct && i.Expected == "created");
        public int Errors => Items.Sum(i => checked(i.Actual.ExtraCopies + (i.Actual.Action == "created" && !i.Correct ? 1 : 0)));
        public int Unknown => Items.Count(i => i.Actual.Action == "unknown");
        public int Pending => Items.Count(i => i.Actual.Action == "pending");
        public int CorrectReuses => Items.Count(i => i.Actual.Action == "reused" && i.Correct);
        public int WrongReuses => Items.Count(i => i.Actual.Action == "reused" && !i.Correct);
        public int WrongSpaces => Items.Count(i => i.Actual.WrongSpace);
        public int SearchMisses => Items.Count(i => i.Searchable && i.Actual.SearchHit == false);
        public int SearchUnknown => Items.Count(i => i.Searchable && i.Actual.SearchHit is null);
        public int MissedConflicts => Items.Count(i => i.Actual.FirstDifference == "missed_conflict");
        public double? Recall => ExpectedCreates == 0 ? null : (double)CorrectCreates / ExpectedCreates;
        public double? Precision => UnknownTurns > 0 || PendingTurns > 0 || Pending > 0 || Unknown > 0 || CorrectCreates + Errors == 0
            ? null : (double)CorrectCreates / (CorrectCreates + Errors);

        private int? Sum(Func<Observation, int?> measure) =>
            Observations.All(t => measure(t).HasValue) ? Observations.Sum(measure) : null;
    }

    internal record Changes(ItemKey[] Gains, ItemKey[] Regressions, ItemKey[] Unresolved);
    internal record Comparison(Changes Writes, Changes Retrieval);

    /// <summary>Compare every item, including writes outside the manifest. Unknown outcomes cannot prove a gain.</summary>
    internal static Comparison Compare(Report baseline, Report trial)
    {
        var before = baseline.Items.ToDictionary(i => i.Id);
        var after = trial.Items.ToDictionary(i => i.Id);
        if (baseline.Group != trial.Group || !baseline.Observations.Select(o => o.Id).ToHashSet()
                .SetEquals(trial.Observations.Select(o => o.Id)))
            throw new ArgumentException("Different replay cohorts", nameof(trial));

        List<ItemKey> gains = [], regressions = [], unresolved = [];
        List<ItemKey> hits = [], misses = [], uncheckedSearch = [];
        foreach (var key in before.Keys.Union(after.Keys))
        {
            var old = before.GetValueOrDefault(key);
            var current = after.GetValueOrDefault(key);
            if ((old?.Expected ?? "unexpected") != (current?.Expected ?? "unexpected"))
                throw new ArgumentException("Different expected items", nameof(trial));
            if (old?.Unknown == true || current?.Unknown == true)
                unresolved.Add(key);
            if (current is null) continue;
            if (old?.Searchable == true && current.Searchable)
            {
                if (old.Actual.SearchHit is null || current.Actual.SearchHit is null) uncheckedSearch.Add(key);
                else if (old.Actual.SearchHit != current.Actual.SearchHit)
                    (current.Actual.SearchHit.Value ? hits : misses).Add(key);
            }
            if (current.Actual.ExtraCopies > (old?.Actual.ExtraCopies ?? 0) ||
                current.WriteError && (old?.WriteError != true || old.Actual.Action != current.Actual.Action) ||
                current.Actual.WrongSpace && old?.Actual.WrongSpace != true ||
                current.Actual.FirstDifference == "missed_conflict" && old?.Actual.FirstDifference != "missed_conflict" ||
                old?.Clean == true && !current.Clean && !current.Unknown)
                regressions.Add(key);
            else if (old is { Unknown: false, Clean: false } && current.Clean)
                gains.Add(key);
        }
        return new(new(gains.ToArray(), regressions.ToArray(), unresolved.ToArray()),
            new(hits.ToArray(), misses.ToArray(), uncheckedSearch.ToArray()));
    }

    /// <summary>Keep the entire frozen manifest, even when a turn has no expected items or delivery receipt.</summary>
    internal static Report[] Evaluate(Case[] manifest, string trial, Observation[] observations)
    {
        var cases = manifest.ToDictionary(c => c.Id);
        var observed = observations.ToDictionary(o => o.Id);
        if (manifest.Length == 0 || cases.Values.Any(c => c.Expected.Values.Any(a => !IsOutcome(a))) ||
            observed.Keys.Except(cases.Keys).Any() || observations.Any(o => !Valid(o)))
            throw new ArgumentException("Invalid replay manifest or observations");

        return manifest.GroupBy(c => c.Group).Select(group =>
        {
            var turns = group.Select(c => observed.GetValueOrDefault(c.Id)
                ?? new Observation(c.Id, "unknown", new Dictionary<string, Item>(), Evidence: "manifest")).ToArray();
            var items = turns.SelectMany(turn =>
            {
                var expected = cases[turn.Id].Expected;
                return expected.Keys.Union(turn.Items.Keys).Select(key =>
                    new Score(new(turn.Id, key), expected.GetValueOrDefault(key, "unexpected"),
                        turn.Items.GetValueOrDefault(key) ?? MissingItem(turn.Stage)));
            }).ToArray();
            var delivery = new Stage("delivery", "turn",
                turns.Count(t => t.Admission == Delivery.Confirmed),
                turns.Count(t => t.Admission is Delivery.NotSent or Delivery.Partial),
                turns.Count(t => t.Admission == Delivery.Pending),
                turns.Count(t => t.Admission == Delivery.Unknown));
            var stages = turns.SelectMany(t => t.Stages ?? [])
                .GroupBy(s => (s.Name, s.Unit))
                .Select(g => new Stage(g.Key.Name, g.Key.Unit, g.Sum(s => s.Passed), g.Sum(s => s.Stopped),
                    g.Sum(s => s.Pending), g.Sum(s => s.Unknown)));
            return new Report(group.Key, trial, turns, stages.Prepend(delivery).ToArray(), items);
        }).ToArray();
    }

    private static Item MissingItem(string stage) => stage switch
    {
        "not_sent" or "unpaired" or "expired" => new("not_written", stage),
        "pending" => new("pending", stage),
        _ => new("unknown", "unknown")
    };

    private static bool IsOutcome(string action) => action is "created" or "reused" or "skipped" or "rejected";

    private static string StageUnit(string name) => name switch
    {
        "pair" or "route" or "extract" => "turn",
        "commit" => "transaction",
        _ => "slot"
    };

    private static bool Valid(Observation turn) =>
        turn.Stage is "committed" or "route" or "empty" or "validation" or "review" or "unknown" or "pending"
            or "not_sent" or "unpaired" or "expired" or "failed" &&
        Enum.IsDefined(turn.Admission) &&
        (turn.Stage is not ("unknown" or "pending") || turn.Items.Count == 0) &&
        (turn.Stage is not ("not_sent" or "unpaired" or "expired") ||
            turn.Items.Values.All(i => i.Action == "not_written" && i.ExtraCopies == 0)) &&
        (turn.Admission is not (Delivery.NotSent or Delivery.Partial or Delivery.Pending) ||
            turn.Stage is "not_sent" or "unpaired" or "pending" or "expired" or "unknown") &&
        turn.Slots is not (< 0 or > 3) && turn.Calls is not < 0 && turn.WaitMs is not < 0 &&
        turn.Items.Values.All(i => i.ExtraCopies >= 0 &&
            (IsOutcome(i.Action) || i.Action is "empty" or "unknown" or "pending" or "not_written")) &&
        (turn.Stages ?? []).All(s => s.Name is "pair" or "route" or "extract" or "validation" or "review"
            or "recall" or "decision" or "commit" && s.Unit == StageUnit(s.Name) &&
            s.Passed >= 0 && s.Stopped >= 0 && s.Pending >= 0 && s.Unknown >= 0);
}
