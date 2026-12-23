namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Views;

public partial class MainWindow : Window
{
    private static readonly FilePickerFileType ImportFiles = new(WindowStrings.FileType_Import) { Patterns = ["*.txt", "*.taskpaper", "*.md", "*.markdown", "*.xit", "*.org", "*.csv", "*.json", "*.ics"] };

    private static readonly FilePickerFileType TodoFiles = new(WindowStrings.FileType_Sheet) { Patterns = ["*.todomark", "*.todo", "*.todo.txt", "*.txt", "*.md"] };

    private readonly DesktopSettings settings = DesktopSettings.Load();

    private readonly MainWindowViewModel model = new();

    // Optional sync of the library folder (Settings > Sync); off until the user connects a provider.
    private readonly DesktopSync sync;

    private readonly DispatcherTimer reminderTimer = new() { Interval = TimeSpan.FromSeconds(20) };

    private readonly Stack<string> closed = new();

    private WindowNotificationManager? notifications;

    private bool exiting;

    private int pendingLine = -1;

    // The last position and size while neither maximized nor minimized: what a restart restores under a maximized window.
    private PixelPoint? normalPosition;

    private Size? normalSize;

    private GlobalHotKey? hotKey;

    private QuickAddWindow? quickAdd;

    public MainWindow()
        : this([])
    {
    }

