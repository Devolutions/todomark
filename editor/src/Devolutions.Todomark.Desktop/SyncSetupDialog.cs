namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Sync.Encryption;
using Devolutions.Todomark.Sync.Folder;
using Devolutions.Todomark.Sync.GitHub;

// Setting up one service, a few short steps with Back and Next, so instructions never sit beside saved settings.
// GitHub: the repository, its key, then this computer's folder and private sheets. A shared folder: that folder, then
// this computer's folder and private sheets. The last step connects with a first sync; nothing is kept if it fails.
internal sealed class SyncSetupDialog : Window
{
    // GitHub's forms, filled in from the link: a private repository named todomark-library in the
    // user's own account (@me, not an organization last used), and a fine-grained token
    // with Contents read and write for a year. No link parameter preselects the repository: the step says to pick it.
    private const string RepoPage = "https://github.com/new?owner=%40me&name=todomark-library&visibility=private&description=Todomark+sheets";
    private const string TokenPage = "https://github.com/settings/personal-access-tokens/new?name=Todomark&description=Todomark+sync&expires_in=366&contents=write";

    private readonly DesktopSync sync;
    private readonly string providerId;
    private readonly List<(string Title, Control Body, Func<string?> Check)> steps = [];
    private readonly TextBlock counter = new() { FontSize = 12 };
    private readonly TextBlock title = new() { FontSize = 17, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly ContentControl body = new();
    private readonly TextBlock problem = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button back = new() { Content = SyncStrings.Setup_Back };
    private readonly Button next = new() { Classes = { "accent" }, IsDefault = true };
    private readonly TextBox repo = new() { PlaceholderText = "you/todomark-library", [AutomationProperties.NameProperty] = SyncStrings.Repo_Name };
    private readonly TextBox token = new() { PasswordChar = '•', PlaceholderText = "github_pat_…", [AutomationProperties.NameProperty] = SyncStrings.Token_Name };
    private readonly TextBox shared = new() { [AutomationProperties.NameProperty] = SyncStrings.Folder_Name };
    private readonly TextBox library = new() { [AutomationProperties.NameProperty] = SyncStrings.Library_Name };
    private readonly RadioButton marked = new() { GroupName = "encrypt", IsChecked = true };
    private readonly RadioButton every = new() { GroupName = "encrypt" };
    private readonly TextBox passphrase = new() { PasswordChar = '•', [AutomationProperties.NameProperty] = SyncStrings.Passphrase_Name };
    private int at;

    public SyncSetupDialog(DesktopSync sync, DesktopSettings settings, string providerId)
    {
        this.sync = sync;
        this.providerId = providerId;
        this.Title = providerId == GitHubSyncProvider.Id ? SyncStrings.Setup_GitHub_Title : SyncStrings.Setup_Folder_Title;
        this.Width = 520;
        this.SizeToContent = SizeToContent.Height;
        this.CanResize = false;
        this.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.ShowInTaskbar = false;

        settings.SyncOptions.TryGetValue("owner", out string? owner);
        if (settings.SyncProvider == GitHubSyncProvider.Id && owner is not null)
        {
            this.repo.Text = owner + "/" + settings.SyncOptions.GetValueOrDefault("repository");
        }

        if (sync.Secrets.Has(GitHubSyncProvider.TokenSecret))
        {
            this.token.PlaceholderText = SyncStrings.Token_Kept;
        }

        if (settings.SyncProvider == FolderSyncProvider.Id)
        {
            this.shared.Text = settings.SyncOptions.GetValueOrDefault("path");
        }

        this.library.Text = sync.Library;
        this.every.IsChecked = settings.SyncOptions.GetValueOrDefault(SyncProviderRegistry.EncryptedOption) == "true";
        this.marked.IsChecked = this.every.IsChecked != true;
        if (sync.Secrets.Has(EncryptedSyncProvider.PassphraseSecret))
        {
            this.passphrase.PlaceholderText = SyncStrings.Passphrase_Kept;
        }

        if (providerId == GitHubSyncProvider.Id)
        {
            this.steps.Add((SyncStrings.Setup_Repo_Title, this.RepoStep(), this.CheckRepo));
            this.steps.Add((SyncStrings.Setup_Token_Title, this.TokenStep(), this.CheckToken));
        }
        else
        {
            this.steps.Add((SyncStrings.Setup_Shared_Title, this.SharedStep(), () => string.IsNullOrWhiteSpace(this.shared.Text) ? SyncStrings.Error_NoFolder : null));
        }

        this.steps.Add((SyncStrings.Setup_Local_Title, this.LocalStep(), this.CheckLocal));

        this.problem.Bind(TextBlock.ForegroundProperty, this.problem.GetResourceObservable("text-danger", static v => v is Color c ? new SolidColorBrush(c) : v));
        Button cancel = new() { Content = SyncStrings.SignIn_Cancel, IsCancel = true };
        cancel.Click += (_, _) => this.Close();
        this.back.Click += (_, _) => this.Show(this.at - 1);
        this.next.Click += async (_, _) => await this.NextAsync();

        DockPanel actions = new() { LastChildFill = false, Margin = new Thickness(0, 18, 0, 0) };
        DockPanel.SetDock(this.back, Dock.Left);
        DockPanel.SetDock(this.next, Dock.Right);
        DockPanel.SetDock(cancel, Dock.Right);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(this.back);
        actions.Children.Add(this.next);
        actions.Children.Add(cancel);

        StackPanel root = new() { Margin = new Thickness(24, 20), Spacing = 6 };
        root.Children.Add(this.counter);
        root.Children.Add(this.title);
        root.Children.Add(this.body);
        root.Children.Add(this.problem);
        root.Children.Add(actions);
        this.Content = root;
        this.Show(0);
    }

    // True once connected.
    public bool Connected { get; private set; }

    private void Show(int index)
    {
        this.at = Math.Clamp(index, 0, this.steps.Count - 1);
        this.counter.Text = string.Format(CultureInfo.CurrentCulture, SyncStrings.Setup_Step, this.at + 1, this.steps.Count);
        this.title.Text = this.steps[this.at].Title;
        this.body.Content = this.steps[this.at].Body;
        this.back.IsVisible = this.at > 0;
        this.next.Content = this.at == this.steps.Count - 1 ? SyncStrings.Connect : SyncStrings.Setup_Next;
        this.problem.IsVisible = false;
    }

    private async Task NextAsync()
    {
        if (this.steps[this.at].Check() is { } error)
        {
            this.Fail(error);
            return;
        }

        if (this.at < this.steps.Count - 1)
        {
            this.Show(this.at + 1);
            return;
        }

        Dictionary<string, string> options = new(StringComparer.Ordinal);
        if (this.providerId == GitHubSyncProvider.Id)
        {
            string[] parts = RepoParts();
            options["owner"] = parts[0];
            options["repository"] = parts[1];
        }
        else
        {
            options["path"] = this.shared.Text!.Trim();
        }

        if (this.every.IsChecked == true)
        {
            options[SyncProviderRegistry.EncryptedOption] = "true";
        }

        this.next.IsEnabled = this.back.IsEnabled = false;
        this.next.Content = SyncStrings.Status_Syncing;
        string? failed;
        try
        {
            failed = await this.sync.ConnectAsync(this.providerId, options, this.providerId == GitHubSyncProvider.Id ? this.token.Text : null, this.passphrase.Text, this.library.Text!.Trim(), this.sync.Device);
        }
        catch (Exception ex)
        {
            // An async click handler that throws takes the app down: the message goes in the dialog instead.
            failed = ex.Message;
        }

        this.next.IsEnabled = this.back.IsEnabled = true;
        this.next.Content = SyncStrings.Connect;
        if (failed is not null)
        {
            this.Fail(failed);
            return;
        }

        this.Connected = true;
        this.Close();
    }

    private void Fail(string text)
    {
        this.problem.Text = text;
        this.problem.IsVisible = true;
    }

    private string[] RepoParts()
    {
        string[] parts = (this.repo.Text ?? string.Empty).Trim().Trim('/').Replace("https://github.com/", string.Empty, StringComparison.OrdinalIgnoreCase).Split('/');
        if (parts.Length == 2 && parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            parts[1] = parts[1][..^4];
        }

        return parts;
    }

    private string? CheckRepo() => RepoParts() is { Length: 2 } parts && !parts.Any(string.IsNullOrWhiteSpace) ? null : SyncStrings.Error_NoRepo;

    private string? CheckToken() => string.IsNullOrWhiteSpace(this.token.Text) && !this.sync.Secrets.Has(GitHubSyncProvider.TokenSecret) ? SyncStrings.Error_NoToken : null;

    private string? CheckLocal()
    {
        if (string.IsNullOrWhiteSpace(this.library.Text))
        {
            return SyncStrings.Error_NoLibraryChosen;
        }

        // A new passphrase has to be long enough to resist guessing; encrypting every sheet needs one, typed or saved.
        bool saved = this.sync.Secrets.Has(EncryptedSyncProvider.PassphraseSecret);
        return (!string.IsNullOrEmpty(this.passphrase.Text) && this.passphrase.Text.Length < 12) || (this.every.IsChecked == true && !saved && string.IsNullOrEmpty(this.passphrase.Text))
            ? SyncStrings.Error_NoPassphrase
            : null;
    }

    private StackPanel RepoStep()
    {
        StackPanel panel = Panel();
        panel.Children.Add(Text(SyncStrings.Setup_Repo_Help));
        panel.Children.Add(this.Open(SyncStrings.Guide_RepoButton, RepoPage));
        panel.Children.Add(Label(SyncStrings.Repo_Name));
        panel.Children.Add(this.repo);
        return panel;
    }

    private StackPanel TokenStep()
    {
        StackPanel panel = Panel();
        panel.Children.Add(Text(SyncStrings.Setup_Token_Help));
        panel.Children.Add(this.Open(SyncStrings.Guide_TokenButton, TokenPage));
        panel.Children.Add(Label(SyncStrings.Token_Name));
        panel.Children.Add(this.token);
        panel.Children.Add(Text(SyncStrings.Setup_Token_Kept));
        return panel;
    }

    private StackPanel SharedStep()
    {
        StackPanel panel = Panel();
        panel.Children.Add(Text(SyncStrings.Setup_Shared_Help));
        panel.Children.Add(this.Browse(this.shared));
        IReadOnlyList<(string Name, string Path)> found = DesktopSync.SuggestedFolders();
        if (found.Count > 0)
        {
            WrapPanel suggestions = new();
            suggestions.Children.Add(new TextBlock { Text = SyncStrings.Guide_Found, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), FontSize = 12 });
            foreach ((string name, string path) in found)
            {
                Button use = new() { Content = name, Margin = new Thickness(0, 2, 6, 2) };
                ToolTip.SetTip(use, path);
                use.Click += (_, _) => this.shared.Text = path;
                suggestions.Children.Add(use);
            }

            panel.Children.Add(suggestions);
        }

        return panel;
    }

