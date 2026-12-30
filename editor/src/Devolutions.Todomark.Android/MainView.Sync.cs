namespace Devolutions.Todomark.Mobile;

using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Views;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Sync.Encryption;
using Devolutions.Todomark.Sync.GitHub;

// Sync with GitHub, in the sheets menu: set up once on its own screen, then a status line, Sync now and Turn off.
public sealed partial class MainView
{
    // GitHub's forms, filled in from the link, as in the desktop app's setup: a private repository named
    // todomark-library, and a fine-grained key with Contents read and write for a year.
    private const string RepoPage = "https://github.com/new?owner=%40me&name=todomark-library&visibility=private&description=Todomark+sheets";
    private const string TokenPage = "https://github.com/settings/personal-access-tokens/new?name=Todomark&description=Todomark+sync&expires_in=366&contents=write";

    // Back on screen, or leaving it (App calls this).
    public void SetSyncActive(bool active) => this.sync.SetActive(active);

    // After each sync: the open sheet takes in what came, or, gone from the library, gives way to the first sheet.
    private void OnSyncStatus()
    {
        this.UpdateSyncLine();
        if (this.sheet?.Store is { } store)
        {
            if (!File.Exists(store.Path))
            {
                this.sheet.Removed();
                this.OpenLocal(FirstSheet());
            }
            else
            {
                this.sheet.TakeDisk();
            }
        }

        // After the open sheet took in what came: Home counts it from memory.
        this.RefreshHome();
        this.UpdateCapture();
    }

    private void AddSyncItems(List<object> items)
    {
        if (!this.sync.IsOn)
        {
            items.Add(this.Item(AppStrings.Sync_Menu_Setup, "reopen", () => this.ShowSyncSetup()));
            return;
        }

        items.Add(new MenuItem { Header = string.Format(System.Globalization.CultureInfo.CurrentCulture, AppStrings.Sync_Menu_Where, this.sync.Where), IsEnabled = false, FontSize = 11, FontWeight = FontWeight.Bold });
        items.Add(new MenuItem { Header = new TextBlock { Text = this.sync.StatusText, TextWrapping = TextWrapping.Wrap, MaxWidth = 260, FontSize = 12 }, IsEnabled = false });
        if (this.sync.NeedsRemovalConfirm)
        {
            items.Add(this.Item(AppStrings.Sync_Menu_ConfirmRemovals, "close", this.sync.ConfirmRemovals));
        }

        items.Add(this.Item(AppStrings.Sync_Menu_Now, "reopen", this.sync.SyncNow));
        items.Add(this.Item(AppStrings.Sync_Menu_Off, "close", this.AskSyncOff));
    }

    private void AskSyncOff()
    {
        Button yes = new() { Content = AppStrings.Sync_Off_Yes, Classes = { "accent" } };
        Button no = new() { Content = AppStrings.Delete_No };
        yes.Click += (_, _) =>
        {
            this.CloseOverlay();
            this.sync.TurnOff();
        };
        no.Click += (_, _) => this.CloseOverlay();
        this.ShowOverlay(
            new TextBlock { Text = AppStrings.Sync_Off_Question, TextWrapping = TextWrapping.Wrap, FontSize = 15 },
            TodoDialogButtons.ActionFirst ? [yes, no] : [no, yes]);
    }

    // First the short way, for someone who already syncs on a computer: its code fills everything in. By hand, one form:
    // the repository, its key, an optional passphrase for encrypted sheets. Connecting runs a first sync, which merges
    // what the phone has with what the repository has; nothing is kept if it fails.
    private void ShowSyncSetup(SyncInvite? invite = null)
    {
        TextBox repo = new() { PlaceholderText = "you/todomark-library", Text = this.sync.IsOn ? this.sync.Where : null };
        TextBox token = new() { PasswordChar = '•', PlaceholderText = this.sync.Secrets.Has(GitHubSyncProvider.TokenSecret) ? AppStrings.Sync_Token_Kept : "github_pat_…" };
        TextBox passphrase = new() { PasswordChar = '•', PlaceholderText = this.sync.Secrets.Has(EncryptedSyncProvider.PassphraseSecret) ? AppStrings.Sync_Token_Kept : AppStrings.Sync_Passphrase_Optional };
        TextBlock problem = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, IsVisible = false, Foreground = Brushes.IndianRed };
        Avalonia.Automation.AutomationProperties.SetName(repo, AppStrings.Sync_Repo_Name);
        Avalonia.Automation.AutomationProperties.SetName(token, AppStrings.Sync_Token_Name);
        Avalonia.Automation.AutomationProperties.SetName(passphrase, AppStrings.Sync_Passphrase_Name);

        static TextBlock Help(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8 };
        static StackPanel Part(params Control[] children)
        {
            StackPanel part = new() { Spacing = 6 };
            part.Children.AddRange(children);
            return part;
        }

        Button connect = new() { Content = AppStrings.Sync_Connect, Classes = { "accent" } };
        Button cancel = new() { Content = AppStrings.About_Close };

        TextBlock filled = new() { Text = AppStrings.Sync_Invite_Filled, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold, IsVisible = false };
        StackPanel repoNew = Part(Help(AppStrings.Sync_Repo_Help), this.OpenButton(AppStrings.Sync_Repo_Button, RepoPage));
        StackPanel tokenPart = Part(Label(AppStrings.Sync_Token_Name), Help(AppStrings.Sync_Token_Help), this.OpenButton(AppStrings.Sync_Token_Button, TokenPage), token);
        StackPanel passphrasePart = Part(Label(AppStrings.Sync_Passphrase_Name), Help(AppStrings.Sync_Passphrase_Help), passphrase);
        StackPanel form = Part(Label(AppStrings.Sync_Repo_Name), repoNew, repo, tokenPart, passphrasePart);

