using PaperTodo.Plugin;

namespace PaperTodo;

internal static class PaperTabs
{
    internal static PaperTabData Create(PaperData paper, string type)
    {
        type = type == PaperTypes.Note ? PaperTypes.Note : PaperTypes.Todo;
        return new PaperTabData
        {
            Type = type,
            Title = PaperTitles.DefaultTitle(
                type,
                paper.Tabs.Count(tab => tab.Type == type) + 1)
        };
    }

    internal static bool CanAdd(PaperData paper)
    {
        var tab = paper.ActiveTab;
        return tab.Type == PaperTypes.Todo ||
            string.Equals(tab.BodyProviderId, PaperBodyProviderIds.Markdown, StringComparison.Ordinal);
    }

    internal static bool HasMultipleBuiltInTabs(PaperData paper) =>
        paper.Tabs.Count > 1;

    internal static void Add(PaperData paper, string type)
    {
        var tab = Create(paper, type);
        paper.Tabs.Add(tab);
        paper.ActiveTabId = tab.Id;
        if (tab.Type == PaperTypes.Todo)
            tab.Items.Add(new PaperItem());
    }

    internal static bool Activate(PaperData paper, string tabId)
    {
        if (string.IsNullOrWhiteSpace(paper.ActiveTabId) ||
            string.Equals(paper.ActiveTabId, tabId, StringComparison.Ordinal))
            return false;
        var tab = paper.Tabs.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, tabId, StringComparison.Ordinal));
        if (tab == null) return false;
        paper.ActiveTabId = tab.Id;
        return true;
    }
}
