// Written by editor/scripts/Update-Strings.ps1 from SettingsStrings.resx: edit the .resx files and run it again.
namespace Devolutions.Todomark.Views.Resources;

using System.Globalization;
using System.Resources;

public static class SettingsStrings
{
    private static readonly ResourceManager Manager = new("Devolutions.Todomark.Views.Resources.SettingsStrings", typeof(SettingsStrings).Assembly);

    public static string Settings_Title => Get("Settings_Title");

    public static string Button_Save => Get("Button_Save");

    public static string Button_Cancel => Get("Button_Cancel");

    public static string Option_Off => Get("Option_Off");

    public static string Option_MatchSystem => Get("Option_MatchSystem");

    public static string Sheet_This => Get("Sheet_This");

    public static string Nav_ThisSheet => Get("Nav_ThisSheet");

    public static string Nav_ThisApp => Get("Nav_ThisApp");

    public static string Nav_ThisAppSub => Get("Nav_ThisAppSub");

    public static string Page_Adding => Get("Page_Adding");

    public static string Page_Closed => Get("Page_Closed");

    public static string Page_Files => Get("Page_Files");

    public static string Page_Board => Get("Page_Board");

    public static string Page_Statuses => Get("Page_Statuses");

    public static string Page_Views => Get("Page_Views");

    public static string Page_Foreign => Get("Page_Foreign");

    public static string Page_Appearance => Get("Page_Appearance");

    public static string Page_Raw => Get("Page_Raw");

    public static string Raw_Back => Get("Raw_Back");

    public static string Raw_Edit => Get("Raw_Edit");

    public static string Changes_None => Get("Changes_None");

    public static string Changes_One => Get("Changes_One");

    public static string Changes_Other => Get("Changes_Other");

    public static string Changes_In => Get("Changes_In");

    public static string Scope_Sheet => Get("Scope_Sheet");

    public static string Scope_App => Get("Scope_App");

    public static string Scope_Kept => Get("Scope_Kept");

    public static string Scope_Everyone => Get("Scope_Everyone");

    public static string Adding_Inbox_Name => Get("Adding_Inbox_Name");

    public static string Adding_Inbox_Desc => Get("Adding_Inbox_Desc");

    public static string Adding_Enter_Name => Get("Adding_Enter_Name");

    public static string Adding_Enter_Desc => Get("Adding_Enter_Desc");

    public static string Adding_Enter_NewTask => Get("Adding_Enter_NewTask");

    public static string Adding_Enter_Newline => Get("Adding_Enter_Newline");

    public static string Adding_Indent_Name => Get("Adding_Indent_Name");

    public static string Adding_Indent_Desc => Get("Adding_Indent_Desc");

    public static string Adding_Indent_4 => Get("Adding_Indent_4");

    public static string Adding_Indent_2 => Get("Adding_Indent_2");

    public static string Adding_Indent_Tab => Get("Adding_Indent_Tab");

    public static string Adding_Dates_Name => Get("Adding_Dates_Name");

    public static string Adding_Dates_Desc => Get("Adding_Dates_Desc");

    public static string Closed_Done_Name => Get("Closed_Done_Name");

    public static string Closed_Done_Desc => Get("Closed_Done_Desc");

    public static string Closed_InPlace => Get("Closed_InPlace");

    public static string Closed_Bottom => Get("Closed_Bottom");

    public static string Closed_Section_Name => Get("Closed_Section_Name");

    public static string Closed_Section_Desc => Get("Closed_Section_Desc");

    public static string Closed_Hide_Name => Get("Closed_Hide_Name");

    public static string Closed_Hide_Desc => Get("Closed_Hide_Desc");

    public static string Closed_Note_Name => Get("Closed_Note_Name");

    public static string Closed_Note_Desc => Get("Closed_Note_Desc");

    public static string Closed_CleanDay_Name => Get("Closed_CleanDay_Name");

    public static string Closed_CleanDay_Desc => Get("Closed_CleanDay_Desc");

    public static string Files_Scope => Get("Files_Scope");

    public static string Files_Archive_Name => Get("Files_Archive_Name");

    public static string Files_Archive_Desc => Get("Files_Archive_Desc");

    public static string Files_Archive_Placeholder => Get("Files_Archive_Placeholder");

    public static string Files_After_Name => Get("Files_After_Name");

    public static string Files_After_Desc => Get("Files_After_Desc");

    public static string Files_After_7 => Get("Files_After_7");

    public static string Files_After_30 => Get("Files_After_30");

    public static string Images_Name => Get("Images_Name");

