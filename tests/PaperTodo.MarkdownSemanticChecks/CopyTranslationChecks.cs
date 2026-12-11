using System.Runtime.CompilerServices;

namespace PaperTodo;

internal static class CopyTranslationChecks
{
    [ModuleInitializer]
    internal static void Run()
    {
        Equal(
            "bold and italic",
            MarkdownSemanticSnapshot.ToPlainText("**bold** and *italic*"),
            "Markdown emphasis is removed from plain-text copy");
        Equal(
            "label",
            MarkdownSemanticSnapshot.ToPlainText("[label](https://example.com)"),
            "Markdown link destination is removed from plain-text copy");

        var markdown = TodoClipboardFormatter.ToMarkdown(
        [
            ("buy milk", false),
            ("submitted", true)
        ]);
        Equal(
            "- [ ] buy milk" + Environment.NewLine + "- [x] submitted",
            markdown,
            "Todo completion state is preserved in Markdown copy");

        var escaped = TodoClipboardFormatter.ToMarkdown(
        [
            ("literal **stars** and [brackets]", false),
            ("first\r\n# heading-looking continuation", true)
        ]);
        Equal(
            "- [ ] literal \\*\\*stars\\*\\* and \\[brackets\\]" +
            Environment.NewLine +
            "- [x] first" + Environment.NewLine +
            "    \\# heading-looking continuation",
            escaped,
            "Todo text remains literal when translated to Markdown");

        var report = TodoWeeklyReportFormatter.Build(
        [
            ("review PR", false),
            ("ship fix", true),
            ("write doc", false)
        ], "Completed", "In progress");
        Equal(
            "Completed" + Environment.NewLine +
            "- [x] ship fix" + Environment.NewLine + Environment.NewLine +
            "In progress" + Environment.NewLine +
            "- [ ] review PR" + Environment.NewLine +
            "- [ ] write doc",
            report,
            "weekly report groups selected items by completion");
        Equal(
            "",
            TodoWeeklyReportFormatter.Build([], "Completed", "In progress"),
            "empty weekly report selection produces empty text");
        Equal(
            "Completed" + Environment.NewLine +
            "- [x] \\# heading-looking text" + Environment.NewLine + Environment.NewLine +
            "In progress" + Environment.NewLine +
            "- [ ] literal \\*\\*stars\\*\\*",
            TodoWeeklyReportFormatter.Build(
            [
                ("literal **stars**", false),
                ("# heading-looking text", true)
            ], "Completed", "In progress"),
            "weekly report preserves Todo text as literal Markdown");

        Console.WriteLine("PASS copy translation checks");
    }

    private static void Equal(string expected, string actual, string message)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{message}: expected [{expected}] actual [{actual}]");
        }
    }
}
