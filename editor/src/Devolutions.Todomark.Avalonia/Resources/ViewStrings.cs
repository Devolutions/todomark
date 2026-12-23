// Written by editor/scripts/Update-Strings.ps1 from ViewStrings.resx: edit the .resx files and run it again.
namespace Devolutions.Todomark.Views.Resources;

using System.Globalization;
using System.Resources;

public static class ViewStrings
{
    private static readonly ResourceManager Manager = new("Devolutions.Todomark.Views.Resources.ViewStrings", typeof(ViewStrings).Assembly);

    public static string Tasks_One => Get("Tasks_One");

    public static string Tasks_Other => Get("Tasks_Other");

    public static string Tasks_Completed_One => Get("Tasks_Completed_One");

    public static string Tasks_Completed_Other => Get("Tasks_Completed_Other");

    public static string Tasks_SelectedCompleted_One => Get("Tasks_SelectedCompleted_One");

    public static string Tasks_SelectedCompleted_Other => Get("Tasks_SelectedCompleted_Other");

    public static string Lines_One => Get("Lines_One");

    public static string Lines_Other => Get("Lines_Other");

    public static string Selected_One => Get("Selected_One");

    public static string Selected_Other => Get("Selected_Other");

    public static string Status_UndoHint => Get("Status_UndoHint");

    public static string Chip_Overdue_Tip => Get("Chip_Overdue_Tip");

    public static string Due_Set => Get("Due_Set");

    public static string Chip_DueToday_Tip => Get("Chip_DueToday_Tip");

    public static string Chip_Subtasks_Tip => Get("Chip_Subtasks_Tip");

    public static string Chip_Estimate_Tip => Get("Chip_Estimate_Tip");

    public static string Chip_Priority_Tip => Get("Chip_Priority_Tip");

    public static string Chip_Category_Tip => Get("Chip_Category_Tip");

    public static string Chip_Notes_Tip => Get("Chip_Notes_Tip");

    public static string Chip_Blocked_Tip => Get("Chip_Blocked_Tip");

    public static string Chip_Sheet_Tip => Get("Chip_Sheet_Tip");

    public static string Chip_Section_Tip => Get("Chip_Section_Tip");

    public static string Waits_For => Get("Waits_For");

    public static string Details_InSection => Get("Details_InSection");

    public static string Board_ShowMore => Get("Board_ShowMore");

    public static string Group_Planned => Get("Group_Planned");

    public static string Group_SuggestionHint => Get("Group_SuggestionHint");

    public static string Empty_Default => Get("Empty_Default");

    public static string Empty_SoonDue => Get("Empty_SoonDue");

    public static string Empty_Today => Get("Empty_Today");

    public static string Empty_Planned => Get("Empty_Planned");

    public static string Empty_Important => Get("Empty_Important");

    public static string Empty_Search => Get("Empty_Search");

    public static string Sheet_Unsaved => Get("Sheet_Unsaved");

    public static string Status_NoSheetNamed => Get("Status_NoSheetNamed");

    public static string Status_LinkNotFound => Get("Status_LinkNotFound");

    public static string Settings_Tip => Get("Settings_Tip");

    public static string Summary_Prefix => Get("Summary_Prefix");

    public static string Summary_Statuses_One => Get("Summary_Statuses_One");

    public static string Summary_Statuses_Other => Get("Summary_Statuses_Other");

    public static string Summary_Lanes => Get("Summary_Lanes");

    public static string Summary_Views_One => Get("Summary_Views_One");

    public static string Summary_Views_Other => Get("Summary_Views_Other");

    public static string Lane_Section => Get("Lane_Section");

    public static string Lane_Category => Get("Lane_Category");

    public static string Lane_Person => Get("Lane_Person");

    public static string View_List_Desc => Get("View_List_Desc");

    public static string View_Board_Desc => Get("View_Board_Desc");

    public static string View_Today_Desc => Get("View_Today_Desc");

    public static string View_Planned_Desc => Get("View_Planned_Desc");

    public static string View_Important_Desc => Get("View_Important_Desc");

