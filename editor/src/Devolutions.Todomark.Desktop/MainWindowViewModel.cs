namespace Devolutions.Todomark.Desktop;

using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Devolutions.Todomark.Views;

public sealed record RecentSheet(string Path)
{
    public string Name => System.IO.Path.GetFileName(this.Path);

    public string Folder => System.IO.Path.GetDirectoryName(this.Path) ?? string.Empty;

    public bool Exists => File.Exists(this.Path);

    public double Opacity => this.Exists ? 1 : 0.5;
}

public sealed class MainWindowViewModel : ObservableObject
{
    private SheetTab? activeTab;

    public ObservableCollection<SheetTab> Tabs { get; } = [];

    public ObservableCollection<RecentSheet> Recent { get; } = [];

    public SheetTab? ActiveTab
    {
        get => this.activeTab;
        set
        {
            if (this.SetProperty(ref this.activeTab, value))
            {
                foreach (SheetTab tab in this.Tabs)
                {
                    tab.IsActive = ReferenceEquals(tab, value);
                }

                this.OnPropertyChanged(nameof(this.ActiveSheet));
            }
        }
    }

    // What the View menu binds to; null when no sheet is open.
    public TodoWorkspaceViewModel? ActiveSheet => this.activeTab?.ViewModel;

    public bool HasTabs => this.Tabs.Count > 0;

    public bool HasRecent => this.Recent.Count > 0;

    public void RefreshCounts()
    {
        this.OnPropertyChanged(nameof(this.HasTabs));
        this.OnPropertyChanged(nameof(this.HasRecent));
    }

    public void SetRecent(System.Collections.Generic.IEnumerable<string> paths)
    {
        this.Recent.Clear();
        foreach (string path in paths.Where(p => this.Tabs.All(t => t.FilePath != p)))
        {
            this.Recent.Add(new RecentSheet(path));
        }

        this.RefreshCounts();
    }
}
