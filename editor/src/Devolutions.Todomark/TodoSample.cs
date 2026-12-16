namespace Devolutions.Todomark;

using System;

// The list the app opens with before a file is chosen; it shows every marker of the format on a small team's week:
// a website to launch, the team's routine and a few errands, nothing tied to one company or product.
public static class TodoSample
{
    public static string Create(DateTime now)
    {
        string today = TodoPlanning.Today(now);
        string monday = TodoPlanning.NextWeekdayAfter(today, [1]);
        return string.Join('\n',
            "---",
            "status % testing active",
            "lanes section",
            "view Waiting = [>] | @waiting",
            "view Website = @@website -closed",
            "---",
            "# This week",
            "[ ] Reply to Sam about the venue quote ~15m @day=" + today,
            "[ ] Publish the new pricing page ~2h << ^copy @@website @day=" + today,
            "    ticket:: WEB-142",
            "[ ] Weekly team check-in @every=monday -> " + monday + " @@team",
            "[>] Domain renewal, waiting for the registrar @waiting",
            "[ ] Pick a photo for the home page @@design",
            "[-] Rewrite the FAQ @@website",
            "[-] Compare newsletter tools https://example.com/newsletter-tools",
            "    > " + today + " me: two left on the list, trying their free plans",
            string.Empty,
            "[-] Order business cards #sam",
            "[ ] Call the dentist to move the appointment",
            "[X] Book the train for the conference",
            "[%] Contact form sends a copy to the sender https://example.com/contact",
            "[?] Draft the welcome email series #assistant",
            "    [x] List the questions new customers ask",
            "    [ ] Write the first email",
            "    > " + today + " assistant: three emails drafted from the support inbox, please review",
            "[~] Print flyers for the spring fair",
            string.Empty,
            "# Later",
            "[ ] Proofread the pricing copy !! ^copy -> " + TodoPlanning.AddDays(today, 2) + " @@website",
            "[ ] Plan the summer team day <- " + TodoPlanning.AddDays(today, 10) + " ~1d",
            "[!] Move the blog to the new host @@website",
            string.Empty,
            "# Inbox",
            string.Empty);
    }
}
