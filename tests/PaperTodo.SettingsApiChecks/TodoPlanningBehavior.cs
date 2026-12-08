using PaperTodo;

internal static class TodoPlanningBehavior
{
    internal static void Run()
    {
        WeightsAndMeaningfulContent();
        CloneKeepsMetadata();
        OrdersWithoutMutatingManualSequence();
        OrdersPlannedDatesAndCompletion();
        HandlesWeekBoundaries();
    }

    private static PaperItem Item(string id, int order, TodoQuadrant quadrant = TodoQuadrant.Unspecified) =>
        new() { Id = id, Text = id, Order = order, Quadrant = quadrant };

    private static void WeightsAndMeaningfulContent()
    {
        Check(TodoPlanningRules.Weight(TodoQuadrant.ImportantUrgent) == 3 &&
              TodoPlanningRules.Weight(TodoQuadrant.ImportantNotUrgent) == 2 &&
              TodoPlanningRules.Weight(TodoQuadrant.NotImportantUrgent) == 1 &&
              TodoPlanningRules.Weight(TodoQuadrant.NotImportantNotUrgent) == 0 &&
              TodoPlanningRules.Weight(TodoQuadrant.Unspecified) == 0 &&
              TodoPlanningRules.Weight((TodoQuadrant)99) == 0,
            "Quadrant weights must be fixed and unknown values must not outrank valid items.");
        Check(TodoRules.IsPlaceholder(new PaperItem()), "A completely empty todo remains the placeholder.");
        Check(TodoRules.HasMeaningfulContent(new PaperItem { Quadrant = TodoQuadrant.ImportantUrgent }) &&
              TodoRules.HasNonTextContent(new PaperItem { PlannedDate = new DateOnly(2026, 12, 7) }),
            "Metadata-only todos must not be removed as placeholders.");
        var invalid = new PaperItem { Quadrant = (TodoQuadrant)(-1), PlannedByWeek = true };
        TodoPlanningRules.Normalize(invalid);
        Check(invalid.Quadrant == TodoQuadrant.Unspecified && invalid.PlannedDate == null && !invalid.PlannedByWeek,
            "Normalization must clear unknown quadrants and meaningless week granularity.");
    }

    private static void CloneKeepsMetadata()
    {
        var original = new PaperItem
        {
            Quadrant = TodoQuadrant.NotImportantUrgent,
            PlannedDate = new DateOnly(2026, 12, 14),
            PlannedByWeek = true
        };
        var clone = TodoRules.Clone(original);
        Check(!ReferenceEquals(original, clone) && clone.Quadrant == original.Quadrant &&
              clone.PlannedDate == original.PlannedDate && clone.PlannedByWeek,
            "Clone must preserve quadrant and complete planning granularity.");
        var target = new PaperItem();
        TodoRules.CopyValues(original, target);
        Check(target.Quadrant == original.Quadrant && target.PlannedDate == original.PlannedDate &&
              target.PlannedByWeek, "CopyValues must preserve the same planning metadata.");
    }

    private static void OrdersWithoutMutatingManualSequence()
    {
        var items = new List<PaperItem>
        {
            Item("z", 7, TodoQuadrant.Unspecified),
            Item("b", 3, (TodoQuadrant)99),
            Item("a", 3, TodoQuadrant.NotImportantNotUrgent),
            Item("urgent", 8, TodoQuadrant.NotImportantUrgent),
            Item("important", 4, TodoQuadrant.ImportantNotUrgent),
            Item("highest", 9, TodoQuadrant.ImportantUrgent)
        };
        var references = items.ToArray();
        var result = TodoRules.OrderForDisplay(items, true, false).ToArray();
        Check(result.Select(item => item.Id).SequenceEqual([
            "highest", "important", "urgent", "a", "b", "z"
        ]), "Weight, order and ordinal id must provide deterministic ties, including invalid quadrants.");
        Check(items.SequenceEqual(references) && items.Select(item => item.Order).SequenceEqual([7, 3, 3, 8, 4, 9]),
            "Display ordering must not mutate the input sequence or any manual Order.");
        Check(TodoRules.OrderForDisplay(items, false, true).Select(item => item.Id)
                  .SequenceEqual(["b", "a", "important", "z", "urgent", "highest"]),
            "Manual display keeps the established stable Order sequence without weight, completion partitioning, or an added Id tie-break.");
    }

