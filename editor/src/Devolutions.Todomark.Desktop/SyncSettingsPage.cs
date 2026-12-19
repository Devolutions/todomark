namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Sync.Encryption;
using Devolutions.Todomark.Sync.Folder;
using Devolutions.Todomark.Sync.GitHub;
using Devolutions.Todomark.Views;

// Settings > Sync, as a short guide: where to keep the sheets (each choice says who it is for), connect (one
// "Sign in with GitHub" button, or a folder with the cloud drives found on this computer suggested), private sheets
// (optional), then a summary. It applies on Connect, not on Save: the choice is checked with a first sync, and a
// sign-in or folder that doesn't work is never saved.
internal static class SyncSettingsPage
{
    public const string Name = "Sync";

    // GitHub's forms, filled in from the link: a private repository named todomark-library, and a fine-grained token
    // with Contents read and write for a year. No link parameter preselects the repository: the page says to pick it.
    private const string RepoPage = "https://github.com/new?name=todomark-library&visibility=private&description=Todomark+sheets";
    private const string TokenPage = "https://github.com/settings/personal-access-tokens/new?name=Todomark&description=Todomark+sync&expires_in=366&contents=write";
    private const string JoinPage = "https://github.com/signup";
    private const string SwitchPage = "https://github.com/logout";

    public static TodoSettingsPage Create(DesktopSync sync, DesktopSettings settings) => new(Name, SyncStrings.Page_Sync, "reopen", window => Build(window, sync, settings));