    public static string View_Search_Desc => Get("View_Search_Desc");

    public static string View_Saved_Desc => Get("View_Saved_Desc");

    public static string View_NotApplied => Get("View_NotApplied");

    public static string View_Search_Title => Get("View_Search_Title");

    public static string QuickAdd_Placeholder => Get("QuickAdd_Placeholder");

    public static string Guide_Kind_Closed => Get("Guide_Kind_Closed");

    public static string Guide_Kind_Active => Get("Guide_Kind_Active");

    public static string Guide_Kind_Open => Get("Guide_Kind_Open");

    public static string Guide_StatusKey => Get("Guide_StatusKey");

    public static string Guide_OneLane => Get("Guide_OneLane");

    public static string Guide_Lanes => Get("Guide_Lanes");

    public static string Guide_Default => Get("Guide_Default");

    public static string Guide_NotApplied => Get("Guide_NotApplied");

    public static string Status_TypeSearchFirst => Get("Status_TypeSearchFirst");

    public static string Status_AlreadyPinned => Get("Status_AlreadyPinned");

    public static string Status_Pinned => Get("Status_Pinned");

    public static string Status_Unpinned => Get("Status_Unpinned");

    public static string Status_ReceivedFromSheet => Get("Status_ReceivedFromSheet");

    public static string Status_SheetChanged => Get("Status_SheetChanged");

    public static string Status_AddedTo => Get("Status_AddedTo");

    public static string Search_NoMatch => Get("Search_NoMatch");

    public static string Search_InSheets => Get("Search_InSheets");

    public static string Save_Saved => Get("Save_Saved");

    public static string Save_NotSaved => Get("Save_NotSaved");

    public static string Save_Failed => Get("Save_Failed");

    public static string Progress_Open => Get("Progress_Open");

    public static string Progress_Doing => Get("Progress_Doing");

    public static string Progress_Overdue => Get("Progress_Overdue");

    public static string Today_Load => Get("Today_Load");

    public static string Today_Tasks_One => Get("Today_Tasks_One");

    public static string Today_Tasks_Other => Get("Today_Tasks_Other");

    public static string Wrap_On => Get("Wrap_On");

    public static string Wrap_Off => Get("Wrap_Off");

    public static string StatusBar_ShowAll => Get("StatusBar_ShowAll");

    public static string Place_Line => Get("Place_Line");

    public static string Bar_F6Tip => Get("Bar_F6Tip");

    public static string Bar_F6BarTip => Get("Bar_F6BarTip");

    public static string Bar_F6Hint => Get("Bar_F6Hint");

    public static string Sel_Category => Get("Sel_Category");

    public static string Sel_Category_Tip => Get("Sel_Category_Tip");

    public static string Sel_Tag => Get("Sel_Tag");

    public static string Sel_Tag_Tip => Get("Sel_Tag_Tip");

    public static string Sel_Person => Get("Sel_Person");

    public static string Sel_Person_Tip => Get("Sel_Person_Tip");

    public static string Sel_Due => Get("Sel_Due");

    public static string Sel_Due_Tip => Get("Sel_Due_Tip");

    public static string Sel_Subtask => Get("Sel_Subtask");

    public static string Sel_Subtask_Tip => Get("Sel_Subtask_Tip");

    public static string Sel_Link => Get("Sel_Link");

    public static string Sel_Link_Tip => Get("Sel_Link_Tip");

    public static string Sel_Literal => Get("Sel_Literal");

    public static string Sel_Literal_Tip => Get("Sel_Literal_Tip");

    public static string Sel_Tasks => Get("Sel_Tasks");

    public static string Sel_Tasks_Tip => Get("Sel_Tasks_Tip");

    public static string Sel_Heading => Get("Sel_Heading");

    public static string Sel_Heading_Tip => Get("Sel_Heading_Tip");

    public static string Sel_ConvertOne => Get("Sel_ConvertOne");

    public static string Sel_ConvertMany => Get("Sel_ConvertMany");

    public static string Suggest_Calendar => Get("Suggest_Calendar");

