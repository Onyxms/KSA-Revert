using Brutal.ImGuiApi;
using KSA;
using QoLity;
using StarMap.API;

namespace Revert;

// This mod's page in the QoLity menu
public partial class Mod
{
    private const string PageName = "Revert";

    private readonly IDisposable? _menuItem;

    public Mod(IServiceProvider services) => _menuItem = QoLityMenu.AddToModsMenu(services, Log);

    [StarMapAfterGui]
    public void OnAfterGui(double dt) => QoLityMenu.Draw();

    private static void DrawPage()
    {
        var why = Program.IsEditorOpen ? "Only while flying" : WhyNot();
        QoLityMenu.Header("GO BACK");
        QoLityMenu.Row("Last launch", why == null ? _launchedId! : "None to go back to");
        ConsoleStyle.PushDisabled(why != null);
        if (ConsoleWidgets.Button("REVERT TO LAUNCH") && why == null) RevertToLaunch();
        ImGui.SameLine();
        if (ConsoleWidgets.Button("REVERT TO VAB") && why == null) RevertToEditor();
        ConsoleStyle.PopDisabled();
        QoLityMenu.Note(why == null ? "Both ask before they do anything. They are in the pause menu as well (Escape)." : $"{why}.");
    }
}
