namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Devolutions.Todomark.Import;
using Devolutions.Todomark.Views;

public sealed record ImportFormatItem(string? Id, string Name, string Hint);

public sealed record ImportChoice(string SourcePath, ITodoImporter Importer, TodoImportResult Result);

public sealed partial class ImportDialog : Window
{
    private static readonly ImportFormatItem[] Formats =
    [
        new(null, "Detect automatically", "From the file name and content"),
        new("todotxt", "todo.txt", "todo.txt, done.txt"),
        new("taskpaper", "TaskPaper", ".taskpaper"),
        new("markdown", "Markdown", "GitHub, Obsidian Tasks, Dataview"),
        new("logseq", "Logseq", "Journal and page files"),
        new("xit", "[x]it!", ".xit"),
        new("org", "Org-mode", ".org"),
        new("todoist-csv", "Todoist", "CSV export"),
        new("ticktick-csv", "TickTick", "CSV backup"),
        new("asana-csv", "Asana", "CSV export"),
        new("google-tasks", "Google Tasks", "Takeout Tasks.json"),
        new("trello", "Trello", "Board JSON export"),
        new("ical", "iCalendar tasks", ".ics: Apple Reminders, Thunderbird, Nextcloud, Outlook"),
        new("plain", "Plain list", "Copied from Microsoft To Do, Apple Reminders, Things..."),
    ];

    private string? path;

    private string? text;

    private ImportChoice? current;

    public ImportDialog()
    {
        this.InitializeComponent();
        TodoDialogButtons.Arrange(this.FooterButtons);
        this.FormatList.ItemsSource = Formats;
        this.FormatList.SelectedIndex = 0;
        this.DropZone.AddHandler(DragDrop.DragEnterEvent, (_, _) => this.DropZone.Classes.Add("over"));
        this.DropZone.AddHandler(DragDrop.DragLeaveEvent, (_, _) => this.DropZone.Classes.Remove("over"));
        this.DropZone.AddHandler(DragDrop.DropEvent, this.OnDrop);
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        this.DropZone.Classes.Remove("over");
        string? dropped = e.DataTransfer.TryGetFiles()?.Select(static f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault();
        if (dropped != null)
        {
            this.Load(dropped);
        }
    }

    private async void OnChoose(object? sender, RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFile> files = await this.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a file to import",
            FileTypeFilter =
            [
                new FilePickerFileType("Tasks from another app") { Patterns = ["*.txt", "*.taskpaper", "*.md", "*.markdown", "*.xit", "*.org", "*.csv", "*.json", "*.ics"] },
                FilePickerFileTypes.All,
            ],
        });
        string? chosen = files.Select(static f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault();
        if (chosen != null)
        {
            this.Load(chosen);
        }
    }

    private void Load(string source)
    {
        try
        {
            this.text = File.ReadAllText(source);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.FooterNote.Text = "Couldn't read that file: " + ex.Message;
            return;
        }

        this.path = source;
        this.FileName.Text = Path.GetFileName(source);
        this.FileFolder.Text = Path.GetDirectoryName(source);
        this.DropZone.IsVisible = false;
        this.FileCard.IsVisible = true;
        this.PreviewArea.IsVisible = true;
        this.Refresh();
    }

    private void OnFormatChanged(object? sender, SelectionChangedEventArgs e) => this.Refresh();

    private void Refresh()
    {
        if (this.path == null || this.text == null)
        {
            return;
        }

        string? id = (this.FormatList.SelectedItem as ImportFormatItem)?.Id;
        ITodoImporter? importer = id != null ? TodoImporters.Find(id) : TodoImporters.Guess(this.path, this.text);
        this.Summary.Children.Clear();
        if (importer == null)
        {
            this.current = null;
            this.Preview.Text = string.Empty;
            this.Summary.Children.Add(Chip("Format not recognised: pick one on the left", "accent-warning-100", "text-400"));
            this.ImportButton.IsEnabled = false;
            return;
        }

        TodoImportResult result = importer.Import(this.text, DateTime.Now);
        this.current = new ImportChoice(this.path, importer, result);
        this.Preview.Text = string.Join("\n", result.Lines.Take(400));
        int tasks = TodoParser.Parse(result.Text).AllTasks().Count();
        int exact = result.Notes.Count(static n => n.Fidelity == TodoImportFidelity.Exact);
        int kept = result.Notes.Count(static n => n.Fidelity is TodoImportFidelity.Approximated or TodoImportFidelity.KeptAsText);
        int lost = result.Notes.Count(static n => n.Fidelity == TodoImportFidelity.Lost);
        this.Summary.Children.Add(Chip((id == null ? "Detected: " : string.Empty) + importer.Name, "accent-brand-100", "text-brand"));
        this.Summary.Children.Add(Chip(tasks + (tasks == 1 ? " task" : " tasks"), "fill-200", "text-400"));
        this.Summary.Children.Add(Chip(exact + " kinds map exactly", "accent-success-100", "accent-success-500"));
        if (kept > 0)
        {
            this.Summary.Children.Add(Chip(kept + " kept in another form", "accent-warning-100", "text-400"));
        }

        if (lost > 0)
        {
            this.Summary.Children.Add(Chip(lost + " left out", "accent-danger-100", "accent-danger-500"));
        }

        this.ImportButton.IsEnabled = true;
    }

    private Border Chip(string label, string back, string fore)
    {
        return new Border
        {
            Classes = { "chip" },
            Margin = new Avalonia.Thickness(0, 0, 6, 6),
            Background = this.Brush(back),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = label,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Foreground = this.Brush(fore),
            },
        };
    }

    // Design-system tokens are colours in some themes and brushes in others.
    private IBrush? Brush(string key) => this.TryFindResource(key, this.ActualThemeVariant, out object? value) switch
    {
        _ when value is IBrush brush => brush,
        _ when value is Color color => new SolidColorBrush(color),
        _ => null,
    };

    private void OnImport(object? sender, RoutedEventArgs e) => this.Close(this.current);

    private void OnCancel(object? sender, RoutedEventArgs e) => this.Close(null);
}