    private static Control Build(TodoSettingsWindow window, DesktopSync sync, DesktopSettings settings)
    {
        StackPanel page = new();
        page.Children.Add(TodoSettingsWindow.PageScope(SyncStrings.Scope));

        // Done: what is connected, and how to add another device. Shown once sync is on.
        StackPanel done = Card();
        TextBlock doneTitle = Heading(SyncStrings.Guide_Done);
        TextBlock doneText = Body(string.Empty);
        done.Children.Add(doneTitle);
        done.Children.Add(doneText);
        done.Children.Add(Body(SyncStrings.Guide_SecondDevice));
        page.Children.Add(done);

        // Step 1: where.
        page.Children.Add(Step(1, SyncStrings.Guide_Where));
        RadioButton github = Choice(SyncStrings.Provider_GitHub, SyncStrings.Guide_GitHub_Pick);
        RadioButton folder = Choice(SyncStrings.Provider_Folder, SyncStrings.Guide_Folder_Pick);
        RadioButton none = Choice(SyncStrings.Provider_Off, SyncStrings.Guide_Off_Pick);
        page.Children.Add(github);
        Button join = Link(SyncStrings.Guide_NoAccount);
        join.Margin = new Thickness(26, -2, 0, 4);
        join.Click += async (_, _) => await window.Launcher.LaunchUriAsync(new Uri(JoinPage));
        page.Children.Add(join);
        page.Children.Add(folder);
        page.Children.Add(none);
        github.IsChecked = settings.SyncProvider == GitHubSyncProvider.Id || settings.SyncProvider.Length == 0;
        folder.IsChecked = settings.SyncProvider == FolderSyncProvider.Id;

        // Step 2: connect.
        TextBlock connectStep = Step(2, SyncStrings.Guide_Connect);
        page.Children.Add(connectStep);

        StackPanel githubPanel = new() { Spacing = 6 };
        Button signIn = new() { Content = SyncStrings.SignIn_Button, Classes = { "accent" }, IsVisible = GitHubSignIn.IsAvailable, [AutomationProperties.NameProperty] = SyncStrings.SignIn_Button };
        githubPanel.Children.Add(signIn);
        Button switchAccount = Link(SyncStrings.SignIn_WrongAccount);
        switchAccount.Click += async (_, _) => await window.Launcher.LaunchUriAsync(new Uri(SwitchPage));
        switchAccount.IsVisible = GitHubSignIn.IsAvailable;
        githubPanel.Children.Add(switchAccount);
        TextBlock scopeNote = Body(SyncStrings.SignIn_Scope);
        scopeNote.IsVisible = GitHubSignIn.IsAvailable;
        githubPanel.Children.Add(scopeNote);

        // While GitHub waits for the code: the code itself, large, and the way to type it there.
        StackPanel codePanel = Card();
        codePanel.IsVisible = false;
        TextBlock code = new() { FontSize = 26, FontWeight = FontWeight.SemiBold, FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace"), Margin = new Thickness(0, 4), [AutomationProperties.NameProperty] = SyncStrings.SignIn_TypeCode };
        Button openGitHub = new() { Content = SyncStrings.SignIn_CopyAndOpen, Classes = { "accent" } };
        Button cancelSignIn = new() { Content = SyncStrings.SignIn_Cancel };
        StackPanel codeButtons = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        codeButtons.Children.Add(openGitHub);
        codeButtons.Children.Add(cancelSignIn);
        codePanel.Children.Add(Body(SyncStrings.SignIn_TypeCode));
        codePanel.Children.Add(code);
        codePanel.Children.Add(codeButtons);
        codePanel.Children.Add(Body(SyncStrings.SignIn_Waiting));
        githubPanel.Children.Add(codePanel);

        settings.SyncOptions.TryGetValue("owner", out string? owner);
        settings.SyncOptions.TryGetValue("repository", out string? repository);
        TextBox repo = new() { Text = owner is null ? string.Empty : owner + "/" + repository, Width = 260, PlaceholderText = "you/todomark-library", [AutomationProperties.NameProperty] = SyncStrings.Repo_Name };
        bool hasToken = sync.Secrets.Has(GitHubSyncProvider.TokenSecret);
        TextBox token = new() { PasswordChar = '•', Width = 260, PlaceholderText = hasToken ? SyncStrings.Token_Kept : "github_pat_…", [AutomationProperties.NameProperty] = SyncStrings.Token_Name };
        // Two short steps on GitHub, each opened with its form filled in, and what to copy back from each.
        Button newRepo = new() { Content = SyncStrings.Guide_RepoButton };
        newRepo.Click += async (_, _) => await window.Launcher.LaunchUriAsync(new Uri(RepoPage));
        Button newToken = new() { Content = SyncStrings.Guide_TokenButton };
        newToken.Click += async (_, _) => await window.Launcher.LaunchUriAsync(new Uri(TokenPage));
        StackPanel tokenPanel = new() { Spacing = 4 };
        tokenPanel.Children.Add(Heading(SyncStrings.Guide_RepoStep));
        tokenPanel.Children.Add(Body(SyncStrings.Guide_RepoHelp));
        tokenPanel.Children.Add(newRepo);
        tokenPanel.Children.Add(window.PageRow(SyncStrings.Repo_Name, SyncStrings.Repo_Desc, repo));
        tokenPanel.Children.Add(Heading(SyncStrings.Guide_TokenStep));
        tokenPanel.Children.Add(Body(SyncStrings.Guide_TokenHelp));
        tokenPanel.Children.Add(newToken);
        tokenPanel.Children.Add(window.PageRow(SyncStrings.Token_Name, SyncStrings.Token_Desc, token));
        Expander useToken = new() { Header = SyncStrings.Guide_UseToken, IsExpanded = true, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 4, 0, 0) };
        if (GitHubSignIn.IsAvailable)
        {
            useToken.IsExpanded = false;
            useToken.Content = tokenPanel;
            githubPanel.Children.Add(useToken);
        }
        else
        {
            githubPanel.Children.Add(tokenPanel);
        }
        page.Children.Add(githubPanel);

        settings.SyncOptions.TryGetValue("path", out string? sharedPath);
        TextBox shared = new() { Text = settings.SyncProvider == FolderSyncProvider.Id ? sharedPath : string.Empty, Width = 440, [AutomationProperties.NameProperty] = SyncStrings.Folder_Name };
        StackPanel folderPanel = new() { Spacing = 4 };
        folderPanel.Children.Add(window.PageRow(SyncStrings.Folder_Name, SyncStrings.Folder_Desc, WithBrowse(window, shared)));
        IReadOnlyList<(string Name, string Path)> found = DesktopSync.SuggestedFolders();
        if (found.Count > 0)
        {
            WrapPanel suggestions = new() { Orientation = Orientation.Horizontal };
            suggestions.Children.Add(new TextBlock { Text = SyncStrings.Guide_Found, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), FontSize = 12 });
            foreach ((string name, string path) in found)
            {
                Button use = new() { Content = name, Margin = new Thickness(0, 2, 6, 2) };
                ToolTip.SetTip(use, path);
                use.Click += (_, _) => shared.Text = path;
                suggestions.Children.Add(use);
            }

            folderPanel.Children.Add(suggestions);
        }

