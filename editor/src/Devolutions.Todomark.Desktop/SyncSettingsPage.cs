namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Sync.Folder;
using Devolutions.Todomark.Sync.GitHub;
using Devolutions.Todomark.Views;

// Settings > Sync in two states. Off: one row per service with Set up, so a new service is one more row; setting up
// happens in SyncSetupDialog. Connected: settings rows like the other pages (where, the folder that syncs, encryption,
// this device) and no instructions.
internal static class SyncSettingsPage
{
    public const string Name = "Sync";

    public static TodoSettingsPage Create(DesktopSync sync, DesktopSettings settings) => new(Name, SyncStrings.Page_Sync, "reopen", window => Build(window, sync, settings));

    private static Control Build(TodoSettingsWindow window, DesktopSync sync, DesktopSettings settings)
    {
        StackPanel page = new();
        page.Children.Add(TodoSettingsWindow.PageScope(SyncStrings.Scope));
        TextBlock problem = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), FontSize = 12, IsVisible = false };
        problem.Bind(TextBlock.ForegroundProperty, problem.GetResourceObservable("text-danger", static v => v is Color c ? new SolidColorBrush(c) : v));
        bool choosing = false;
        Action refresh = () => { };

        // Off, or choosing another service: the list.
        StackPanel services = new();
        services.Children.Add(new TextBlock { Text = SyncStrings.Services_Intro, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        Border list = new() { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(0) };
        list.Bind(Border.BorderBrushProperty, list.GetResourceObservable("border-default", static v => v is Color c ? new SolidColorBrush(c) : v));
        StackPanel rows = new();
        rows.Children.Add(new TextBlock { Text = SyncStrings.Services_Later, FontSize = 12, Opacity = 0.6, Margin = new Thickness(14, 10) });
        list.Child = rows;
        services.Children.Add(list);
        Control moveNote = TodoSettingsWindow.PageNote(SyncStrings.Note_Move);
        services.Children.Add(moveNote);
        Button keep = new() { Content = SyncStrings.SignIn_Cancel, Margin = new Thickness(0, 10, 0, 0) };
        keep.Click += (_, _) =>
        {
            choosing = false;
            refresh();
        };
        services.Children.Add(keep);
        page.Children.Add(services);

        // Connected: what, its state, and the settings that stay.
        StackPanel connected = new();
        TextBlock where = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        TextBlock state = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        Button now = new() { Content = SyncStrings.SyncNow, VerticalAlignment = VerticalAlignment.Center };
        now.Click += (_, _) => sync.SyncNow();
        StackPanel heading = new() { Spacing = 2 };
        heading.Children.Add(where);
        heading.Children.Add(state);
        DockPanel top = new() { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(now, Dock.Right);
        top.Children.Add(now);
        top.Children.Add(heading);
        connected.Children.Add(top);

        TextBlock folderPath = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 300, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        Button openFolder = new() { Content = SyncStrings.OpenFolder };
        openFolder.Click += async (_, _) => await window.Launcher.LaunchDirectoryInfoAsync(new System.IO.DirectoryInfo(sync.Library));
        Button changeFolder = new() { Content = SyncStrings.Connected_Change };
        StackPanel folderControls = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        folderControls.Children.Add(folderPath);
        folderControls.Children.Add(openFolder);
        folderControls.Children.Add(changeFolder);
        connected.Children.Add(window.PageRow(SyncStrings.Connected_Folder, SyncStrings.Connected_Folder_Desc, folderControls));

        TextBlock encryption = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        Button changeEncryption = new() { Content = SyncStrings.Connected_Change };
        StackPanel encryptionControls = new() { Orientation = Orientation.Horizontal };
        encryptionControls.Children.Add(encryption);
        encryptionControls.Children.Add(changeEncryption);
        connected.Children.Add(window.PageRow(SyncStrings.Encrypt_Name, SyncStrings.Connected_Encrypt_Desc, encryptionControls));
        ToggleSwitch newSheets = new() { IsChecked = settings.SyncNewSheets, OnContent = null, OffContent = null, [AutomationProperties.NameProperty] = SyncStrings.Connected_NewSheets };
        newSheets.IsCheckedChanged += (_, _) =>
        {
            settings.SyncNewSheets = newSheets.IsChecked == true;
            settings.Save();
        };
        connected.Children.Add(window.PageRow(SyncStrings.Connected_NewSheets, SyncStrings.Connected_NewSheets_Desc, newSheets));
        connected.Children.Add(window.PageRow(SyncStrings.Device_Name, SyncStrings.Device_Desc, new TextBlock { Text = sync.Device, VerticalAlignment = VerticalAlignment.Center }));

        // The other device's setup, without typing: the repository and its secrets as a code its camera reads.
        Button phone = new() { Content = SyncStrings.Phone_Button };
        phone.Click += async (_, _) => await new SyncPhoneDialog(sync, settings).ShowDialog(window);
        Button changeService = new() { Content = SyncStrings.Connected_Service };
        changeService.Click += (_, _) =>
        {
            choosing = true;
            Update();
        };
        Button off = new() { Content = SyncStrings.TurnOff };
        off.Click += (_, _) =>
        {
            sync.TurnOff();
            Update();
        };
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(phone);
        buttons.Children.Add(changeService);
        buttons.Children.Add(off);
        connected.Children.Add(buttons);
        connected.Children.Add(new TextBlock { Text = SyncStrings.Guide_SecondDevice, FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.75, Margin = new Thickness(0, 12, 0, 0) });
        page.Children.Add(connected);
        page.Children.Add(problem);

        void Update()
        {
            bool on = sync.IsOn;
            services.IsVisible = !on || choosing;
            connected.IsVisible = on && !choosing;
            keep.IsVisible = moveNote.IsVisible = on && choosing;
            where.Text = settings.SyncProvider == GitHubSyncProvider.Id
                ? string.Format(CultureInfo.CurrentCulture, SyncStrings.Connected_GitHub, settings.SyncOptions.GetValueOrDefault("owner") + "/" + settings.SyncOptions.GetValueOrDefault("repository"))
                : string.Format(CultureInfo.CurrentCulture, SyncStrings.Connected_Shared, settings.SyncOptions.GetValueOrDefault("path"));
            phone.IsVisible = settings.SyncProvider == GitHubSyncProvider.Id;
            state.Text = sync.StatusText;
            folderPath.Text = sync.Library;
            encryption.Text = settings.SyncOptions.GetValueOrDefault(SyncProviderRegistry.EncryptedOption) == "true" ? SyncStrings.Connected_Encrypt_All : SyncStrings.Connected_Encrypt_Marked;
        }

        // A service's row: what it is for, and Set up.
        Control Service(string name, string description, string id)
        {
            StackPanel text = new() { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = name, FontWeight = FontWeight.SemiBold });
            text.Children.Add(new TextBlock { Text = description, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
            Button setUp = new() { Content = SyncStrings.Services_SetUp, VerticalAlignment = VerticalAlignment.Center, [AutomationProperties.NameProperty] = SyncStrings.Services_SetUp + " " + name };
            setUp.Click += async (_, _) => await SetUp(id);
            DockPanel row = new() { Margin = new Thickness(14, 10) };
            DockPanel.SetDock(setUp, Dock.Right);
            row.Children.Add(setUp);
            row.Children.Add(text);
            return row;
        }

        async System.Threading.Tasks.Task SetUp(string id)
        {
            problem.IsVisible = false;
            SyncSetupDialog dialog = new(sync, settings, id);
            await dialog.ShowDialog(window);
            if (dialog.Connected)
            {
                choosing = false;
            }

            Update();
        }

        // A new folder of this computer with the same service: Connect moves the library, as the guide's note says.
        changeFolder.Click += async (_, _) =>
        {
            problem.IsVisible = false;
            IReadOnlyList<IStorageFolder> picked = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
            if (picked.Count == 0 || picked[0].TryGetLocalPath() is not { } path)
            {
                return;
            }

            changeFolder.IsEnabled = false;
            string? error;
            try
            {
                error = await sync.ConnectAsync(settings.SyncProvider, new Dictionary<string, string>(settings.SyncOptions, StringComparer.Ordinal), null, null, path, sync.Device);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            changeFolder.IsEnabled = true;
            if (error is not null)
            {
                problem.Text = error;
                problem.IsVisible = true;
            }

            Update();
        };

        rows.Children.Insert(0, Service(SyncStrings.Provider_GitHub, SyncStrings.Services_GitHub, GitHubSyncProvider.Id));
        rows.Children.Insert(1, Service(SyncStrings.Provider_Folder, SyncStrings.Services_Folder, FolderSyncProvider.Id));
        changeEncryption.Click += async (_, _) => await SetUp(settings.SyncProvider);
        refresh = Update;
        sync.StatusChanged += Update;
        window.Closed += (_, _) => sync.StatusChanged -= Update;
        Update();
        return page;
    }
}
