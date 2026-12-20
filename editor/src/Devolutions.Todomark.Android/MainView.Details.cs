namespace Devolutions.Todomark.Mobile;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Views;

// A task's details, in a sheet from the bottom: everything about it as plain rows, each saved into its line as it
// changes.
public sealed partial class MainView
{
    private void ShowDetails(TodoTask task, bool focusNote = false)
    {
        if (this.sheet?.ViewModel.Document is not { } doc || this.list.Current(task) is not { } t)
        {
            return;
        }

        int line = t.Line;
        string raw = doc.Lines[line];
        string me = this.sheet.ViewModel.Me;

        // The task shown, in the newest parse: still on its line with the same words, or, after a sync moved it, the
        // only line that reads the same. Anything else is another task: nothing is done to it.
        TodoTask? Find(TodoDocument now)
        {
            if (line < now.Lines.Count && now.Lines[line] == raw && now.AllTasks().FirstOrDefault(x => x.Line == line) is { } same)
            {
                return same;
            }

            List<TodoTask> twins = now.AllTasks().Where(x => now.Lines[x.Line] == raw).ToList();
            return twins.Count == 1 ? twins[0] : null;
        }

        // After a change in place the task is still on its line: the sheet is drawn again from the new parse. A change
        // that moved it (done, with "done = bottom") closes the sheet instead of showing the task that took its line.
        void Change(Func<TodoDocument, TodoTask, List<string>> edit)
        {
            if (this.sheet?.ViewModel.Document is not { } now || Find(now) is not { } current)
            {
                this.CloseSheet();
                return;
            }

            List<string> lines = edit(now, current);
            int tail = now.Lines.Count - current.End;
            bool inPlace = tail >= 0 && lines.Count >= current.Line + tail
                && lines.Take(current.Line).SequenceEqual(now.Lines.Take(current.Line))
                && lines.Skip(lines.Count - tail).SequenceEqual(now.Lines.Skip(current.End));
            int at = current.Line;
            this.list.Apply(lines);
            if (inPlace && this.sheet.ViewModel.Document.AllTasks().FirstOrDefault(x => x.Line == at) is { } after)
            {
                this.ShowDetails(after);
            }
            else
            {
                this.CloseSheet();
            }
        }

        List<string> SetText(TodoDocument d, TodoTask x, string text) => TodoEdits.SetText(d.Lines, x.Line, text);

        StackPanel body = new() { Spacing = 0 };

        // The title, editable as the line itself.
        Grid head = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Border circle = MobileTaskList.Circle(t, 28);
        circle.Margin = new Thickness(0, 6, 12, 0);
        Border circleHit = new() { Child = circle, Background = Brushes.Transparent };
        void Toggle() => Change((d, x) => TodoActions.ToggleDone(d, x, me, DateTime.Now));
        circleHit.Tapped += (_, _) => Toggle();
        MobileTaskList.AsCheckBox(circleHit, t, Toggle);
        head.Children.Add(circleHit);
        // A photo's link stays out of the box and is put back on save: the words are edited, the photo is kept.
        IReadOnlyList<string> photos = TaskRowText.ImageLinks(t);
        string shown = TaskRowText.WithoutImageLinks(t, t.Text);
        TextBox titleBox = new() { Text = shown, FontSize = 19, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, AcceptsReturn = false, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0, 4) };
        titleBox.Flat();
        void SaveTitle()
        {
            if ((titleBox.Text ?? string.Empty).Trim() == shown)
            {
                // Untouched: the line stays as written, its photo link where it was.
                return;
            }

            string typed = (titleBox.Text ?? string.Empty).Trim();
            string text = string.Join(' ', new[] { typed }.Concat(photos).Where(static s => s.Length > 0));
            if (text.Length > 0 && this.sheet?.ViewModel.Document is { } now && Find(now) is { } current && current.Text != text)
            {
                shown = typed;
                line = current.Line;
                this.list.Apply(SetText(now, current, text));
                if (this.sheet?.ViewModel.Document is { } saved && line < saved.Lines.Count)
                {
                    raw = saved.Lines[line];
                }
            }
        }

        titleBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                SaveTitle();
                this.Focus();
            }
        };
        titleBox.LostFocus += (_, _) => SaveTitle();
        Grid.SetColumn(titleBox, 1);
        head.Children.Add(titleBox);
        body.Children.Add(head);

        // A photo taken for the line, large enough to read what it shows.
        if (this.list.ImageFile(t) is { } photoFile)
        {
            try
            {
                using FileStream stream = File.OpenRead(photoFile);
                Avalonia.Media.Imaging.Bitmap photo = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream, 1080);
                body.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(12),
                    ClipToBounds = true,
                    Margin = new Thickness(0, 8, 0, 8),
                    MaxHeight = 320,
                    Child = new Image { Source = photo, Stretch = Stretch.Uniform },
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException || MobilePlatform.IsError(ex))
            {
                App.Log(ex);
            }
        }

        // Status: every status the sheet knows, as chips.
        WrapPanel statuses = new() { Margin = new Thickness(0, 12, 0, 4) };
        foreach (TodoStatus status in doc.Statuses.Where(static s => !s.Unknown))
        {
            char c = status.Char;
            Button chip = MobileUi.Chip(status.Name, status.Char == t.Char, () => Change((d, x) => TodoActions.SetStatus(d, x, c, me, DateTime.Now)));
            chip.Margin = new Thickness(0, 0, 8, 8);
            statuses.Children.Add(chip);
        }

        body.Children.Add(statuses);

        // Due, priority: chips with the value they set; the current one lit.
        DateTime? due = MobileTaskList.DueDate(t);
        body.Children.Add(MobileUi.SectionLabel(AppStrings.Details_Due + (due is { } d0 ? " · " + MobileTaskList.DueText(d0) : string.Empty)));
        WrapPanel dates = new();
        foreach ((string label, int? days) in new (string, int?)[] { (AppStrings.Date_Today, 0), (AppStrings.Date_Tomorrow, 1), (AppStrings.Date_NextWeek, 7), (AppStrings.Date_Clear, null) })
        {
            bool on = days is int n ? due == DateTime.Today.AddDays(n) : due == null;
            Button chip = MobileUi.Chip(label, on, () => Change((d, x) => SetText(d, x, days is int n2 ? TodoEdits.SetDue(x.Text, Day(n2)) : TodoEdits.RemoveMarkers(x.Text, static m => m.Type == TodoMarkerType.Due).TrimEnd())));
            chip.Margin = new Thickness(0, 0, 8, 8);
            dates.Children.Add(chip);
        }

        body.Children.Add(dates);
        body.Children.Add(MobileUi.SectionLabel(AppStrings.Details_Priority));
        WrapPanel priorities = new();
        foreach ((string label, int level) in new[] { (AppStrings.Details_None, 0), (AppStrings.Priority_Low, 1), (AppStrings.Priority_Medium, 2), (AppStrings.Priority_High, 3) })
        {
            Button chip = MobileUi.Chip(label, t.Priority == level, () => Change((d, x) => SetText(d, x, TodoEdits.SetPriority(x.Text, level))), level > 0 ? "important" : null);
            chip.Margin = new Thickness(0, 0, 8, 8);
            priorities.Children.Add(chip);
        }

        body.Children.Add(priorities);

        // What there is to read, as rows: size, tags, people.
        if (t.Estimate > 0)
        {
            body.Children.Add(Field(AppStrings.Details_Estimate, "~" + (t.Estimate >= 60 ? (t.Estimate / 60.0).ToString("0.#", CultureInfo.CurrentCulture) + "h" : t.Estimate + "m")));
        }

        string tags = string.Join("  ", t.NonTwinTags.Where(static x => x.Name != null).Select(static x => x.Raw).Concat(t.People.Where(static p => p.Name != null).Select(static p => p.Raw)));
        if (tags.Length > 0)
        {
            body.Children.Add(Field(AppStrings.Details_Tags, tags));
        }

        // Section: move it to another one. Sections as the list shows them: headings, and the title lines over tasks.
        List<TodoOutlineEntry> outline = TodoOutline.Build(doc);
        if (outline.Count > 0)
        {
            body.Children.Add(MobileUi.SectionLabel(AppStrings.Details_Section));
            WrapPanel sections = new();
            int? Within(TodoDocument d, TodoTask x) => TodoOutline.Build(d).LastOrDefault(e => e.Line < x.Line)?.Line;
            int? mine = Within(doc, t);
            foreach (TodoOutlineEntry section in outline)
            {
                int target = section.Line;
                string name = section.Name;
                Button chip = MobileUi.Chip(name, mine == section.Line, () =>
                {
                    if (this.sheet?.ViewModel.Document is { } now && Find(now) is { } current && Within(now, current) != target)
                    {
                        (List<string> lines, _) = TodoEdits.MoveToSection(now, current.Line, current.End, target, null);
                        this.list.Apply(lines);
                        this.CloseSheet();
                        this.ShowToast(string.Format(CultureInfo.CurrentCulture, AppStrings.Toast_Moved, name));
                    }
                }, "sections");
                chip.Margin = new Thickness(0, 0, 8, 8);
                sections.Children.Add(chip);
            }

            body.Children.Add(sections);
        }

        // Notes: what was said, then a box to add one, written as a dated note line under the task.
        body.Children.Add(MobileUi.SectionLabel(AppStrings.Details_Notes));
        foreach (TodoNote note in t.Notes)
        {
            StackPanel n = new() { Margin = new Thickness(4, 2, 0, 8) };
            n.Children.Add(MobileUi.Text(note.Body, 15));
            string by = string.Join(" · ", new[] { note.Date, note.Who }.Where(static s => !string.IsNullOrEmpty(s)));
            if (by.Length > 0)
            {
                n.Children.Add(MobileUi.Text(by, 12, "text-100"));
            }

            body.Children.Add(n);
        }

        foreach (TodoDescription description in t.Description)
        {
            TextBlock text = MobileUi.Text(description.Text.Trim(), 15, "text-300");
            text.Margin = new Thickness(4, 2, 0, 8);
            body.Children.Add(text);
        }

        TextBox noteBox = new() { PlaceholderText = AppStrings.Details_AddNote, AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, MinHeight = 44, FontSize = 15 };
        noteBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
            {
                return;
            }

            e.Handled = true;
            string text = (noteBox.Text ?? string.Empty).Trim();
            if (text.Length > 0)
            {
                Change((d, x) => TodoEdits.AddNote(d.Lines, x, me, text, DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            }
        };
        body.Children.Add(noteBox);

        // The line itself, for what has no row here; and delete.
        body.Children.Add(MobileUi.ListRow("raw", AppStrings.Details_AsText, null, () =>
        {
            this.CloseSheet();
            this.SetScreen(Screen.Text);
            int at = line;
            Dispatcher.UIThread.Post(() => this.sheet?.ViewModel.RevealLine(at), DispatcherPriority.Background);
        }, "text-brand"));
        body.Children.Add(MobileUi.ListRow("close", AppStrings.Details_Delete, null, () =>
        {
            if (this.sheet?.ViewModel.Document is { } now && Find(now) is { } current)
            {
                this.list.Apply(TodoActions.DeleteTasks(now, [current.Line]));
                this.CloseSheet();
                this.ShowToast(string.Format(CultureInfo.CurrentCulture, AppStrings.Toast_Deleted, TaskRowText.Title(current)));
            }
        }, "accent-danger-500"));

        this.ShowSheet(body);
        if (focusNote)
        {
            Dispatcher.UIThread.Post(() =>
            {
                noteBox.BringIntoView();
                noteBox.Focus();
            }, DispatcherPriority.Background);
        }
    }

    private static Control Field(string label, string value)
    {
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 46 };
        row.Children.Add(MobileUi.Text(label, 15));
        TextBlock right = MobileUi.Text(value, 15, "text-brand");
        Grid.SetColumn(right, 1);
        row.Children.Add(right);
        return new Border { Child = row, BorderThickness = new Thickness(0, 0, 0, 1) }.Res(Border.BorderBrushProperty, "border-200");
    }
}
