namespace PaperTodo;

internal static class TodoPlanningRules
{
    internal static int Weight(TodoQuadrant quadrant) => quadrant switch
    {
        TodoQuadrant.ImportantUrgent => 3,
        TodoQuadrant.ImportantNotUrgent => 2,
        TodoQuadrant.NotImportantUrgent => 1,
        _ => 0
    };

    // Null PlannedDate is the only no-plan state: it has no week end and clears granularity.
    internal static void Normalize(PaperItem item)
    {
        if (!Enum.IsDefined(item.Quadrant)) item.Quadrant = TodoQuadrant.Unspecified;
        if (!item.PlannedDate.HasValue) item.PlannedByWeek = false;
    }

    internal static DateOnly WeekStart(DateOnly date) =>
        date.AddDays(-((7 + (int)date.DayOfWeek - (int)DayOfWeek.Monday) % 7));

    internal static DateOnly NextWeekStart(DateOnly today) => WeekStart(today).AddDays(7);

    internal static DateOnly PlanEnd(DateOnly plannedDate, bool byWeek) =>
        byWeek ? WeekStart(plannedDate).AddDays(6) : plannedDate;
}