    private static void OrdersPlannedDatesAndCompletion()
    {
        var week = new DateOnly(2026, 12, 14);
        var items = new List<PaperItem>
        {
            new() { Id = "no-plan", Order = 0, Quadrant = TodoQuadrant.ImportantUrgent },
            new() { Id = "later-day", Order = 1, Quadrant = TodoQuadrant.ImportantUrgent, PlannedDate = new DateOnly(2026, 12, 16) },
            new() { Id = "week", Order = 2, Quadrant = TodoQuadrant.ImportantUrgent, PlannedDate = week, PlannedByWeek = true },
            new() { Id = "same-day-first-order", Order = 3, Quadrant = TodoQuadrant.ImportantUrgent, PlannedDate = week },
            new() { Id = "done-first", Order = 4, Done = true, Quadrant = TodoQuadrant.ImportantUrgent, PlannedDate = new DateOnly(2026, 12, 1) },
            new() { Id = "done-second", Order = 5, Done = true, Quadrant = TodoQuadrant.ImportantUrgent, PlannedDate = new DateOnly(2026, 12, 2) }
        };
        Check(TodoRules.OrderForDisplay(items, true, false).Select(item => item.Id).SequenceEqual([
                  "done-first", "done-second", "week", "same-day-first-order", "later-day", "no-plan"
              ]), "Absolute date ties must ignore granularity and use manual Order; completion alone must not partition.");
        Check(TodoRules.OrderForDisplay(items, true, true).Select(item => item.Id).SequenceEqual([
                  "week", "same-day-first-order", "later-day", "no-plan", "done-first", "done-second"
              ]), "Completion partitioning precedes all weights and dates while retaining their ordering in each partition.");
    }

    private static void HandlesWeekBoundaries()
    {
        Check(TodoPlanningRules.WeekStart(new DateOnly(2026, 12, 7)) == new DateOnly(2026, 12, 7) &&
              TodoPlanningRules.WeekStart(new DateOnly(2026, 12, 12)) == new DateOnly(2026, 12, 7) &&
              TodoPlanningRules.WeekStart(new DateOnly(2026, 12, 13)) == new DateOnly(2026, 12, 7),
            "Monday, Saturday and Sunday belong to the same Monday-starting week.");
        var today = new DateOnly(2026, 12, 7);
        Check(TodoPlanningRules.NextWeekStart(today) == new DateOnly(2026, 12, 14) &&
              TodoPlanningRules.PlanEnd(TodoPlanningRules.NextWeekStart(today), true) == new DateOnly(2026, 12, 20),
            "Next week must be the absolute 2026-12-14 through 2026-12-20 range.");
        Check(TodoPlanningRules.WeekStart(new DateOnly(2026, 11, 30)) == new DateOnly(2026, 11, 30) &&
              TodoPlanningRules.NextWeekStart(new DateOnly(2026, 11, 30)) == new DateOnly(2026, 12, 7) &&
              TodoPlanningRules.WeekStart(new DateOnly(2027, 1, 1)) == new DateOnly(2026, 12, 28) &&
              TodoPlanningRules.NextWeekStart(new DateOnly(2027, 1, 1)) == new DateOnly(2027, 1, 4),
            "Week calculations must cross month and year boundaries without rolling dates forward.");
        Check(TodoPlanningRules.PlanEnd(new DateOnly(2026, 12, 16), false) == new DateOnly(2026, 12, 16) &&
              TodoPlanningRules.PlanEnd(new DateOnly(2026, 12, 14), true) == new DateOnly(2026, 12, 20),
            "PlanEnd must distinguish a single day from Monday plus six days.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
