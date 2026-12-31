// Written by editor/scripts/Update-Strings.ps1 from WorkspaceStrings.resx: edit the .resx files and run it again.
namespace Devolutions.Todomark.Views.Resources;

using System.Globalization;
using System.Resources;

public static class WorkspaceStrings
{
    private static readonly ResourceManager Manager = new("Devolutions.Todomark.Views.Resources.WorkspaceStrings", typeof(WorkspaceStrings).Assembly);

    public static string Nav_Views => Get("Nav_Views");

    public static string Nav_Unpin => Get("Nav_Unpin");

    public static string Nav_PinSearch_Tip => Get("Nav_PinSearch_Tip");

    public static string Nav_PinSearch_Name => Get("Nav_PinSearch_Name");

    public static string Sections_Name => Get("Sections_Name");

    public static string View_Close_Tip => Get("View_Close_Tip");

    public static string View_Close_Name => Get("View_Close_Name");

    public static string QuickAdd_Name => Get("QuickAdd_Name");

    public static string Toolbar_Views_Tip => Get("Toolbar_Views_Tip");

    public static string Toolbar_Views_Name => Get("Toolbar_Views_Name");

    public static string Toolbar_Settings_Name => Get("Toolbar_Settings_Name");

    public static string Toolbar_Raw_Tip => Get("Toolbar_Raw_Tip");

    public static string Toolbar_Raw_ListOnly => Get("Toolbar_Raw_ListOnly");

    public static string Toolbar_Raw_Name => Get("Toolbar_Raw_Name");

    public static string Toolbar_Guide_Tip => Get("Toolbar_Guide_Tip");

    public static string Toolbar_Guide_Name => Get("Toolbar_Guide_Name");

    public static string AllSheets_Label => Get("AllSheets_Label");

    public static string AllSheets_Tip => Get("AllSheets_Tip");

    public static string Editor_Watermark => Get("Editor_Watermark");

    public static string Editor_Watermark_Phone => Get("Editor_Watermark_Phone");

    public static string Row_Box_Tip => Get("Row_Box_Tip");

    public static string Row_Box_Name => Get("Row_Box_Name");

    public static string Row_Edit_Name => Get("Row_Edit_Name");

    public static string Row_EditBox_Name => Get("Row_EditBox_Name");

    public static string Row_ShowInList => Get("Row_ShowInList");

    public static string Row_AddToday_Label => Get("Row_AddToday_Label");

    public static string Row_AddToday_Name => Get("Row_AddToday_Name");

    public static string Badge_Help => Get("Badge_Help");

    public static string Badge_Tip => Get("Badge_Tip");

    public static string Card_Tip => Get("Card_Tip");

    public static string Card_Edit_Tip => Get("Card_Edit_Tip");

    public static string Card_Progress_Tip => Get("Card_Progress_Tip");

    public static string Column_ShowAll_Tip => Get("Column_ShowAll_Tip");

    public static string Column_AddCard => Get("Column_AddCard");

    public static string Column_AddCard_Tip => Get("Column_AddCard_Tip");

    public static string Column_AddCard_Placeholder => Get("Column_AddCard_Placeholder");

    public static string Column_AddCard_PlaceholderTouch => Get("Column_AddCard_PlaceholderTouch");

    public static string Board_Sections_All => Get("Board_Sections_All");

    public static string Board_Sections_Some => Get("Board_Sections_Some");

    public static string Board_Sections_Tip => Get("Board_Sections_Tip");

    public static string Board_Sections_New => Get("Board_Sections_New");

    public static string Board_Sections_NewPlaceholder => Get("Board_Sections_NewPlaceholder");

    public static string Board_Section_Added => Get("Board_Section_Added");

    public static string Board_Section_Exists => Get("Board_Section_Exists");

    public static string StatusBar_Open_Tip => Get("StatusBar_Open_Tip");

    public static string StatusBar_Progress_Tip => Get("StatusBar_Progress_Tip");

    public static string StatusBar_Doing_Tip => Get("StatusBar_Doing_Tip");

    public static string StatusBar_Overdue_Tip => Get("StatusBar_Overdue_Tip");

    public static string StatusBar_TodayLoad_Tip => Get("StatusBar_TodayLoad_Tip");

    public static string StatusBar_Undo => Get("StatusBar_Undo");

    public static string StatusBar_Selection_Tip => Get("StatusBar_Selection_Tip");

    public static string StatusBar_Wrap_Tip => Get("StatusBar_Wrap_Tip");

