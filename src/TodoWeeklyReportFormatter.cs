using System.Text;

namespace PaperTodo;

internal static class TodoWeeklyReportFormatter
{
    internal static string Build(
        IReadOnlyList<(string Text, bool Done)> items,
        string completedHeading,
        string inProgressHeading)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            return string.Empty;
        }

        var completed = new List<(string Text, bool Done)>();
        var inProgress = new List<(string Text, bool Done)>();
        foreach (var item in items)
        {
            (item.Done ? completed : inProgress).Add(item);
        }

        var sections = new StringBuilder();
        AppendSection(sections, completedHeading, completed);
        AppendSection(sections, inProgressHeading, inProgress);
        return sections.ToString();
    }

    private static void AppendSection(
        StringBuilder result,
        string heading,
        IReadOnlyList<(string Text, bool Done)> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        if (result.Length > 0)
        {
            result.AppendLine().AppendLine();
        }

        result.Append(heading).AppendLine().Append(TodoClipboardFormatter.ToMarkdown(items));
    }
}
