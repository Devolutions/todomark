namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

public static class TodoHeaderEdits
{
    // Adds "view <name> = <query>" at the end of the header, creating a header when the sheet has none.
    // Null when the name is unusable or a view with that name already exists.
    public static List<string>? AddView(TodoDocument doc, string name, string query)
    {
        name = name.Replace(" = ", " ").Trim();
        query = query.Trim();
        if (name.Length == 0 || query.Length == 0 || doc.Header.Views.Any(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        List<string> lines = [.. doc.Lines];
        string line = "view " + name + " = " + query;
        if (doc.Header.End > 0)
        {
            lines.Insert(doc.Header.End - 1, line);
        }
        else
        {
            lines.InsertRange(0, ["---", line, "---"]);
        }

        return lines;
    }

    // Removes the header line of the saved view with this name; null when there is none.
    public static List<string>? RemoveView(TodoDocument doc, string name)
    {
        for (int i = 1; i < doc.Header.End - 1; i++)
        {
            string t = doc.Lines[i].Trim();
            int eq = t.IndexOf(" = ", StringComparison.Ordinal);
            if (t.StartsWith("view ", StringComparison.Ordinal) && eq > 5 && t[5..eq].Trim() == name)
            {
                List<string> lines = [.. doc.Lines];
                lines.RemoveAt(i);

                // A header left with nothing in it goes too, so pinning then removing gives back the original file.
                if (lines.Take(doc.Header.End - 2).Skip(1).All(string.IsNullOrWhiteSpace))
                {
                    lines.RemoveRange(0, doc.Header.End - 1);
                }

                return lines;
            }
        }

        return null;
    }
}
