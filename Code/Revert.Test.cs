#if DEV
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
