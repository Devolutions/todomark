namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Sync.Encryption;
using Devolutions.Todomark.Sync.Folder;
using Devolutions.Todomark.Sync.GitHub;
using Devolutions.Todomark.Views;

// Settings > Sync. Unlike the other app settings it applies on Connect, not on Save: the choice is checked with a
// first sync, and a token or folder that doesn't work is never saved.
internal static class SyncSettingsPage
{
    public const string Name = "Sync";

    // GitHub's form for a fine-grained token; the user picks the repository and "Contents: Read and write".
    private const string TokenPage = "https://github.com/settings/personal-access-tokens/new";

    public static TodoSettingsPage Create(DesktopSync sync, DesktopSettings settings) => new(Name, SyncStrings.Page_Sync, "reopen", window => Build(window, sync, settings));

    private static Control Build(TodoSettingsWindow window, DesktopSync sync, DesktopSettings settings)
    {
        StackPanel page = new();
        page.Children.Add(TodoSettingsWindow.PageScope(SyncStrings.Scope));

        (string Id, string Label)[] providers = [(string.Empty, SyncStrings.Provider_Off), (GitHubSyncProvider.Id, SyncStrings.Provider_GitHub), (FolderSyncProvider.Id, SyncStrings.Provider_Folder)];
        ComboBox provider = new() { ItemsSource = providers.Select(p => p.Label).ToList(), Width = 200, [AutomationProperties.NameProperty] = SyncStrings.Provider_Name };
        provider.SelectedIndex = Math.Max(0, Array.FindIndex(providers, p => p.Id == settings.SyncProvider));
        page.Children.Add(window.PageRow(SyncStrings.Provider_Name, SyncStrings.Provider_Desc, provider));

        TextBox library = new() { Text = sync.Library, Width = 260, [AutomationProperties.NameProperty] = SyncStrings.Library_Name };
        Control libraryRow = window.PageRow(SyncStrings.Library_Name, SyncStrings.Library_Desc, WithBrowse(window, library));

        settings.SyncOptions.TryGetValue("owner", out string? owner);
        settings.SyncOptions.TryGetValue("repository", out string? repository);
        TextBox repo = new() { Text = owner is null ? string.Empty : owner + "/" + repository, Width = 260, PlaceholderText = "owner/todomark", [AutomationProperties.NameProperty] = SyncStrings.Repo_Name };
        Control repoRow = window.PageRow(SyncStrings.Repo_Name, SyncStrings.Repo_Desc, repo);

        bool hasToken = sync.Secrets.Has(GitHubSyncProvider.TokenSecret);
        TextBox token = new() { PasswordChar = '•', Width = 260, PlaceholderText = hasToken ? SyncStrings.Token_Kept : "github_pat_…", [AutomationProperties.NameProperty] = SyncStrings.Token_Name };
        Button create = Link(SyncStrings.Token_Create);
        create.Click += async (_, _) => await window.Launcher.LaunchUriAsync(new Uri(TokenPage));
        Control tokenRow = window.PageRow(SyncStrings.Token_Name, SyncStrings.Token_Desc, token, create);

        settings.SyncOptions.TryGetValue("path", out string? sharedPath);
        TextBox shared = new() { Text = settings.SyncProvider == FolderSyncProvider.Id ? sharedPath : string.Empty, Width = 260, [AutomationProperties.NameProperty] = SyncStrings.Folder_Name };
        Control folderRow = window.PageRow(SyncStrings.Folder_Name, SyncStrings.Folder_Desc, WithBrowse(window, shared));

        TextBox device = new() { Text = sync.Device, Width = 260, [AutomationProperties.NameProperty] = SyncStrings.Device_Name };
        Control deviceRow = window.PageRow(SyncStrings.Device_Name, SyncStrings.Device_Desc, device);

        page.Children.Add(libraryRow);
        page.Children.Add(repoRow);
        page.Children.Add(tokenRow);
        page.Children.Add(folderRow);
        ToggleSwitch encrypt = new() { IsChecked = settings.SyncOptions.GetValueOrDefault(Devolutions.Todomark.Sync.SyncProviderRegistry.EncryptedOption) == "true", OnContent = null, OffContent = null, [AutomationProperties.NameProperty] = SyncStrings.Encrypt_Name };
        Control encryptRow = window.PageRow(SyncStrings.Encrypt_Name, SyncStrings.Encrypt_Desc, encrypt);
        bool hasPassphrase = sync.Secrets.Has(EncryptedSyncProvider.PassphraseSecret);
        TextBox passphrase = new() { PasswordChar = '•', Width = 260, PlaceholderText = hasPassphrase ? SyncStrings.Passphrase_Kept : string.Empty, [AutomationProperties.NameProperty] = SyncStrings.Passphrase_Name };
        Control passphraseRow = window.PageRow(SyncStrings.Passphrase_Name, SyncStrings.Passphrase_Desc, passphrase);
        page.Children.Add(encryptRow);
        page.Children.Add(passphraseRow);
        page.Children.Add(deviceRow);

        TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), FontSize = 12 };
        TextBlock problem = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 12, IsVisible = false };
        problem.Bind(TextBlock.ForegroundProperty, problem.GetResourceObservable("text-danger", static v => v is Color c ? new SolidColorBrush(c) : v));
        Button connect = new() { Content = SyncStrings.Connect, Classes = { "accent" } };
        Button now = new() { Content = SyncStrings.SyncNow };
        Button off = new() { Content = SyncStrings.TurnOff };
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(connect);
        buttons.Children.Add(now);
        buttons.Children.Add(off);
        page.Children.Add(buttons);
        page.Children.Add(problem);
        page.Children.Add(status);
        page.Children.Add(TodoSettingsWindow.PageNote(SyncStrings.Note_Move));

        string Picked() => providers[Math.Max(0, provider.SelectedIndex)].Id;

        void Update()
        {
            string id = Picked();
            libraryRow.IsVisible = deviceRow.IsVisible = encryptRow.IsVisible = id.Length > 0;
            passphraseRow.IsVisible = id.Length > 0;
            repoRow.IsVisible = tokenRow.IsVisible = id == GitHubSyncProvider.Id;
            folderRow.IsVisible = id == FolderSyncProvider.Id;
            connect.IsVisible = id.Length > 0;
            now.IsVisible = sync.IsOn && id == settings.SyncProvider;
            off.IsVisible = sync.IsOn || settings.SyncProvider.Length > 0;
            status.Text = sync.StatusText;
        }

        provider.SelectionChanged += (_, _) => Update();
        encrypt.IsCheckedChanged += (_, _) => Update();
        sync.StatusChanged += Update;
        window.Closed += (_, _) => sync.StatusChanged -= Update;
        Update();

        now.Click += (_, _) => sync.SyncNow();
        off.Click += (_, _) =>
        {
            sync.TurnOff();
            provider.SelectedIndex = 0;
            Update();
        };

        connect.Click += async (_, _) =>
        {
            problem.IsVisible = false;
            string id = Picked();
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            if (id == GitHubSyncProvider.Id)
            {
                string[] parts = (repo.Text ?? string.Empty).Trim().Trim('/').Replace("https://github.com/", string.Empty, StringComparison.OrdinalIgnoreCase).Split('/');
                if (parts.Length != 2 || parts.Any(string.IsNullOrWhiteSpace))
                {
                    Show(problem, SyncStrings.Error_NoRepo);
                    return;
                }

                if (string.IsNullOrWhiteSpace(token.Text) && !sync.Secrets.Has(GitHubSyncProvider.TokenSecret))
                {
                    Show(problem, SyncStrings.Error_NoToken);
                    return;
                }

                options["owner"] = parts[0];
                options["repository"] = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1][..^4] : parts[1];
            }
            else if (string.IsNullOrWhiteSpace(shared.Text))
            {
                Show(problem, SyncStrings.Error_NoFolder);
                return;
            }
            else
            {
                options["path"] = shared.Text.Trim();
            }

            // A new passphrase has to be long enough to resist guessing; encrypting every sheet needs one, typed or saved.
            bool saved = sync.Secrets.Has(EncryptedSyncProvider.PassphraseSecret);
            if ((!string.IsNullOrEmpty(passphrase.Text) && passphrase.Text.Length < 12) || (encrypt.IsChecked == true && !saved && string.IsNullOrEmpty(passphrase.Text)))
            {
                Show(problem, SyncStrings.Error_NoPassphrase);
                return;
            }

            if (encrypt.IsChecked == true)
            {
                options[Devolutions.Todomark.Sync.SyncProviderRegistry.EncryptedOption] = "true";
            }

            connect.IsEnabled = false;
            status.Text = SyncStrings.Status_Syncing;
            string? error;
            try
            {
                error = await sync.ConnectAsync(id, options, token.Text, passphrase.Text, string.IsNullOrWhiteSpace(library.Text) ? DesktopSync.DefaultLibrary : library.Text.Trim(), string.IsNullOrWhiteSpace(device.Text) ? Environment.MachineName : device.Text.Trim());
            }
            catch (Exception ex)
            {
                // An async click handler that throws takes the app down: the message goes on the page instead.
                error = ex.Message;
            }
            finally
            {
                connect.IsEnabled = true;
            }

            if (error != null)
            {
                Show(problem, error);
            }
            else
            {
                token.Text = string.Empty;
                token.PlaceholderText = SyncStrings.Token_Kept;
                if (!string.IsNullOrEmpty(passphrase.Text))
                {
                    passphrase.Text = string.Empty;
                    passphrase.PlaceholderText = SyncStrings.Passphrase_Kept;
                }
            }

            Update();
        };

        return page;
    }

    private static void Show(TextBlock problem, string text)
    {
        problem.Text = text;
        problem.IsVisible = true;
    }

    private static Control WithBrowse(TodoSettingsWindow window, TextBox box)
    {
        Button browse = new() { Content = SyncStrings.Browse };
        browse.Click += async (_, _) =>
        {
            IReadOnlyList<IStorageFolder> picked = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
            if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
            {
                box.Text = path;
            }
        };

        StackPanel panel = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        panel.Children.Add(box);
        panel.Children.Add(browse);
        return panel;
    }

    private static Button Link(string text)
    {
        Button button = new() { Content = text, Classes = { "ghost" }, Padding = new Thickness(4, 1), Margin = new Thickness(-4, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        button.Bind(Button.ForegroundProperty, button.GetResourceObservable("text-brand", static v => v is Color c ? new SolidColorBrush(c) : v));
        return button;
    }
}
