// Written by editor/scripts/Update-Strings.ps1 from MainStrings.resx: edit the .resx files and run it again.
namespace Devolutions.Todomark.Desktop.Resources;

using System.Globalization;
using System.Resources;

public static class MainStrings
{
    private static readonly ResourceManager Manager = new("Devolutions.Todomark.Desktop.Resources.MainStrings", typeof(MainStrings).Assembly);

    public static string Menu_Tip => Get("Menu_Tip");

    public static string Menu_Automation => Get("Menu_Automation");

    public static string Menu_CommandPalette => Get("Menu_CommandPalette");

    public static string Menu_NewSheet => Get("Menu_NewSheet");

    public static string Menu_OpenSheet => Get("Menu_OpenSheet");

    public static string Menu_OpenRecent => Get("Menu_OpenRecent");

    public static string Menu_ReopenClosed => Get("Menu_ReopenClosed");

    public static string Menu_Import => Get("Menu_Import");

    public static string Menu_Save => Get("Menu_Save");

    public static string Menu_SaveAs => Get("Menu_SaveAs");

    public static string Menu_Autosave => Get("Menu_Autosave");

    public static string Menu_ShowInFolder => Get("Menu_ShowInFolder");

    public static string Menu_ShowBackups => Get("Menu_ShowBackups");

    public static string Menu_View => Get("Menu_View");

    public static string Menu_View_List => Get("Menu_View_List");

    public static string Menu_View_Board => Get("Menu_View_Board");

    public static string Menu_View_Today => Get("Menu_View_Today");

    public static string Menu_View_Panel => Get("Menu_View_Panel");

    public static string Menu_View_Raw => Get("Menu_View_Raw");

    public static string Menu_View_WordWrap => Get("Menu_View_WordWrap");

    public static string Menu_View_Guide => Get("Menu_View_Guide");

    public static string Menu_Appearance => Get("Menu_Appearance");

    public static string Menu_Theme_System => Get("Menu_Theme_System");

    public static string Menu_Theme_Light => Get("Menu_Theme_Light");

    public static string Menu_Theme_Dark => Get("Menu_Theme_Dark");

    public static string Menu_Font => Get("Menu_Font");

    public static string Menu_BadgeColours => Get("Menu_BadgeColours");

    public static string Menu_TextSize => Get("Menu_TextSize");

    public static string Menu_Sample => Get("Menu_Sample");

    public static string Menu_Walkthrough => Get("Menu_Walkthrough");

    public static string Menu_Walkthrough_Tip => Get("Menu_Walkthrough_Tip");

    public static string Menu_About => Get("Menu_About");

    public static string Menu_CloseSheet => Get("Menu_CloseSheet");

    public static string Menu_Exit => Get("Menu_Exit");

    public static string Tab_Unsaved_Tip => Get("Tab_Unsaved_Tip");

    public static string Tab_Close_Tip => Get("Tab_Close_Tip");

    public static string Tab_Pinned_Tip => Get("Tab_Pinned_Tip");

    public static string Tabs_AllSheets => Get("Tabs_AllSheets");

    public static string Tabs_Add_Tip => Get("Tabs_Add_Tip");

    public static string Tabs_Add_Name => Get("Tabs_Add_Name");

    public static string Search_Tip => Get("Search_Tip");

    public static string Search_Name => Get("Search_Name");

    public static string Search_Placeholder => Get("Search_Placeholder");

    public static string Search_Pin => Get("Search_Pin");

    public static string Search_Pin_Tip => Get("Search_Pin_Tip");

    public static string Search_Pin_Name => Get("Search_Pin_Name");

    public static string Search_Clear => Get("Search_Clear");

    public static string Caption_Minimize => Get("Caption_Minimize");

    public static string Caption_Maximize => Get("Caption_Maximize");

    public static string Caption_Close => Get("Caption_Close");

    public static string Update_Download => Get("Update_Download");

    public static string Update_WhatsNew => Get("Update_WhatsNew");

    public static string Update_Skip => Get("Update_Skip");

    public static string Update_Dismiss_Tip => Get("Update_Dismiss_Tip");

    public static string Update_Dismiss_Name => Get("Update_Dismiss_Name");

    public static string Damage_ShowBackups => Get("Damage_ShowBackups");

    public static string Damage_Dismiss_Tip => Get("Damage_Dismiss_Tip");

    public static string Damage_Dismiss_Name => Get("Damage_Dismiss_Name");

    public static string Archive_Now => Get("Archive_Now");

    public static string Archive_Never => Get("Archive_Never");

    public static string Archive_Never_Tip => Get("Archive_Never_Tip");

    public static string Archive_Later_Tip => Get("Archive_Later_Tip");

    public static string Archive_Dismiss_Name => Get("Archive_Dismiss_Name");

    public static string Conflict_UseDisk => Get("Conflict_UseDisk");

    public static string Conflict_KeepMine => Get("Conflict_KeepMine");

    public static string Empty_Tagline => Get("Empty_Tagline");

    public static string Empty_Headline => Get("Empty_Headline");

    public static string Empty_Body => Get("Empty_Body");

    public static string Empty_Create_Title => Get("Empty_Create_Title");

    public static string Empty_Create_Caption => Get("Empty_Create_Caption");

    public static string Empty_Open_Title => Get("Empty_Open_Title");

    public static string Empty_Open_Caption => Get("Empty_Open_Caption");

    public static string Empty_Import_Title => Get("Empty_Import_Title");

    public static string Empty_Import_Caption => Get("Empty_Import_Caption");

    public static string Empty_Sample_Title => Get("Empty_Sample_Title");

    public static string Empty_Sample_Caption => Get("Empty_Sample_Caption");

    public static string Empty_Recent => Get("Empty_Recent");

    public static string Empty_Preview_Header => Get("Empty_Preview_Header");

    public static string Empty_Preview_Caption => Get("Empty_Preview_Caption");

    public static string Tray_Tip => Get("Tray_Tip");

    public static string Tray_Add => Get("Tray_Add");

    public static string Tray_Show => Get("Tray_Show");

    public static string Menu_Settings => Get("Menu_Settings");

    public static string Tabs_More_Tip => Get("Tabs_More_Tip");

    public static string Tabs_More_Name => Get("Tabs_More_Name");

    public static string Tab_Encrypted_Tip => Get("Tab_Encrypted_Tip");

    public static string Menu_Sheet => Get("Menu_Sheet");

    public static string Menu_View_HideClosed => Get("Menu_View_HideClosed");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
