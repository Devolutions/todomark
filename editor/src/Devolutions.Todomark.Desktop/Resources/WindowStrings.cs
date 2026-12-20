// Written by editor/scripts/Update-Strings.ps1 from WindowStrings.resx: edit the .resx files and run it again.
namespace Devolutions.Todomark.Desktop.Resources;

using System.Globalization;
using System.Resources;

public static class WindowStrings
{
    private static readonly ResourceManager Manager = new("Devolutions.Todomark.Desktop.Resources.WindowStrings", typeof(WindowStrings).Assembly);

    public static string FileType_Import => Get("FileType_Import");

    public static string FileType_Sheet => Get("FileType_Sheet");

    public static string Key_Ctrl => Get("Key_Ctrl");

    public static string Key_Shift => Get("Key_Shift");

    public static string Common_Save => Get("Common_Save");

    public static string Common_DontSave => Get("Common_DontSave");

    public static string Common_Cancel => Get("Common_Cancel");

    public static string Common_Ok => Get("Common_Ok");

    public static string Notice_Restarted_Title => Get("Notice_Restarted_Title");

    public static string Notice_Restarted_Text => Get("Notice_Restarted_Text");

    public static string Notice_QuickAdd_Title => Get("Notice_QuickAdd_Title");

    public static string Notice_QuickAdd_Taken => Get("Notice_QuickAdd_Taken");

    public static string Notice_OpenFailed_Title => Get("Notice_OpenFailed_Title");

    public static string Notice_Reminder_Title => Get("Notice_Reminder_Title");

    public static string Notice_NotFound_Title => Get("Notice_NotFound_Title");

    public static string Notice_NotFound_Text => Get("Notice_NotFound_Text");

    public static string Notice_UpdateNotInstalled_Title => Get("Notice_UpdateNotInstalled_Title");

    public static string Notice_UpdateNotInstalled_Text => Get("Notice_UpdateNotInstalled_Text");

    public static string Tray_Tip => Get("Tray_Tip");

    public static string Tray_Tip_Keys => Get("Tray_Tip_Keys");

    public static string QuickAdd_NoSheet => Get("QuickAdd_NoSheet");

    public static string QuickAdd_Conflict => Get("QuickAdd_Conflict");

    public static string Update_Unreachable => Get("Update_Unreachable");

    public static string Update_Available => Get("Update_Available");

    public static string Update_AvailableWaiting => Get("Update_AvailableWaiting");

    public static string Update_UpToDate => Get("Update_UpToDate");

    public static string Update_NotChecked => Get("Update_NotChecked");

    public static string Update_Banner => Get("Update_Banner");

    public static string Update_Restart => Get("Update_Restart");

    public static string Update_Download => Get("Update_Download");

    public static string Update_Restart_Tip => Get("Update_Restart_Tip");

    public static string Update_Downloading => Get("Update_Downloading");

    public static string Update_DownloadingPercent => Get("Update_DownloadingPercent");

    public static string Update_Installing => Get("Update_Installing");

    public static string Update_Failed => Get("Update_Failed");

    public static string Update_Failed_Unexpected => Get("Update_Failed_Unexpected");

    public static string Tab_Pinned_Status => Get("Tab_Pinned_Status");

    public static string Save_NewTitle => Get("Save_NewTitle");

    public static string Save_AsTitle => Get("Save_AsTitle");

    public static string Save_ImportedTitle => Get("Save_ImportedTitle");

    public static string Open_Title => Get("Open_Title");

    public static string Ask_Save_Text => Get("Ask_Save_Text");

    public static string Recent_None => Get("Recent_None");

    public static string Color_Theme => Get("Color_Theme");

    public static string Color_ResetAll => Get("Color_ResetAll");

    public static string Window_Restore => Get("Window_Restore");

    public static string Window_Maximize => Get("Window_Maximize");

    public static string Backup_None_Status => Get("Backup_None_Status");

    public static string Import_Done_Status => Get("Import_Done_Status");

    public static string Import_Kept_Status => Get("Import_Kept_Status");

    public static string Import_Left_Status => Get("Import_Left_Status");

    public static string Menu_File => Get("Menu_File");

    public static string Menu_Appearance => Get("Menu_Appearance");

    public static string Menu_Help => Get("Menu_Help");

    public static string Menu_NewSheet => Get("Menu_NewSheet");

    public static string Menu_OpenSheet => Get("Menu_OpenSheet");

    public static string Menu_ReopenClosed => Get("Menu_ReopenClosed");

    public static string Menu_Import => Get("Menu_Import");

    public static string Menu_SaveAs => Get("Menu_SaveAs");

    public static string Menu_ShowInFinder => Get("Menu_ShowInFinder");

    public static string Menu_ShowInFolder => Get("Menu_ShowInFolder");

    public static string Menu_CloseSheet => Get("Menu_CloseSheet");

    public static string Menu_MatchSystem => Get("Menu_MatchSystem");

    public static string Menu_Light => Get("Menu_Light");