    public static string StatusBar_Wrap_Off => Get("StatusBar_Wrap_Off");

    public static string StatusBar_Shortcuts => Get("StatusBar_Shortcuts");

    public static string StatusBar_Shortcuts_Tip => Get("StatusBar_Shortcuts_Tip");

    public static string StatusBar_Shortcuts_Name => Get("StatusBar_Shortcuts_Name");

    public static string Guide_Title => Get("Guide_Title");

    public static string Guide_Close_Name => Get("Guide_Close_Name");

    public static string Guide_Close_Tip => Get("Guide_Close_Tip");

    public static string Guide_Intro => Get("Guide_Intro");

    public static string Guide_Writing => Get("Guide_Writing");

    public static string Guide_Example => Get("Guide_Example");

    public static string Guide_Dates => Get("Guide_Dates");

    public static string Guide_Settings_Title => Get("Guide_Settings_Title");

    public static string Guide_Settings_Text => Get("Guide_Settings_Text");

    public static string Syntax_Boxes => Get("Syntax_Boxes");

    public static string Syntax_Due => Get("Syntax_Due");

    public static string Syntax_Start => Get("Syntax_Start");

    public static string Syntax_Priority => Get("Syntax_Priority");

    public static string Syntax_Estimate => Get("Syntax_Estimate");

    public static string Syntax_Category => Get("Syntax_Category");

    public static string Syntax_Person => Get("Syntax_Person");

    public static string Syntax_Tag => Get("Syntax_Tag");

    public static string Syntax_Every => Get("Syntax_Every");

    public static string Syntax_Remind => Get("Syntax_Remind");

    public static string Syntax_Id => Get("Syntax_Id");

    public static string Syntax_Link => Get("Syntax_Link");

    public static string Syntax_Property => Get("Syntax_Property");

    public static string Syntax_Section => Get("Syntax_Section");

    public static string Shortcut_Search_Keys => Get("Shortcut_Search_Keys");

    public static string Shortcut_Search => Get("Shortcut_Search");

    public static string Shortcut_NewTask_Keys => Get("Shortcut_NewTask_Keys");

    public static string Shortcut_NewTask => Get("Shortcut_NewTask");

    public static string Shortcut_SplitLine_Keys => Get("Shortcut_SplitLine_Keys");

    public static string Shortcut_SplitLine => Get("Shortcut_SplitLine");

    public static string Shortcut_ToggleDone_Keys => Get("Shortcut_ToggleDone_Keys");

    public static string Shortcut_ToggleDone => Get("Shortcut_ToggleDone");

    public static string Shortcut_SetStatus_Keys => Get("Shortcut_SetStatus_Keys");

    public static string Shortcut_SetStatus => Get("Shortcut_SetStatus");

    public static string Shortcut_SetPriority_Keys => Get("Shortcut_SetPriority_Keys");

    public static string Shortcut_SetPriority => Get("Shortcut_SetPriority");

    public static string Shortcut_SelectMany_Keys => Get("Shortcut_SelectMany_Keys");

    public static string Shortcut_SelectMany => Get("Shortcut_SelectMany");

    public static string Shortcut_SelectionBar => Get("Shortcut_SelectionBar");

    public static string Shortcut_GoSection_Keys => Get("Shortcut_GoSection_Keys");

    public static string Shortcut_GoSection => Get("Shortcut_GoSection");

    public static string Shortcut_Fold_Keys => Get("Shortcut_Fold_Keys");

    public static string Shortcut_Fold => Get("Shortcut_Fold");

    public static string Shortcut_Replace_Keys => Get("Shortcut_Replace_Keys");

    public static string Shortcut_Replace => Get("Shortcut_Replace");

    public static string Shortcut_WordWrap => Get("Shortcut_WordWrap");

    public static string Shortcut_ClickBox_Keys => Get("Shortcut_ClickBox_Keys");

    public static string Shortcut_ClickBox => Get("Shortcut_ClickBox");

    public static string Shortcut_StatusMenu_Keys => Get("Shortcut_StatusMenu_Keys");

    public static string Shortcut_StatusMenu => Get("Shortcut_StatusMenu");

    public static string Shortcut_Today_Keys => Get("Shortcut_Today_Keys");

    public static string Shortcut_Today => Get("Shortcut_Today");

    public static string Shortcut_Indent_Keys => Get("Shortcut_Indent_Keys");

    public static string Shortcut_Indent => Get("Shortcut_Indent");

    public static string Shortcut_MoveTask => Get("Shortcut_MoveTask");

