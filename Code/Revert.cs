using System.Reflection;
using System.Reflection.Emit;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using StarMap.API;
using QoLity;

namespace Revert;

// Adds REVERT TO LAUNCH and REVERT TO VAB to the pause menu, as in Kerbal Space Program.
//
// Right after every launch the whole game is saved as "revert-launch". Reverting to launch loads that save. Reverting
// to the VAB loads it too, copies the rocket's design, takes the rocket off the pad and opens the normal vehicle
// editor (the level one, out in empty space) with that design in it. Launching from there is an ordinary new launch.
[StarMapMod]
public partial class Mod
{
    private const string ModName = "Revert";
    private const string LaunchSaveName = "revert-launch";

    // ---- the launch we can go back to ----
    private static string? _launchedId;        // the rocket's name
    private static GameSave? _save;            // the game as it was just after launch
    private static object? _system;            // the star system that save belongs to

    // ---- waiting ----
    private static string? _pendingId;         // just launched, save it once the game has settled
    private static int _settleFrames;
    private static bool _loading;              // our own save is being loaded
    private static bool _toEditor;             // and the editor should open after that
    private static bool _loaded;
    private static readonly Dictionary<string, GameSave> _sinceLaunch = new();  // the player's saves, and the launch each was made after
    private static UncompressedSave? _applying; // the save the game is putting in place right now
    private static PartTree? _design;          // the rocket's design, waiting for the rocket to leave the pad
    private static Vehicle? _leaving;

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            var harmony = new Harmony("revert.patches");
            harmony.Patch(Method(typeof(InputEvents), "ApplyInputEvents"), postfix: Hook(nameof(AfterInputEvents)));
            harmony.Patch(Method(typeof(InputEvents.CreateVehicleData), "Apply"), postfix: Hook(nameof(AfterLaunchMenuLaunch)));
            harmony.Patch(Method(typeof(VehicleEditor), "Dispose"), prefix: Hook(nameof(BeforeEditorClose)), postfix: Hook(nameof(AfterEditorClose)));
            harmony.Patch(Method(typeof(UncompressedSave), "Make"), postfix: Hook(nameof(AfterSave)));
            harmony.Patch(Method(typeof(UncompressedSave), "ApplyLoaded"), prefix: Hook(nameof(BeforeApplyLoaded)));
            harmony.Patch(Method(typeof(Program), "OnGameLoaded"), postfix: Hook(nameof(AfterGameLoaded)));
            harmony.Patch(Method(typeof(EscMenu), "Draw"), transpiler: Hook(nameof(AddButtons)));
            QoLityMenu.Add(1, PageName, DrawPage);
            Log("ready");
        }
        catch (Exception e) { Log($"could not start, the game may have changed: {e.Message}"); }
    }

    private static MethodInfo Method(Type type, string name) =>
        AccessTools.Method(type, name) ?? throw new MissingMethodException($"{type.Name}.{name}");

    private static HarmonyMethod Hook(string name) => new(typeof(Mod), name);

    // ---------------------------------------------------------------- noticing a launch

    // The launch window (and the editor's launch button) hand the new rocket to the game as an input event
    private static void AfterLaunchMenuLaunch(ref InputEvents.CreateVehicleData __instance)
    {
        if (__instance.Template == null && Program.ControlledVehicle is { } rocket) Launched(rocket);
    }

    // Leaving the editor with LAUNCH makes the rocket in VehicleEditor.Dispose
    private static void BeforeEditorClose(VehicleEditor __instance, out bool __state)
    {
        __state = __instance.ExistingVehicle == null && __instance.LaunchNewVehicle && __instance.EditingSpace.Parts != null;
    }

    private static void AfterEditorClose(VehicleEditor __instance, bool __state)
    {
        try
        {
            if (!__state) return;
            if (__instance.ExistingVehicle is { IsDisposed: false } rocket) Launched(rocket);
        }
        catch (Exception e) { Log($"missed a launch: {e.Message}"); }
    }

    private static void Launched(Vehicle rocket)
    {
        _pendingId = rocket.Id;
        _settleFrames = 3;
        _loading = false;
    }

    // ---------------------------------------------------------------- every frame

    private static void AfterInputEvents()
    {
        try
        {
            TestCommands();
            if (Universe.CurrentSystem == null || Program.IsEditorOpen) return;

            if (_loaded)
            {
                _loaded = false;
                FinishRevert();
            }
            else if (_design != null && _leaving is not { IsDisposed: false }) OpenEditor();

            if (_pendingId != null && --_settleFrames <= 0) SaveLaunch();
        }
        catch (Exception e)
        {
            Log($"error: {e}");
            _pendingId = null;
            _toEditor = false;
            _design = null;
            _leaving = null;
        }
    }

    private static void SaveLaunch()
    {
        var id = _pendingId!;
        _pendingId = null;
        if (Find(id) == null) { Log($"{id} was gone before it could be saved"); return; }
        var save = UncompressedSave.Make(LaunchSaveName);
        if (save == null) { Log("the launch could not be saved"); return; }
        _save = save;
        _launchedId = id;
        _system = Universe.CurrentSystem;
        Log($"saved the launch of {id}");
    }

    private static Vehicle? Find(string id) =>
        Universe.CurrentSystem is { } system && system.All.TryGet(id, out Astronomical? found) && found is Vehicle v && !v.IsDisposed ? v : null;

    // ---------------------------------------------------------------- reverting

    /// <summary>Why reverting cannot be done now, or null if it can.</summary>
    private static string? WhyNot()
    {
        if (_save == null || _launchedId == null) return "Nothing has been launched since the game started";
        if (_system != Universe.CurrentSystem) return "Another game was loaded since the launch";
        if (_pendingId != null || _loading || _design != null) return "Busy";
        return null;
    }

    private static void RevertToLaunch() => Ask(toEditor: false);

    private static void RevertToEditor() => Ask(toEditor: true);

    private static void Ask(bool toEditor)
    {
        if (WhyNot() is { } why) { TimedAlert.CreateWarning(why, 4); return; }
        var question = toEditor ? $"Take {_launchedId} back to the vehicle editor?" : $"Go back to the launch of {_launchedId}?";
        ConfirmActionPopup.Create(() => Revert(toEditor), toEditor ? "REVERT TO VAB" : "REVERT TO LAUNCH",
            $"{question} Everything since the launch will be lost.");
    }

    private static void Revert(bool toEditor)
    {
        if (WhyNot() is { } why) { TimedAlert.CreateWarning(why, 4); return; }
        Log($"reverting {_launchedId} to {(toEditor ? "the editor" : "launch")}");
        _loading = true;
        _toEditor = toEditor;
        EscMenu.Open = false;
        _save!.Load();
    }

    // Any save made during the flight, by hand or by a quicksave mod
    private static void AfterSave(string name, GameSave? __result)
    {
        if (__result == null || name == LaunchSaveName) return;
        if (_save != null && _pendingId == null && _system == Universe.CurrentSystem) _sinceLaunch[name] = _save;
        else _sinceLaunch.Remove(name);
    }

    private static void BeforeApplyLoaded(UncompressedSave __instance) => _applying = __instance;

    private static void AfterGameLoaded()
    {
        var save = _applying;
        _applying = null;
        if (_loading)
        {
            _loading = false;
            _loaded = save == null || save.Id == LaunchSaveName;
            if (_loaded) return;
        }
        if (_save != null && save != null && _sinceLaunch.GetValueOrDefault(save.Id) == _save)
        {
            _system = Universe.CurrentSystem;   // a save from this same flight: its launch is still there to go back to
            _pendingId = null;
            _design = null;
            _leaving = null;
            return;
        }
        // the player loaded some other save: there is no launch to go back to any more
        _save = null;
        _launchedId = null;
        _pendingId = null;
        _design = null;
        _leaving = null;
    }

    private static void FinishRevert()
    {
        _system = Universe.CurrentSystem;
        var toEditor = _toEditor;
        _toEditor = false;
        var rocket = Find(_launchedId!);
        if (rocket == null) { Log($"{_launchedId} is not in the reverted game"); return; }
        Program.ControlledVehicle = rocket;
        if (!toEditor) return;

        // A copy of the design, as it stood on the pad. The game's own vehicle saves are made the same way.
        var data = rocket.Parts.Serialize();
        _design = PartTree.Deserialize(data);
        _design.ResourceGroupList.RepairCollapsedStages();

        // Then the rocket leaves the pad as RECOVER VEHICLE takes it, but without a recovery message, and its crew
        // go back to the roster as if the flight never happened
        var crew = rocket.Crew;
        for (var i = 0; i < crew.Length; i++)
            if (crew[i].AssignedKittenHash != KeyHash.Zero) Universe.KittenRoster.Find(crew[i].AssignedKittenHash)?.LeaveVehicle(false);
        InputEvents.VehicleDestroyBuffer.Add(new InputEvents.VehicleDestroyData { Vehicle = rocket, Recovered = true });
        _leaving = rocket;
    }

    // Once the rocket is gone: the normal editor, as NEW VEHICLE opens it, with the design loaded under its old name
    private static void OpenEditor()
    {
        var design = _design!;
        _design = null;
        _leaving = null;
        Program.Editor = new VehicleEditor(Program.ControlledVehicle, newVehicle: true);
        Program.ControlledVehicle = null;
        Program.EditorFlag = true;
        Program.Editor.EditingSpace.Id = _launchedId!;
        Program.Editor.LoadVehicle(design);
        Log($"opened {_launchedId} in the editor");
    }

    // ---------------------------------------------------------------- the pause menu

    // Two more buttons under RESUME, and the window two rows taller to fit them
    private static IEnumerable<CodeInstruction> AddButtons(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var rows = code.FindIndex(c => c.opcode == OpCodes.Ldc_I4_7);   // the number of buttons in flight
        var resume = code.FindIndex(c => c.opcode == OpCodes.Ldstr && c.operand as string == "RESUME");
        var size = resume < 0 ? -1 : code.FindIndex(resume, c => c.IsLdloc());
        var after = resume < 0 ? -1 : code.FindIndex(resume, c => c.opcode == OpCodes.Stsfld && c.operand is FieldInfo { Name: "Open" }) + 1;
        if (rows < 0 || size < 0 || after <= 0)
        {
            Log("the pause menu has changed, the revert buttons are not shown");
            return code;
        }

        var draw = new List<CodeInstruction>
        {
            new(code[size].opcode, code[size].operand),
            new(OpCodes.Call, AccessTools.Method(typeof(Mod), nameof(DrawButtons))),
        };
        draw[0].labels.AddRange(code[after].labels);   // RESUME's "if" ends here: our buttons are drawn either way
        code[after].labels.Clear();
        code.InsertRange(after, draw);
        code.Insert(rows + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Mod), nameof(MoreRows))));
        return code;
    }

    private static int MoreRows(int rows) => rows + 2;

    private static void DrawButtons(float2 size)
    {
        if (Program.Editor != null) return;
        var why = WhyNot();
        ConsoleStyle.PushDisabled(why != null);
        var toLaunch = ConsoleWidgets.Button("REVERT TO LAUNCH", size);
        if (why != null) ConsoleWidgets.ItemTooltip(why);
        var toEditor = ConsoleWidgets.Button("REVERT TO VAB", size);
        if (why != null) ConsoleWidgets.ItemTooltip(why);
        ConsoleStyle.PopDisabled();
        if (why != null) return;
        if (toLaunch) RevertToLaunch();
        if (toEditor) RevertToEditor();
    }

    // ---------------------------------------------------------------- small things

    private static void Log(string text) => Console.WriteLine($"[{ModName}] {text}");

    static partial void TestCommands();
}
