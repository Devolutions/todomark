// Written by editor/scripts/Update-Strings.ps1 from DialogStrings.resx: edit the .resx files and run it again.
namespace Devolutions.Todomark.Desktop.Resources;

using System.Globalization;
using System.Resources;

public static class DialogStrings
{
    private static readonly ResourceManager Manager = new("Devolutions.Todomark.Desktop.Resources.DialogStrings", typeof(DialogStrings).Assembly);

    public static string Import_Title => Get("Import_Title");

    public static string Import_Subtitle => Get("Import_Subtitle");

    public static string Import_Format_Eyebrow => Get("Import_Format_Eyebrow");

    public static string Import_Format_Name => Get("Import_Format_Name");

    public static string Import_File_Eyebrow => Get("Import_File_Eyebrow");

    public static string Import_Drop => Get("Import_Drop");

    public static string Import_Drop_Formats => Get("Import_Drop_Formats");

    public static string Import_Choose => Get("Import_Choose");

    public static string Import_ChooseAnother => Get("Import_ChooseAnother");

    public static string Import_Footer_Note => Get("Import_Footer_Note");

    public static string Import_Button => Get("Import_Button");

    public static string Import_Cancel => Get("Import_Cancel");

    public static string Import_Format_Auto => Get("Import_Format_Auto");

    public static string Import_Format_Auto_Hint => Get("Import_Format_Auto_Hint");

    public static string Import_Format_Logseq_Hint => Get("Import_Format_Logseq_Hint");

    public static string Import_Format_CsvExport_Hint => Get("Import_Format_CsvExport_Hint");

    public static string Import_Format_CsvBackup_Hint => Get("Import_Format_CsvBackup_Hint");

    public static string Import_Format_Trello_Hint => Get("Import_Format_Trello_Hint");

    public static string Import_Format_ICal => Get("Import_Format_ICal");

    public static string Import_Format_Plain => Get("Import_Format_Plain");

    public static string Import_Format_Plain_Hint => Get("Import_Format_Plain_Hint");

    public static string Import_Picker_Title => Get("Import_Picker_Title");

    public static string Import_Picker_Filter => Get("Import_Picker_Filter");

    public static string Import_ReadError => Get("Import_ReadError");

    public static string Import_NotRecognised => Get("Import_NotRecognised");

    public static string Import_Detected => Get("Import_Detected");

    public static string Import_Tasks_One => Get("Import_Tasks_One");

    public static string Import_Tasks_Other => Get("Import_Tasks_Other");

    public static string Import_Exact_One => Get("Import_Exact_One");

    public static string Import_Exact_Other => Get("Import_Exact_Other");

    public static string Import_Kept => Get("Import_Kept");

    public static string Import_Lost => Get("Import_Lost");

    public static string About_Title => Get("About_Title");

    public static string About_Tagline => Get("About_Tagline");

    public static string About_Version => Get("About_Version");

    public static string About_Version_Name => Get("About_Version_Name");

    public static string About_Unknown => Get("About_Unknown");

    public static string About_Fact_Format => Get("About_Fact_Format");

    public static string About_Fact_Runtime => Get("About_Fact_Runtime");

    public static string About_Fact_System => Get("About_Fact_System");

    public static string About_Project_Tip => Get("About_Project_Tip");

    public static string About_CheckForUpdates => Get("About_CheckForUpdates");

    public static string About_Checking => Get("About_Checking");

    public static string About_Copy => Get("About_Copy");

    public static string About_Copy_Tip => Get("About_Copy_Tip");

    public static string About_Copied => Get("About_Copied");

    public static string About_Close => Get("About_Close");

    public static string QuickAdd_Title => Get("QuickAdd_Title");

    public static string QuickAdd_Placeholder => Get("QuickAdd_Placeholder");

    public static string QuickAdd_Section_Name => Get("QuickAdd_Section_Name");

    public static string QuickAdd_Section_Tip => Get("QuickAdd_Section_Tip");

    public static string QuickAdd_TopOfSheet => Get("QuickAdd_TopOfSheet");

    public static string QuickAdd_Inbox => Get("QuickAdd_Inbox");

    public static string QuickAdd_NewSection => Get("QuickAdd_NewSection");

    public static string QuickAdd_Keys => Get("QuickAdd_Keys");

    public static string QuickAdd_Target => Get("QuickAdd_Target");

    public static string QuickAdd_Added => Get("QuickAdd_Added");

    public static string Tray_Tip => Get("Tray_Tip");

    public static string Update_Error_CannotUpdateItself => Get("Update_Error_CannotUpdateItself");

    public static string Update_Error_NoChecksum => Get("Update_Error_NoChecksum");

    public static string Update_Error_ChecksumMismatch => Get("Update_Error_ChecksumMismatch");

    public static string Update_Error_NoExe => Get("Update_Error_NoExe");

    public static string Update_Error_DownloadFailed => Get("Update_Error_DownloadFailed");

    public static string Update_Error_InstallerNotStarted => Get("Update_Error_InstallerNotStarted");

    public static string Update_Error_ReplaceFailed => Get("Update_Error_ReplaceFailed");

    public static string Update_Error_NotSigned => Get("Update_Error_NotSigned");

    public static string Update_Error_TooLarge => Get("Update_Error_TooLarge");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