    public static string Suggest_PickDay => Get("Suggest_PickDay");

    public static string Due_Clear => Get("Due_Clear");

    public static string Due_Removed => Get("Due_Removed");

    public static string Status_Sel_Category => Get("Status_Sel_Category");

    public static string Status_Sel_Tag => Get("Status_Sel_Tag");

    public static string Status_Sel_Person => Get("Status_Sel_Person");

    public static string Status_Sel_Due => Get("Status_Sel_Due");

    public static string Status_Sel_Subtask => Get("Status_Sel_Subtask");

    public static string Status_Sel_Literal => Get("Status_Sel_Literal");

    public static string Status_Sel_Heading => Get("Status_Sel_Heading");

    public static string Status_Sel_Tasks => Get("Status_Sel_Tasks");

    public static string Status_Moved => Get("Status_Moved");

    public static string Status_DropToMove => Get("Status_DropToMove");

    public static string Status_MovedLinesToSheet => Get("Status_MovedLinesToSheet");

    public static string Status_TextSize => Get("Status_TextSize");

    public static string Status_TextSizeReset => Get("Status_TextSizeReset");

    public static string Bulk_Tag => Get("Bulk_Tag");

    public static string Bulk_Tag_Prompt => Get("Bulk_Tag_Prompt");

    public static string Bulk_Tag_Tip => Get("Bulk_Tag_Tip");

    public static string Bulk_Category => Get("Bulk_Category");

    public static string Bulk_Category_Prompt => Get("Bulk_Category_Prompt");

    public static string Bulk_Category_Tip => Get("Bulk_Category_Tip");

    public static string Bulk_Person => Get("Bulk_Person");

    public static string Bulk_Person_Prompt => Get("Bulk_Person_Prompt");

    public static string Bulk_Person_Tip => Get("Bulk_Person_Tip");

    public static string Bulk_Due => Get("Bulk_Due");

    public static string Bulk_Due_Prompt => Get("Bulk_Due_Prompt");

    public static string Bulk_Due_Tip => Get("Bulk_Due_Tip");

    public static string Bulk_Status => Get("Bulk_Status");

    public static string Bulk_Status_Tip => Get("Bulk_Status_Tip");

    public static string Bulk_Convert => Get("Bulk_Convert");

    public static string Bulk_Convert_Tip => Get("Bulk_Convert_Tip");

    public static string Bulk_Close_Tip => Get("Bulk_Close_Tip");

    public static string Bulk_Hint => Get("Bulk_Hint");

    public static string Bulk_BadDate => Get("Bulk_BadDate");

    public static string Bulk_TypeName => Get("Bulk_TypeName");

    public static string Status_Bulk_Tag => Get("Status_Bulk_Tag");

    public static string Status_Bulk_Category => Get("Status_Bulk_Category");

    public static string Status_Bulk_Person => Get("Status_Bulk_Person");

    public static string Status_Bulk_Due => Get("Status_Bulk_Due");

    public static string Status_Bulk_PriorityRemoved => Get("Status_Bulk_PriorityRemoved");

    public static string Status_Bulk_Priority => Get("Status_Bulk_Priority");

    public static string Status_Bulk_Color => Get("Status_Bulk_Color");

    public static string Status_Bulk_Progress => Get("Status_Bulk_Progress");

    public static string Status_Bulk_Status => Get("Status_Bulk_Status");

    public static string Find_Find => Get("Find_Find");

    public static string Find_ReplaceWith => Get("Find_ReplaceWith");

    public static string Find_MatchCase => Get("Find_MatchCase");

    public static string Find_Previous => Get("Find_Previous");

    public static string Find_Next => Get("Find_Next");

    public static string Find_Replace => Get("Find_Replace");

    public static string Find_Replace_Tip => Get("Find_Replace_Tip");

    public static string Find_ReplaceAll => Get("Find_ReplaceAll");

    public static string Find_ReplaceAll_Tip => Get("Find_ReplaceAll_Tip");

    public static string Find_Close => Get("Find_Close");

    public static string Find_NoResults => Get("Find_NoResults");