    public static string Menu_Dark => Get("Menu_Dark");

    public static string Menu_OpenSample => Get("Menu_OpenSample");

    public static string Menu_About => Get("Menu_About");

    public static string Tab_Close => Get("Tab_Close");

    public static string Tab_CloseOthers => Get("Tab_CloseOthers");

    public static string Tab_CloseRight => Get("Tab_CloseRight");

    public static string Tab_Pin => Get("Tab_Pin");

    public static string Tab_Unpin => Get("Tab_Unpin");

    public static string Tab_CopyPath => Get("Tab_CopyPath");

    public static string Tab_AllSheets_Name => Get("Tab_AllSheets_Name");

    public static string Status_Copied => Get("Status_Copied");

    public static string Palette_Placeholder => Get("Palette_Placeholder");

    public static string Palette_Name => Get("Palette_Name");

    public static string Palette_Group_Recent => Get("Palette_Group_Recent");

    public static string Palette_Group_OpenSheets => Get("Palette_Group_OpenSheets");

    public static string Palette_Group_Commands => Get("Palette_Group_Commands");

    public static string Palette_Group_Search => Get("Palette_Group_Search");

    public static string Palette_Group_Examples => Get("Palette_Group_Examples");

    public static string Palette_Example_Open => Get("Palette_Example_Open");

    public static string Palette_Example_Due => Get("Palette_Example_Due");

    public static string Palette_Example_Tagged => Get("Palette_Example_Tagged");

    public static string Palette_Group_Views => Get("Palette_Group_Views");

    public static string Palette_Group_Sections => Get("Palette_Group_Sections");

    public static string Palette_Group_Tasks => Get("Palette_Group_Tasks");

    public static string Palette_Group_Tags => Get("Palette_Group_Tags");

    public static string Palette_Footer_Idle => Get("Palette_Footer_Idle");

    public static string Palette_Footer_Results => Get("Palette_Footer_Results");

    public static string Palette_NoMatch => Get("Palette_NoMatch");

    public static string Palette_Result_One => Get("Palette_Result_One");

    public static string Palette_Result_Other => Get("Palette_Result_Other");

    public static string Palette_FilterRow => Get("Palette_FilterRow");

    public static string Palette_FilterRow_Detail => Get("Palette_FilterRow_Detail");

    public static string Palette_View_Detail => Get("Palette_View_Detail");

    public static string Palette_ThisSheet => Get("Palette_ThisSheet");

    public static string Palette_SheetFallback => Get("Palette_SheetFallback");

    public static string Palette_NotSaved => Get("Palette_NotSaved");

    public static string Palette_Section_Open => Get("Palette_Section_Open");

    public static string Palette_Tag_One => Get("Palette_Tag_One");

    public static string Palette_Tag_Other => Get("Palette_Tag_Other");

    public static string Palette_ClearFilter => Get("Palette_ClearFilter");

    public static string Palette_NewSheet => Get("Palette_NewSheet");

    public static string Palette_FindReplace => Get("Palette_FindReplace");

    public static string Palette_MoveSection => Get("Palette_MoveSection");

    public static string Palette_MoveCompleted => Get("Palette_MoveCompleted");

    public static string Palette_HidePanel => Get("Palette_HidePanel");

    public static string Palette_ShowPanel => Get("Palette_ShowPanel");

    public static string Palette_RawOff => Get("Palette_RawOff");

    public static string Palette_RawOn => Get("Palette_RawOn");

    public static string Palette_WrapOff => Get("Palette_WrapOff");

    public static string Palette_WrapOn => Get("Palette_WrapOn");

    public static string Palette_GuideHide => Get("Palette_GuideHide");

    public static string Palette_GuideShow => Get("Palette_GuideShow");

    public static string Palette_UnpinTab => Get("Palette_UnpinTab");

    public static string Palette_PinTab => Get("Palette_PinTab");

    public static string Palette_SheetSettings => Get("Palette_SheetSettings");

    public static string Palette_CopyPath => Get("Palette_CopyPath");

    public static string Palette_ShowBackups => Get("Palette_ShowBackups");

    public static string Palette_ThemeLight => Get("Palette_ThemeLight");

    public static string Palette_ThemeDark => Get("Palette_ThemeDark");

    public static string Palette_ThemeSystem => Get("Palette_ThemeSystem");

    public static string Palette_Walkthrough => Get("Palette_Walkthrough");

    public static string Palette_Exit => Get("Palette_Exit");

    public static string Status_SectionMoved => Get("Status_SectionMoved");

    public static string Sheet_Untitled => Get("Sheet_Untitled");

    public static string Sheet_Sample => Get("Sheet_Sample");

    public static string Sheet_NotSavedAnywhere => Get("Sheet_NotSavedAnywhere");

    public static string Sheet_Unsaved_Tip => Get("Sheet_Unsaved_Tip");

    public static string Sheet_Kept_Status => Get("Sheet_Kept_Status");