    public static string Shortcut_Undo_Keys => Get("Shortcut_Undo_Keys");

    public static string Shortcut_Undo => Get("Shortcut_Undo");

    public static string Shortcut_QuickAdd_Keys => Get("Shortcut_QuickAdd_Keys");

    public static string Shortcut_QuickAdd => Get("Shortcut_QuickAdd");

    public static string Shortcut_SearchSheet_Keys => Get("Shortcut_SearchSheet_Keys");

    public static string Shortcut_SearchSheet => Get("Shortcut_SearchSheet");

    public static string Shortcut_OpenView => Get("Shortcut_OpenView");

    public static string Shortcut_BackToList_Keys => Get("Shortcut_BackToList_Keys");

    public static string Shortcut_BackToList => Get("Shortcut_BackToList");

    public static string Shortcut_CloseView_Keys => Get("Shortcut_CloseView_Keys");

    public static string Shortcut_CloseView => Get("Shortcut_CloseView");

    public static string Shortcut_Arrows => Get("Shortcut_Arrows");

    public static string Shortcut_BoardMove_Keys => Get("Shortcut_BoardMove_Keys");

    public static string Shortcut_BoardMove => Get("Shortcut_BoardMove");

    public static string Shortcut_BoardColor => Get("Shortcut_BoardColor");

    public static string Shortcut_BoardDates => Get("Shortcut_BoardDates");

    public static string Shortcut_BoardDone_Keys => Get("Shortcut_BoardDone_Keys");

    public static string Shortcut_BoardDone => Get("Shortcut_BoardDone");

    public static string Shortcut_BoardNew => Get("Shortcut_BoardNew");

    public static string Shortcut_BoardSelect_Keys => Get("Shortcut_BoardSelect_Keys");

    public static string Shortcut_BoardSelect => Get("Shortcut_BoardSelect");

    public static string Shortcut_EditRow => Get("Shortcut_EditRow");

    public static string Shortcut_ViewsPanel_Keys => Get("Shortcut_ViewsPanel_Keys");

    public static string Shortcut_ViewsPanel => Get("Shortcut_ViewsPanel");

    public static string Shortcut_ListSettings_Keys => Get("Shortcut_ListSettings_Keys");

    public static string Shortcut_ListSettings => Get("Shortcut_ListSettings");

    public static string Shortcut_RawText_Keys => Get("Shortcut_RawText_Keys");

    public static string Shortcut_RawText => Get("Shortcut_RawText");

    public static string Shortcut_NextSheet_Keys => Get("Shortcut_NextSheet_Keys");

    public static string Shortcut_NextSheet => Get("Shortcut_NextSheet");

    public static string Shortcut_Guide => Get("Shortcut_Guide");

    public static string Shortcut_ThisList_Keys => Get("Shortcut_ThisList_Keys");

    public static string Shortcut_ThisList => Get("Shortcut_ThisList");

    public static string Hint_NotList => Get("Hint_NotList");

    public static string Hint_Board => Get("Hint_Board");

    public static string Hint_Header => Get("Hint_Header");

    public static string Hint_Task => Get("Hint_Task");

    public static string Hint_Section => Get("Hint_Section");

    public static string Hint_Blank => Get("Hint_Blank");

    public static string Hint_Note => Get("Hint_Note");

    public static string Message_SettingsSaved => Get("Message_SettingsSaved");

    public static string Message_StillUpdating => Get("Message_StillUpdating");

    public static string Message_WrapOn => Get("Message_WrapOn");

    public static string Message_WrapOff => Get("Message_WrapOff");

    public static string Message_ImageNotFound => Get("Message_ImageNotFound");

    public static string Message_Pasted => Get("Message_Pasted");

    public static string Message_PastedTasks => Get("Message_PastedTasks");

    public static string Message_PastedNotExact => Get("Message_PastedNotExact");

    public static string Message_Copied => Get("Message_Copied");

    public static string Message_SortedByStatus => Get("Message_SortedByStatus");

    public static string Message_SortedByPriority => Get("Message_SortedByPriority");

    public static string Message_SortedByDue => Get("Message_SortedByDue");

    public static string Message_SortedByCategory => Get("Message_SortedByCategory");

    public static string Message_SortedByName => Get("Message_SortedByName");

    public static string Link_ConfirmOpen => Get("Link_ConfirmOpen");

    public static string Link_Open => Get("Link_Open");

    public static string Link_Cancel => Get("Link_Cancel");

    public static string Menu_OpenLink => Get("Menu_OpenLink");

