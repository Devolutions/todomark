namespace Devolutions.Todomark;

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

// The JSON projection of a parsed sheet described by the "Data model" section of the spec: what todomark list --json
// and the conformance tests share. Line numbers are 1-based, absent values are null and absent lists are empty.
public static class TodoDataModel
{
    public static string ToJson(TodoDocument doc, bool indented = false)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter w = new(stream, new JsonWriterOptions { Indented = indented, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            Write(w, doc);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static void Write(Utf8JsonWriter w, TodoDocument doc)
    {
        w.WriteStartObject();
        w.WritePropertyName("header");
        if (doc.Header.Start < 0)
        {
            w.WriteNullValue();
        }
        else
        {
            WriteHeader(w, doc.Header);
        }

        w.WriteStartArray("lines");

        // The empty piece after a final line ending is not a line.
        int count = doc.Lines.Count > 0 && doc.Lines[^1].Length == 0 ? doc.Lines.Count - 1 : doc.Lines.Count;
        foreach (TodoLineInfo info in doc.LineInfo.Take(count))
        {
            w.WriteStringValue(info.Kind.ToString().ToLowerInvariant());
        }

        w.WriteEndArray();
        w.WriteStartArray("tasks");
        foreach (TodoTask task in doc.Tasks)
        {
            WriteTask(w, task);
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void WriteHeader(Utf8JsonWriter w, TodoHeader header)
    {
        w.WriteStartObject();
        w.WriteString("version", header.Version);
        w.WriteStartArray("statuses");
        foreach (TodoStatus status in header.Statuses)
        {
            w.WriteStartObject();
            w.WriteString("char", status.Char.ToString());
            w.WriteString("name", status.Name);
            w.WriteString("kind", status.Kind.ToString().ToLowerInvariant());
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("views");
        foreach (TodoSavedView view in header.Views)
        {
            w.WriteStartObject();
            w.WriteString("name", view.Name);
            w.WriteString("query", view.Query);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartObject("settings");
        foreach (KeyValuePair<string, string> setting in header.Settings)
        {
            w.WriteString(setting.Key, setting.Value);
        }

        w.WriteEndObject();
        w.WriteEndObject();
    }

    public static void WriteTask(Utf8JsonWriter w, TodoTask task)
    {
        w.WriteStartObject();
        w.WriteNumber("line", task.Line + 1);
        w.WriteString("status", task.Char.ToString());
        w.WriteString("kind", task.Status.Kind.ToString().ToLowerInvariant());
        w.WriteString("title", task.Title);
        w.WriteString("section", task.Section?.Name);
        w.WriteString("id", task.Id);
        w.WriteString("due", task.Due);
        w.WriteString("start", task.Start);
        WriteNumberOrNull(w, "priority", task.Priority);
        WriteNumberOrNull(w, "estimate", task.Estimate);
        w.WriteString("category", task.Category);
        w.WriteStartArray("people");
        foreach (TodoMarker person in task.People)
        {
            w.WriteStringValue(person.Name);
        }

        w.WriteEndArray();
        w.WriteStartArray("after");
        foreach (string id in task.After)
        {
            w.WriteStringValue(id);
        }

        w.WriteEndArray();
        w.WriteStartArray("tags");
        foreach (TodoMarker tag in task.NonTwinTags)
        {
            w.WriteStartObject();
            w.WriteString("name", tag.Name);
            w.WriteString("value", tag.Value);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("links");
        foreach (TodoMarker link in task.Links)
        {
            w.WriteStringValue(link.Value);
        }

        w.WriteEndArray();
        w.WriteStartArray("sheetLinks");
        foreach (TodoMarker marker in task.Markers.Where(static m => m.Type == TodoMarkerType.SheetLink))
        {
            TodoSheetLink link = TodoLinks.Parse(marker.Value!);
            w.WriteStartObject();
            w.WriteString("file", link.File);
            w.WriteString("heading", link.Heading);
            w.WriteString("id", link.Id);
            w.WriteString("label", link.Label);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("notes");
        foreach (TodoNote note in task.Notes)
        {
            w.WriteStartObject();
            w.WriteString("date", note.Date);
            w.WriteString("who", note.Who);
            w.WriteString("text", note.Body);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("properties");
        foreach (TodoProperty property in task.Properties)
        {
            w.WriteStartObject();
            w.WriteString("name", property.Name);
            w.WriteString("value", property.Value);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("description");
        foreach (TodoDescription line in task.Description)
        {
            w.WriteStringValue(line.Text);
        }

        w.WriteEndArray();
        w.WriteStartArray("children");
        foreach (TodoTask child in task.Children)
        {
            WriteTask(w, child);
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void WriteNumberOrNull(Utf8JsonWriter w, string name, int value)
    {
        if (value > 0)
        {
            w.WriteNumber(name, value);
        }
        else
        {
            w.WriteNull(name);
        }
    }
}