    public static string Find_Position => Get("Find_Position");

    public static string Find_Matches_One => Get("Find_Matches_One");

    public static string Find_Matches_Other => Get("Find_Matches_Other");

    public static string Status_Replaced_One => Get("Status_Replaced_One");

    public static string Status_Replaced_Other => Get("Status_Replaced_Other");

    public static string Status_ConvertOtherSheet => Get("Status_ConvertOtherSheet");

    public static string Label_Turn => Get("Label_Turn");

    public static string Label_Turn_BecomesTag => Get("Label_Turn_BecomesTag");

    public static string Label_Turned => Get("Label_Turned");

    public static string Label_Turn_All => Get("Label_Turn_All");

    public static string Label_Turned_All => Get("Label_Turned_All");

    public static string Label_Move_Badges_Tags => Get("Label_Move_Badges_Tags");

    public static string Label_Move_Badges_Categories => Get("Label_Move_Badges_Categories");

    public static string Label_Move_Tags_Categories => Get("Label_Move_Tags_Categories");

    public static string Label_Move_Tags_Badges => Get("Label_Move_Tags_Badges");

    public static string Label_Move_Categories_Tags => Get("Label_Move_Categories_Tags");

    public static string Label_Move_Categories_Badges => Get("Label_Move_Categories_Badges");

    public static string Label_Turned_Badges_Tags => Get("Label_Turned_Badges_Tags");

    public static string Label_Turned_Badges_Categories => Get("Label_Turned_Badges_Categories");

    public static string Label_Turned_Tags_Categories => Get("Label_Turned_Tags_Categories");

    public static string Label_Turned_Tags_Badges => Get("Label_Turned_Tags_Badges");

    public static string Label_Turned_Categories_Tags => Get("Label_Turned_Categories_Tags");

    public static string Label_Turned_Categories_Badges => Get("Label_Turned_Categories_Badges");

    public static string Closed_Move => Get("Closed_Move");

    public static string Status_NoCompletedOutside => Get("Status_NoCompletedOutside");

    public static string Status_Moved_To => Get("Status_Moved_To");

    public static string Status_Moved_Tasks_To => Get("Status_Moved_Tasks_To");

    public static string Menu_MoveSection => Get("Menu_MoveSection");

    public static string Status_CaretInSection => Get("Status_CaretInSection");

    public static string Status_SectionMovedOut => Get("Status_SectionMovedOut");

    public static string Move_ToSection => Get("Move_ToSection");

    public static string Move_TasksToSection => Get("Move_TasksToSection");

    public static string Move_Here => Get("Move_Here");

    public static string Move_NewSection => Get("Move_NewSection");

    public static string Move_SectionPlaceholder => Get("Move_SectionPlaceholder");

    public static string Move_NewSectionHint => Get("Move_NewSectionHint");

    public static string Color_Green => Get("Color_Green");

    public static string Color_Yellow => Get("Color_Yellow");

    public static string Color_Orange => Get("Color_Orange");

    public static string Color_Red => Get("Color_Red");

    public static string Color_Purple => Get("Color_Purple");

    public static string Color_Blue => Get("Color_Blue");

    public static string Color_None => Get("Color_None");

    public static string Progress_None => Get("Progress_None");

    public static string Status_Person_Removed => Get("Status_Person_Removed");

    public static string Status_Person_Assigned => Get("Status_Person_Assigned");

    public static string Status_Person_RemovedOn => Get("Status_Person_RemovedOn");

    public static string Status_Person_AssignedOn => Get("Status_Person_AssignedOn");

    public static string Status_SaveSheetFirst => Get("Status_SaveSheetFirst");

    public static string Status_ImageNotSaved => Get("Status_ImageNotSaved");

    public static string Status_ImageSaved => Get("Status_ImageSaved");

    public static string Image_OpenDefault => Get("Image_OpenDefault");

    public static string Image_Unreadable => Get("Image_Unreadable");

    public static string Status_Unfolded => Get("Status_Unfolded");

    public static string Status_NothingToFold => Get("Status_NothingToFold");

