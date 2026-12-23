namespace Devolutions.Todomark;

using System.Collections.Generic;
using System.Linq;

// The title shown on cards and rows: the spec's title, except that a tag or person used as a word in the sentence
// ("Read about the @vendor licence terms") stays as that word instead of leaving a gap.
public static class TaskRowText
{
    public static string Title(TodoTask task) => WithoutImagePaths(task, TitleWithWords(task, task.Text));

    // The title with its "{Group}" badges apart, for rows that draw them in front of the words.
    public static TodoBadgedTitle Badged(TodoTask task) => TodoLabels.Badged(task, Title(task), text => WithoutImagePaths(task, TitleWithWords(task, text)));

    // The image links of a line that say only where the file is ([[work.assets/photo.jpg]]), as written.
    public static IReadOnlyList<string> ImageLinks(TodoTask task) => task.Markers
        .Where(static m => m.Type == TodoMarkerType.SheetLink && m.Value != null && TodoLinks.Parse(m.Value) is { Label: null } link && TodoImages.ImageTarget(link) != null)
        .Select(static m => m.Raw)
        .ToList();

    // The line's text with those links taken out, for editing the words around a photo without touching the photo.
    public static string WithoutImageLinks(TodoTask task, string text)
    {
        foreach (string raw in ImageLinks(task))
        {
            text = text.Replace(raw, string.Empty, System.StringComparison.Ordinal);
        }

        return string.Join(' ', text.Split(' ', System.StringSplitOptions.RemoveEmptyEntries));
    }

    // An image link without its own | text says only where the file is: rows and cards show it as a pill, not in the title.
    private static string WithoutImagePaths(TodoTask task, string title)
    {
        foreach (TodoMarker marker in task.Markers.Where(static m => m.Type == TodoMarkerType.SheetLink && m.Value != null))
        {
            if (TodoLinks.Parse(marker.Value!) is { Label: null } link && TodoImages.ImageTarget(link) is { } target)
            {
                title = title.Replace(marker.Raw, string.Empty, System.StringComparison.Ordinal).Replace(target, string.Empty, System.StringComparison.Ordinal);
            }
        }

        return string.Join(' ', title.Split(' ', System.StringSplitOptions.RemoveEmptyEntries));
    }

    private static string TitleWithWords(TodoTask task, string text)
    {
        List<TodoMarker> words = task.Markers.Where(m => m.Type is TodoMarkerType.Tag or TodoMarkerType.Person && m.Value == null && m.Name != null && TodoParser.IsInSentence(text, m, task.Markers)).ToList();
        if (words.Count == 0)
        {
            return TodoParser.TitleOf(text, task.Markers);
        }

        string title = TodoParser.TitleOf(text, task.Markers.Except(words).ToList());
        foreach (TodoMarker word in words)
        {
            title = title.Replace(word.Raw, word.Name, System.StringComparison.Ordinal);
        }

        return title;
    }
}