        Button byHand = new() { Content = AppStrings.Sync_ByHand, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        StackPanel computer = Part(
            Label(AppStrings.Sync_Computer_Title),
            new TextBlock { Text = AppStrings.Sync_Computer_Step1, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = AppStrings.Sync_Computer_Step2, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = AppStrings.Sync_Computer_Step3, TextWrapping = TextWrapping.Wrap },
            byHand);
        void ShowForm(bool shown)
        {
            computer.IsVisible = !shown;
            form.IsVisible = connect.IsVisible = shown;
        }

        ShowForm(invite != null);
        byHand.Click += (_, _) => ShowForm(true);
        StackPanel body = Part(
            new TextBlock { Text = AppStrings.Sync_Setup_Title, FontSize = 18, FontWeight = FontWeight.SemiBold },
            new TextBlock { Text = AppStrings.Sync_Setup_Intro, TextWrapping = TextWrapping.Wrap },
            filled,
            computer,
            form);

        // From the computer's code, or its link pasted where the repository goes: every box it has something for. What it
        // settles is not asked again; anything wrong brings it all back, to be corrected.
        void Fill(SyncInvite from)
        {
            repo.Text = from.Owner + "/" + from.Repository;
            token.Text = from.Token ?? token.Text;
            passphrase.Text = from.Passphrase ?? passphrase.Text;
            filled.IsVisible = true;
            repoNew.IsVisible = false;
            tokenPart.IsVisible = from.Token == null;
            passphrasePart.IsVisible = false;
        }

        repo.TextChanged += (_, _) =>
        {
            if (SyncInvite.Parse(repo.Text) is { } pasted)
            {
                Fill(pasted);
            }
        };
        if (invite != null)
        {
            Fill(invite);
        }

        cancel.Click += (_, _) => this.CloseOverlay();
        connect.Click += async (_, _) =>
        {
            void Problem(string text)
            {
                problem.Text = text;
                problem.IsVisible = true;
                tokenPart.IsVisible = passphrasePart.IsVisible = true;
            }

            // "you/todomark-library", or the repository's address pasted from the browser.
            string[] parts = (repo.Text ?? string.Empty).Trim().Replace("https://github.com/", string.Empty, StringComparison.OrdinalIgnoreCase).TrimEnd('/').Split('/');
            if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
            {
                Problem(AppStrings.Sync_Error_Repo);
                return;
            }

            if (string.IsNullOrWhiteSpace(token.Text) && !this.sync.Secrets.Has(GitHubSyncProvider.TokenSecret))
            {
                Problem(AppStrings.Sync_Error_Token);
                return;
            }

            if (!string.IsNullOrEmpty(passphrase.Text) && passphrase.Text.Length < 12)
            {
                Problem(AppStrings.Sync_Error_Passphrase);
                return;
            }

            this.sheet?.SaveNow();
            connect.IsEnabled = cancel.IsEnabled = false;
            connect.Content = AppStrings.Sync_Status_Syncing;
            problem.IsVisible = false;
            string? failed;
            try
            {
                failed = await this.sync.ConnectAsync(parts[0], parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1][..^4] : parts[1], token.Text ?? string.Empty, passphrase.Text);
            }
            catch (Exception ex)
            {
                // An async click handler that throws takes the app down: the message goes on the screen instead.
                failed = ex.Message;
            }

            if (failed is null)
            {
                this.CloseOverlay();
                this.Status(AppStrings.Sync_Connected);
                return;
            }

            connect.IsEnabled = cancel.IsEnabled = true;
            connect.Content = AppStrings.Sync_Connect;
            Problem(failed);
        };

        // As tall as it needs, up to the screen; with the keyboard up, the form scrolls and what went wrong stays in sight. The
        // scroll bar is in the card's margin, clear of the boxes.
        body.Margin = new Thickness(0, 0, 14, 0);
        DockPanel.SetDock(problem, Dock.Bottom);
        problem.Margin = new Thickness(0, 8, 0, 0);
        this.ShowOverlay(new DockPanel { Children = { problem, new ScrollViewer { Content = body, Margin = new Thickness(0, 0, -14, 0) } } }, TodoDialogButtons.ActionFirst ? [connect, cancel] : [cancel, connect]);
    }

    // The link of the computer's "Add a phone" code, opened from the camera: the setup screen, filled in. Nothing
    // connects before the person has seen the repository and said so; a link can come from anywhere.
    public void OpenSyncLink(string link)
    {
        if (SyncInvite.Parse(link) is { } invite)
        {
            // The link may be what started the app: the screen under the setup has to be there first.
            void Open() => Avalonia.Threading.Dispatcher.UIThread.Post(() => this.ShowSyncSetup(invite), Avalonia.Threading.DispatcherPriority.Background);
            if (this.IsLoaded)
            {
                Open();
            }
            else
            {
                this.Loaded += (_, _) => Open();
            }
        }
        else
        {
            this.Status(AppStrings.Sync_Invite_Bad);
        }
    }

    // A link that came before the view was there.
    public static string? PendingSyncLink { get; set; }

    private void OpenPendingSyncLink()
    {
        if (PendingSyncLink is { } link)
        {
            PendingSyncLink = null;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => this.OpenSyncLink(link));
        }
    }

    private static TextBlock Label(string text) => new() { Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 0) };

    private Button OpenButton(string text, string url)
    {
        Button button = new() { Content = text, Margin = new Thickness(0, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(url));
        return button;
    }
}