        page.Children.Add(folderPanel);

        // Step 3: private sheets.
        TextBlock privateStep = Step(3, SyncStrings.Guide_Private);
        page.Children.Add(privateStep);
        bool encryptsAll = settings.SyncOptions.GetValueOrDefault(SyncProviderRegistry.EncryptedOption) == "true";
        RadioButton marked = Choice(SyncStrings.Guide_Marked, SyncStrings.Guide_Marked_Desc);
        RadioButton every = Choice(SyncStrings.Encrypt_Name, SyncStrings.Encrypt_Desc);
        marked.GroupName = every.GroupName = "encrypt";
        marked.IsChecked = !encryptsAll;
        every.IsChecked = encryptsAll;
        page.Children.Add(marked);
        page.Children.Add(every);
        bool hasPassphrase = sync.Secrets.Has(EncryptedSyncProvider.PassphraseSecret);
        TextBox passphrase = new() { PasswordChar = '•', Width = 260, PlaceholderText = hasPassphrase ? SyncStrings.Passphrase_Kept : string.Empty, [AutomationProperties.NameProperty] = SyncStrings.Passphrase_Name };
        TextBlock strength = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        StackPanel passphraseBox = new() { Orientation = Orientation.Horizontal };
        passphraseBox.Children.Add(passphrase);
        passphraseBox.Children.Add(strength);
        Control passphraseRow = window.PageRow(SyncStrings.Passphrase_Name, SyncStrings.Passphrase_Desc, passphraseBox);
        page.Children.Add(passphraseRow);

