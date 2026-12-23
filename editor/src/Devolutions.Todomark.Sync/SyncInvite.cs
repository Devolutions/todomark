namespace Devolutions.Todomark.Sync;

using System;
using System.Collections.Generic;
using System.Linq;

// What a second device needs to join a library on GitHub, as one link: todomark://sync?repo=owner/name, with the
// passphrase of encrypted sheets and, when the person chose to, the key to the repository. The computer shows it as a
// QR code; the phone opens it and fills its setup screen, which the person still confirms.
public sealed record SyncInvite(string Owner, string Repository, string? Passphrase = null, string? Token = null)
{
    public const string Scheme = "todomark";

    private const string Start = Scheme + "://sync?";

    public string ToLink()
    {
        List<string> parts = ["repo=" + Uri.EscapeDataString(this.Owner + "/" + this.Repository)];
        if (!string.IsNullOrEmpty(this.Passphrase))
        {
            parts.Add("pass=" + Uri.EscapeDataString(this.Passphrase));
        }

        if (!string.IsNullOrEmpty(this.Token))
        {
            parts.Add("token=" + Uri.EscapeDataString(this.Token));
        }

        return Start + string.Join('&', parts);
    }

    public static bool IsLink(string? text) => text?.TrimStart().StartsWith(Start, StringComparison.OrdinalIgnoreCase) == true;

    // Null for anything else than such a link with a repository written owner/name.
    public static SyncInvite? Parse(string? text)
    {
        if (!IsLink(text))
        {
            return null;
        }

        Dictionary<string, string> values = new(StringComparer.Ordinal);
        foreach (string part in text!.Trim()[Start.Length..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = part.IndexOf('=');
            if (equals <= 0)
            {
                return null;
            }

            try
            {
                values[part[..equals]] = Uri.UnescapeDataString(part[(equals + 1)..]);
            }
            catch (UriFormatException)
            {
                return null;
            }
        }

        string[] repo = values.GetValueOrDefault("repo", string.Empty).Split('/');
        if (repo.Length != 2 || !repo.All(static name => name.Length > 0 && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')))
        {
            return null;
        }

        return new SyncInvite(repo[0], repo[1], Empty(values.GetValueOrDefault("pass")), Empty(values.GetValueOrDefault("token")));
    }

    private static string? Empty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