    public static string Images_Desc => Get("Images_Desc");

    public static string Images_Sub => Get("Images_Sub");

    public static string Images_SubDesc => Get("Images_SubDesc");

    public static string Images_Beside => Get("Images_Beside");

    public static string Images_BesideDesc => Get("Images_BesideDesc");

    public static string Images_Same => Get("Images_Same");

    public static string Images_SameDesc => Get("Images_SameDesc");

    public static string Images_SaveFirst => Get("Images_SaveFirst");

    public static string Images_Next => Get("Images_Next");

    public static string Board_Lanes_Name => Get("Board_Lanes_Name");

    public static string Board_Lanes_Desc => Get("Board_Lanes_Desc");

    public static string Board_Lanes_State => Get("Board_Lanes_State");

    public static string Board_Lanes_Section => Get("Board_Lanes_Section");

    public static string Board_Lanes_Category => Get("Board_Lanes_Category");

    public static string Board_Week_Name => Get("Board_Week_Name");

    public static string Board_Week_Desc => Get("Board_Week_Desc");

    public static string Board_Week_Monday => Get("Board_Week_Monday");

    public static string Board_Week_Sunday => Get("Board_Week_Sunday");

    public static string Statuses_Scope => Get("Statuses_Scope");

    public static string Statuses_Custom => Get("Statuses_Custom");

    public static string Statuses_Remove_Tip => Get("Statuses_Remove_Tip");

    public static string Statuses_Remove_Name => Get("Statuses_Remove_Name");

    public static string Statuses_Add => Get("Statuses_Add");

    public static string Statuses_Builtin => Get("Statuses_Builtin");

    public static string Statuses_Rename_Tip => Get("Statuses_Rename_Tip");

    public static string Statuses_Note => Get("Statuses_Note");

    public static string Statuses_Kind_Open => Get("Statuses_Kind_Open");

    public static string Statuses_Kind_Active => Get("Statuses_Kind_Active");

    public static string Statuses_Kind_Closed => Get("Statuses_Kind_Closed");

    public static string Statuses_Char_Name => Get("Statuses_Char_Name");

    public static string Statuses_Name_Name => Get("Statuses_Name_Name");

    public static string Statuses_Name_Placeholder => Get("Statuses_Name_Placeholder");

    public static string Statuses_Kind_Name => Get("Statuses_Kind_Name");

    public static string Statuses_Add_Button => Get("Statuses_Add_Button");

    public static string Statuses_Rename_Button => Get("Statuses_Rename_Button");

    public static string Statuses_Error_Char => Get("Statuses_Error_Char");

    public static string Statuses_Error_Name => Get("Statuses_Error_Name");

    public static string Statuses_Form_Add => Get("Statuses_Form_Add");

    public static string Statuses_Form_Rename => Get("Statuses_Form_Rename");

    public static string Views_Scope => Get("Views_Scope");

    public static string Views_None => Get("Views_None");

    public static string Views_NewName_Placeholder => Get("Views_NewName_Placeholder");

    public static string Views_NewName_Name => Get("Views_NewName_Name");

    public static string Views_NewQuery_Name => Get("Views_NewQuery_Name");

    public static string Views_Add => Get("Views_Add");

    public static string Views_Error_Missing => Get("Views_Error_Missing");

    public static string Views_Error_Duplicate => Get("Views_Error_Duplicate");

    public static string Views_Name_Name => Get("Views_Name_Name");

    public static string Views_Query_Name => Get("Views_Query_Name");

    public static string Views_MoveUp => Get("Views_MoveUp");

    public static string Views_MoveDown => Get("Views_MoveDown");

    public static string Views_Remove => Get("Views_Remove");

    public static string Foreign_Scope => Get("Foreign_Scope");

    public static string Foreign_Note => Get("Foreign_Note");

    public static string Foreign_None => Get("Foreign_None");

    public static string Foreign_Prefix => Get("Foreign_Prefix");

    public static string Foreign_NoPrefix => Get("Foreign_NoPrefix");

    public static string Foreign_KeptOther => Get("Foreign_KeptOther");

    public static string Foreign_KeptNewer => Get("Foreign_KeptNewer");

    public static string Foreign_Hint => Get("Foreign_Hint");

    public static string Raw_Scope => Get("Raw_Scope");

    public static string Raw_Name => Get("Raw_Name");

    public static string Appearance_Scope => Get("Appearance_Scope");

    public static string Appearance_Theme_Name => Get("Appearance_Theme_Name");

    public static string Appearance_Theme_Light => Get("Appearance_Theme_Light");

