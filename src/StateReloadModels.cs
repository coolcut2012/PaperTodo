using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PaperTodo;

/// <summary>Copies the validated snapshot into the existing model identities held by windows.</summary>
internal static class StateReloadModels
{
    private static readonly PropertyInfo[] AppProperties = Properties<AppState>(nameof(AppState.Papers));
    private static readonly PropertyInfo[] PaperProperties = Properties<PaperData>(
        nameof(PaperData.Type), nameof(PaperData.Title), nameof(PaperData.TextZoom),
        nameof(PaperData.BodyProviderId), nameof(PaperData.BodyHeaderText), nameof(PaperData.BodyCapsuleText),
        nameof(PaperData.Items), nameof(PaperData.Content), nameof(PaperData.Tabs), nameof(PaperData.ActiveTabId),
        nameof(PaperData.LegacyType), nameof(PaperData.LegacyTitle), nameof(PaperData.LegacyTextZoom),
        nameof(PaperData.LegacyBodyProviderId), nameof(PaperData.LegacyBodyHeaderText),
        nameof(PaperData.LegacyBodyCapsuleText), nameof(PaperData.LegacyItems), nameof(PaperData.LegacyContent));
    private static readonly PropertyInfo[] TabProperties = Properties<PaperTabData>(nameof(PaperTabData.Items));

    private static PropertyInfo[] Properties<T>(params string[] excluded) => typeof(T)
        .GetProperties(BindingFlags.Instance | BindingFlags.Public)
        .Where(p => p.GetMethod != null && p.SetMethod?.IsPublic == true && !excluded.Contains(p.Name))
        .ToArray();

    internal static void Apply(AppState current, AppState next)
    {
        // Keep the committed comparison snapshot immutable, including dictionaries/new papers.
        next = StateStore.CopyForReload(next);
        Copy(AppProperties, next, current);
        var existing = current.Papers.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var papers = new List<PaperData>(next.Papers.Count);
        foreach (var source in next.Papers)
        {
            if (!existing.TryGetValue(source.Id, out var target)) target = source;
            else
            {
                Copy(PaperProperties, source, target);
                var tabs = target.Tabs.ToDictionary(tab => tab.Id, StringComparer.Ordinal);
                var orderedTabs = new List<PaperTabData>(source.Tabs.Count);
                foreach (var sourceTab in source.Tabs)
                {
                    if (!tabs.TryGetValue(sourceTab.Id, out var targetTab)) targetTab = sourceTab;
                    else
                    {
                        Copy(TabProperties, sourceTab, targetTab);
                        CopyItems(sourceTab, targetTab);
                    }
                    orderedTabs.Add(targetTab);
                }
                // Keep the lazy list identity across its temporary empty state; a fresh getter
                // would seed a default tab before the surviving tabs can be appended.
                var targetTabs = target.Tabs;
                targetTabs.Clear();
                targetTabs.AddRange(orderedTabs);
                target.ActiveTabId = source.ActiveTabId;
            }
            papers.Add(target);
        }
        current.Papers.Clear();
        current.Papers.AddRange(papers);
    }

    private static void CopyItems(PaperTabData source, PaperTabData target)
    {
        var items = target.Items.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var ordered = new List<PaperItem>(source.Items.Count);
        foreach (var item in source.Items)
        {
            if (!items.TryGetValue(item.Id, out var live)) live = item;
            else TodoRules.CopyValues(item, live);
            ordered.Add(live);
        }
        target.Items.Clear();
        target.Items.AddRange(ordered);
    }

    private static void Copy(IEnumerable<PropertyInfo> properties, object source, object target)
    {
        foreach (var property in properties) property.SetValue(target, property.GetValue(source));
    }

    internal static bool SettingsChanged(AppState before, AppState after) =>
        AppProperties.Any(p => !Equivalent(p.GetValue(before), p.GetValue(after)));

    internal static bool Equivalent<T>(T before, T after) =>
        JsonNode.DeepEquals(JsonSerializer.SerializeToNode(before), JsonSerializer.SerializeToNode(after));
}
