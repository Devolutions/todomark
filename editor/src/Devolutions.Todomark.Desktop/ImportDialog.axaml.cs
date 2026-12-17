namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Import;
using Devolutions.Todomark.Views;
using Devolutions.Todomark.Views.Resources;

public sealed record ImportFormatItem(string? Id, string Name, string Hint);

public sealed record ImportChoice(string SourcePath, ITodoImporter Importer, TodoImportResult Result);

public sealed partial class ImportDialog : Window
{
    private static readonly ImportFormatItem[] Formats =
    [
        new(null, DialogStrings.Import_Format_Auto, DialogStrings.Import_Format_Auto_Hint),
        new("todotxt", "todo.txt", "todo.txt, done.txt"),
        new("taskpaper", "TaskPaper", ".taskpaper"),
        new("markdown", "Markdown", "GitHub, Obsidian Tasks, Dataview"),
        new("logseq", "Logseq", DialogStrings.Import_Format_Logseq_Hint),
        new("xit", "[x]it!", ".xit"),
        new("org", "Org-mode", ".org"),
        new("todoist-csv", "Todoist", DialogStrings.Import_Format_CsvExport_Hint),
        new("ticktick-csv", "TickTick", DialogStrings.Import_Format_CsvBackup_Hint),
        new("asana-csv", "Asana", DialogStrings.Import_Format_CsvExport_Hint),
        new("google-tasks", "Google Tasks", "Takeout Tasks.json"),
        new("trello", "Trello", DialogStrings.Import_Format_Trello_Hint),
        new("ical", DialogStrings.Import_Format_ICal, ".ics: Apple Reminders, Thunderbird, Nextcloud, Outlook"),
        new("plain", DialogStrings.Import_Format_Plain, DialogStrings.Import_Format_Plain_Hint),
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
            Title = DialogStrings.Import_Picker_Title,
            FileTypeFilter =
            [
                new FilePickerFileType(DialogStrings.Import_Picker_Filter) { Patterns = ["*.txt", "*.taskpaper", "*.md", "*.markdown", "*.xit", "*.org", "*.csv", "*.json", "*.ics"] },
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
            this.FooterNote.Text = string.Format(CultureInfo.CurrentCulture, DialogStrings.Import_ReadError, ex.Message);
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
            this.Summary.Children.Add(Chip(DialogStrings.Import_NotRecognised, "accent-warning-100", "text-400"));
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
        this.Summary.Children.Add(Chip(id == null ? string.Format(CultureInfo.CurrentCulture, DialogStrings.Import_Detected, importer.Name) : importer.Name, "accent-brand-100", "text-brand"));
        this.Summary.Children.Add(Chip(Plural.Pick(tasks, DialogStrings.Import_Tasks_One, DialogStrings.Import_Tasks_Other), "fill-200", "text-400"));
        this.Summary.Children.Add(Chip(Plural.Pick(exact, DialogStrings.Import_Exact_One, DialogStrings.Import_Exact_Other), "accent-success-100", "accent-success-500"));
        if (kept > 0)
        {
            this.Summary.Children.Add(Chip(string.Format(CultureInfo.CurrentCulture, DialogStrings.Import_Kept, kept), "accent-warning-100", "text-400"));
        }

        if (lost > 0)
        {
            this.Summary.Children.Add(Chip(string.Format(CultureInfo.CurrentCulture, DialogStrings.Import_Lost, lost), "accent-danger-100", "accent-danger-500"));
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
