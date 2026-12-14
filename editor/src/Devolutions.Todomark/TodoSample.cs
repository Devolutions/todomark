namespace Devolutions.Todomark;

using System;

// The list the app opens with before a file is chosen; it shows every marker of the format.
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
            "view Ops = @@ops -closed",
            "---",
            "# NEXT",
            "[ ] Reply to Marc about the shared settings API ~15m @day=" + today,
            "[ ] Patch SQL01 ~2h << ^backup @@ops @day=" + today,
            "    ticket:: RDMW-1234",
            "[ ] Weekly patch review @every=monday -> " + monday + " @@ops",
            "[>] Lab licence renewal, waiting for the vendor @waiting",
            "[ ] IP list entry type revamp @@entry-types",
            "[-] Rack entry type revamp @@entry-types",
            "[-] IP list @connection https://forum.devolutions.net/topics/51648/custom-entry",
            "    > " + today + " me: waiting for feedback on the forum topic",
            string.Empty,
            "[-] RefreshSharedSettings API for DVLS and Hub #marc",
            "[ ] Open VPN if unable to ping (VPNMode.PowerShell)",
            "[X] Local stats for opened sessions",
            "[%] ImportFromChromiumLocal https://forum.devolutions.net/topics/52308",
            "[?] User specific setting as template to reuse it and could be applied to a folder #claude",
            "    [x] Find where user specific settings are stored",
            "    [ ] Draft the template model",
            "    > " + today + " claude: settings live in the user settings vault; model drafted, please review",
            string.Empty,
            "# LATER",
            "[ ] Check why the nightly backup failed !! ^backup -> " + TodoPlanning.AddDays(today, 2) + " @@ops",
            "[ ] Plan the 2027.1 bug bash <- " + TodoPlanning.AddDays(today, 10) + " ~1d",
            "[!] Upgrade the lab DVLS @@ops",
            string.Empty,
            "# Inbox",
            string.Empty);
    }
}