    public MainWindow(string[] args)
    {
        this.InitializeComponent();
        this.DataContext = this.model;
        this.RestorePlacement();
        this.Screens.Changed += (_, _) => Dispatcher.UIThread.Post(this.BringBackIfLost, DispatcherPriority.Background);
        this.PositionChanged += (_, e) =>
        {
            if (this.WindowState == WindowState.Normal)
            {
                this.normalPosition = e.Point;
            }
        };
        SheetTab.Autosave = this.settings.Autosave;
        TodoWorkspaceViewModel.Reminders = this.settings.Reminders;
        this.AutosaveItem.IsChecked = this.settings.Autosave;
        this.ApplyPlatformChrome();

        this.ApplyTheme(this.settings.Theme);
        Devolutions.Todomark.Views.TodoAppearance.Load(this.settings.FontSize, this.settings.BadgeColors, this.settings.EditorFont, this.settings.WordWrap);
        Devolutions.Todomark.Views.TodoAppearance.LoadHiddenStatusParts(this.settings.HiddenStatusParts);
        Devolutions.Todomark.Views.TodoAppearance.LoadHiddenViews(this.settings.HideBoard, this.settings.HideSections);
        Devolutions.Todomark.Views.TodoAppearance.SetCompactNav(this.settings.CompactNav);
        Devolutions.Todomark.Views.TodoAppearance.ViewsChanged += (_, _) =>
        {
            if (this.settings.CompactNav != Devolutions.Todomark.Views.TodoAppearance.CompactNav)
            {
                this.settings.CompactNav = Devolutions.Todomark.Views.TodoAppearance.CompactNav;
                this.settings.Save();
            }
        };
        Devolutions.Todomark.Views.TodoAppearance.DeleteKey = this.settings.DeleteKey;
        Devolutions.Todomark.TodoSettings.AppDefaults = this.settings.SheetDefaults;
        Devolutions.Todomark.Views.TodoAppearance.LoadTaskPanel(this.settings.TaskPanel, this.settings.TaskPanelWidth);
        Devolutions.Todomark.Views.TodoAppearance.TaskPanelChanged += (_, _) =>
        {
            this.settings.TaskPanel = Devolutions.Todomark.Views.TodoAppearance.TaskPanel;
            this.settings.TaskPanelWidth = Devolutions.Todomark.Views.TodoAppearance.TaskPanelWidth;
            this.settings.Save();
        };
        this.WordWrapItem.IsChecked = this.settings.WordWrap;
        Devolutions.Todomark.Views.TodoAppearance.Changed += (_, _) =>
        {
            this.settings.WordWrap = Devolutions.Todomark.Views.TodoAppearance.WordWrap;
            this.WordWrapItem.IsChecked = this.settings.WordWrap;
            this.settings.FontSize = Devolutions.Todomark.Views.TodoAppearance.FontSize;
            this.settings.BadgeColors = new(Devolutions.Todomark.Views.TodoAppearance.CustomColors);
            this.settings.EditorFont = Devolutions.Todomark.Views.TodoAppearance.Font == Devolutions.Todomark.Views.TodoAppearance.DefaultFont ? null : Devolutions.Todomark.Views.TodoAppearance.Font;
            this.settings.HiddenStatusParts = [.. Devolutions.Todomark.Views.TodoAppearance.HiddenStatusParts];
            this.settings.Save();
        };

        Devolutions.Todomark.Views.TodoSettingsWindow.App = new AppSettings(this);
        this.sync = new DesktopSync(this.settings);
        if (!Devolutions.Todomark.Views.TodoSettingsWindow.ExtraAppPages.Exists(static p => p.Name == SyncSettingsPage.Name))
        {
            Devolutions.Todomark.Views.TodoSettingsWindow.ExtraAppPages.Add(SyncSettingsPage.Create(this.sync, this.settings));
            Devolutions.Todomark.Views.TodoSettingsWindow.SyncOn = () => this.sync.IsOn;
        }

        this.syncChip = new Button
        {
            Classes = { "sb" },
            IsVisible = false,
            [Avalonia.Automation.AutomationProperties.NameProperty] = SyncStrings.Chip_Name,
            Content = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6, Children = { this.syncChipDot, this.syncChipText } },
        };
        this.syncChip.Click += this.OnSyncChip;
        this.model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.ActiveTab))
            {
                this.PlaceSyncChip();
            }
        };
        this.sync.StatusChanged += this.ShowSyncStatus;
        this.Activated += (_, _) => this.sync.SetActivity(Devolutions.Todomark.Sync.SyncActivity.Active);
        this.Deactivated += (_, _) => this.sync.SetActivity(Devolutions.Todomark.Sync.SyncActivity.Background);
        this.sync.Start();
        // Switching to another program is not a tray click: only a deactivation that lands on the taskbar counts.
        this.Deactivated += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (ForegroundWindow.IsTaskbarInFront())
            {
                this.lastDeactivated = DateTime.UtcNow;
            }
        }, DispatcherPriority.Background);

        // Rebuilt when opened, never while open: replacing the clicked item kept the menu from closing.
        this.FillBadgeColorsMenu();
        this.EditorFontMenu.SubmenuOpened += (_, e) =>
        {
            if (e.Source == this.EditorFontMenu)
            {
                this.FillBadgeColorsMenu();
            }
        };
        this.BadgeColorsMenu.SubmenuOpened += (_, e) =>
        {
            if (e.Source == this.BadgeColorsMenu)
            {
                this.FillBadgeColorsMenu();
            }
        };
        this.reminderTimer.Tick += (_, _) => this.CheckReminders();
        this.reminderTimer.Start();
        this.Deactivated += (_, _) =>
        {
            this.SaveAll();
            this.SaveNewSheetsToSync(includeActive: true);
            this.PersistOpenSheets();
        };
        this.RecentMenu.SubmenuOpened += (_, _) => this.FillRecentMenu();
        this.AddHandler(KeyDownEvent, this.OnWindowKeyDown, RoutingStrategies.Tunnel);
        this.WireTabDrag();

        List<string> toOpen = [.. this.settings.Tabs.Count > 0 ? this.settings.Tabs : this.settings.OpenFiles];
        if (toOpen.Count == 0 && this.settings.FilePath != null)
        {
            toOpen.Add(this.settings.FilePath);
        }

        // "--line n" comes from "Todomark open": the caret lands on that line of the first file once the window shows.
        this.pendingLine = TakeLineFlag(ref args);

        toOpen.AddRange(FileArguments(args).Select(Path.GetFullPath));
        foreach (string token in toOpen.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (token.StartsWith(UnsavedPrefix, StringComparison.Ordinal))
            {
                string id = token[UnsavedPrefix.Length..];
                if (File.Exists(Path.Combine(SheetTab.BackupFolder, id + ".todomark")))
                {
                    this.OpenSheet(null, activate: false, backupId: id);
                }
            }
            else if (File.Exists(token))
            {
                this.OpenSheet(token, activate: false);
            }
        }

        string? wanted = FileArguments(args).FirstOrDefault() is { } a ? Path.GetFullPath(a) : this.settings.ActiveFile;
        SheetTab? active = this.model.Tabs.FirstOrDefault(t => string.Equals(TabToken(t), wanted, StringComparison.OrdinalIgnoreCase));
        this.Activate(active ?? this.model.Tabs.FirstOrDefault());
        this.RefreshRecent();
    }

    // The zero-based line of "--line n", removed from args; -1 when there is none.
    private static int TakeLineFlag(ref string[] args)
    {
        int lineFlag = Array.IndexOf(args, "--line");
        if (lineFlag < 0 || lineFlag + 1 >= args.Length || !int.TryParse(args[lineFlag + 1], out int line))
        {
            return -1;
        }

        args = [.. args.Where((_, i) => i != lineFlag && i != lineFlag + 1)];
        return line - 1;
    }

    // Todomark started again while this copy runs: the files it was given open here and the window comes to the front.
    public void OpenFromAnotherStart(string[] args)
    {
        // The start at sign-in while a copy already runs: nothing to open, and no window asked for.
        if (this.exiting || Array.IndexOf(args, StartWithWindows.TrayArgument) >= 0)
        {
            return;
        }

        int line = TakeLineFlag(ref args);
        string[] files = [.. FileArguments(args).Where(File.Exists)];
        foreach (string file in files)
        {
            this.OpenSheet(file, activate: file == files[0]);
        }

        this.ShowFromTray();

        // The first file may have failed to open: the line belongs to it, not to the sheet that was already in front.
        if (line >= 0 && files.Length > 0 && this.model.ActiveTab is { } tab && string.Equals(tab.FilePath, files[0], StringComparison.OrdinalIgnoreCase))
        {
            this.RevealLineSoon(tab, line);
        }
    }

    private static IEnumerable<string> FileArguments(string[] args) => args.Where(static a => !a.StartsWith('-'));

    // After the first layout: a sheet just opened has no lines to scroll to yet.
    private void RevealLineSoon(SheetTab tab, int line) =>
        Dispatcher.UIThread.Post(() => tab.ViewModel.RevealLine(line), DispatcherPriority.Background);

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        this.notifications = new WindowNotificationManager(this) { Position = NotificationPosition.BottomRight, MaxItems = 3 };
        if (Program.StartedAfterRenderError)
        {
            // After the first layout: a notice shown while the window is still opening is never seen.
            Dispatcher.UIThread.Post(() => this.notifications?.Show(new Notification(WindowStrings.Notice_Restarted_Title, WindowStrings.Notice_Restarted_Text, NotificationType.Warning, TimeSpan.FromSeconds(15))), DispatcherPriority.Background);
        }
        // A window opened minimized (the start in the tray) is not at a place worth remembering.
        if (this.WindowState != WindowState.Minimized)
        {
            this.normalPosition ??= this.Position;
            this.normalSize ??= this.ClientSize;
        }
        this.model.ActiveTab?.View.FocusEditor();
        if (this.pendingLine >= 0 && this.model.ActiveTab is { } tab)
        {
            int line = this.pendingLine;
            this.pendingLine = -1;
            this.RevealLineSoon(tab, line);
        }

        // After the first layout, like the notice above: a reminder shown while the window is still opening is never seen.
        Dispatcher.UIThread.Post(this.CheckReminders, DispatcherPriority.Background);
        this.ScheduleUpdateCheck();
        if (!this.hotKeyApplied)
        {
            this.hotKeyApplied = true;

            // Said once at start, or the shortcut would just seem broken. A copy run beside the main one always loses it.
            if (!this.ApplyQuickAddHotKey() && !Program.MultiInstance)
            {
                this.notifications?.Show(new Notification(WindowStrings.Notice_QuickAdd_Title, string.Format(CultureInfo.CurrentCulture, WindowStrings.Notice_QuickAdd_Taken, this.settings.QuickAddHotKey), NotificationType.Warning, TimeSpan.FromSeconds(12)));
            }
        }
    }

    // Once per window: Opened comes again each time the window returns from the tray.
    private bool hotKeyApplied;

    // Registers the shortcut from the settings in place of the current one. False when another app holds it: quick add
    // then has no shortcut until another one is chosen.
    private bool ApplyQuickAddHotKey()
    {
        this.hotKey?.Dispose();
        this.hotKey = null;
        TodoHotKey? keys = null;
        bool wanted = OperatingSystem.IsWindows() && TodoHotKey.TryParse(this.settings.QuickAddHotKey, out keys);
        if (wanted && keys != null)
        {
            this.hotKey = GlobalHotKey.Register(this, keys);
            if (this.hotKey != null)
            {
                this.hotKey.Pressed += (_, _) => this.ShowQuickAdd(nearTray: false);
            }
        }

        if (OperatingSystem.IsWindows() && TrayIcon.GetIcons(Application.Current!) is { Count: > 0 } icons)
        {
            icons[0].ToolTipText = this.hotKey != null ? string.Format(CultureInfo.CurrentCulture, WindowStrings.Tray_Tip_Keys, keys) : WindowStrings.Tray_Tip;
        }

        return !wanted || this.hotKey != null;
    }

    // Tray click and the quick-add shortcut: the box adds to the active sheet, saved or not.
    public void ShowQuickAdd(bool nearTray = true)
    {
        if (this.QuickAddTarget() is not { } target)
        {
            this.ShowFromTray();
            return;
        }

        if (this.quickAdd != null)
        {
            this.quickAdd.Activate();
            return;
        }

        TodoDocument doc = target.ViewModel.Document;
        List<TodoOutlineEntry> outline = TodoOutline.Build(doc);
        QuickAddWindow box = new(
            target.Title,
            TodoSettings.Get(doc, TodoSettings.Inbox).Trim(),
            [.. outline.Select(static s => (s.Name, s.Level))],
            // The section picked last time, when this sheet has it; else where a task goes with none picked.
            this.lastQuickAddSection is { } last && outline.Exists(s => string.Equals(s.Name.Trim(), last, StringComparison.OrdinalIgnoreCase))
                ? last
                : TodoOutline.DefaultAddSection(doc, outline),
            this.AddQuickTask);
        this.quickAdd = box;
        box.Closed += (_, _) =>
        {
            this.lastQuickAddSection = box.PickedSection;
            this.quickAdd = null;
        };
        if (nearTray)
        {
            this.quickAdd.PlaceNearTray();
        }
        else
        {
            this.quickAdd.PlaceCentered();
        }

        this.quickAdd.Show();
        this.quickAdd.Activate();
    }

    private SheetTab? QuickAddTarget() => this.model.ActiveTab ?? this.model.Tabs.FirstOrDefault();

    // The section the last quick add box was left on, by name: the next box starts there when the sheet still has it.
    private string? lastQuickAddSection;

    private string? AddQuickTask(string text, int? sectionIndex)
    {
        if (this.QuickAddTarget() is not { } target)
        {
            return WindowStrings.QuickAdd_NoSheet;
        }

        if (target.HasConflict)
        {
            return string.Format(CultureInfo.CurrentCulture, WindowStrings.QuickAdd_Conflict, target.Title);
        }

        target.ViewModel.AddFromOutside(text, sectionIndex);
        target.SaveIfAutosave();
        this.model.RefreshCounts();
        return null;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        this.SaveAll();
        this.PersistOpenSheets();
        if (!this.exiting && this.settings.CloseToTray && this.model.Tabs.Any(static t => t.Store != null))
        {
            // Reminders keep running from the tray, and unsaved edits stay in memory.
            e.Cancel = true;
            this.Hide();
        }
        else if (!this.exiting)
        {
            // Not kept in the tray: closing the window quits, asking first about edits that would be lost. Left running
            // with no window, the app would have nothing to bring it back where no tray icon shows.
            e.Cancel = true;
            Dispatcher.UIThread.Post(this.ExitApp);
        }

        base.OnClosing(e);
    }

    // ---------- updates ----------

    private DispatcherTimer? updateTimer;

    // The notice's × hides it until the next start; Skip hides that version for good.
    private bool updateDismissed;

    // The saved answer shows at once; GitHub is asked 30 seconds after start (not on the startup path), then every few
    // hours while the app stays open, at most once a day.
    private void ScheduleUpdateCheck()
    {
        if (this.updateTimer != null)
        {
            return;
        }

        _ = Task.Run(UpdateInstaller.CleanUp);
        this.ShowUpdateBanner();
        this.updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        this.updateTimer.Tick += async (_, _) =>
        {
            this.updateTimer.Interval = TimeSpan.FromHours(6);
            if (this.settings.CheckForUpdates && (this.settings.LastUpdateCheck is not { } last || DateTime.UtcNow - last >= TimeSpan.FromDays(1)))
            {
                // An async void handler: anything that escapes would end the app, and the check is only a convenience.
                try
                {
                    await this.CheckForUpdatesAsync();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Debug.WriteLine("Update check failed: " + ex.Message);
                }
            }
        };
        this.updateTimer.Start();
    }

    // Also About's "Check for updates": returns the line it shows.
    public async Task<string> CheckForUpdatesAsync()
    {
        UpdateCheckResult result = await UpdateChecker.CheckAsync(this.settings.UpdateETag);
        if (result.Failed)
        {
            return WindowStrings.Update_Unreachable;
        }

        this.settings.LastUpdateCheck = DateTime.UtcNow;
        this.settings.UpdateETag = result.ETag;
        if (result.Release is { } release)
        {
            if (this.settings.LatestSeen == null || !string.Equals(this.settings.LatestVersion, release.Version, StringComparison.OrdinalIgnoreCase))
            {
                this.settings.LatestSeen = DateTime.UtcNow;
            }

            this.settings.LatestVersion = release.Version;
            this.settings.LatestPage = release.PageUrl;
            this.settings.LatestDownload = release.DownloadUrl;
        }
        else if (!result.NotModified)
        {
            this.settings.LatestVersion = null;
        }

        // An answer kept from before this field existed still starts the wait.
        this.settings.LatestSeen ??= DateTime.UtcNow;
        this.settings.Save();
        this.ShowUpdateBanner();
        return this.UpdateStatus();
    }

    public string UpdateStatus() => this.NewerVersion() is { } version
        ? string.Format(CultureInfo.CurrentCulture, UpdateChecker.StillWaiting(this.settings.LatestSeen, DateTime.UtcNow) ? WindowStrings.Update_AvailableWaiting : WindowStrings.Update_Available, version)
        : this.settings.LastUpdateCheck is { } last
            ? string.Format(CultureInfo.CurrentCulture, WindowStrings.Update_UpToDate, last.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
            : WindowStrings.Update_NotChecked;

    private string? NewerVersion() =>
        this.settings.LatestVersion is { } version && TodoUpdates.IsNewer(version, AboutWindow.Version) ? version : null;

    // "Update and restart": the download or install under way, and the checked package, kept when the exit it asked
    // for was cancelled so the next click does not download again.
    private CancellationTokenSource? updateWork;

    private UpdatePackage? updatePackage;

    private string? updatePackageVersion;

    // After a failed try the button opens the download in the browser, as it does where the app cannot update itself.
    private bool updateHereFailed;

    // The file must be the one of the version the notice names: an older signed package is not an update.
    private bool CanUpdateHere => !this.updateHereFailed && this.NewerVersion() is { } version
        && TodoUpdates.ReleaseFileName(this.settings.LatestDownload) is { } name
        && name.StartsWith("Devolutions.Todomark-" + version + "-", StringComparison.OrdinalIgnoreCase)
        && UpdateInstaller.Supports(UpdateChecker.InstallKind, this.settings.LatestDownload);

    private void ShowUpdateBanner()
    {
        if (this.updateWork != null)
        {
            return;
        }

        string? version = this.NewerVersion();
        bool show = version != null && this.settings.CheckForUpdates && !this.updateDismissed && !UpdateChecker.StillWaiting(this.settings.LatestSeen, DateTime.UtcNow)
            && !string.Equals(version, this.settings.SkippedVersion, StringComparison.OrdinalIgnoreCase);
        this.UpdateBanner.IsVisible = show;
        if (show)
        {
            this.UpdateText.Text = string.Format(CultureInfo.CurrentCulture, WindowStrings.Update_Banner, version, AboutWindow.ShortVersion);
            this.UpdateDownload.IsVisible = this.DownloadForThisInstall() != null;
            bool here = this.CanUpdateHere;
            this.UpdateDownload.Content = here ? WindowStrings.Update_Restart : WindowStrings.Update_Download;
            ToolTip.SetTip(this.UpdateDownload, here ? WindowStrings.Update_Restart_Tip : null);
        }
    }

    private async void OnUpdateDownload(object? sender, RoutedEventArgs e)
    {
        if (!this.CanUpdateHere || this.settings.LatestDownload is not { } url || this.NewerVersion() is not { } version)
        {
            this.OpenUrl(this.DownloadForThisInstall() ?? this.settings.LatestPage);
            return;
        }

        if (this.updateWork != null)
        {
            return;
        }

        CancellationTokenSource work = this.updateWork = new CancellationTokenSource();
        string? failure = null;

        // Started from About while the notice was closed or skipped: the progress shows there all the same.
        this.UpdateBanner.IsVisible = true;
        this.UpdateDownload.IsEnabled = false;
        try
        {
            if (this.updatePackage == null || this.updatePackageVersion != version)
            {
                this.UpdateText.Text = string.Format(CultureInfo.CurrentCulture, WindowStrings.Update_Downloading, version);
                Progress<double> progress = new(done =>
                {
                    if (this.updateWork == work && !work.IsCancellationRequested)
                    {
                        this.UpdateText.Text = string.Format(CultureInfo.CurrentCulture, WindowStrings.Update_DownloadingPercent, version, Math.Floor(done * 100).ToString("0", CultureInfo.InvariantCulture));
                    }
                });
                this.updatePackage = await UpdateInstaller.DownloadAsync(UpdateChecker.InstallKind, url, progress, work.Token);
                this.updatePackageVersion = version;
            }

            work.Token.ThrowIfCancellationRequested();
            this.UpdateText.Text = string.Format(CultureInfo.CurrentCulture, WindowStrings.Update_Installing, version);
            await this.ExitAsync(this.updatePackage);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // An async void handler: anything that escapes would end the app.
            if (ex is not UpdateException)
            {
                Program.Log(ex);
            }

            this.updateHereFailed = true;
            this.updatePackage = null;
            failure = string.Format(CultureInfo.CurrentCulture, WindowStrings.Update_Failed, version, ex is UpdateException ? ex.Message : WindowStrings.Update_Failed_Unexpected);
        }
        finally
        {
            work.Dispose();
            this.updateWork = null;
            this.UpdateDownload.IsEnabled = true;
            this.ShowUpdateBanner();
            if (failure != null)
            {
                this.UpdateText.Text = failure;
            }
        }
    }

    // An answer kept from an older version offered the MSI to an MSIX install: that one is not for it.
    private string? DownloadForThisInstall() =>
        this.settings.LatestDownload is { } url && (!UpdateChecker.UpdatesItself || url.EndsWith(".msix", StringComparison.OrdinalIgnoreCase)) ? url : null;

    private void OnUpdateNotes(object? sender, RoutedEventArgs e) => this.OpenUrl(this.settings.LatestPage);

    private void OnUpdateSkip(object? sender, RoutedEventArgs e)
    {
        this.CancelUpdateDownload();
        this.settings.SkippedVersion = this.settings.LatestVersion;
        this.settings.Save();
        this.ShowUpdateBanner();
    }

    // Closing or skipping the notice stops a download under way; the banner is drawn again when it has stopped.
    private void CancelUpdateDownload()
    {
        try
        {
            this.updateWork?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void OnUpdateDismiss(object? sender, RoutedEventArgs e)
    {
        this.CancelUpdateDownload();
        this.updateDismissed = true;
        this.ShowUpdateBanner();
    }

    // Only the release page or one of its files: the addresses come from GitHub's answer for this repository.
    private void OpenUrl(string? url)
    {
        if (Uri.TryCreate(url ?? TodoUpdates.ReleasesPage, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps
            && (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase)))
        {
            _ = this.Launcher.LaunchUriAsync(uri);
        }
    }

    public void CloseQuickAdd() => this.quickAdd?.Close();

    // How the window was before it was minimized, to the tray or not.
    private WindowState stateBeforeTray = WindowState.Normal;

    // Started with Windows: only the tray icon shows. The window opens minimized, without a taskbar button, for the
    // time of the call, so everything its first opening sets up (the shortcut, reminders, the update check) is in place.
    public void StartInTray()
    {
        this.sync.SetActivity(Devolutions.Todomark.Sync.SyncActivity.Background);
        this.ShowActivated = false;
        this.ShowInTaskbar = false;
        this.WindowState = WindowState.Minimized;
        this.Show();

        // Once the opening has settled: hidden any sooner, the window is shown again by what the opening still has queued.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (this.WindowState == WindowState.Minimized)
                {
                    this.Hide();
                }

                this.ShowInTaskbar = true;
                this.ShowActivated = true;
            },
            DispatcherPriority.Background);
    }

    private DateTime lastDeactivated = DateTime.MinValue;

    // In front just before the tray icon was clicked: pressing the icon makes the taskbar the active window first, so a
    // window deactivated a moment ago counts as in front.
    public bool WasInFront => this.IsVisible && this.WindowState != WindowState.Minimized
        && (this.IsActive || DateTime.UtcNow - this.lastDeactivated < TimeSpan.FromSeconds(1));

    // The tray icon's double-click on a window in front: to the tray, whatever the close button does. The icon brings it
    // back, so nothing quits and nothing asks.
    public void HideToTray()
    {
        this.SaveAll();
        this.PersistOpenSheets();
        this.Hide();
    }

    // The tray (double-click, Show Todomark), a second start: whatever state the window is in (hidden, minimized,
    // behind other windows), it ends up restored, in front and with the keyboard. Without takeFocus it is only shown.
    public void ShowFromTray(bool takeFocus = true)
    {
        // Before Show, so a window hidden while minimized comes back in one step instead of minimized then restored.
        if (this.WindowState == WindowState.Minimized)
        {
            this.WindowState = this.stateBeforeTray;
        }

        if (!takeFocus)
        {
            this.ShowActivated = false;
            this.Show();
            this.ShowActivated = true;
            return;
        }

        this.Show();
        this.Activate();
        this.BringToFront();

        // Showing a hidden window finishes after this call returns, and Windows can refuse the first request then.
        Dispatcher.UIThread.Post(this.BringToFront, DispatcherPriority.Background);
    }

    private void BringToFront()
    {
        if (this.exiting || !this.IsVisible || this.TryGetPlatformHandle()?.Handle is not { } handle || ForegroundWindow.IsInFront(handle))
        {
            return;
        }

        ForegroundWindow.BringToFront(handle);
    }

    // Set while ExitApp waits on the unsaved-changes questions: a second Exit (the tray, --quit again) adds no prompt.
    private bool exitAsking;

    public async void ExitApp() => await this.ExitAsync(null);

    // The exit is under way: the sheets are saved and closed, and nothing more is to be asked.
    public bool IsExiting => this.exiting;

    // With a package, the update is installed on the way out and the new copy starts. False when the app stays open:
    // a sheet's question was cancelled. An update that cannot be applied throws before anything is closed.
    private async Task<bool> ExitAsync(UpdatePackage? update)
    {
        if (this.exitAsking)
        {
            return false;
        }

        HashSet<SheetTab> asked = [];
        if (this.model.Tabs.Any(static t => t.NeedsSaveBeforeExit))
        {
            this.ShowFromTray();
            this.exitAsking = true;
            try
            {
                foreach (SheetTab tab in this.model.Tabs.Where(static t => t.NeedsSaveBeforeExit).ToList())
                {
                    asked.Add(tab);
                    if (!await this.ConfirmUnsaved(tab))
                    {
                        return false;
                    }
                }
            }
            finally
            {
                this.exitAsking = false;
            }
        }

        if (update != null)
        {
            this.SaveAll();

            // A sheet nobody was asked about and that is still not on disk: its save just failed, or the file changed
            // under it. Exiting now would lose those edits, so the update waits.
            if (this.model.Tabs.FirstOrDefault(t => t.Store != null && t.IsDirty && !asked.Contains(t)) is { } unsaved)
            {
                this.ShowFromTray();
                this.Activate(unsaved);
                this.notifications?.Show(new Notification(WindowStrings.Notice_UpdateNotInstalled_Title, string.Format(CultureInfo.CurrentCulture, WindowStrings.Notice_UpdateNotInstalled_Text, unsaved.Title), NotificationType.Warning, TimeSpan.FromSeconds(15)));
                return false;
            }

            if (update.Kind == "msi")
            {
                // Its script waits for this process to end before it installs.
                UpdateInstaller.StartMsi(update);
            }
            else
            {
                UpdateInstaller.ApplyZip(update);
            }
        }

        this.exiting = true;
        SingleInstance.Release();
        this.hotKey?.Dispose();
        this.SaveAll();
        this.PersistOpenSheets();
        // What was just saved goes out before the app does, a few seconds at most.
        await this.sync.FlushAsync();
        this.sync.Dispose();
        foreach (SheetTab tab in this.model.Tabs)
        {
            tab.Dispose();
        }

        // The portable copy's files are already the new ones: start them. The MSI's script starts the installed copy.
        if (update is { Kind: "zip" } && Environment.ProcessPath is { } exe)
        {
            ProcessStartInfo start = new(exe) { UseShellExecute = false };
            if (Program.MultiInstance)
            {
                start.ArgumentList.Add(Program.MultiInstanceArgument);
            }

            try
            {
                Process.Start(start)?.Dispose();
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
            {
                Program.Log(ex);
            }
        }

        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }

        return true;
    }

    // After an error while drawing, the window shows no new frame: save, start a new copy that reopens the same tabs, quit.
    // Nothing can be asked meanwhile, so a changed file that autosave would not write keeps this copy up instead; so does a
    // copy that was itself just restarted, rather than looping.
    public void RestartAfterRenderError()
    {
        bool justRestarted = Program.StartedAfterRenderError
            && DateTime.Now - Process.GetCurrentProcess().StartTime < TimeSpan.FromMinutes(1);
        if (this.exiting || justRestarted || Environment.ProcessPath is not { } exe || this.model.Tabs.Any(static t => t.NeedsSaveBeforeExit))
        {
            return;
        }

        // A save can still meet a conflict or fail; a sheet with a file has no backup of its unsaved text, so the app stays.
        this.SaveAll();
        if (this.model.Tabs.Any(static t => t.Store != null && (t.IsDirty || t.HasConflict)))
        {
            return;
        }

        this.exiting = true;

        // Before the new copy starts, so it takes over at once instead of waiting for this one to end.
        SingleInstance.Release();
        this.hotKey?.Dispose();
        this.PersistOpenSheets();
        foreach (SheetTab tab in this.model.Tabs)
        {
            tab.Dispose();
        }

        ProcessStartInfo start = new(exe) { UseShellExecute = false };
        start.Environment[Program.RestartedVariable] = "1";

        // A test copy that restarts stays on its own instead of handing its tabs to the installed app.
        if (Program.MultiInstance)
        {
            start.ArgumentList.Add(Program.MultiInstanceArgument);
        }
        try
        {
            Process.Start(start);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            Program.Log(ex);
        }

        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    // ---------- sheets ----------

    private const string UnsavedPrefix = "unsaved:";

    private static string? TabToken(SheetTab tab) => tab.FilePath ?? (tab.BackupId is { } id ? UnsavedPrefix + id : null);

    private void OpenSheet(string? path, bool activate = true, string? newText = null, string? backupId = null)
    {
        SheetTab? existing = newText != null || backupId != null ? null : path == null
            ? this.model.Tabs.FirstOrDefault(static t => t.Store == null && !t.IsNew)
            : this.model.Tabs.FirstOrDefault(t => string.Equals(t.FilePath, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
        if (existing == null)
        {
            try
            {
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                existing = new SheetTab(path, this.settings.Me, newText, backupId);
                Devolutions.Todomark.Views.TodoPerfLog.Write("open-sheet", ("create", start, System.Diagnostics.Stopwatch.GetTimestamp()));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                this.notifications?.Show(new Notification(WindowStrings.Notice_OpenFailed_Title, ex.Message, NotificationType.Error));
                return;
            }

            // A sheet with no file is remembered by its backup ("unsaved:" and its name): its pin comes back too.
            if (TabToken(existing) is { } token && this.settings.Sheets.FirstOrDefault(p => string.Equals(p.Key, token, StringComparison.OrdinalIgnoreCase)).Value is { } state)
            {
                // A saved view the file no longer defines falls back to the list.
                if (state.View != null && existing.ViewModel.NavItems.Any(n => n.Key == state.View))
                {
                    existing.ViewModel.CurrentView = state.View;
                }

                existing.ViewModel.ShowRaw = state.Raw;
                existing.ViewModel.ShowSidePanel = state.SidePanel;
                existing.ViewModel.SetHiddenBoardSections(state.HiddenBoardSections);
                existing.IsPinned = state.Pinned;
                if (state.NoArchiveOffer)
                {
                    existing.DismissArchiveOffer();
                }
            }

            if (existing.IsNew)
            {
                HashSet<int> taken = [.. this.model.Tabs.Where(static t => t.IsNew).Select(static t => t.UntitledNumber)];
                existing.UntitledNumber = Enumerable.Range(1, taken.Count + 1).First(n => !taken.Contains(n));
            }

            existing.ViewModel.ReminderDue += (_, task) => this.OnReminderDue(existing, task);
            existing.ViewModel.OpenSheetRequested += (_, request) => this.OpenLinkedSheet(request.Path, request.Link);

            // "All open sheets" in Today, Planned, Important and search: the other tabs, and their changes as they happen.
            SheetTab self = existing;
            existing.ViewModel.OtherSheets = () => [.. this.model.Tabs.Where(t => !ReferenceEquals(t, self)).Select(static t => t.ViewModel)];
            existing.ViewModel.RevealInOtherSheetRequested += (_, request) => this.RevealInSheet(request.Sheet, request.Line);
            existing.View.SheetTabUnderPointer = e => this.SheetTabAt(self, e);
            existing.View.SectionMovedOut += (_, section) => this.OpenMovedSection(self, section.Name, section.Lines);

            // The status bar's save part: a saved sheet shows in its folder; anything else is saved now.
            existing.ViewModel.SaveStateClicked += (_, _) =>
            {
                if (self.ViewModel.SaveState == TodoSaveState.Saved && self.FilePath is { } path)
                {
                    this.ShowInFolder(path);
                }
                else
                {
                    _ = this.SaveTab(self);
                }
            };
            existing.ViewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TodoWorkspaceViewModel.Text) && this.model.ActiveTab is { } active && !ReferenceEquals(active, self))
                {
                    active.ViewModel.OtherSheetsChanged();
                }
            };

            // A sheet that was pinned comes back with the other pinned ones, at the front.
            if (existing.IsPinned)
            {
                this.model.Tabs.Insert(this.model.Tabs.Count(static t => t.IsPinned), existing);
            }
            else
            {
                this.model.Tabs.Add(existing);
            }

            existing.View.IsVisible = false;
            this.SheetHost.Children.Add(existing.View);
            if (existing.FilePath != null)
            {
                this.settings.AddRecent(existing.FilePath);
            }

            this.model.RefreshCounts();
        }

        if (activate)
        {
            this.Activate(existing);
            this.PersistOpenSheets();
            this.RefreshRecent();
        }
    }

    // The arrow of a row of another sheet in an "All open sheets" view: that sheet's tab, the line shown in its list.
    private void RevealInSheet(TodoWorkspaceViewModel sheet, int line)
    {
        if (this.model.Tabs.FirstOrDefault(t => ReferenceEquals(t.ViewModel, sheet)) is { } tab)
        {
            this.Activate(tab);
            sheet.RevealLine(line);
        }
    }

    private void OpenLinkedSheet(string path, TodoSheetLink link)
    {
        this.OpenSheet(path);
        SheetTab? tab = this.model.Tabs.FirstOrDefault(t => string.Equals(t.FilePath, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
        if (link.Heading != null || link.Id != null)
        {
            tab?.ViewModel.RevealLink(link);
        }
    }

    private void Activate(SheetTab? tab)
    {
        this.model.ActiveTab?.SaveIfAutosave();
        SheetTab? left = this.model.ActiveTab;
        this.model.ActiveTab = tab;
        if (left is { Store: null } && left != tab)
        {
            Dispatcher.UIThread.Post(() => this.SaveNewSheetsToSync(includeActive: false), DispatcherPriority.Background);
        }

        foreach (SheetTab t in this.model.Tabs)
        {
            t.View.IsVisible = ReferenceEquals(t, tab);
        }

        this.Title = tab == null ? "Todomark" : tab.Title + " - Todomark";

        // Other sheets may have changed, opened or closed while this one was hidden.
        tab?.ViewModel.OtherSheetsChanged();
        tab?.View.FocusEditor();

        // A sheet picked from the list of those not shown takes a place in the strip.
        this.tabPanel?.InvalidateMeasure();
    }

    private void CloseSheet(SheetTab tab)
    {
        int index = this.model.Tabs.IndexOf(tab);

        // What the sheet showed (view, side panel, hidden board sections) is kept while the tab is still open: the save
        // after it closes only covers the tabs left, so a change made just before closing would be lost.
        this.PersistOpenSheets();

        // Only reached once the user agreed or nothing would be lost: the backup of a sheet without a file goes with the tab.
        tab.DiscardBackup();
        tab.Dispose();
        if (tab.FilePath != null)
        {
            this.closed.Push(tab.FilePath);
        }

        this.model.Tabs.Remove(tab);
        this.SheetHost.Children.Remove(tab.View);
        this.model.RefreshCounts();
        if (ReferenceEquals(this.model.ActiveTab, tab))
        {
            this.model.ActiveTab = null;
            this.Activate(this.model.Tabs.Count == 0 ? null : this.model.Tabs[Math.Min(index, this.model.Tabs.Count - 1)]);
        }
        else
        {
            this.model.ActiveTab?.ViewModel.OtherSheetsChanged();
        }

        this.PersistOpenSheets();
        this.RefreshRecent();
    }

    private void SaveAll()
    {
        foreach (SheetTab tab in this.model.Tabs)
        {
            tab.SaveIfAutosave();
            tab.WriteBackup();
        }
    }

    // While sync is on (and the setting allows it), each new sheet with something typed in is saved into the sync
    // folder under the name Save would offer, and its tab moves to that file, so it syncs like the others. The sheet
    // being typed in waits until it is left, so the caret never jumps.
    private void SaveNewSheetsToSync(bool includeActive)
    {
        if (!this.sync.SavesNewSheets)
        {
            return;
        }

        foreach (SheetTab tab in this.model.Tabs.Where(t => t.Store == null && t.IsDirty && !string.IsNullOrWhiteSpace(t.ViewModel.Text) && (includeActive || !t.IsActive)).ToList())
        {
            try
            {
                string path = this.sync.NewSheetPath(tab.SuggestedFileName);
                SaveTextTo(path, tab.ViewModel.Text);
                this.GiveFile(tab, path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Kept as an unsaved backup, as before; tried again the next time.
                tab.ViewModel.Status = ex.Message;
            }
        }
    }

    // Closing a sheet that would lose edits asks first: Save, Don't save or Cancel. False when the user cancelled.
    private async Task<bool> ConfirmUnsaved(SheetTab tab)
    {
        if (!tab.NeedsSaveBeforeClose)
        {
            return true;
        }

        this.Activate(tab);
        string? choice = await this.AskSave(tab.Title);
        return choice switch
        {
            "save" => await this.SaveTab(tab),
            "discard" => true,
            _ => false,
        };
    }

    private async Task RequestClose(SheetTab tab)
    {
        if (tab.IsPinned)
        {
            tab.ViewModel.Status = WindowStrings.Tab_Pinned_Status;
            return;
        }

        if (await this.ConfirmUnsaved(tab) && this.model.Tabs.Contains(tab))
        {
            this.CloseSheet(tab);
        }
    }

    // Save (Ctrl+S): writes the file now, or asks where for a sheet that has none. True when nothing is left unsaved.
    private async Task<bool> SaveTab(SheetTab tab)
    {
        if (tab.Store != null)
        {
            tab.SaveNow();
            return !tab.IsDirty;
        }

        string? path = await this.PickSavePath(tab.SuggestedFileName, tab.IsNew ? WindowStrings.Save_NewTitle : WindowStrings.Save_AsTitle);
        if (path == null)
        {
            return false;
        }

        SaveTextTo(path, tab.ViewModel.Text);
        this.ReopenAsFile(tab, path);
        return true;
    }

    // A new sheet now has its file: the tab follows it in place (caret, scroll and undo stay), unless that file is already
    // open in another tab, which then takes over so two tabs never save over each other.
    private void GiveFile(SheetTab tab, string path)
    {
        string full = Path.GetFullPath(path);
        if (this.model.Tabs.Any(t => !ReferenceEquals(t, tab) && string.Equals(t.FilePath, full, StringComparison.OrdinalIgnoreCase)))
        {
            this.ReopenAsFile(tab, path);
            return;
        }

        tab.AttachFile(path);
        this.settings.AddRecent(full);
        this.RefreshRecent();
        this.PersistOpenSheets();
    }

    // A sheet without a file saved to one: its tab is replaced by the file's, in the same place, pinned if it was.
    private void ReopenAsFile(SheetTab tab, string path)
    {
        bool pinned = tab.IsPinned;
        int index = this.model.Tabs.IndexOf(tab);
        this.CloseSheet(tab);
        this.OpenSheet(path);
        if (this.model.Tabs.FirstOrDefault(t => string.Equals(t.FilePath, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) is not { } reopened)
        {
            return;
        }

        if (pinned)
        {
            this.SetPinned(reopened, true);
        }
        else if (this.model.Tabs.IndexOf(reopened) is var at && index >= 0 && at != index)
        {
            this.model.Tabs.Move(at, Math.Clamp(index, this.model.Tabs.Count(static t => t.IsPinned), this.model.Tabs.Count - 1));
            this.PersistOpenSheets();
        }
    }

    // Move a sheet into the sync folder, or copy it there and keep the original: true for copy, null when cancelled.
    private Task<bool?> AskMoveOrCopy(string name)
    {
        TaskCompletionSource<bool?> result = new();
        Window dialog = new()
        {
            Title = WindowStrings.Tab_MoveToSync,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        Button move = new() { Content = WindowStrings.Move_Move, IsDefault = true };
        Button copy = new() { Content = WindowStrings.Move_Copy };
        Button cancel = new() { Content = WindowStrings.Common_Cancel, IsCancel = true };
        move.Click += (_, _) => { result.TrySetResult(false); dialog.Close(); };
        copy.Click += (_, _) => { result.TrySetResult(true); dialog.Close(); };
        cancel.Click += (_, _) => dialog.Close();
        dialog.Closed += (_, _) => result.TrySetResult(null);
        dialog.Opened += (_, _) => Dispatcher.UIThread.Post(() => move.Focus(NavigationMethod.Tab), DispatcherPriority.Input);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = string.Format(CultureInfo.CurrentCulture, WindowStrings.Move_Text, name, this.sync.Library), TextWrapping = global::Avalonia.Media.TextWrapping.Wrap },
                TodoDialogButtons.Row(move, copy, cancel),
            },
        };
        _ = dialog.ShowDialog(this);
        return result.Task;
    }

    // Most of the sync folder went missing at once: removing those sheets everywhere only on a clear yes.
    private Task<bool> AskRemovals()
    {
        TaskCompletionSource<bool> result = new();
        Window dialog = new()
        {
            Title = WindowStrings.Removals_Title,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        Button keep = new() { Content = WindowStrings.Removals_Keep, IsDefault = true, IsCancel = true };
        Button remove = new() { Content = WindowStrings.Removals_Remove };
        keep.Click += (_, _) => dialog.Close();
        remove.Click += (_, _) => { result.TrySetResult(true); dialog.Close(); };
        dialog.Closed += (_, _) => result.TrySetResult(false);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = string.Format(CultureInfo.CurrentCulture, WindowStrings.Removals_Text, this.sync.Library), TextWrapping = global::Avalonia.Media.TextWrapping.Wrap },
                TodoDialogButtons.Row(keep, remove),
            },
        };
        _ = dialog.ShowDialog(this);
        return result.Task;
    }

    private Task<string?> AskSave(string title)
    {
        TaskCompletionSource<string?> result = new();
        Window dialog = new()
        {
            Title = "Todomark",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        Button save = new() { Content = WindowStrings.Common_Save, IsDefault = true };
        Button discard = new() { Content = WindowStrings.Common_DontSave };
        Button cancel = new() { Content = WindowStrings.Common_Cancel, IsCancel = true };
        save.Click += (_, _) => { result.TrySetResult("save"); dialog.Close(); };
        discard.Click += (_, _) => { result.TrySetResult("discard"); dialog.Close(); };
        cancel.Click += (_, _) => dialog.Close();
        dialog.Closed += (_, _) => result.TrySetResult(null);

        // The keys start on Save: Enter saves, Tab reaches Don't save, Esc cancels.
        dialog.Opened += (_, _) => Dispatcher.UIThread.Post(() => save.Focus(NavigationMethod.Tab), DispatcherPriority.Input);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = string.Format(CultureInfo.CurrentCulture, WindowStrings.Ask_Save_Text, title), TextWrapping = global::Avalonia.Media.TextWrapping.Wrap },
                TodoDialogButtons.Row(save, discard, cancel),
            },
        };
        _ = dialog.ShowDialog(this);
        return result.Task;
    }

    private void PersistOpenSheets()
    {
        this.settings.OpenFiles = this.model.Tabs.Select(static t => t.FilePath).OfType<string>().ToList();
        this.settings.Tabs = this.model.Tabs.Select(TabToken).OfType<string>().ToList();
        this.settings.ActiveFile = this.model.ActiveTab is { } activeTab ? TabToken(activeTab) : null;
        this.settings.FilePath = null;
        // A sheet without a file keeps its state under its backup's token; those of sheets no longer open are dropped.
        HashSet<string> open = [.. this.model.Tabs.Select(TabToken).OfType<string>()];
        foreach (string gone in this.settings.Sheets.Keys.Where(k => k.StartsWith(UnsavedPrefix, StringComparison.Ordinal) && !open.Contains(k)).ToList())
        {
            this.settings.Sheets.Remove(gone);
        }

        foreach (SheetTab tab in this.model.Tabs)
        {
            if (TabToken(tab) is not { } key)
            {
                continue;
            }

            this.settings.Sheets.TryGetValue(key, out SheetState? old);
            this.settings.Sheets[key] = new SheetState
            {
                View = tab.ViewModel.CurrentView == TodoWorkspaceViewModel.SearchKey ? null : tab.ViewModel.CurrentView,
                Raw = tab.ViewModel.ShowRaw,
                SidePanel = tab.ViewModel.ShowSidePanel,
                Pinned = tab.IsPinned,
                NoArchiveOffer = old?.NoArchiveOffer == true,
                HiddenBoardSections = [.. tab.ViewModel.HiddenBoardSections],
                Unknown = old?.Unknown,
            };
        }

        // A minimized window keeps the placement it had before.
        if (this.WindowState != WindowState.Minimized && this.normalPosition is { } position && this.normalSize is { } size)
        {
            this.settings.Window = new WindowPlacement { X = position.X, Y = position.Y, Width = size.Width, Height = size.Height, Maximized = this.WindowState == WindowState.Maximized, Unknown = this.settings.Window?.Unknown };
        }

        this.settings.Save();
    }

    private void RestorePlacement()
    {
        if (this.settings.Window is not { Width: >= 300, Height: >= 200 } saved)
        {
            return;
        }

        this.Width = Math.Max(saved.Width, this.MinWidth);
        this.Height = Math.Max(saved.Height, this.MinHeight);
        this.normalSize = new Size(this.Width, this.Height);

        // A screen unplugged since then would leave the window out of reach: keep the default centring unless enough of its
        // title bar shows to grab it.
        if (this.TitleBarReachable(new PixelPoint(saved.X, saved.Y), this.Width))
        {
            this.WindowStartupLocation = WindowStartupLocation.Manual;
            this.Position = new PixelPoint(saved.X, saved.Y);
            this.normalPosition = this.Position;
        }

        if (saved.Maximized)
        {
            this.WindowState = WindowState.Maximized;
        }
    }

    // Any 100 by 20 of the title bar on a screen will do, so a window parked partly off an edge stays where it was put.
    // Width and the 46 of the top bar are in DIPs: each screen scales them to its own pixels.
    private bool TitleBarReachable(PixelPoint position, double width)
    {
        return this.Screens.All.Any(screen =>
        {
            double scale = screen.Scaling;
            PixelRect titleBar = new(position.X, position.Y, (int)(Math.Max(width, 160) * scale), (int)(46 * scale));
            return screen.WorkingArea.Intersect(titleBar) is { } seen && seen.Width >= 100 * scale && seen.Height >= 20 * scale;
        });
    }

    // A screen unplugged while the app runs, or a remote session at a smaller size: bring the window back to the main screen.
    private void BringBackIfLost()
    {
        if (this.WindowState != WindowState.Normal || this.Screens.Primary is not { } primary || this.TitleBarReachable(this.Position, this.Bounds.Width))
        {
            return;
        }

        PixelRect area = primary.WorkingArea;
        PixelSize size = PixelSize.FromSize(this.ClientSize, primary.Scaling);
        this.Position = new PixelPoint(area.X + Math.Max(0, (area.Width - size.Width) / 2), area.Y + Math.Max(0, (area.Height - size.Height) / 2));
        this.normalPosition = this.Position;
    }

    private void RefreshRecent()
    {
        this.model.SetRecent(this.settings.RecentFiles);
    }

    private void FillRecentMenu()
    {
        List<MenuItem> items = this.settings.RecentFiles.Select(path =>
        {
            MenuItem item = new() { Header = Path.GetFileName(path) + "   " + Path.GetDirectoryName(path), IsEnabled = File.Exists(path) };
            item.Click += (_, _) => this.OpenSheet(path);
            return item;
        }).ToList();
        this.RecentMenu.ItemsSource = items.Count > 0 ? items : [new MenuItem { Header = WindowStrings.Recent_None, IsEnabled = false }];
    }

    private void CheckReminders()
    {
        foreach (SheetTab tab in this.model.Tabs)
        {
            tab.ViewModel.CheckReminders();
        }
    }

    private void OnReminderDue(SheetTab tab, TodoTask task)
    {
        this.notifications?.Show(new Notification(string.Format(CultureInfo.CurrentCulture, WindowStrings.Notice_Reminder_Title, tab.Title), TodoLabels.Plain(task.Title), NotificationType.Information, TimeSpan.FromSeconds(30), () => this.Activate(tab)));
        if (!this.IsVisible)
        {
            // Shown, not brought in front: a reminder must not take the keys someone is typing in another app.
            this.ShowFromTray(takeFocus: false);
        }
    }

    // One submenu per badge kind: the theme's colour, or a swatch. A check marks the current choice.
    private void FillBadgeColorsMenu()
    {
        // Each font name is drawn in its own font, so the menu doubles as a preview.
        this.EditorFontMenu.Items.Clear();
        foreach ((string fontName, string family) in Devolutions.Todomark.Views.TodoAppearance.Fonts)
        {
            MenuItem font = new() { Header = fontName, FontFamily = new Avalonia.Media.FontFamily(family), ToggleType = MenuItemToggleType.Radio, IsChecked = family == Devolutions.Todomark.Views.TodoAppearance.Font };
            font.Click += (_, _) => Devolutions.Todomark.Views.TodoAppearance.SetFont(family);
            this.EditorFontMenu.Items.Add(font);
        }

        this.BadgeColorsMenu.Items.Clear();
        foreach ((string kind, string name) in Devolutions.Todomark.Views.TodoAppearance.Kinds)
        {
            Avalonia.Media.Color? current = Devolutions.Todomark.Views.TodoAppearance.ColorFor(kind);
            MenuItem sub = new() { Header = name, Icon = Swatch(current) };
            MenuItem theme = new() { Header = WindowStrings.Color_Theme, ToggleType = MenuItemToggleType.Radio, IsChecked = current == null };
            theme.Click += (_, _) => Devolutions.Todomark.Views.TodoAppearance.SetColor(kind, null);
            sub.Items.Add(theme);
            sub.Items.Add(new Separator());
            foreach ((string swatchName, string hex) in Devolutions.Todomark.Views.TodoAppearance.Swatches)
            {
                Avalonia.Media.Color color = Avalonia.Media.Color.Parse(hex);
                MenuItem item = new() { Header = swatchName, Icon = Swatch(color), ToggleType = MenuItemToggleType.Radio, IsChecked = current == color };
                item.Click += (_, _) => Devolutions.Todomark.Views.TodoAppearance.SetColor(kind, hex);
                sub.Items.Add(item);
            }

            this.BadgeColorsMenu.Items.Add(sub);
        }

        MenuItem reset = new() { Header = WindowStrings.Color_ResetAll, IsEnabled = Devolutions.Todomark.Views.TodoAppearance.CustomColors.Count > 0 };
        reset.Click += (_, _) => Devolutions.Todomark.Views.TodoAppearance.Load(Devolutions.Todomark.Views.TodoAppearance.FontSize, null);
        this.BadgeColorsMenu.Items.Add(new Separator());
        this.BadgeColorsMenu.Items.Add(reset);
    }

    private static Avalonia.Controls.Shapes.Rectangle? Swatch(Avalonia.Media.Color? color) => color is { } c
        ? new Avalonia.Controls.Shapes.Rectangle { Width = 14, Height = 14, RadiusX = 4, RadiusY = 4, Fill = new Avalonia.Media.SolidColorBrush(c) }
        : null;
    private void ApplyTheme(string theme)
    {
        this.settings.Theme = theme;
        if (Application.Current != null)
        {
            Application.Current.RequestedThemeVariant = theme switch
            {
                "Light" => ThemeVariant.Light,
                "Dark" => ThemeVariants.DarkBlue,
                _ => Application.Current.PlatformSettings?.GetColorValues().ThemeVariant == Avalonia.Platform.PlatformThemeVariant.Dark ? ThemeVariants.DarkBlue : ThemeVariant.Light,
            };
        }

        this.ThemeSystem.IsChecked = theme == "System";
        this.ThemeLight.IsChecked = theme == "Light";
        this.ThemeDark.IsChecked = theme == "Dark";
    }

    // The title bar each system's users expect around our own tabs and search.
    private void ApplyPlatformChrome()
    {
        this.PaletteHintText.Text = Devolutions.Todomark.Desktop.Resources.WindowStrings.Key_Ctrl + " K";
        if (OperatingSystem.IsMacOS())
        {
            this.PaletteHintText.Text = "⌘K";

            // The traffic lights stay on the left, drawn by macOS; the app menu moves to the system menu bar.
            this.WindowDecorations = WindowDecorations.Full;
            this.CaptionButtons.IsVisible = false;
            this.AppMenuButton.IsVisible = false;
            if (this.AppMenuButton.Parent is Grid bar)
            {
                bar.Margin = new Thickness(78, 0, 0, 0);
            }

            NativeMenu.SetMenu(this, this.BuildMacMenu());
            NativeMenu.SetMenu(Application.Current!, this.BuildMacAppMenu());
        }
        else if (OperatingSystem.IsLinux())
        {
            // GNOME shows close only by default; the other desktops (KDE, Xfce, Cinnamon...) have all three. The Windows
            // glyph font is missing there, so the buttons are drawn.
            bool gnome = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? string.Empty).Contains("GNOME", StringComparison.OrdinalIgnoreCase);
            this.MinimizeButton.IsVisible = !gnome;
            this.MaximizeButton.IsVisible = !gnome;
            this.MinimizeButton.Content = new TodoIcon { Kind = "minimize", Width = 12, Height = 12, Thickness = 1.5 };
            this.MaximizeButton.Content = new TodoIcon { Kind = "maximize", Width = 12, Height = 12, Thickness = 1.5 };
            this.CloseButton.Content = new TodoIcon { Kind = "close", Width = 12, Height = 12, Thickness = 1.5 };
        }

    }

    // macOS: the Todomark menu's commands in the system menu bar, with their ⌘ shortcuts.
    private NativeMenu BuildMacMenu()
    {
        NativeMenuItem Item(string header, Action run, string? gesture = null)
        {
            NativeMenuItem item = new(header);
            if (gesture != null)
            {
                item.Gesture = KeyGesture.Parse(gesture);
            }

            item.Click += (_, _) => run();
            return item;
        }

        RoutedEventArgs args = new();
        NativeMenu file = new()
        {
            Item(WindowStrings.Menu_NewSheet, () => this.OnNew(null, args), "Meta+Shift+N"),
            Item(WindowStrings.Menu_OpenSheet, () => this.OnOpen(null, args), "Meta+O"),
            Item(WindowStrings.Menu_ReopenClosed, () => this.OnReopenClosed(null, args), "Meta+Shift+T"),
            new NativeMenuItemSeparator(),
            Item(WindowStrings.Menu_Import, () => this.OnImport(null, args)),
            Item(WindowStrings.Common_Save, () => this.OnSave(null, args), "Meta+S"),
            Item(WindowStrings.Menu_SaveAs, () => this.OnSaveAs(null, args), "Meta+Shift+S"),
            Item(WindowStrings.Menu_ShowInFinder, () => this.OnShowInFolder(null, args)),
            new NativeMenuItemSeparator(),
            Item(WindowStrings.Menu_CloseSheet, () => this.OnCloseActive(null, args), "Meta+W"),
        };

        // Edit sends the key to whatever has the keyboard, which already knows it: the sheet, a card, any text box.
        NativeMenuItem Key(string header, Key key, KeyModifiers modifiers = KeyModifiers.Meta)
        {
            NativeMenuItem item = new(header) { Gesture = new KeyGesture(key, modifiers) };
            item.Click += (_, _) => (this.FocusManager?.GetFocusedElement() as Interactive ?? this).RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = key, KeyModifiers = modifiers });
            return item;
        }

        NativeMenu edit = new()
        {
            Key(WindowStrings.Edit_Undo, Avalonia.Input.Key.Z),
            Key(WindowStrings.Edit_Redo, Avalonia.Input.Key.Z, KeyModifiers.Meta | KeyModifiers.Shift),
            new NativeMenuItemSeparator(),
            Key(WindowStrings.Edit_Cut, Avalonia.Input.Key.X),
            Key(WindowStrings.Edit_Copy, Avalonia.Input.Key.C),
            Key(WindowStrings.Edit_Paste, Avalonia.Input.Key.V),
            Key(WindowStrings.Edit_SelectAll, Avalonia.Input.Key.A),
            new NativeMenuItemSeparator(),
            Item(WindowStrings.Palette_FindReplace, () => this.model.ActiveTab?.View.OpenFindReplace()),
        };

        // The switches carry no shortcut here: the sheet handles those keys itself, and a second run would undo the first.
        void Show(string view) => this.model.ActiveSheet?.SelectViewCommand.Execute(view);
        NativeMenu view = new()
        {
            Item(MainStrings.Menu_View_List, () => Show("list")),
            Item(MainStrings.Menu_View_Board, () => Show("board")),
            Item(Devolutions.Todomark.Views.Resources.Strings.Nav_Calendar, () => Show("calendar")),
            Item(MainStrings.Menu_View_Today, () => Show("Today")),
            new NativeMenuItemSeparator(),
            Item(MainStrings.Menu_CommandPalette, this.TogglePalette),
            Item(MainStrings.Menu_View_Panel, () => { if (this.model.ActiveSheet is { } sheet) { sheet.ShowSidePanel = !sheet.ShowSidePanel; } }),
            Item(MainStrings.Menu_View_Raw, () => { if (this.model.ActiveSheet is { IsListView: true } sheet) { sheet.ShowRaw = !sheet.ShowRaw; } }),
            Item(MainStrings.Menu_View_Guide, () => { if (this.model.ActiveSheet is { } sheet) { sheet.ShowGuide = !sheet.ShowGuide; } }),
        };
        NativeMenu windowMenu = new()
        {
            Item(MainStrings.Caption_Minimize, () => this.WindowState = WindowState.Minimized, "Meta+M"),
            Item(WindowStrings.Window_Zoom, () => this.OnMaximize(null, args)),
        };
        NativeMenu appearance = new()
        {
            Item(WindowStrings.Menu_MatchSystem, () => this.SetTheme("System")),
            Item(WindowStrings.Menu_Light, () => this.SetTheme("Light")),
            Item(WindowStrings.Menu_Dark, () => this.SetTheme("Dark")),
        };
        NativeMenu help = new()
        {
            Item(WindowStrings.Menu_OpenSample, () => this.OnSample(null, args)),
            Item(WindowStrings.Palette_Walkthrough, () => this.OnWalkthrough(null, args)),
        };
        return
        [
            new NativeMenuItem(WindowStrings.Menu_File) { Menu = file },
            new NativeMenuItem(WindowStrings.Menu_Edit) { Menu = edit },
            new NativeMenuItem(MainStrings.Menu_View) { Menu = view },
            new NativeMenuItem(WindowStrings.Menu_Appearance) { Menu = appearance },
            new NativeMenuItem(WindowStrings.Menu_Window) { Menu = windowMenu },
            new NativeMenuItem(WindowStrings.Menu_Help) { Menu = help },
        ];
    }

    // The menu named after the app: About and Settings are looked for there on a Mac. macOS adds Hide and Quit itself.
    private NativeMenu BuildMacAppMenu()
    {
        RoutedEventArgs args = new();
        NativeMenuItem about = new(WindowStrings.Menu_About);
        // The menu stays while the window is hidden in the menu bar, and a dialog needs a window that shows to open over.
        about.Click += (_, _) =>
        {
            this.ShowFromTray();
            this.OnAbout(null, args);
        };
        NativeMenuItem settings = new(MainStrings.Menu_Settings) { Gesture = new KeyGesture(Avalonia.Input.Key.OemComma, KeyModifiers.Meta) };
        settings.Click += (_, _) =>
        {
            this.ShowFromTray();
            this.OpenAppSettings();
        };
        return [about, new NativeMenuItemSeparator(), settings];
    }

    private void SetTheme(string theme)
    {
        this.ApplyTheme(theme);
        this.settings.Save();
    }


    // ---------- commands ----------

    private void OnPinSearch(object? sender, RoutedEventArgs e) => this.model.ActiveSheet?.PinSearch();

    private void OnMinimize(object? sender, RoutedEventArgs e) => this.WindowState = WindowState.Minimized;

    private void OnMaximize(object? sender, RoutedEventArgs e) =>
        this.WindowState = this.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseWindow(object? sender, RoutedEventArgs e) => this.Close();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ClientSizeProperty && this.WindowState == WindowState.Normal && this.IsVisible)
        {
            this.normalSize = this.ClientSize;
        }

        if (change.Property == WindowStateProperty && this.WindowState == WindowState.Minimized)
        {
            // Coming back restores the window as it was, maximized or not.
            this.stateBeforeTray = change.GetOldValue<WindowState>() == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
        }

        if (change.Property == WindowStateProperty && this.WindowState == WindowState.Minimized && OperatingSystem.IsWindows()
            && this.settings.MinimizeToTray && !this.exiting && this.IsVisible)
        {
            // The tray icon already stands for the app: minimizing hides the taskbar button too.
            Dispatcher.UIThread.Post(() =>
            {
                if (this.WindowState == WindowState.Minimized && !this.exiting)
                {
                    this.SaveAll();
                    this.PersistOpenSheets();
                    this.Hide();
                }
            });
        }

        if (change.Property == WindowStateProperty && this.MaximizeButton != null)
        {
            bool maximized = this.WindowState == WindowState.Maximized;
            // Linux draws its own buttons: the glyph font is Windows'.
            if (!OperatingSystem.IsLinux())
            {
                this.MaximizeButton.Content = maximized ? "" : "";
            }

            global::Avalonia.Automation.AutomationProperties.SetName(this.MaximizeButton, maximized ? WindowStrings.Window_Restore : WindowStrings.Window_Maximize);
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        KeyModifiers ctrlShift = TodoKeys.Command | KeyModifiers.Shift;

        // The focus was on something an edit removed: the sheet takes it back, and this key.
        IInputElement? focused = this.FocusManager?.GetFocusedElement();
        bool lost = focused is not Visual visual || !global::Avalonia.VisualTree.VisualExtensions.IsAttachedToVisualTree(visual) || ReferenceEquals(focused, this);
        if (lost && this.model.ActiveTab is { } active && active.View.HandleLostKey(e))
        {
            e.Handled = true;
            return;
        }

        // While the palette is open its keys are its own: a shortcut would act on the sheet underneath.
        if (this.IsPaletteOpen && !(e.KeyModifiers == TodoKeys.Command && e.Key is Key.K or Key.F))
        {
            return;
        }

        if (e.KeyModifiers == TodoKeys.Command && e.Key == Key.K)
        {
            this.TogglePalette();
        }
        else if (e.KeyModifiers == TodoKeys.Command && e.Key == Key.OemComma)
        {
            this.OpenAppSettings();
        }
        else if (e.KeyModifiers == TodoKeys.Command && e.Key == Key.O)
        {
            this.OnOpen(null, new RoutedEventArgs());
        }
        else if (e.KeyModifiers == TodoKeys.Command && e.Key == Key.F && this.model.HasTabs)
        {
            // Search and the palette are one box: Ctrl+F opens it as Ctrl+K does.
            this.TogglePalette();
        }
        else if (e.KeyModifiers == ctrlShift && e.Key == Key.N)
        {
            this.OnNew(null, new RoutedEventArgs());
        }
        else if (e.KeyModifiers == TodoKeys.Command && e.Key == Key.S && this.model.ActiveTab is { } saving)
        {
            _ = this.SaveTab(saving);
        }
        else if (e.KeyModifiers == ctrlShift && e.Key == Key.S)
        {
            this.OnSaveAs(null, new RoutedEventArgs());
        }
        else if (e.KeyModifiers == ctrlShift && e.Key == Key.T)
        {
            this.OnReopenClosed(null, new RoutedEventArgs());
        }
        else if (e.KeyModifiers == TodoKeys.Command && e.Key == Key.W && this.model.ActiveTab != null)
        {
            _ = this.RequestClose(this.model.ActiveTab);
        }
        else if ((e.KeyModifiers == KeyModifiers.Control || e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift)) && e.Key == Key.Tab && this.model.Tabs.Count > 1)
        {
            int step = e.KeyModifiers == ctrlShift ? -1 : 1;
            int index = (this.model.Tabs.IndexOf(this.model.ActiveTab!) + step + this.model.Tabs.Count) % this.model.Tabs.Count;
            this.Activate(this.model.Tabs[index]);
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    private void OnTabClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: SheetTab tab })
        {
            this.Activate(tab);
        }
    }

    private void OnTabPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Middle && sender is Control { DataContext: SheetTab tab })
        {
            _ = this.RequestClose(tab);
            e.Handled = true;
        }
        else if (e.InitialPressMouseButton == MouseButton.Right && sender is Control { DataContext: SheetTab rightClicked } target)
        {
            this.ShowTabMenu(rightClicked, target);
            e.Handled = true;
        }
    }

    private void OnTabClose(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: SheetTab tab })
        {
            _ = this.RequestClose(tab);
            e.Handled = true;
        }
    }

    private void OnCloseActive(object? sender, RoutedEventArgs e)
    {
        if (this.model.ActiveTab != null)
        {
            _ = this.RequestClose(this.model.ActiveTab);
        }
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        if (this.model.ActiveTab is { } tab)
        {
            _ = this.SaveTab(tab);
        }
    }

    private void OnWordWrap(object? sender, RoutedEventArgs e) =>
        Devolutions.Todomark.Views.TodoAppearance.SetWordWrap(sender is MenuItem { IsChecked: true });

    private void OnAutosave(object? sender, RoutedEventArgs e)
    {
        this.settings.Autosave = sender is MenuItem { IsChecked: true };
        SheetTab.Autosave = this.settings.Autosave;
        this.settings.Save();
        foreach (SheetTab tab in this.model.Tabs)
        {
            tab.ScheduleSaveState();
        }

        // Turning it back on writes what was waiting.
        this.SaveAll();
    }

    private void OnRecentClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: RecentSheet recent })
        {
            if (recent.Exists)
            {
                this.OpenSheet(recent.Path);
            }
            else
            {
                this.settings.RecentFiles.Remove(recent.Path);
                this.settings.Save();
                this.RefreshRecent();
                this.notifications?.Show(new Notification(WindowStrings.Notice_NotFound_Title, string.Format(CultureInfo.CurrentCulture, WindowStrings.Notice_NotFound_Text, recent.Path), NotificationType.Warning));
            }
        }
    }

    private void OnReopenClosed(object? sender, RoutedEventArgs e)
    {
        while (this.closed.Count > 0)
        {
            string path = this.closed.Pop();
            if (File.Exists(path))
            {
                this.OpenSheet(path);
                return;
            }
        }
    }

    private void OnUseDisk(object? sender, RoutedEventArgs e) => this.model.ActiveTab?.UseDiskVersion();

    private void OnKeepMine(object? sender, RoutedEventArgs e) => this.model.ActiveTab?.KeepMine();

    // The app's own settings, for the This app pages of the settings window; each change is applied and saved at once.
    private sealed class AppSettings(MainWindow window) : Devolutions.Todomark.Views.ITodoAppSettings
    {
        public string Theme
        {
            get => window.settings.Theme;
            set
            {
                if (value != window.settings.Theme)
                {
                    window.ApplyTheme(value);
                    window.settings.Save();
                }
            }
        }


        public string Language
        {
            get => window.settings.Language;
            set
            {
                if (value != window.settings.Language)
                {
                    window.settings.Language = value;
                    window.settings.Save();
                }
            }
        }

        public string Me
        {
            get => window.settings.Me;
            set
            {
                if (value != window.settings.Me)
                {
                    window.settings.Me = value;
                    window.settings.Save();
                    foreach (SheetTab tab in window.model.Tabs)
                    {
                        tab.ViewModel.Me = value;
                    }
                }
            }
        }

        public bool Autosave
        {
            get => window.settings.Autosave;
            set
            {
                if (value != window.settings.Autosave)
                {
                    window.settings.Autosave = value;
                    SheetTab.Autosave = value;
                    window.AutosaveItem.IsChecked = value;
                    window.settings.Save();
                    window.SaveAll();
                }
            }
        }

        public bool Reminders
        {
            get => window.settings.Reminders;
            set
            {
                if (value != window.settings.Reminders)
                {
                    window.settings.Reminders = value;
                    TodoWorkspaceViewModel.Reminders = value;
                    window.settings.Save();
                }
            }
        }

        public Dictionary<string, string> SheetDefaults
        {
            get => window.settings.SheetDefaults;
            set
            {
                window.settings.SheetDefaults = value;
                window.settings.Save();
                Devolutions.Todomark.TodoSettings.AppDefaults = value;
                foreach (SheetTab tab in window.model.Tabs)
                {
                    tab.ViewModel.FollowAppDefaults();
                }
            }
        }

        public bool SoftwareRendering
        {
            get => window.settings.SoftwareRendering;
            set
            {
                window.settings.SoftwareRendering = value;
                window.settings.Save();
            }
        }

        public bool HideBoard
        {
            get => window.settings.HideBoard;
            set
            {
                window.settings.HideBoard = value;
                window.settings.Save();
            }
        }

        public bool HideSections
        {
            get => window.settings.HideSections;
            set
            {
                window.settings.HideSections = value;
                window.settings.Save();
            }
        }

        public string DeleteKey
        {
            get => window.settings.DeleteKey;
            set
            {
                window.settings.DeleteKey = value;
                window.settings.Save();
            }
        }

        public bool CloseToTray
        {
            get => window.settings.CloseToTray;
            set
            {
                window.settings.CloseToTray = value;
                window.settings.Save();
            }
        }

        public bool MinimizeToTray
        {
            get => window.settings.MinimizeToTray;
            set
            {
                window.settings.MinimizeToTray = value;
                window.settings.Save();
            }
        }

        public string StartupMode => Desktop.StartWithWindows.Mode;

        public bool StartWithWindows
        {
            get => Desktop.StartWithWindows.IsOn;
            set
            {
                if (value != Desktop.StartWithWindows.IsOn)
                {
                    Desktop.StartWithWindows.Set(value);
                }
            }
        }

        public string QuickAddHotKey
        {
            get => window.settings.QuickAddHotKey;
            set
            {
                string text = TodoHotKey.TryParse(value, out TodoHotKey? keys) && keys != null ? keys.ToString() : string.Empty;
                if (text == window.settings.QuickAddHotKey)
                {
                    return;
                }

                window.settings.QuickAddHotKey = text;
                window.settings.Save();
                if (!window.ApplyQuickAddHotKey())
                {
                    window.notifications?.Show(new Notification(WindowStrings.Notice_QuickAdd_Title, string.Format(CultureInfo.CurrentCulture, WindowStrings.Notice_QuickAdd_Taken, text), NotificationType.Warning, TimeSpan.FromSeconds(12)));
                }
            }
        }

        public bool CheckForUpdates
        {
            get => window.settings.CheckForUpdates;
            set
            {
                window.settings.CheckForUpdates = value;
                window.settings.Save();
                window.ShowUpdateBanner();
            }
        }
    }

    private void OnTheme(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string theme })
        {
            this.ApplyTheme(theme);
            this.settings.Save();
        }
    }

    private void OnShowInFolder(object? sender, RoutedEventArgs e) => this.ShowInFolder(this.model.ActiveTab?.FilePath);

    private void OnArchiveOffer(object? sender, RoutedEventArgs e) => this.model.ActiveTab?.ArchiveAllClosed();

    private void OnArchiveOfferLater(object? sender, RoutedEventArgs e) => this.model.ActiveTab?.DismissArchiveOffer();

    private void OnArchiveOfferNever(object? sender, RoutedEventArgs e)
    {
        if (this.model.ActiveTab is not { FilePath: { } path } tab)
        {
            return;
        }

        tab.DismissArchiveOffer();
        if (!this.settings.Sheets.TryGetValue(path, out SheetState? state))
        {
            state = new SheetState();
            this.settings.Sheets[path] = state;
        }

        state.NoArchiveOffer = true;
        this.settings.Save();
    }

    private void ShowInFolder(string? path)
    {
        if (path != null && OperatingSystem.IsWindows())
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
        }
        else if (path != null && OperatingSystem.IsMacOS())
        {
            Process.Start("open", ["-R", path]);
        }
        else if (path != null)
        {
            this.Launcher.LaunchUriAsync(new Uri(Path.GetDirectoryName(path)!));
        }
    }

    // The copies taken before saves replaced this sheet; open one, or copy its text back, to recover.
    private void OnShowBackups(object? sender, RoutedEventArgs e)
    {
        if (this.model.ActiveTab is not { FilePath: { } path } tab)
        {
            return;
        }

        string folder = TodoBackups.FolderFor(path);
        if (!Directory.Exists(folder) || TodoBackups.Of(path).Count == 0)
        {
            tab.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Backup_None_Status, (int)TodoBackups.Every.TotalMinutes);
            return;
        }

        _ = this.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder));
    }

    private void OnRestoreBackup(object? sender, RoutedEventArgs e) => this.model.ActiveTab?.RestoreBackup();

    private void OnDismissDamage(object? sender, RoutedEventArgs e) => this.model.ActiveTab?.DismissDamage();

    private async void OnOpen(object? sender, RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFile> files = await this.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = WindowStrings.Open_Title,
            AllowMultiple = true,
            FileTypeFilter = [TodoFiles, FilePickerFileTypes.All],
        });
        foreach (string path in files.Select(static f => f.TryGetLocalPath()).OfType<string>())
        {
            this.OpenSheet(path);
        }
    }

    private void OnNew(object? sender, RoutedEventArgs e) => this.OpenSheet(null, newText: string.Empty);

    // Converts another app's list into a new sheet beside it; the source file is never changed.
    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        ImportChoice? choice = await new ImportDialog().ShowDialog<ImportChoice?>(this);
        if (choice == null)
        {
            return;
        }

        string source = choice.SourcePath;
        Devolutions.Todomark.Import.ITodoImporter importer = choice.Importer;
        Devolutions.Todomark.Import.TodoImportResult result = choice.Result;
        string name = Path.GetFileName(source);
        string stem = name.EndsWith(".todo.txt", StringComparison.OrdinalIgnoreCase) ? name[..^9] : Path.GetFileNameWithoutExtension(name);
        string? path = await this.PickSavePath(stem + ".todomark", WindowStrings.Save_ImportedTitle);
        if (path == null)
        {
            return;
        }

        SaveTextTo(path, TodoLineEndings.Convert(result.Text, TodoLineEndings.Default));
        this.OpenSheet(path);
        int kept = result.Notes.Count(static n => n.Fidelity is Devolutions.Todomark.Import.TodoImportFidelity.Approximated or Devolutions.Todomark.Import.TodoImportFidelity.KeptAsText);
        int lost = result.Notes.Count(static n => n.Fidelity == Devolutions.Todomark.Import.TodoImportFidelity.Lost);
        if (this.model.ActiveTab is { } tab)
        {
            tab.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Import_Done_Status, importer.Name)
                + (kept > 0 ? "  ·  " + string.Format(CultureInfo.CurrentCulture, WindowStrings.Import_Kept_Status, kept) : string.Empty)
                + (lost > 0 ? "  ·  " + string.Format(CultureInfo.CurrentCulture, WindowStrings.Import_Left_Status, lost) : string.Empty);
        }
    }

    // A file chosen in a save dialog may be an existing sheet: it gets a backup like any sheet a save replaces. When it is
    // open, its autosave in flight finishes first; none starts meanwhile, as saves start on this thread.
    private void SaveTextTo(string path, string text)
    {
        string full = Path.GetFullPath(path);
        foreach (SheetTab open in this.model.Tabs.Where(t => t.FilePath != null && string.Equals(Path.GetFullPath(t.FilePath), full, StringComparison.OrdinalIgnoreCase)))
        {
            open.WaitForBackgroundSave();
        }

        if (File.Exists(path))
        {
            TodoBackups.BeforeReplaceFile(path, text, DateTime.Now);
        }

        TodoFileStore.WriteTextSafely(path, text);
    }

    private async void OnSaveAs(object? sender, RoutedEventArgs e)
    {
        SheetTab? tab = this.model.ActiveTab;
        if (tab == null)
        {
            return;
        }

        string? path = await this.PickSavePath(tab.SuggestedFileName, tab.IsNew ? WindowStrings.Save_NewTitle : WindowStrings.Save_AsTitle);
        if (path != null)
        {
            SaveTextTo(path, tab.ViewModel.Text);
            if (tab.Store == null)
            {
                this.GiveFile(tab, path);
            }
            else
            {
                this.OpenSheet(path);
            }
        }
    }

    private async Task<string?> PickSavePath(string suggested, string title)
    {
        IStorageFile? file = await this.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggested,
            FileTypeChoices = [TodoFiles],
        });
        return file?.TryGetLocalPath();
    }

    private void ShowMessage(string title, string text)
    {
        Button ok = new() { Content = WindowStrings.Common_Ok, HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right, IsDefault = true };
        Window dialog = new()
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(20), Spacing = 16, Children = { new TextBlock { Text = text, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap }, ok } },
        };
        ok.Click += (_, _) => dialog.Close();
        _ = dialog.ShowDialog(this);
    }

    private void OnSample(object? sender, RoutedEventArgs e) => this.OpenSheet(null);

    private void OnAppSettings(object? sender, RoutedEventArgs e) => this.OpenAppSettings();

    // The app's settings, with or without a sheet open; ShowApp keeps it to one window.
    public async void OpenAppSettings() => await Devolutions.Todomark.Views.TodoSettingsWindow.ShowApp(this);

    // The sync badge, in the status bar of the sheet in front, right after its save state: a dot in the state's colour
    // and one word, the rest in its tooltip. Hidden while sync is off; a click syncs now, or opens Settings > Sync when
    // it needs the user.
    private readonly Button syncChip;
    private readonly Avalonia.Controls.Shapes.Ellipse syncChipDot = new() { Width = 7, Height = 7, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
    private readonly TextBlock syncChipText = new();
    private SheetTab? syncChipTab;

    // One badge for the window: it leaves the bar it was in before it enters the next one.
    private void PlaceSyncChip()
    {
        SheetTab? tab = this.sync.State == SyncChipState.Off ? null : this.model.ActiveTab;
        if (ReferenceEquals(tab, this.syncChipTab))
        {
            return;
        }

        if (this.syncChipTab is { } old)
        {
            old.View.StatusBarExtra = null;
        }

        this.syncChipTab = tab;
        if (tab is not null)
        {
            tab.View.StatusBarExtra = this.syncChip;
        }
    }

    private void ShowSyncStatus()
    {
        SheetTab.EncryptionRule = this.sync.IsOn ? this.sync.WillEncrypt : null;
        string where = this.sync.Where;
        SheetTab.SyncNote = this.sync.IsOn
            ? path => path is null ? (this.sync.SavesNewSheets ? WindowStrings.Tab_Tip_NewSyncs : WindowStrings.Tab_Tip_NewNotSynced)
                : this.sync.InLibrary(path) ? string.Format(CultureInfo.CurrentCulture, WindowStrings.Tab_Tip_Synced, where) : WindowStrings.Tab_NotSynced
            : null;
        foreach (SheetTab tab in this.model.Tabs)
        {
            tab.RefreshEncrypted();
        }

        this.syncChip.IsVisible = this.sync.State != SyncChipState.Off;
        this.syncChipText.Text = this.sync.State switch
        {
            SyncChipState.Syncing => SyncStrings.Chip_Syncing,
            SyncChipState.Offline => SyncStrings.Chip_Offline,
            SyncChipState.Paused => SyncStrings.Chip_Paused,
            SyncChipState.Error => SyncStrings.Chip_Error,
            _ => SyncStrings.Chip_UpToDate,
        };
        string colour = this.sync.State switch
        {
            SyncChipState.Error => "accent-danger-500",
            SyncChipState.Offline or SyncChipState.Paused => "accent-warning-500",
            SyncChipState.Syncing => "accent-brand-500",
            _ => "accent-success-500",
        };
        this.syncChipDot[!Avalonia.Controls.Shapes.Shape.FillProperty] = this.Brush(colour);

        // A state that asks for something tints the whole badge; the others stay quiet, with only the dot in colour.
        string? tint = this.sync.State switch
        {
            SyncChipState.Error => "danger",
            SyncChipState.Offline or SyncChipState.Paused => "warning",
            _ => null,
        };
        // Quiet, it looks like "Saved" beside it; tinted, it is the one coloured thing in the bar.
        if (tint is null)
        {
            this.syncChip.ClearValue(Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty);
            this.syncChipText.ClearValue(TextBlock.ForegroundProperty);
        }
        else
        {
            this.syncChip[!Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty] = this.Brush("accent-" + tint + "-100");
            this.syncChipText[!TextBlock.ForegroundProperty] = this.Brush("text-400");
        }

        this.syncChipText.FontWeight = tint is null ? Avalonia.Media.FontWeight.Normal : Avalonia.Media.FontWeight.SemiBold;
        this.PlaceSyncChip();
        ToolTip.SetTip(this.syncChip, this.SyncTip(where, colour));
    }

    private Avalonia.Data.BindingBase Brush(string key) => this.GetResourceObservable(key, static v => v is Avalonia.Media.Color c ? new Avalonia.Media.SolidColorBrush(c) : v).ToBinding();

    // The badge's tooltip, as a small card rather than a paragraph: the state, then one fact per row (when, how many
    // sheets, which folder, with what), what needs attention if anything, and what a click does.
    // The state's colour is on the dot and on what needs attention; the values are bold, their names dimmed.
    private Control SyncTip(string where, string colour)
    {
        StackPanel card = new() { Spacing = 6, MaxWidth = 340 };
        card.Children.Add(new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 7,
            Children =
            {
                new Avalonia.Controls.Shapes.Ellipse { Width = 9, Height = 9, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, [!Avalonia.Controls.Shapes.Shape.FillProperty] = this.Brush(colour) },
                new TextBlock { Text = this.syncChipText.Text, FontSize = 14, FontWeight = Avalonia.Media.FontWeight.Bold },
            },
        });
        if (this.sync.IsOn)
        {
            Grid rows = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowSpacing = 2, ColumnSpacing = 12 };
            void Row(string name, string value)
            {
                TextBlock label = new() { Text = name, FontSize = 12, Opacity = 0.65 };
                TextBlock text = new() { Text = value, FontSize = 12, FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
                rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Grid.SetRow(label, rows.RowDefinitions.Count - 1);
                Grid.SetRow(text, rows.RowDefinitions.Count - 1);
                Grid.SetColumn(text, 1);
                rows.Children.Add(label);
                rows.Children.Add(text);
            }

            if (this.sync.LastSync is { } last)
            {
                Row(SyncStrings.Tip_Last, last.ToString(last.Date == DateTimeOffset.Now.Date ? "t" : "g", CultureInfo.CurrentCulture));
            }

            int sheets = this.sync.SheetCount();
            Row(SyncStrings.Tip_Sheets, sheets == 0 ? SyncStrings.Tip_NoSheets : sheets.ToString(CultureInfo.CurrentCulture));
            Row(SyncStrings.Tip_Folder, this.sync.Library);
            Row(SyncStrings.Tip_With, where);
            card.Children.Add(rows);
        }

        foreach (string note in this.sync.StatusNotes)
        {
            // The colour is on a mark in front, not on the words: orange text on a light tooltip is hard to read.
            Avalonia.Controls.Shapes.Ellipse mark = new() { Width = 7, Height = 7, Margin = new Thickness(1, 5, 0, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            mark[!Avalonia.Controls.Shapes.Shape.FillProperty] = this.Brush(this.sync.State == SyncChipState.Error ? "accent-danger-500" : "accent-warning-500");
            TextBlock line = new() { Text = note, FontSize = 12, FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            Grid.SetColumn(line, 1);
            card.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 7, Children = { mark, line } });
        }

        card.Children.Add(new TextBlock
        {
            Text = this.sync.NeedsRemovalConfirm || this.sync.State == SyncChipState.Error ? SyncStrings.Tip_ClickAttention : SyncStrings.Tip_ClickSync,
            FontSize = 12,
            Opacity = 0.65,
        });
        return card;
    }

    private async void OnSyncChip(object? sender, RoutedEventArgs e)
    {
        if (this.sync.NeedsRemovalConfirm)
        {
            if (await this.AskRemovals())
            {
                this.sync.ConfirmRemovals();
            }
        }
        else if (this.sync.State == SyncChipState.Error)
        {
            await Devolutions.Todomark.Views.TodoSettingsWindow.ShowApp(this, SyncSettingsPage.Name);
        }
        else
        {
            this.sync.SyncNow();
        }
    }

    // A new unsaved sheet each time, so trying the examples never changes a file.
    private void OnWalkthrough(object? sender, RoutedEventArgs e) => this.OpenSheet(null, newText: TodoWalkthrough.Create(DateTime.Now));

    private void OnAbout(object? sender, RoutedEventArgs e) => _ = new AboutWindow(
        this.CheckForUpdatesAsync,
        this.UpdateStatus(),
        () => this.NewerVersion() == null || UpdateChecker.StillWaiting(this.settings.LatestSeen, DateTime.UtcNow) ? null : this.CanUpdateHere ? WindowStrings.Update_Restart : WindowStrings.Update_Download,
        () => this.OnUpdateDownload(null, new RoutedEventArgs()),
        this.settings.CheckForUpdates).ShowDialog(this);

    private void OnExit(object? sender, RoutedEventArgs e) => this.ExitApp();
}