    public static string Status_Folded => Get("Status_Folded");

    public static string Status_SectionMoved_End => Get("Status_SectionMoved_End");

    public static string Status_SectionMoved_Before => Get("Status_SectionMoved_Before");

    public static string Box_Tip => Get("Box_Tip");

    public static string Box_TipTouch => Get("Box_TipTouch");

    public static string Priority_High => Get("Priority_High");

    public static string Priority_Medium => Get("Priority_Medium");

    public static string Priority_Low => Get("Priority_Low");

    public static string Priority_High_Inline => Get("Priority_High_Inline");

    public static string Priority_Medium_Inline => Get("Priority_Medium_Inline");

    public static string Priority_Low_Inline => Get("Priority_Low_Inline");

    public static string Stamp_Done => Get("Stamp_Done");

    public static string Stamp_From => Get("Stamp_From");

    public static string Pill_NotFound => Get("Pill_NotFound");

    public static string Pill_OpenHint => Get("Pill_OpenHint");

    public static string Pill_DuplicateId => Get("Pill_DuplicateId");

    public static string Pill_FilterTip => Get("Pill_FilterTip");

    public static string Badge_FilterTip => Get("Badge_FilterTip");

    public static string Pill_ImageOpen => Get("Pill_ImageOpen");

    public static string Pill_Starts => Get("Pill_Starts");

    public static string Date_Today => Get("Date_Today");

    public static string Date_Tomorrow => Get("Date_Tomorrow");

    public static string Date_Yesterday => Get("Date_Yesterday");

    public static string Date_Short => Get("Date_Short");

    public static string Date_ShortYear => Get("Date_ShortYear");

    public static string Pill_ProgressTip => Get("Pill_ProgressTip");

    public static string Bulk_Color => Get("Bulk_Color");

    public static string Bulk_Color_Tip => Get("Bulk_Color_Tip");

    public static string Bulk_Progress => Get("Bulk_Progress");

    public static string Bulk_Progress_Tip => Get("Bulk_Progress_Tip");

    public static string Panel_Close_Tip => Get("Panel_Close_Tip");

    public static string Panel_Close_Name => Get("Panel_Close_Name");

    public static string Panel_Resize_Tip => Get("Panel_Resize_Tip");

    public static string Panel_Empty => Get("Panel_Empty");

    public static string Panel_Title_None => Get("Panel_Title_None");

    public static string Panel_Title_One => Get("Panel_Title_One");

    public static string Panel_Title_Many => Get("Panel_Title_Many");

    public static string Panel_Lines_One => Get("Panel_Lines_One");

    public static string Panel_Lines_Other => Get("Panel_Lines_Other");

    public static string Panel_Mixed => Get("Panel_Mixed");

    public static string Panel_MixedShort => Get("Panel_MixedShort");

    public static string Panel_Title_Name => Get("Panel_Title_Name");

    public static string Panel_Status => Get("Panel_Status");

    public static string Panel_Priority => Get("Panel_Priority");

    public static string Panel_None => Get("Panel_None");

    public static string Panel_Color => Get("Panel_Color");

    public static string Panel_Progress => Get("Panel_Progress");

    public static string Panel_Due => Get("Panel_Due");

    public static string Panel_Due_Placeholder => Get("Panel_Due_Placeholder");

    public static string Panel_Estimate => Get("Panel_Estimate");

    public static string Panel_BadEstimate => Get("Panel_BadEstimate");

    public static string Panel_Category => Get("Panel_Category");

    public static string Panel_People => Get("Panel_People");

    public static string Panel_Tags => Get("Panel_Tags");

    public static string Panel_SpacesHint => Get("Panel_SpacesHint");

    public static string Status_Panel_Title => Get("Status_Panel_Title");

    public static string Status_Panel_Due => Get("Status_Panel_Due");

    public static string Status_Panel_Estimate => Get("Status_Panel_Estimate");

    public static string Status_Panel_Category => Get("Status_Panel_Category");

    public static string Status_Panel_People => Get("Status_Panel_People");

