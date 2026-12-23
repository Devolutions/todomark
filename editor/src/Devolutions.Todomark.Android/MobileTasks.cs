namespace Devolutions.Todomark.Mobile;

using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Views;

// What the phone's screens share about a sheet's sections and tasks: which section a pill names, what is for today, a
// date in words, and the round box drawn for a status.
public static class MobileTasks
{
    // The tasks above the first heading, as Home's "Tasks" row opens them.
    public const string LooseSection = "\u0001";

    // How a pill remembers its section: by its name and, where several share a name, by which of them it is
    // in the sheet's order, so the second "Later" is not taken for the first. A name alone is the first of that name.
    public static string SectionKey(IReadOnlyList<TodoOutlineEntry> outline, int index)
    {
        string name = outline[index].Name;
        int before = 0;
        for (int i = 0; i < index; i++)
        {
            if (outline[i].Name == name)
            {
                before++;
            }
        }

        return before == 0 ? name : name + "\u0002" + before.ToString(CultureInfo.InvariantCulture);
    }

    // Where the section a key names is in the outline now; -1 once it was renamed or removed.
    public static int SectionIndex(IReadOnlyList<TodoOutlineEntry> outline, string key)
    {
        for (int i = 0; i < outline.Count; i++)
        {
            if (SectionKey(outline, i) == key)
            {
                return i;
            }
        }

        return -1;
    }

    // Due by today, or planned for today ("@day=", as the desktop's Today view plans a day): what Home's Today counts.
    // The desktop's Today, rule for rule: a day picked, a scheduled or due day reached (a week or a month due
    // counts by its last day), never a task that has not started yet.
    public static bool IsToday(TodoTask task, TodoDocument doc) => TodoPlanning.IsToday(task, DateTime.Now, TodoPlanning.WeekStartsSunday(doc));

    public static DateTime? DueDate(TodoTask task) =>
        task.Due != null && DateTime.TryParseExact(task.Due.Replace('/', '-'), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime due) ? due : null;

    // The circle is drawn, not a CheckBox: it says so itself, with the task's name, and takes the focus and Space.
    public static void AsCheckBox(Border hit, TodoTask task, Action toggle)
    {
        hit.Focusable = true;
        Avalonia.Automation.AutomationProperties.SetControlTypeOverride(hit, Avalonia.Automation.Peers.AutomationControlType.CheckBox);
        Avalonia.Automation.AutomationProperties.SetName(hit, (task.IsClosed ? AppStrings.Swipe_Done + ": " : string.Empty) + TaskRowText.Title(task));
        hit.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Space or Key.Enter)
            {
                e.Handled = true;
                toggle();
            }
        };
    }

    // The status as a round box: blue and ticked when done, amber while it is under way, red or amber for priority.
    public static Border Circle(TodoTask task, double size = 24)
    {
        Border circle = new()
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 14, 0, 0),
        };
        string border = task.IsDone ? "accent-brand-500"
            : task.IsClosed ? "text-100"
            : task.Status.Kind == TodoStatusKind.Active ? "accent-warning-500"
            : task.Priority >= 2 ? "accent-danger-500"
            : task.Priority == 1 ? "accent-warning-500"
            : "text-100";
        circle.Res(Border.BorderBrushProperty, border);
        if (task.IsDone)
        {
            circle.Res(Border.BackgroundProperty, "accent-brand-500");
            circle.Child = MobileUi.Icon("check", size * 0.62, "fill-100");
            ((TodoIcon)circle.Child).Thickness = 2.6;
        }
        else if (task.IsClosed)
        {
            circle.Child = MobileUi.Icon("close", size * 0.55, "text-100");
        }
        else if (task.Status.Kind == TodoStatusKind.Active)
        {
            circle.Res(Border.BackgroundProperty, "accent-warning-100");
            circle.Child = MobileUi.Icon("minus", size * 0.6, "accent-warning-600");
            ((TodoIcon)circle.Child).Thickness = 2.6;
        }
        else if (task.Char != ' ')
        {
            circle.Child = new TextBlock { Text = task.Char.ToString(), FontSize = size * 0.5, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                .Res(TextBlock.ForegroundProperty, "text-200");
        }

        return circle;
    }

    public static string DueText(DateTime due)
    {
        DateTime today = DateTime.Today;
        if (due == today)
        {
            return AppStrings.Date_Today;
        }

        if (due == today.AddDays(1))
        {
            return AppStrings.Date_Tomorrow;
        }

        if (due > today && due < today.AddDays(7))
        {
            return CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(due.DayOfWeek);
        }

        return due.ToString(due.Year == today.Year ? "d MMM" : "d MMM yyyy", CultureInfo.CurrentCulture);
    }
}