    public static string Sheet_New_Status => Get("Sheet_New_Status");

    public static string Sheet_Sample_Status => Get("Sheet_Sample_Status");

    public static string Sheet_Opened_Status => Get("Sheet_Opened_Status");

    public static string Archive_Offer => Get("Archive_Offer");

    public static string Archive_Moved_One => Get("Archive_Moved_One");

    public static string Archive_Moved_Other => Get("Archive_Moved_Other");

    public static string Archive_Failed_Status => Get("Archive_Failed_Status");

    public static string Archive_Done_One => Get("Archive_Done_One");

    public static string Archive_Done_Other => Get("Archive_Done_Other");

    public static string Archive_Skipped_Status => Get("Archive_Skipped_Status");

    public static string Save_Failed_Tip => Get("Save_Failed_Tip");

    public static string Save_NotInFile_Tip => Get("Save_NotInFile_Tip");

    public static string Save_Unsaved_Tip => Get("Save_Unsaved_Tip");

    public static string Save_Saved_Tip => Get("Save_Saved_Tip");

    public static string Restore_Label => Get("Restore_Label");

    public static string Damage_Emptied_Copy => Get("Damage_Emptied_Copy");

    public static string Damage_Emptied_NoCopy => Get("Damage_Emptied_NoCopy");

    public static string Damage_Nul_Copy => Get("Damage_Nul_Copy");

    public static string Damage_Nul_NoCopy => Get("Damage_Nul_NoCopy");

    public static string Restore_Done_Status => Get("Restore_Done_Status");

    public static string Restore_Failed_Status => Get("Restore_Failed_Status");

    public static string Backup_Failed_Status => Get("Backup_Failed_Status");

    public static string Save_Retrying_Status => Get("Save_Retrying_Status");

    public static string Conflict_Reloaded_Status => Get("Conflict_Reloaded_Status");

    public static string Conflict_KeptMine_Status => Get("Conflict_KeptMine_Status");

    public static string Conflict_Merged_Status => Get("Conflict_Merged_Status");

    public static string Conflict_Text => Get("Conflict_Text");

    public static string Conflict_Damaged_Text => Get("Conflict_Damaged_Text");

    public static string Disk_Updated_One => Get("Disk_Updated_One");

    public static string Disk_Updated_Other => Get("Disk_Updated_Other");

    public static string Palette_PanelShow => Get("Palette_PanelShow");

    public static string Palette_PanelHide => Get("Palette_PanelHide");

    public static string Palette_AppSettings => Get("Palette_AppSettings");

    public static string Edit_Copy => Get("Edit_Copy");

    public static string Edit_Cut => Get("Edit_Cut");

    public static string Edit_Paste => Get("Edit_Paste");

    public static string Edit_Redo => Get("Edit_Redo");

    public static string Edit_SelectAll => Get("Edit_SelectAll");

    public static string Edit_Undo => Get("Edit_Undo");

    public static string Menu_Edit => Get("Menu_Edit");

    public static string Menu_Window => Get("Menu_Window");

    public static string Window_Zoom => Get("Window_Zoom");

    public static string Tab_Encrypt => Get("Tab_Encrypt");

    public static string Status_Encrypted => Get("Status_Encrypted");

    public static string Status_Readable => Get("Status_Readable");

    public static string Tab_NotSynced => Get("Tab_NotSynced");

    public static string Tab_MoveToSync => Get("Tab_MoveToSync");

    public static string Tab_Tip_Synced => Get("Tab_Tip_Synced");

    public static string Tab_Tip_Encrypted => Get("Tab_Tip_Encrypted");

    public static string Move_Text => Get("Move_Text");

    public static string Move_Move => Get("Move_Move");

    public static string Move_Copy => Get("Move_Copy");

    public static string Tab_SaveToSync => Get("Tab_SaveToSync");

    public static string Tab_Tip_NewSyncs => Get("Tab_Tip_NewSyncs");

    public static string Tab_Tip_NewNotSynced => Get("Tab_Tip_NewNotSynced");

    public static string Tab_Rename => Get("Tab_Rename");

    public static string Rename_Name => Get("Rename_Name");

    public static string Rename_Invalid => Get("Rename_Invalid");

    public static string Rename_Taken => Get("Rename_Taken");

    public static string Rename_Done => Get("Rename_Done");

    public static string Rename_DoneLinks => Get("Rename_DoneLinks");

    public static string Move_DoneLinks => Get("Move_DoneLinks");

    public static string Rename_DoneLinks_One => Get("Rename_DoneLinks_One");

    public static string Move_DoneLinks_One => Get("Move_DoneLinks_One");

    public static string Removals_Title => Get("Removals_Title");

    public static string Removals_Text => Get("Removals_Text");

    public static string Removals_Keep => Get("Removals_Keep");

    public static string Removals_Remove => Get("Removals_Remove");

    public static string Palette_ClosedHide => Get("Palette_ClosedHide");

    public static string Palette_ClosedShow => Get("Palette_ClosedShow");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