    public static string Status_Panel_Tags => Get("Status_Panel_Tags");

    public static string Panel_Priority_Low => Get("Panel_Priority_Low");

    public static string Panel_Priority_Medium => Get("Panel_Priority_Medium");

    public static string Panel_Priority_High => Get("Panel_Priority_High");

    public static string Panel_Progress_None => Get("Panel_Progress_None");

    public static string Panel_Color_None => Get("Panel_Color_None");

    public static string Status_Card_Reordered => Get("Status_Card_Reordered");

    public static string Status_Card_Dropped => Get("Status_Card_Dropped");

    public static string Card_Drop => Get("Card_Drop");

    public static string Card_Delete => Get("Card_Delete");

    public static string Status_Card_Deleted => Get("Status_Card_Deleted");

    public static string Status_Cards_Deleted => Get("Status_Cards_Deleted");

    public static string Stamp_Dropped => Get("Stamp_Dropped");

    public static string View_Calendar_Desc => Get("View_Calendar_Desc");

    public static string Cal_Week => Get("Cal_Week");

    public static string Cal_Month => Get("Cal_Month");

    public static string Cal_Today => Get("Cal_Today");

    public static string Cal_Tomorrow => Get("Cal_Tomorrow");

    public static string Cal_NextWeek => Get("Cal_NextWeek");

    public static string Cal_Previous => Get("Cal_Previous");

    public static string Cal_Next => Get("Cal_Next");

    public static string Cal_AnyTime => Get("Cal_AnyTime");

    public static string Cal_Planned => Get("Cal_Planned");

    public static string Cal_Free => Get("Cal_Free");

    public static string Cal_More => Get("Cal_More");

    public static string Cal_NoDate => Get("Cal_NoDate");

    public static string Cal_Count => Get("Cal_Count");

    public static string Cal_Search => Get("Cal_Search");

    public static string Cal_NoSection => Get("Cal_NoSection");

    public static string Cal_NoneLeft => Get("Cal_NoneLeft");

    public static string Cal_NoMatch => Get("Cal_NoMatch");

    public static string Cal_Hint => Get("Cal_Hint");

    public static string Cal_Schedule => Get("Cal_Schedule");

    public static string Cal_InSection => Get("Cal_InSection");

    public static string Cal_Day => Get("Cal_Day");

    public static string Cal_AnotherDay => Get("Cal_AnotherDay");

    public static string Cal_Time => Get("Cal_Time");

    public static string Cal_Earlier => Get("Cal_Earlier");

    public static string Cal_Later => Get("Cal_Later");

    public static string Cal_Duration => Get("Cal_Duration");

    public static string Cal_Written => Get("Cal_Written");

    public static string Cal_OpenInList => Get("Cal_OpenInList");

    public static string Cal_Status_Moved => Get("Cal_Status_Moved");

    public static string QuickAdd_Placeholder_Touch => Get("QuickAdd_Placeholder_Touch");

    public static string View_Board_Desc_Touch => Get("View_Board_Desc_Touch");

    public static string View_Today_Desc_Touch => Get("View_Today_Desc_Touch");

    public static string View_Calendar_Desc_Touch => Get("View_Calendar_Desc_Touch");

    public static string Cal_Days => Get("Cal_Days");

    public static string Heading_Progress => Get("Heading_Progress");

    public static string Ignored_due => Get("Ignored_due");

    public static string Ignored_start => Get("Ignored_start");

    public static string Ignored_priority => Get("Ignored_priority");

    public static string Ignored_category => Get("Ignored_category");

    public static string Ignored_id => Get("Ignored_id");

    public static string Ignored_setting => Get("Ignored_setting");

    public static string Ignored_section => Get("Ignored_section");

    public static string Ignored_nosection => Get("Ignored_nosection");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    // Why a marker or a header line counts for nothing (TodoConflicts): its kind is due, start, setting, nosection...
    public static string Ignored(string kind, string? name = null) => string.Format(CultureInfo.CurrentCulture, Get("Ignored_" + kind), name ?? string.Empty);

    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
