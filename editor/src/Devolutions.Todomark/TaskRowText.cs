namespace Devolutions.Todomark;

using System.Collections.Generic;
using System.Linq;

// The title shown on cards and rows: the spec's title, except that a tag or person used as a word in the sentence
// ("Read about the @vendor licence terms") stays as that word instead of leaving a gap.
public static class TaskRowText
{
    public static string Title(TodoTask task)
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
