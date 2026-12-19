// Written by editor/scripts/Update-Strings.ps1 from SyncStrings.resx: edit the .resx files and run it again.
namespace Devolutions.Todomark.Desktop.Resources;

using System.Globalization;
using System.Resources;

public static class SyncStrings
{
    private static readonly ResourceManager Manager = new("Devolutions.Todomark.Desktop.Resources.SyncStrings", typeof(SyncStrings).Assembly);

    public static string Page_Sync => Get("Page_Sync");

    public static string Scope => Get("Scope");

    public static string Provider_Name => Get("Provider_Name");

    public static string Provider_Desc => Get("Provider_Desc");

    public static string Provider_Off => Get("Provider_Off");

    public static string Provider_GitHub => Get("Provider_GitHub");

    public static string Provider_Folder => Get("Provider_Folder");

    public static string Library_Name => Get("Library_Name");

    public static string Library_Desc => Get("Library_Desc");

    public static string Browse => Get("Browse");

    public static string OpenFolder => Get("OpenFolder");

    public static string Repo_Name => Get("Repo_Name");

    public static string Repo_Desc => Get("Repo_Desc");

    public static string Token_Name => Get("Token_Name");

    public static string Token_Desc => Get("Token_Desc");

    public static string Token_Create => Get("Token_Create");

    public static string Token_Kept => Get("Token_Kept");

    public static string Folder_Name => Get("Folder_Name");

    public static string Folder_Desc => Get("Folder_Desc");

    public static string Device_Name => Get("Device_Name");

    public static string Device_Desc => Get("Device_Desc");

    public static string Connect => Get("Connect");

    public static string SyncNow => Get("SyncNow");

    public static string TurnOff => Get("TurnOff");

    public static string Status_Off => Get("Status_Off");

    public static string Status_Syncing => Get("Status_Syncing");

    public static string Status_UpToDate => Get("Status_UpToDate");

    public static string Status_Never => Get("Status_Never");

    public static string Status_Offline => Get("Status_Offline");

    public static string Status_Paused => Get("Status_Paused");

    public static string Status_Error => Get("Status_Error");

    public static string Status_Conflicts => Get("Status_Conflicts");

    public static string Chip_UpToDate => Get("Chip_UpToDate");

    public static string Chip_Syncing => Get("Chip_Syncing");

    public static string Chip_Offline => Get("Chip_Offline");

    public static string Chip_Paused => Get("Chip_Paused");

    public static string Chip_Error => Get("Chip_Error");

    public static string Chip_Tip => Get("Chip_Tip");

    public static string Chip_Name => Get("Chip_Name");

    public static string Error_SameFolder => Get("Error_SameFolder");

    public static string Error_NoRepo => Get("Error_NoRepo");

    public static string Error_NoToken => Get("Error_NoToken");

    public static string Error_NoFolder => Get("Error_NoFolder");

    public static string Error_Offline => Get("Error_Offline");

    public static string Result_Done => Get("Result_Done");

    public static string Encrypt_Name => Get("Encrypt_Name");

    public static string Encrypt_Desc => Get("Encrypt_Desc");

    public static string Passphrase_Name => Get("Passphrase_Name");

    public static string Passphrase_Desc => Get("Passphrase_Desc");

    public static string Passphrase_Kept => Get("Passphrase_Kept");

    public static string Error_NoPassphrase => Get("Error_NoPassphrase");

    public static string Note_Move => Get("Note_Move");

    public static string Status_NeedPassphrase => Get("Status_NeedPassphrase");

    public static string Status_History => Get("Status_History");

    public static string Error_NoLibrary => Get("Error_NoLibrary");

    public static string Guide_Where => Get("Guide_Where");

    public static string Guide_GitHub_Pick => Get("Guide_GitHub_Pick");

    public static string Guide_Folder_Pick => Get("Guide_Folder_Pick");

    public static string Guide_Off_Pick => Get("Guide_Off_Pick");

    public static string Guide_NoAccount => Get("Guide_NoAccount");

    public static string Guide_Connect => Get("Guide_Connect");

    public static string SignIn_Button => Get("SignIn_Button");

    public static string SignIn_WrongAccount => Get("SignIn_WrongAccount");

    public static string SignIn_Scope => Get("SignIn_Scope");

    public static string SignIn_TypeCode => Get("SignIn_TypeCode");

    public static string SignIn_CopyAndOpen => Get("SignIn_CopyAndOpen");

    public static string SignIn_Cancel => Get("SignIn_Cancel");

    public static string SignIn_Waiting => Get("SignIn_Waiting");

    public static string SignIn_Created => Get("SignIn_Created");

    public static string SignIn_Found => Get("SignIn_Found");

    public static string Guide_UseToken => Get("Guide_UseToken");

    public static string Guide_Found => Get("Guide_Found");

    public static string Guide_Private => Get("Guide_Private");

    public static string Guide_Marked => Get("Guide_Marked");

    public static string Guide_Marked_Desc => Get("Guide_Marked_Desc");

    public static string Guide_More => Get("Guide_More");

    public static string Guide_Done => Get("Guide_Done");

    public static string Guide_Done_GitHub => Get("Guide_Done_GitHub");

    public static string Guide_Done_Folder => Get("Guide_Done_Folder");

    public static string Guide_SecondDevice => Get("Guide_SecondDevice");

    public static string Strength_Short => Get("Strength_Short");

    public static string Strength_Fair => Get("Strength_Fair");

    public static string Strength_Good => Get("Strength_Good");

    public static string Guide_RepoStep => Get("Guide_RepoStep");

    public static string Guide_RepoHelp => Get("Guide_RepoHelp");

    public static string Guide_RepoButton => Get("Guide_RepoButton");

    public static string Guide_TokenStep => Get("Guide_TokenStep");

    public static string Guide_TokenHelp => Get("Guide_TokenHelp");

    public static string Guide_TokenButton => Get("Guide_TokenButton");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