        // Rarely changed: which folder of this computer, and this device's name in the history.
        TextBox library = new() { Text = sync.Library, Width = 440, [AutomationProperties.NameProperty] = SyncStrings.Library_Name };
        TextBox device = new() { Text = sync.Device, Width = 260, [AutomationProperties.NameProperty] = SyncStrings.Device_Name };
        StackPanel morePanel = new();
        morePanel.Children.Add(window.PageRow(SyncStrings.Library_Name, SyncStrings.Library_Desc, WithBrowse(window, library)));
        morePanel.Children.Add(window.PageRow(SyncStrings.Device_Name, SyncStrings.Device_Desc, device));
        Expander more = new() { Header = SyncStrings.Guide_More, Content = morePanel, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 10, 0, 0) };
        page.Children.Add(more);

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

        CancellationTokenSource? signingIn = null;
        string Picked() => github.IsChecked == true ? GitHubSyncProvider.Id : folder.IsChecked == true ? FolderSyncProvider.Id : string.Empty;

        void Update()
        {
            string id = Picked();
            bool chosen = id.Length > 0;
            connectStep.IsVisible = privateStep.IsVisible = marked.IsVisible = every.IsVisible = passphraseRow.IsVisible = more.IsVisible = chosen;
            githubPanel.IsVisible = join.IsVisible = id == GitHubSyncProvider.Id;
            folderPanel.IsVisible = id == FolderSyncProvider.Id;

            // With sign-in, Connect belongs to the token path; the sign-in button connects by itself.
            connect.IsVisible = chosen && (id != GitHubSyncProvider.Id || !GitHubSignIn.IsAvailable || useToken.IsExpanded || sync.IsOn);
            now.IsVisible = sync.IsOn && id == settings.SyncProvider;
            off.IsVisible = sync.IsOn || settings.SyncProvider.Length > 0;
            status.Text = sync.StatusText;
            done.IsVisible = sync.IsOn;
            doneText.Text = settings.SyncProvider == GitHubSyncProvider.Id
                ? string.Format(System.Globalization.CultureInfo.CurrentCulture, SyncStrings.Guide_Done_GitHub, settings.SyncOptions.GetValueOrDefault("owner") + "/" + settings.SyncOptions.GetValueOrDefault("repository"))
                : string.Format(System.Globalization.CultureInfo.CurrentCulture, SyncStrings.Guide_Done_Folder, settings.SyncOptions.GetValueOrDefault("path"));
        }

        void UpdateStrength()
        {
            string text = passphrase.Text ?? string.Empty;
            strength.Text = text.Length == 0 ? string.Empty
                : text.Length < 12 ? SyncStrings.Strength_Short
                : text.Length < 16 && !text.Contains(' ') ? SyncStrings.Strength_Fair
                : SyncStrings.Strength_Good;
        }

        github.IsCheckedChanged += (_, _) => Update();
        folder.IsCheckedChanged += (_, _) => Update();
        none.IsCheckedChanged += (_, _) => Update();
        useToken.PropertyChanged += (_, e) =>
        {
            if (e.Property == Expander.IsExpandedProperty)
            {
                Update();
            }
        };
        passphrase.TextChanged += (_, _) => UpdateStrength();
        sync.StatusChanged += Update;
        window.Closed += (_, _) =>
        {
            sync.StatusChanged -= Update;
            signingIn?.Cancel();
        };
        Update();

        now.Click += (_, _) => sync.SyncNow();
        off.Click += (_, _) =>
        {
            sync.TurnOff();
            none.IsChecked = true;
            Update();
        };

        // The settings of steps 2 and 3, checked. Null: something to fix, already shown on the page.
        Dictionary<string, string>? Options(string id, bool signedIn)
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            if (id == GitHubSyncProvider.Id && !signedIn)
            {
                string[] parts = (repo.Text ?? string.Empty).Trim().Trim('/').Replace("https://github.com/", string.Empty, StringComparison.OrdinalIgnoreCase).Split('/');
                if (parts.Length != 2 || parts.Any(string.IsNullOrWhiteSpace))
                {
                    Show(problem, SyncStrings.Error_NoRepo);
                    return null;
                }

                if (string.IsNullOrWhiteSpace(token.Text) && !sync.Secrets.Has(GitHubSyncProvider.TokenSecret))
                {
                    Show(problem, SyncStrings.Error_NoToken);
                    return null;
                }

                options["owner"] = parts[0];
                options["repository"] = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1][..^4] : parts[1];
            }
            else if (id == FolderSyncProvider.Id)
            {
                if (string.IsNullOrWhiteSpace(shared.Text))
                {
                    Show(problem, SyncStrings.Error_NoFolder);
                    return null;
                }

                options["path"] = shared.Text.Trim();
            }

            // A new passphrase has to be long enough to resist guessing; encrypting every sheet needs one, typed or saved.
            bool saved = sync.Secrets.Has(EncryptedSyncProvider.PassphraseSecret);
            if ((!string.IsNullOrEmpty(passphrase.Text) && passphrase.Text.Length < 12) || (every.IsChecked == true && !saved && string.IsNullOrEmpty(passphrase.Text)))
            {
                Show(problem, SyncStrings.Error_NoPassphrase);
                return null;
            }

            if (every.IsChecked == true)
            {
                options[SyncProviderRegistry.EncryptedOption] = "true";
            }

            return options;
        }

        async Task ConnectAsync(string id, Dictionary<string, string> options, string? typedToken)
        {
            connect.IsEnabled = signIn.IsEnabled = false;
            status.Text = SyncStrings.Status_Syncing;
            string? error;
            try
            {
                error = await sync.ConnectAsync(id, options, typedToken, passphrase.Text, string.IsNullOrWhiteSpace(library.Text) ? DesktopSync.DefaultLibrary : library.Text.Trim(), string.IsNullOrWhiteSpace(device.Text) ? Environment.MachineName : device.Text.Trim());
            }
            catch (Exception ex)
            {
                // An async click handler that throws takes the app down: the message goes on the page instead.
                error = ex.Message;
            }
            finally
            {
                connect.IsEnabled = signIn.IsEnabled = true;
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
        }

        connect.Click += async (_, _) =>
        {
            problem.IsVisible = false;
            string id = Picked();
            if (Options(id, signedIn: false) is { } options)
            {
                await ConnectAsync(id, options, id == GitHubSyncProvider.Id ? token.Text : null);
            }
        };

        signIn.Click += async (_, _) =>
        {
            problem.IsVisible = false;

            // Checked before GitHub is asked anything: a passphrase too short is said now, not after the sign-in.
            if (Options(GitHubSyncProvider.Id, signedIn: true) is null)
            {
                return;
            }

            signingIn?.Cancel();
            signingIn = new CancellationTokenSource();
            CancellationToken cancel = signingIn.Token;
            signIn.IsEnabled = false;
            try
            {
                GitHubDeviceCode deviceCode = await sync.StartGitHubSignInAsync(cancel);
                code.Text = deviceCode.UserCode;
                codePanel.IsVisible = true;
                openGitHub.Tag = deviceCode;
                (string signedOwner, string signedRepository, bool created) = await sync.FinishGitHubSignInAsync(deviceCode, cancel);
                codePanel.IsVisible = false;
                repo.Text = signedOwner + "/" + signedRepository;
                status.Text = string.Format(System.Globalization.CultureInfo.CurrentCulture, created ? SyncStrings.SignIn_Created : SyncStrings.SignIn_Found, signedOwner + "/" + signedRepository);
                Dictionary<string, string> options = Options(GitHubSyncProvider.Id, signedIn: true)!;
                options["owner"] = signedOwner;
                options["repository"] = signedRepository;
                await ConnectAsync(GitHubSyncProvider.Id, options, null);
            }
            catch (OperationCanceledException)
            {
                codePanel.IsVisible = false;
            }
            catch (Exception ex)
            {
                codePanel.IsVisible = false;
                Show(problem, ex is System.Net.Http.HttpRequestException ? string.Format(System.Globalization.CultureInfo.CurrentCulture, SyncStrings.Error_Offline, ex.Message) : ex.Message);
            }
            finally
            {
                signIn.IsEnabled = true;
            }
        };

        openGitHub.Click += async (_, _) =>
        {
            if (openGitHub.Tag is GitHubDeviceCode deviceCode)
            {
                if (window.Clipboard is { } clipboard)
                {
                    await clipboard.SetTextAsync(deviceCode.UserCode);
                }

                await window.Launcher.LaunchUriAsync(deviceCode.VerificationUri);
            }
        };

        cancelSignIn.Click += (_, _) => signingIn?.Cancel();
        return page;
    }

    private static TextBlock Step(int number, string text) => new()
    {
        Text = number.ToString(System.Globalization.CultureInfo.CurrentCulture) + ". " + text,
        FontSize = 15,
        FontWeight = FontWeight.SemiBold,
        Margin = new Thickness(0, 18, 0, 6),
    };

    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 14, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };

    private static TextBlock Body(string text) => new() { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };

    private static StackPanel Card() => new() { Spacing = 4, Margin = new Thickness(0, 8, 0, 4) };

    // A choice with the line that says who it is for.
    private static RadioButton Choice(string title, string description)
    {
        StackPanel content = new() { Spacing = 1 };
        content.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold });
        content.Children.Add(new TextBlock { Text = description, FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.75 });
        return new RadioButton { Content = content, GroupName = "where", Margin = new Thickness(0, 3), [AutomationProperties.NameProperty] = title };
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
