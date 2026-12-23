using System.Windows.Forms;

namespace Reborn.Launcher.UI;

/// <summary>The launcher's questions and messages. The buttons carry their own English words; those of MessageBox come in the
/// language of Windows, which mixes two languages in one window and says only Yes or No.</summary>
internal static class Ask
{
    /// <summary>True when the player pressed yes; the other button, Esc and closing the window are no.</summary>
    public static bool Question(IWin32Window owner, string title, string text, string yes, string no)
    {
        var page = Page(title, text, TaskDialogIcon.Information, yes, no);
        return TaskDialog.ShowDialog(owner, page) == page.Buttons[0];
    }

    public static void Message(IWin32Window owner, string title, string text) =>
        TaskDialog.ShowDialog(owner, Page(title, text, TaskDialogIcon.Warning, "OK"));

    internal static TaskDialogPage Page(string title, string text, TaskDialogIcon icon, params string[] buttons)
    {
        var page = new TaskDialogPage { Caption = title, Text = text, Icon = icon, AllowCancel = true, SizeToContent = true };
        foreach (string b in buttons) page.Buttons.Add(new TaskDialogButton(b));
        page.DefaultButton = page.Buttons[0];
        return page;
    }
}
