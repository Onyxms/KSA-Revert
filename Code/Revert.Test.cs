#if DEV
using Brutal.GlfwApi;
using KSA;

namespace Revert;

// Only in a test version (dotnet build -p:Dev=true): takes an order from the file revert-test.txt in the game's
// documents folder.
public partial class Mod
{
    private static long _nextLook;

    static partial void TestCommands()
    {
        if (Environment.TickCount64 < _nextLook) return;
        _nextLook = Environment.TickCount64 + 250;
        var file = Path.Combine(Constants.DocumentsFolderPath, "revert-test.txt");
        if (!File.Exists(file)) return;
        var order = File.ReadAllText(file).Trim();
        File.Delete(file);
        Log($"test order: {order}");
        if (order == "menu") EscMenu.Open = !EscMenu.Open;
        else if (order == "launch") Revert(toEditor: false);
        else if (order == "vab") Revert(toEditor: true);
        else if (order == "ask") RevertToLaunch();
        else if (order == "askvab") RevertToEditor();
        else if (order == "close")
            foreach (var p in (System.Collections.IEnumerable)HarmonyLib.AccessTools.Field(typeof(Popup), "Popups").GetValue(null)!) ((Popup)p).Active = false;
        else if (order.StartsWith("key ")) { SendKey(order[4..], GlfwKeyAction.Press); SendKey(order[4..], GlfwKeyAction.Release); }
        else if (order.StartsWith("down ")) SendKey(order[5..], GlfwKeyAction.Press);
        else if (order.StartsWith("up ")) SendKey(order[3..], GlfwKeyAction.Release);
        else if (order.StartsWith("name ")) Program.Editor!.EditingSpace.Id = order[5..];
        else if (order == "yes") Answer();
        else if (order.StartsWith("field ")) { var p = order.Split(' ', 4); var f = HarmonyLib.AccessTools.Field(ModType(p[1]), p[2]); f.SetValue(null, Convert.ChangeType(p[3], f.FieldType, System.Globalization.CultureInfo.InvariantCulture)); }
        else if (order.StartsWith("call ")) { var p = order.Split(' ', 4); var m = HarmonyLib.AccessTools.Method(ModType(p[1]), p[2]); Log($"-> {m.Invoke(null, p.Length > 3 ? new object[] { p[3] } : null)}"); }
        else if (order.StartsWith("group ")) Group(order.Split(' '));
        else if (order == "delete") { var e = Program.Editor!; var part = e.EditingSpace.Parts!.Parts.ToArray().First(p => p.DisplayName.Contains("Leg")); HarmonyLib.AccessTools.Method(typeof(VehicleEditor), "DeletePart", new[] { typeof(Part) })?.Invoke(e, new object[] { part }); Log($"parts {e.EditingSpace.Parts.Parts.Length}"); }
        else if (order == "groups") Groups();
        else if (order.StartsWith("alarm ")) { var p = order.Split(' ', 3); HarmonyLib.AccessTools.Method(ModType("Alarms"), "Add").Invoke(null, new object[] { p.Length > 2 ? p[2] : "test", Universe.GetElapsedTime() + double.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture) }); }
        else if (order.StartsWith("warp ")) Universe.SetSimulationSpeed(double.Parse(order[5..]));
        else if (order == "exit") Program.Editor?.RequestExit();
        else if (order.StartsWith("fly ")) Fly(order[4..], false);
        else if (order.StartsWith("crew ")) Fly(order[5..], true);
        else if (order.StartsWith("build ")) Build(order[6..]);
        else if (order == "golaunch") Program.Editor?.RequestExit(launchNewVehicle: true);
        else if (order == "ignite") HarmonyLib.AccessTools.Method(typeof(Vehicle), "SetAction", new[] { typeof(VehicleEngine) }).Invoke(Program.ControlledVehicle, new object[] { VehicleEngine.MainIgnite });
        else if (order == "where")
        {
            var v = Program.ControlledVehicle;
            var seated = new List<string>();
            if (v != null) foreach (var seat in v.Crew) if (seat.AssignedKittenHash != KeyHash.Zero) seated.Add(Universe.KittenRoster.Find(seat.AssignedKittenHash) is { } k ? $"{k.Name}->{k.AssignedVehicleId}" : "?");
            Log($"crew [{string.Join(", ", seated)}] vehicles {CountVehicles()}");
            Log($"flying {v?.Id ?? "nothing"} {v?.Situation} parts {v?.Parts.Count} speed {v?.GetVelocityCci().Length():F1} editor {Program.IsEditorOpen} saved {_launchedId} why-not {WhyNot()}");
            if (v != null) Log($"throttle {v.GetManualThrottle():F2} (lowest {v.GetMinThrottle():F2}) height {v.GetPositionCci().Length():F0} plan {v.ShowPatchWindow} paused {Universe.IsPaused()}");
            if (Program.Editor is { } ed) Log($"name box {ed.EditingSpace.Id}, parts {ed.EditingSpace.Parts?.Count}, unsaved {ed.EditingSpace.Parts?.HasUnsavedChanges}");
        }
    }

    private static Type ModType(string name) => AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == name).GetType(name + ".Mod")!;

    private static PartTree? Tree() => Program.Editor is { } e ? e.EditingSpace.Parts : Program.ControlledVehicle?.Parts;

    // Puts every part that does something in an action group
    private static void Group(string[] p)
    {
        var t = ModType("ActionGroups");
        var kind = Enum.Parse(t.Assembly.GetType("ActionGroups.Kind")!, p[1]);
        foreach (var part in Tree()!.Parts.ToArray())
            if (Kinds(part).Contains(p[1]) && (p.Length < 4 || part.DisplayName.Contains(p[3])))
                HarmonyLib.AccessTools.Method(t, "Assign").Invoke(null, new object[] { Tree()!, new List<Part> { part }, kind, int.Parse(p[2]), true });
    }

    private static List<string> Kinds(Part part) =>
        ((System.Collections.IEnumerable)HarmonyLib.AccessTools.Method(ModType("ActionGroups"), "KindsOf").Invoke(null, new object[] { part })!).Cast<object>().Select(k => k.ToString()!).ToList();

    private static void Groups()
    {
        var t = ModType("ActionGroups");
        var kinds = t.Assembly.GetType("ActionGroups.Kind")!;
        foreach (var part in Tree()!.Parts.ToArray())
        {
            var text = "";
            foreach (var k in Kinds(part)) text += $" {k}={HarmonyLib.AccessTools.Method(t, "BitsOf").Invoke(null, new object[] { part, Enum.Parse(kinds, k) })}";
            if (text == "") continue;
            foreach (var e in part.SubtreeModules.Get<EngineController>()) text += e.IsActive ? " on" : " off";
            foreach (var m in part.SubtreeModules.Get<KeyframeAnimationModule>()) if (m.ShowDeployRetract) text += $" goal {m.TimeGoal:F1}";
            foreach (var d in part.SubtreeModules.Get<ParachuteDeploy>()) text += $" chute {d.IsActive}";
            Log($"G {part.DisplayName.Split('_')[^1]}{text} lit {part.LightSwitch?.LightIsActive}");
        }
    }

    // The way a key press from the window goes: "Control+Shift S"
    private static void SendKey(string text, GlfwKeyAction action)
    {
        var parts = text.Split(' ');
        var mods = parts.Length > 1 ? Enum.Parse<GlfwModifier>(parts[0].Replace("+", ", ")) : 0;
        var program = HarmonyLib.AccessTools.Field(typeof(Program), "Instance")?.GetValue(null) ?? HarmonyLib.AccessTools.Property(typeof(Program), "Instance").GetValue(null);
        HarmonyLib.AccessTools.Method(typeof(Program), "OnKey").Invoke(program, new object?[] { default(GlfwWindow), Enum.Parse<GlfwKey>(parts[^1]), 0, action, mods });
    }

    // CONFIRM on the popup that is open
    private static void Answer()
    {
        foreach (var p in ((System.Collections.IEnumerable)HarmonyLib.AccessTools.Field(typeof(Popup), "Popups").GetValue(null)!).Cast<object>().ToList())
        {
            Log($"popup {p.GetType().Name} {HarmonyLib.AccessTools.Field(p.GetType(), "_message")?.GetValue(p)}");
            HarmonyLib.AccessTools.Method(p.GetType(), "OnSuccess", Type.EmptyTypes)?.Invoke(p, null);
            ((Popup)p).Active = false;
        }
    }

    private static int CountVehicles() { var n = 0; if (Universe.CurrentSystem is { } s) foreach (var _ in s.All.OfType<Vehicle>()) n++; return n; }

    // What OPEN IN EDITOR in the launch window does
    private static void Build(string name)
    {
        foreach (var save in VehicleSaves.AsSpan())
        {
            if (save.Id != name) continue;
            var tree = save.Load(Program.MainViewport);
            if (tree == null) break;
            Program.Editor = new VehicleEditor(Program.ControlledVehicle, newVehicle: true);
            Program.ControlledVehicle = null;
            Program.EditorFlag = true;
            Program.Editor.LoadVehicle(tree);
            return;
        }
        Log($"could not open {name}");
    }

    // What the game's own launch window does, for one of the saved vehicles
    private static void Fly(string name, bool crewed)
    {
        const System.Reflection.BindingFlags any = (System.Reflection.BindingFlags)60;
        var type = typeof(Universe).Assembly.GetType("KSA.VehicleLaunchMenu")!;
        var menu = Activator.CreateInstance(type, true)!;
        foreach (var save in (System.Collections.IEnumerable)type.GetField("_vehicleSaves", any)!.GetValue(menu)!)
        {
            var id = save.GetType().GetProperty("Save", any)!.GetValue(save) is { } s ? s.GetType().GetProperty("Id", any)!.GetValue(s) as string : null;
            if (id != name) continue;
            type.GetField("_selectedVehicleSave", any)!.SetValue(menu, save);
            type.GetField("_vehicleName", any)!.SetValue(menu, name);
            type.GetMethod("LoadPreview", any)!.Invoke(menu, new object?[] { Program.MainViewport });
            if (crewed && type.GetField("_previewTree", any)!.GetValue(menu) is PartTree preview)
                CrewAssignmentWindow.FillSeats(new List<IVASeat>(preview.Modules.Get<IVASeat>().ToArray()), preview, name, hasLaunched: false);   // "Fill ALL vehicle seats"
            type.GetMethod("LaunchVehicle", any)!.Invoke(menu, new[] { type.GetField("_previewTree", any)!.GetValue(menu) });
            return;
        }
        Log($"no saved vehicle called {name}");
    }
}
#endif