    public static string Appearance_Theme_Dark => Get("Appearance_Theme_Dark");

    public static string Appearance_Language_Name => Get("Appearance_Language_Name");

    public static string Appearance_Language_Desc => Get("Appearance_Language_Desc");

    public static string Appearance_Wrap_Name => Get("Appearance_Wrap_Name");

    public static string Appearance_Wrap_Desc => Get("Appearance_Wrap_Desc");

    public static string Appearance_Wrap_On => Get("Appearance_Wrap_On");

    public static string Appearance_Wrap_Off => Get("Appearance_Wrap_Off");

    public static string Appearance_Font_Name => Get("Appearance_Font_Name");

    public static string Appearance_Font_Desc => Get("Appearance_Font_Desc");

    public static string Appearance_Size_Name => Get("Appearance_Size_Name");

    public static string Appearance_Size_Desc => Get("Appearance_Size_Desc");

    public static string Appearance_Size_Smaller => Get("Appearance_Size_Smaller");

    public static string Appearance_Size_Bigger => Get("Appearance_Size_Bigger");

    public static string Appearance_Badges_Name => Get("Appearance_Badges_Name");

    public static string Appearance_Badges_Desc => Get("Appearance_Badges_Desc");

    public static string Appearance_Badges_Theme => Get("Appearance_Badges_Theme");

    public static string Appearance_Badges_Pick => Get("Appearance_Badges_Pick");

    public static string Behaviour_Scope => Get("Behaviour_Scope");

    public static string Behaviour_Me_Name => Get("Behaviour_Me_Name");

    public static string Behaviour_Me_Desc => Get("Behaviour_Me_Desc");

    public static string Behaviour_Autosave_Name => Get("Behaviour_Autosave_Name");

    public static string Behaviour_Autosave_Desc => Get("Behaviour_Autosave_Desc");

    public static string Behaviour_Tray_Name => Get("Behaviour_Tray_Name");

    public static string Behaviour_Tray_Desc => Get("Behaviour_Tray_Desc");

    public static string Behaviour_Minimize_Name => Get("Behaviour_Minimize_Name");

    public static string Behaviour_Minimize_Desc => Get("Behaviour_Minimize_Desc");

    public static string Behaviour_Startup_Name => Get("Behaviour_Startup_Name");

    public static string Behaviour_Startup_Desc => Get("Behaviour_Startup_Desc");

    public static string Behaviour_Startup_WindowsDesc => Get("Behaviour_Startup_WindowsDesc");

    public static string Behaviour_Startup_Button => Get("Behaviour_Startup_Button");

    public static string Behaviour_Startup_ButtonName => Get("Behaviour_Startup_ButtonName");

    public static string Behaviour_QuickAdd_Name => Get("Behaviour_QuickAdd_Name");

    public static string Behaviour_QuickAdd_Desc => Get("Behaviour_QuickAdd_Desc");

    public static string Behaviour_QuickAdd_None => Get("Behaviour_QuickAdd_None");

    public static string Behaviour_QuickAdd_Problem => Get("Behaviour_QuickAdd_Problem");

    public static string Behaviour_Updates_Name => Get("Behaviour_Updates_Name");

    public static string Behaviour_Updates_Desc => Get("Behaviour_Updates_Desc");

    public static string Row_Default => Get("Row_Default");

    public static string Row_NotWritten => Get("Row_NotWritten");

    public static string Row_Reset => Get("Row_Reset");

    public static string Row_ResetDefault => Get("Row_ResetDefault");

    public static string Badge_Tag => Get("Badge_Tag");

    public static string Badge_Category => Get("Badge_Category");

    public static string Badge_Person => Get("Badge_Person");

    public static string Badge_Priority => Get("Badge_Priority");

    public static string Badge_Due => Get("Badge_Due");

    public static string Badge_Link => Get("Badge_Link");

    public static string Badge_Group => Get("Badge_Group");

    public static string Badge_Other => Get("Badge_Other");

    public static string Font_CascadiaDefault => Get("Font_CascadiaDefault");

    public static string Colour_Blue => Get("Colour_Blue");

    public static string Colour_Teal => Get("Colour_Teal");

    public static string Colour_Green => Get("Colour_Green");

    public static string Colour_Amber => Get("Colour_Amber");

    public static string Colour_Orange => Get("Colour_Orange");

    public static string Colour_Red => Get("Colour_Red");

    public static string Colour_Pink => Get("Colour_Pink");

    public static string Colour_Purple => Get("Colour_Purple");

    public static string Colour_Slate => Get("Colour_Slate");

