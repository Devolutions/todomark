// Written by editor/scripts/Update-Strings.ps1 from SyncStrings.resx: edit the .resx files and run it again.
namespace Devolutions.Todomark.Desktop.Resources;

using System.Globalization;
using System.Resources;

public static class SyncStrings
{
    private static readonly ResourceManager Manager = new("Devolutions.Todomark.Desktop.Resources.SyncStrings", typeof(SyncStrings).Assembly);

    public static string Page_Sync => Get("Page_Sync");

    public static string Scope => Get("Scope");

    public static string Provider_GitHub => Get("Provider_GitHub");

    public static string Provider_Folder => Get("Provider_Folder");

    public static string Library_Name => Get("Library_Name");

    public static string Browse => Get("Browse");

    public static string OpenFolder => Get("OpenFolder");

    public static string Repo_Name => Get("Repo_Name");

    public static string Token_Name => Get("Token_Name");

    public static string Token_Kept => Get("Token_Kept");

    public static string Folder_Name => Get("Folder_Name");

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

    public static string Chip_Name => Get("Chip_Name");

    public static string Error_SameFolder => Get("Error_SameFolder");

    public static string Error_NoRepo => Get("Error_NoRepo");

    public static string Error_NoToken => Get("Error_NoToken");

    public static string Error_NoFolder => Get("Error_NoFolder");

    public static string Error_Offline => Get("Error_Offline");

    public static string Result_Done => Get("Result_Done");

    public static string Encrypt_Name => Get("Encrypt_Name");

    public static string Passphrase_Name => Get("Passphrase_Name");

    public static string Passphrase_Desc => Get("Passphrase_Desc");

    public static string Passphrase_Kept => Get("Passphrase_Kept");

    public static string Error_NoPassphrase => Get("Error_NoPassphrase");

    public static string Note_Move => Get("Note_Move");

    public static string Status_NeedPassphrase => Get("Status_NeedPassphrase");

    public static string Status_History => Get("Status_History");

    public static string Error_NoLibrary => Get("Error_NoLibrary");

    public static string SignIn_Cancel => Get("SignIn_Cancel");

    public static string Guide_Found => Get("Guide_Found");

    public static string Guide_Private => Get("Guide_Private");

    public static string Guide_Marked => Get("Guide_Marked");

    public static string Guide_Marked_Desc => Get("Guide_Marked_Desc");

    public static string Guide_SecondDevice => Get("Guide_SecondDevice");

    public static string Guide_RepoButton => Get("Guide_RepoButton");

    public static string Guide_TokenButton => Get("Guide_TokenButton");

    public static string Services_Intro => Get("Services_Intro");

    public static string Services_GitHub => Get("Services_GitHub");

    public static string Services_Folder => Get("Services_Folder");

    public static string Services_Later => Get("Services_Later");

    public static string Services_SetUp => Get("Services_SetUp");

    public static string Setup_GitHub_Title => Get("Setup_GitHub_Title");

    public static string Setup_Folder_Title => Get("Setup_Folder_Title");

    public static string Setup_Step => Get("Setup_Step");

    public static string Setup_Back => Get("Setup_Back");

    public static string Setup_Next => Get("Setup_Next");

    public static string Setup_Repo_Title => Get("Setup_Repo_Title");

    public static string Setup_Repo_Help => Get("Setup_Repo_Help");

    public static string Setup_Token_Title => Get("Setup_Token_Title");

    public static string Setup_Token_Help => Get("Setup_Token_Help");

    public static string Setup_Token_Kept => Get("Setup_Token_Kept");

    public static string Setup_Shared_Title => Get("Setup_Shared_Title");

    public static string Setup_Shared_Help => Get("Setup_Shared_Help");

    public static string Setup_Local_Title => Get("Setup_Local_Title");

    public static string Setup_Local_Help => Get("Setup_Local_Help");

    public static string Setup_Every_Desc => Get("Setup_Every_Desc");

    public static string Error_NoLibraryChosen => Get("Error_NoLibraryChosen");

    public static string Connected_GitHub => Get("Connected_GitHub");

    public static string Connected_Shared => Get("Connected_Shared");

    public static string Connected_Folder => Get("Connected_Folder");

    public static string Connected_Folder_Desc => Get("Connected_Folder_Desc");

    public static string Connected_Change => Get("Connected_Change");

    public static string Connected_Encrypt_Desc => Get("Connected_Encrypt_Desc");

    public static string Connected_Encrypt_All => Get("Connected_Encrypt_All");

    public static string Connected_Encrypt_Marked => Get("Connected_Encrypt_Marked");

    public static string Connected_Service => Get("Connected_Service");

    public static string Where_GitHub => Get("Where_GitHub");

    public static string Where_Folder => Get("Where_Folder");

    public static string Connected_NewSheets => Get("Connected_NewSheets");

    public static string Connected_NewSheets_Desc => Get("Connected_NewSheets_Desc");

    public static string Phone_Button => Get("Phone_Button");

    public static string Phone_Title => Get("Phone_Title");

    public static string Phone_Heading => Get("Phone_Heading");

    public static string Phone_Intro => Get("Phone_Intro");

    public static string Phone_WithoutKey => Get("Phone_WithoutKey");

    public static string Phone_WithKey => Get("Phone_WithKey");

    public static string Phone_Warning => Get("Phone_Warning");

    public static string Phone_Hidden => Get("Phone_Hidden");

    public static string Phone_Show => Get("Phone_Show");

    public static string Phone_Close => Get("Phone_Close");

    public static string Phone_Code => Get("Phone_Code");

    public static string Tip_Last => Get("Tip_Last");

    public static string Tip_Sheets => Get("Tip_Sheets");

    public static string Tip_NoSheets => Get("Tip_NoSheets");

    public static string Tip_Folder => Get("Tip_Folder");

    public static string Tip_With => Get("Tip_With");

    public static string Tip_ClickSync => Get("Tip_ClickSync");

    public static string Tip_ClickAttention => Get("Tip_ClickAttention");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