    private StackPanel LocalStep()
    {
        StackPanel panel = Panel();
        panel.Children.Add(Label(SyncStrings.Library_Name));
        panel.Children.Add(Text(SyncStrings.Setup_Local_Help));
        panel.Children.Add(this.Browse(this.library));
        panel.Children.Add(Label(SyncStrings.Guide_Private));
        this.marked.Content = Choice(SyncStrings.Guide_Marked, SyncStrings.Guide_Marked_Desc);
        this.every.Content = Choice(SyncStrings.Encrypt_Name, SyncStrings.Setup_Every_Desc);
        panel.Children.Add(this.marked);
        panel.Children.Add(this.every);
        panel.Children.Add(Label(SyncStrings.Passphrase_Name));
        panel.Children.Add(Text(SyncStrings.Passphrase_Desc));
        panel.Children.Add(this.passphrase);
        return panel;
    }

    private Button Open(string text, string url)
    {
        Button button = new() { Content = text, Margin = new Thickness(0, 4, 0, 4) };
        button.Click += async (_, _) => await this.Launcher.LaunchUriAsync(new Uri(url));
        return button;
    }

    private Control Browse(TextBox box)
    {
        Button browse = new() { Content = SyncStrings.Browse };
        browse.Click += async (_, _) =>
        {
            IReadOnlyList<IStorageFolder> picked = await this.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
            if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
            {
                box.Text = path;
            }
        };

        DockPanel row = new();
        DockPanel.SetDock(browse, Dock.Right);
        browse.Margin = new Thickness(6, 0, 0, 0);
        row.Children.Add(browse);
        row.Children.Add(box);
        return row;
    }

    private static StackPanel Panel() => new() { Spacing = 6, Margin = new Thickness(0, 6, 0, 0) };

    private static TextBlock Text(string text) => new() { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap };

    private static TextBlock Label(string text) => new() { Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) };

    private static StackPanel Choice(string name, string description)
    {
        StackPanel content = new() { Spacing = 1 };
        content.Children.Add(new TextBlock { Text = name });
        content.Children.Add(new TextBlock { Text = description, FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.75 });
        return content;
    }
}