    public static string StatusPart_Save => Get("StatusPart_Save");

    public static string StatusPart_Open => Get("StatusPart_Open");

    public static string StatusPart_Doing => Get("StatusPart_Doing");

    public static string StatusPart_Overdue => Get("StatusPart_Overdue");

    public static string StatusPart_Today => Get("StatusPart_Today");

    public static string StatusPart_Selection => Get("StatusPart_Selection");

    public static string StatusPart_Place => Get("StatusPart_Place");

    public static string StatusPart_Wrap => Get("StatusPart_Wrap");

    public static string StatusPart_Shortcuts => Get("StatusPart_Shortcuts");

    public static string Settings_SheetTitle => Get("Settings_SheetTitle");

    public static string Link_AppSettings => Get("Link_AppSettings");

    public static string Behaviour_Board_Name => Get("Behaviour_Board_Name");

    public static string Behaviour_Board_Desc => Get("Behaviour_Board_Desc");

    public static string Behaviour_DeleteKey_Name => Get("Behaviour_DeleteKey_Name");

    public static string Behaviour_DeleteKey_Desc => Get("Behaviour_DeleteKey_Desc");

    public static string Behaviour_DeleteKey_Drop => Get("Behaviour_DeleteKey_Drop");

    public static string Behaviour_DeleteKey_Delete => Get("Behaviour_DeleteKey_Delete");

    public static string Behaviour_Sections_Name => Get("Behaviour_Sections_Name");

    public static string Behaviour_Sections_Desc => Get("Behaviour_Sections_Desc");

    public static string Closed_Mark_Name => Get("Closed_Mark_Name");

    public static string Closed_Mark_Desc => Get("Closed_Mark_Desc");

    public static string Closed_Mark_Default => Get("Closed_Mark_Default");

    public static string Closed_Mark_Date => Get("Closed_Mark_Date");

    public static string Closed_Mark_DateTime => Get("Closed_Mark_DateTime");

    public static string Behaviour_Mark_Name => Get("Behaviour_Mark_Name");

    public static string Behaviour_Mark_Desc => Get("Behaviour_Mark_Desc");

    public static string Behaviour_Software_Name => Get("Behaviour_Software_Name");

    public static string Behaviour_Software_Desc => Get("Behaviour_Software_Desc");

    public static string Page_General => Get("Page_General");

    public static string Page_Tasks => Get("Page_Tasks");

    public static string Page_Display => Get("Page_Display");

    public static string Page_Tray => Get("Page_Tray");

    public static string Page_Advanced => Get("Page_Advanced");

    public static string Search_Placeholder => Get("Search_Placeholder");

    public static string Search_Title => Get("Search_Title");

    public static string Search_None => Get("Search_None");

    public static string Search_Open => Get("Search_Open");

    public static string Behaviour_Startup_Login_Desc => Get("Behaviour_Startup_Login_Desc");

    public static string Behaviour_Startup_Login_Name => Get("Behaviour_Startup_Login_Name");

    public static string Behaviour_Tray_Desc_Mac => Get("Behaviour_Tray_Desc_Mac");

    public static string Behaviour_Tray_Name_Mac => Get("Behaviour_Tray_Name_Mac");

    public static string Font_Default => Get("Font_Default");

    public static string Page_Tray_Mac => Get("Page_Tray_Mac");

    public static string Files_Encrypt_Name => Get("Files_Encrypt_Name");

    public static string Files_Encrypt_Desc => Get("Files_Encrypt_Desc");

    public static string Files_Encrypt_Default => Get("Files_Encrypt_Default");

    public static string Files_Encrypt_On => Get("Files_Encrypt_On");

    public static string Files_Encrypt_Off => Get("Files_Encrypt_Off");

    public static string Behaviour_HideDone_Name => Get("Behaviour_HideDone_Name");

    public static string Behaviour_HideDone_Desc => Get("Behaviour_HideDone_Desc");

    public static string Behaviour_WeekStart_Name => Get("Behaviour_WeekStart_Name");

    public static string Behaviour_WeekStart_Desc => Get("Behaviour_WeekStart_Desc");

    public static string Behaviour_Enter_Desc => Get("Behaviour_Enter_Desc");

    public static string Behaviour_Indent_Desc => Get("Behaviour_Indent_Desc");

    public static string Behaviour_Dates_Desc => Get("Behaviour_Dates_Desc");

    public static string Behaviour_Reminders_Name => Get("Behaviour_Reminders_Name");

    public static string Behaviour_Reminders_Desc => Get("Behaviour_Reminders_Desc");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
