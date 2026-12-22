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

    public static string Menu_RenameSheet => Get("Menu_RenameSheet");

    public static string Name_Label => Get("Name_Label");

    public static string Name_Create => Get("Name_Create");

    public static string Name_Rename => Get("Name_Rename");

    public static string Name_Cancel => Get("Name_Cancel");

    public static string Name_Invalid => Get("Name_Invalid");

    public static string Name_Taken => Get("Name_Taken");

    public static string Status_Renamed => Get("Status_Renamed");

    public static string Menu_Theme => Get("Menu_Theme");

    public static string Menu_About => Get("Menu_About");

    public static string Sheet_Default => Get("Sheet_Default");

    public static string Sheet_FirstSection => Get("Sheet_FirstSection");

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

    public static string Status_DeleteFailed => Get("Status_DeleteFailed");

    public static string Status_SheetChanged => Get("Status_SheetChanged");

    public static string Status_Unsaved => Get("Status_Unsaved");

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

    public static string Sync_Menu_Setup => Get("Sync_Menu_Setup");

    public static string Sync_Menu_Where => Get("Sync_Menu_Where");

    public static string Sync_Menu_Now => Get("Sync_Menu_Now");

    public static string Sync_Menu_Off => Get("Sync_Menu_Off");

    public static string Sync_Menu_ConfirmRemovals => Get("Sync_Menu_ConfirmRemovals");

    public static string Sync_Off_Question => Get("Sync_Off_Question");

    public static string Sync_Off_Yes => Get("Sync_Off_Yes");

    public static string Sync_Setup_Title => Get("Sync_Setup_Title");

    public static string Sync_Setup_Intro => Get("Sync_Setup_Intro");

    public static string Sync_Repo_Name => Get("Sync_Repo_Name");

    public static string Sync_Repo_Help => Get("Sync_Repo_Help");

    public static string Sync_Repo_Button => Get("Sync_Repo_Button");

    public static string Sync_Token_Name => Get("Sync_Token_Name");

    public static string Sync_Token_Help => Get("Sync_Token_Help");

    public static string Sync_Token_Button => Get("Sync_Token_Button");

    public static string Sync_Token_Kept => Get("Sync_Token_Kept");

    public static string Sync_Passphrase_Name => Get("Sync_Passphrase_Name");

    public static string Sync_Passphrase_Help => Get("Sync_Passphrase_Help");

    public static string Sync_Passphrase_Optional => Get("Sync_Passphrase_Optional");

    public static string Sync_Connect => Get("Sync_Connect");

    public static string Sync_Connected => Get("Sync_Connected");

    public static string Sync_Error_Repo => Get("Sync_Error_Repo");

    public static string Sync_Error_Token => Get("Sync_Error_Token");

    public static string Sync_Error_Passphrase => Get("Sync_Error_Passphrase");

    public static string Sync_Error_Offline => Get("Sync_Error_Offline");

    public static string Sync_Status_Off => Get("Sync_Status_Off");

    public static string Sync_Status_Syncing => Get("Sync_Status_Syncing");

    public static string Sync_Status_UpToDate => Get("Sync_Status_UpToDate");

    public static string Sync_Status_Offline => Get("Sync_Status_Offline");

    public static string Sync_Status_Paused => Get("Sync_Status_Paused");

    public static string Sync_Status_Error => Get("Sync_Status_Error");

    public static string Sync_Status_Conflicts => Get("Sync_Status_Conflicts");

    public static string Sync_Status_NeedPassphrase => Get("Sync_Status_NeedPassphrase");

    public static string Tab_Home => Get("Tab_Home");

    public static string Tab_Search => Get("Tab_Search");

    public static string Home_Left => Get("Home_Left");

    public static string Home_DoneCount => Get("Home_DoneCount");

    public static string Home_Expand => Get("Home_Expand");

    public static string Home_Collapse => Get("Home_Collapse");

    public static string Home_Today => Get("Home_Today");

    public static string Home_Target => Get("Home_Target");

    public static string Home_Target_Pick => Get("Home_Target_Pick");

    public static string Home_Target_Default => Get("Home_Target_Default");

    public static string Home_Target_Here => Get("Home_Target_Here");

    public static string Capture_Placeholder => Get("Capture_Placeholder");

    public static string Capture_PhotoPlaceholder => Get("Capture_PhotoPlaceholder");

    public static string Capture_Photo => Get("Capture_Photo");

    public static string Capture_PhotoTaken => Get("Capture_PhotoTaken");

    public static string Capture_Add => Get("Capture_Add");

    public static string Capture_PhotoFailed => Get("Capture_PhotoFailed");

    public static string Toast_Added => Get("Toast_Added");

    public static string SearchAll_Placeholder => Get("SearchAll_Placeholder");

    public static string SearchAll_Hint => Get("SearchAll_Hint");

    public static string Tab_List => Get("Tab_List");

    public static string Tab_List2 => Get("Tab_List2");

    public static string Notes_Done => Get("Notes_Done");

    public static string Keys_Left => Get("Keys_Left");

    public static string Keys_Right => Get("Keys_Right");

    public static string Keys_LineEnd => Get("Keys_LineEnd");

    public static string Tab_Board => Get("Tab_Board");

    public static string More_Tip => Get("More_Tip");

    public static string Section_All => Get("Section_All");

    public static string Section_Count => Get("Section_Count");

    public static string Section_Tasks => Get("Section_Tasks");

    public static string Section_Add => Get("Section_Add");

    public static string Swipe_Done => Get("Swipe_Done");

    public static string Swipe_Tomorrow => Get("Swipe_Tomorrow");

    public static string Toast_Done => Get("Toast_Done");

    public static string Toast_Reopened => Get("Toast_Reopened");

    public static string Toast_Snoozed => Get("Toast_Snoozed");

    public static string Toast_Deleted => Get("Toast_Deleted");

    public static string Toast_Moved => Get("Toast_Moved");

    public static string Toast_Undo => Get("Toast_Undo");

    public static string New_Placeholder => Get("New_Placeholder");

    public static string Acc_Date => Get("Acc_Date");

    public static string Acc_Priority => Get("Acc_Priority");

    public static string Acc_Tag => Get("Acc_Tag");

    public static string Acc_Section => Get("Acc_Section");

    public static string Acc_Note => Get("Acc_Note");

    public static string Acc_Done => Get("Acc_Done");

    public static string Details_Due => Get("Details_Due");

    public static string Details_Priority => Get("Details_Priority");

    public static string Details_Estimate => Get("Details_Estimate");

    public static string Details_Tags => Get("Details_Tags");

    public static string Details_Section => Get("Details_Section");

    public static string Details_Notes => Get("Details_Notes");

    public static string Details_AddNote => Get("Details_AddNote");

    public static string Details_None => Get("Details_None");

    public static string Details_Delete => Get("Details_Delete");

    public static string Details_AsText => Get("Details_AsText");

    public static string Date_Today => Get("Date_Today");

    public static string Date_Tomorrow => Get("Date_Tomorrow");

    public static string Date_NextWeek => Get("Date_NextWeek");

    public static string Date_Clear => Get("Date_Clear");

    public static string Date_Overdue => Get("Date_Overdue");

    public static string Priority_Low => Get("Priority_Low");

    public static string Priority_Medium => Get("Priority_Medium");

    public static string Priority_High => Get("Priority_High");

    public static string Filter_Title => Get("Filter_Title");

    public static string Filter_All => Get("Filter_All");

    public static string Filter_Today => Get("Filter_Today");

    public static string Filter_Important => Get("Filter_Important");

    public static string Filter_Planned => Get("Filter_Planned");

    public static string Title_More => Get("Title_More");

    public static string Title_Calendar => Get("Title_Calendar");

    public static string Title_PlainText => Get("Title_PlainText");

    public static string Title_BackToList => Get("Title_BackToList");

    public static string Sheets_Add => Get("Sheets_Add");

    public static string Sheets_Sync => Get("Sheets_Sync");

    public static string Sheets_More => Get("Sheets_More");

    public static string Empty_Section => Get("Empty_Section");

    public static string Empty_Filter => Get("Empty_Filter");

    public static string Notes_Properties => Get("Notes_Properties");

    public static string Notes_Task => Get("Notes_Task");

    public static string Notes_Heading => Get("Notes_Heading");

    public static string Notes_Indent => Get("Notes_Indent");

    public static string Notes_Outdent => Get("Notes_Outdent");

    public static string Notes_MakeTask => Get("Notes_MakeTask");

    public static string Notes_MakeHeading => Get("Notes_MakeHeading");

    public static string Notes_Color => Get("Notes_Color");

    public static string Notes_AllDetails => Get("Notes_AllDetails");

    public static string Notes_Cut => Get("Notes_Cut");

    public static string Notes_Copy => Get("Notes_Copy");

    public static string Notes_Paste => Get("Notes_Paste");

    public static string Notes_SelectAll => Get("Notes_SelectAll");

    public static string Date_Pick => Get("Date_Pick");

    public static string Notes_Under => Get("Notes_Under");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