    public static string Menu_CopyLineLink => Get("Menu_CopyLineLink");

    public static string Menu_CopySheetLink => Get("Menu_CopySheetLink");

    public static string Menu_DueDate => Get("Menu_DueDate");

    public static string Menu_Sort => Get("Menu_Sort");

    public static string Menu_SortByStatus => Get("Menu_SortByStatus");

    public static string Menu_SortByPriority => Get("Menu_SortByPriority");

    public static string Menu_SortByDue => Get("Menu_SortByDue");

    public static string Menu_SortByCategory => Get("Menu_SortByCategory");

    public static string Menu_SortByName => Get("Menu_SortByName");

    public static string Menu_ConvertSelected => Get("Menu_ConvertSelected");

    public static string Menu_ConvertSheet => Get("Menu_ConvertSheet");

    public static string Menu_Cut => Get("Menu_Cut");

    public static string Menu_Copy => Get("Menu_Copy");

    public static string Menu_Paste => Get("Menu_Paste");

    public static string Menu_PasteAsText => Get("Menu_PasteAsText");

    public static string Menu_Color => Get("Menu_Color");

    public static string Menu_Progress => Get("Menu_Progress");

    public static string Toolbar_Panel_Tip => Get("Toolbar_Panel_Tip");

    public static string Toolbar_Panel_Name => Get("Toolbar_Panel_Name");

    public static string Shortcut_AppSettings => Get("Shortcut_AppSettings");

    public static string Shortcut_AppSettings_Keys => Get("Shortcut_AppSettings_Keys");

    public static string Nav_Compact => Get("Nav_Compact");

    public static string Nav_Expand => Get("Nav_Expand");

    public static string Menu_Due_Today => Get("Menu_Due_Today");

    public static string Menu_Due_Tomorrow => Get("Menu_Due_Tomorrow");

    public static string Menu_Due_NextWeek => Get("Menu_Due_NextWeek");

    public static string Menu_Due_Pick => Get("Menu_Due_Pick");

    public static string Menu_Due_Clear => Get("Menu_Due_Clear");

    public static string Menu_Row_Status => Get("Menu_Row_Status");

    public static string Menu_Row_Due => Get("Menu_Row_Due");

    public static string Menu_Row_Priority => Get("Menu_Row_Priority");

    public static string Menu_PriorityLevel => Get("Menu_PriorityLevel");

    public static string Menu_Section => Get("Menu_Section");

    public static string Menu_CopyLink => Get("Menu_CopyLink");

    public static string Menu_CopySectionLink => Get("Menu_CopySectionLink");

    public static string Menu_CopyLinkAddress => Get("Menu_CopyLinkAddress");

    public static string Menu_FoldSection => Get("Menu_FoldSection");

    public static string Shortcut_Duplicate_Keys => Get("Shortcut_Duplicate_Keys");

    public static string Shortcut_Duplicate => Get("Shortcut_Duplicate");

    public static string Nav_Archive => Get("Nav_Archive");

    public static string Nav_Archive_Tip => Get("Nav_Archive_Tip");

    public static string Closed_Hidden_One => Get("Closed_Hidden_One");

    public static string Closed_Hidden_Other => Get("Closed_Hidden_Other");

    public static string Closed_Hidden_Tip => Get("Closed_Hidden_Tip");

    public static string Status_ClosedShown => Get("Status_ClosedShown");

    public static string Status_ClosedHidden => Get("Status_ClosedHidden");

    public static string Shortcut_HideClosed_Keys => Get("Shortcut_HideClosed_Keys");

    public static string Shortcut_HideClosed => Get("Shortcut_HideClosed");

    public static string Menu_MakeSubsection => Get("Menu_MakeSubsection");

    public static string Menu_MoveOutLevel => Get("Menu_MoveOutLevel");

    public static string Status_NoSectionAbove => Get("Status_NoSectionAbove");

    public static string Status_TopLevel => Get("Status_TopLevel");

    public static string Sections_Collapsed => Get("Sections_Collapsed");

    public static string Sections_Expanded => Get("Sections_Expanded");

    public static string Rename_Offer => Get("Rename_Offer");

    public static string Rename_Links_One => Get("Rename_Links_One");

    public static string Rename_Links_Other => Get("Rename_Links_Other");

    public static string Rename_Colour => Get("Rename_Colour");

    public static string Rename_Both => Get("Rename_Both");

    public static string Rename_Update => Get("Rename_Update");

    public static string Rename_Done => Get("Rename_Done");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
