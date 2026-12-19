// Written by editor/scripts/Update-Strings.ps1 from AppStrings.resx: edit the .resx files and run it again.
namespace Devolutions.Todomark.Mobile.Resources;

using System.Globalization;
using System.Resources;

public static class AppStrings
{
    private static readonly ResourceManager Manager = new("Devolutions.Todomark.Mobile.Resources.AppStrings", typeof(AppStrings).Assembly);

    public static string Menu_Tip => Get("Menu_Tip");

    public static string Menu_Sheets => Get("Menu_Sheets");

    public static string Menu_NewSheet => Get("Menu_NewSheet");

    public static string Menu_OpenFile => Get("Menu_OpenFile");

    public static string Menu_SaveCopy => Get("Menu_SaveCopy");

    public static string Menu_Import => Get("Menu_Import");

    public static string Menu_CloseFile => Get("Menu_CloseFile");

    public static string Menu_DeleteSheet => Get("Menu_DeleteSheet");

    public static string Menu_Theme => Get("Menu_Theme");

    public static string Menu_About => Get("Menu_About");

    public static string Sheet_Default => Get("Sheet_Default");

    public static string Sheet_NewName => Get("Sheet_NewName");

    public static string Sheet_File_Tip => Get("Sheet_File_Tip");

    public static string Status_Opened => Get("Status_Opened");

    public static string Status_OpenFailed => Get("Status_OpenFailed");

    public static string Status_SaveFailed => Get("Status_SaveFailed");

    public static string Status_ReadOnly => Get("Status_ReadOnly");

    public static string Status_Copied => Get("Status_Copied");

    public static string Status_Imported => Get("Status_Imported");

    public static string Status_ImportUnknown => Get("Status_ImportUnknown");

    public static string Status_Deleted => Get("Status_Deleted");

    public static string Status_ChangedOutside => Get("Status_ChangedOutside");

    public static string Delete_Question => Get("Delete_Question");

    public static string Delete_Yes => Get("Delete_Yes");

    public static string Delete_No => Get("Delete_No");

    public static string Picker_Open_Title => Get("Picker_Open_Title");

    public static string Picker_Import_Title => Get("Picker_Import_Title");

    public static string Picker_Save_Title => Get("Picker_Save_Title");

    public static string Picker_Filter => Get("Picker_Filter");

    public static string About_Text => Get("About_Text");

    public static string About_Note => Get("About_Note");

    public static string About_Close => Get("About_Close");

    public static string Search_Tip => Get("Search_Tip");

    public static string Search_Placeholder => Get("Search_Placeholder");

    public static string Search_Close => Get("Search_Close");

    public static string Status_NotASheet => Get("Status_NotASheet");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
