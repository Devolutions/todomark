namespace Devolutions.Todomark;

using System.Collections.Generic;
using System.Linq;

// The title shown on cards and rows: the spec's title, except that a tag or person used as a word in the sentence
// ("Read about the @vendor licence terms") stays as that word instead of leaving a gap.
public static class TaskRowText
{
    public static string Title(TodoTask task) => WithoutImagePaths(task, TitleWithWords(task));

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

    private static string TitleWithWords(TodoTask task)
    {
        List<TodoMarker> words = task.Markers.Where(m => m.Type is TodoMarkerType.Tag or TodoMarkerType.Person && m.Value == null && m.Name != null && TodoParser.IsInSentence(task.Text, m, task.Markers)).ToList();
        if (words.Count == 0)
        {
            return task.Title;
        }

        string title = TodoParser.TitleOf(task.Text, task.Markers.Except(words).ToList());
        foreach (TodoMarker word in words)
        {
            title = title.Replace(word.Raw, word.Name, System.StringComparison.Ordinal);
        }

        return title;
    }
}
