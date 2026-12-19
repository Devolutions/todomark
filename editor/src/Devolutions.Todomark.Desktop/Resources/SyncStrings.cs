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

    public static string P => Get("P");

    public static string E => Get("E");

    public static string C => Get("C");

    public static string J => Get("J");

    public static string Error_NoLibrary => Get("Error_NoLibrary");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
