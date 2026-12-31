using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace QoLity;

// One menu for all the QoLity mods: Mods > QoLity, with a page for each mod that is installed.
//
// Every QoLity mod has its own copy of this file, so none of them needs another one. The copies find each other through a small table that
// belongs to the whole program and holds only ordinary .NET things: each mod puts its page in, and one of them draws the window. A mod that is
// not there puts no page in. The names in that table must stay the same, so that older and newer copies understand each other.
internal static class QoLityMenu
{
    private const int Version = 1;             // the newest copy draws the window
    private static readonly Dictionary<string, object> _shared = Shared();
    private static readonly object _me = new();

    private static List<object[]> Pages => (List<object[]>)_shared["pages"];      // order, title, Action that draws it
    private static bool IsOpen { get => (bool)_shared["open"]; set => _shared["open"] = value; }
    private static string Current { get => (string)_shared["page"]; set => _shared["page"] = value; }

    private static Dictionary<string, object> Shared()
    {
        var domain = AppDomain.CurrentDomain;
        if (domain.GetData("QoLity.menu") is Dictionary<string, object> there) return there;
        var table = new Dictionary<string, object> { ["pages"] = new List<object[]>(), ["open"] = false, ["page"] = "", ["version"] = 0 };
        domain.SetData("QoLity.menu", table);
        return table;
    }

    /// <summary>Puts QoLity in the Mods menu, unless another mod did. StarMap's menu is looked up by name instead of being compiled in, so
    /// the mod still loads on a StarMap without one.</summary>
    public static IDisposable? AddToModsMenu(IServiceProvider services, Action<string> log)
    {
        try
        {
            if (_shared.ContainsKey("item")) return null;
            var type = AppDomain.CurrentDomain.GetAssemblies()
                                .Select(a => a.GetType("StarMap.API.Services.IModMenuService"))
                                .FirstOrDefault(t => t != null);
            if (type == null || services.GetService(type) is not { } menu) { log("this StarMap has no Mods menu"); return null; }
            var item = type.GetMethod("AddModMenuItem")?.Invoke(menu, new object[] { "QoLity", (Action)(() => IsOpen = !IsOpen) }) as IDisposable;
            _shared["item"] = true;
            return item;
        }
        catch (Exception e) { log($"mod menu error: {e.Message}"); return null; }
    }

    public static void Add(int order, string title, Action draw)
    {
        Pages.Add(new object[] { order, title, draw });
        Pages.Sort((a, b) => ((int)a[0]).CompareTo((int)b[0]));
        if ((int)_shared["version"] >= Version) return;
        _shared["version"] = Version;
        _shared["owner"] = _me;
    }

    /// <summary>Opens the menu on this page, or closes it if that page is showing.</summary>
    public static void Toggle(string title)
    {
        IsOpen = !IsShowing(title);
        Current = title;
    }

    public static bool IsShowing(string title) => IsOpen && Current == title;

    /// <summary>Every mod calls this once a frame. Only one of them really draws.</summary>
    public static void Draw()
    {
        if (!IsOpen || Pages.Count == 0 || !_shared.TryGetValue("owner", out var owner) || owner != _me) return;
        var unit = ConsoleStyle.FrameHeightPx / 26f;      // one pixel at the normal size of the game's letters
        var screen = ImGui.GetMainViewport();
        var most = screen.WorkSize - new float2(32, 32);
        ImGui.SetNextWindowSizeConstraints(new float2(MathF.Min(640 * unit, most.X), MathF.Min(260 * unit, most.Y)), most);
        ImGui.SetNextWindowPos(screen.GetCenter(), ImGuiCond.FirstUseEver, new float2(0.5f, 0.5f));
        var open = true;
        var shown = ConsoleStyle.BeginWindow("QoLityMenu", "", "MOD", ref open, new float2(980, 520) * unit, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!open) IsOpen = false;
        if (!shown) return;
        try
        {
            DrawTitle();
            ConsoleStyle.PushWidgetStyle();
            try { DrawPages(); }
            finally { ConsoleStyle.PopWidgetStyle(); }
        }
        finally { ConsoleStyle.EndWindow(); }
    }

    // The name where the game writes a window's title, with QoL (quality of life) standing out
    private static void DrawTitle()
    {
        var bar = ConsoleStyle.CurrentLayout;
        ConsoleStyle.PushSignatureFont();
        var x = ConsoleStyle.TitlebarHorizontalPaddingPx + ImGui.CalcTextSize("MOD").X + ConsoleStyle.TitlebarSignatureGapPx;
        ConsoleStyle.PopFont();
        ConsoleStyle.PushLabelFont();
        var at = bar.TitlebarPos + new float2(x, MathF.Round((bar.TitlebarSize.Y - ImGui.GetFontSize()) / 2));
        var draw = ImGui.GetWindowDrawList();
        draw.AddText(at, ConsoleStyle.PendingU32, "QoL");
        draw.AddText(at + new float2(ImGui.CalcTextSize("QoL").X, 0), ConsoleStyle.TextPrimaryU32, "ity");
        ConsoleStyle.PopFont();
    }

    private static void DrawPages()
    {
        var layout = ConsoleStyle.CurrentLayout;
        var pad = ConsoleStyle.ContentPaddingPx;
        var at = layout.BodyPos + new float2(pad, pad);
        var room = layout.WindowPos + layout.WindowSize - at - new float2(pad, pad);
        var names = Pages.ConvertAll(p => ((string)p[1]).ToUpperInvariant()).ToArray();
        var page = Math.Max(0, Pages.FindIndex(p => (string)p[1] == Current));

        var rail = ConsoleWidgets.NavRailWidth(names) + ConsoleStyle.WindowBorderThicknessPx;
        ConsoleStyle.BeginBody("QoLityRail", at, new float2(rail, room.Y), ImGuiWindowFlags.NoScrollbar);
        ConsoleWidgets.NavRail("QoLityNav", names, ref page, default, room.Y, out _);
        ConsoleStyle.EndBody();

        var chosen = Pages[Math.Clamp(page, 0, Pages.Count - 1)];
        Current = (string)chosen[1];
        ConsoleStyle.BeginBody($"QoLity{Current}", at + new float2(rail + pad, 0), new float2(room.X - rail - pad, room.Y));
        try { ((Action)chosen[2])(); }
        catch (Exception e)
        {
            chosen[2] = (Action)(() => Note("This page does not work, the game may have changed."));
            Console.WriteLine($"[QoLity] the page {Current} was closed: {e}");
        }
        ConsoleStyle.EndBody();
    }

    // ---------------------------------------------------------------- pieces for the pages

    public static void Header(string text) => ConsoleWidgets.RegionHeader(text);

    /// <summary>A line with something on the left and a value or a key on the right.</summary>
    public static void Row(string label, string value)
    {
        ConsoleWidgets.BeginRow(label);
        ConsoleWidgets.ValueText(value);
        ConsoleWidgets.EndRow();
    }

    public static bool Switch(string label, ref bool on)
    {
        ConsoleWidgets.BeginRow(label);
        var changed = ConsoleWidgets.Checkbox(label, ref on, false);
        ConsoleWidgets.EndRow();
        return changed;
    }

    public static bool Slider(string label, ref int value, int min, int max, string unit)
    {
        ConsoleWidgets.BeginRow(label);
        var changed = ConsoleWidgets.SliderInt(label, ref value, min, max, $"{value}{unit}", $"{max}{unit}", false);
        ConsoleWidgets.EndRow();
        value = Math.Clamp(value, min, max);
        return changed;
    }

    public static void Note(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.TextMuted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }
}
