using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length == 3 && args[0] is "--desktop" or "--desktop-mac")
{
    DesktopPatch.Apply(args[1], args[2], args[0] == "--desktop-mac");
    return 0;
}

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: LinuxManaged <original-managed-dir> <output-managed-dir>");
    return 1;
}

using var plugins = Read("Assembly-CSharp-firstpass.dll");
foreach (var type in plugins.MainModule.GetTypes())
{
    foreach (var method in type.Methods.Where(CallsAndroid))
        ReplaceAndroidCall(method);
}
plugins.Write(Path.Combine(args[1], "Assembly-CSharp-firstpass.dll"));

using var game = Read("Assembly-CSharp.dll");
var module = game.MainModule;
// This serialized field is present in the iOS prefab and absent from the APK assembly.
module.GetType("AppOfTheDay").Fields.Insert(0,
    new FieldDefinition("handleClick", FieldAttributes.Public, module.TypeSystem.Boolean));
SetBeforeMethod("UICamera", "Awake", "useMouse", 1);
SetBeforeMethod("MagmaLoading", "Start", "IntroSceneIndex", 2);
SetBeforeMethod("PluginScript", "Awake", "pub", 0);
ReturnValue(GetMethod("AppConfig", "get_Platform"), 0);
ReturnValue(GetMethod("Ask4RateScreen", "CanShow"), 0);
ReturnValue(GetMethod("UnityAdsHelper", "get_IsSupported"), 0);
ReturnValue(GetMethod("UnityAdsHelper", "get_IsReady"), 0);
ReturnValue(GetMethod("UnityAdsHelper", "Show"), 0);
AddKeyboardAliases();
game.Write(Path.Combine(args[1], "Assembly-CSharp.dll"));
return 0;

AssemblyDefinition Read(string name) => AssemblyDefinition.ReadAssembly(Path.Combine(args[0], name));

MethodDefinition GetMethod(string type, string name) =>
    module.GetType(type).Methods.Single(method => method.Name == name);

void SetBeforeMethod(string type, string method, string field, int value)
{
    var target = GetMethod(type, method);
    var il = target.Body.GetILProcessor();
    var first = target.Body.Instructions[0];
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4, value));
    il.InsertBefore(first, il.Create(OpCodes.Stfld,
        target.DeclaringType.Fields.Single(item => item.Name == field)));
}

void AddKeyboardAliases()
{
    var update = GetMethod("Pompier", "Update");
    var getKey = GetMethod("Input", "GetKey");
    var aliases = new MethodDefinition("GetActionKey", MethodAttributes.Static | MethodAttributes.Private,
                                       module.TypeSystem.Boolean);
    for (int index = 0; index < 2; index++)
        aliases.Parameters.Add(new ParameterDefinition(getKey.Parameters[0].ParameterType));
    update.DeclaringType.Methods.Add(aliases);
    var il = aliases.Body.GetILProcessor();
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Call, getKey);
    il.Emit(OpCodes.Ldarg_1);
    il.Emit(OpCodes.Call, getKey);
    il.Emit(OpCodes.Or);
    il.Emit(OpCodes.Ret);

    il = update.Body.GetILProcessor();
    foreach (var (original, alternative) in new[] { (119, 32), (120, 306) }) // W/Space, X/LeftControl
    {
        var call = update.Body.Instructions.Single(instruction =>
            instruction.Operand is MethodReference target && target.FullName == getKey.FullName &&
            (instruction.Previous.OpCode == OpCodes.Ldc_I4_S && (sbyte)instruction.Previous.Operand == original ||
             instruction.Previous.OpCode == OpCodes.Ldc_I4 && (int)instruction.Previous.Operand == original));
        il.InsertBefore(call, il.Create(OpCodes.Ldc_I4, alternative));
        call.Operand = aliases;
    }
}

static bool CallsAndroid(MethodDefinition method) =>
    method.HasBody && method.Body.Instructions.Any(instruction =>
        instruction.Operand is MethodReference call &&
        (call.DeclaringType.FullName == "UnityEngine.AndroidJNI" ||
         call.DeclaringType.FullName.StartsWith("UnityEngine.AndroidJava", StringComparison.Ordinal)));

static void ReplaceAndroidCall(MethodDefinition method)
{
    object fallback = method.FullName switch
    {
        "System.String AndroidPlugin.Core::get_PackageName()" => "com.magmamobile.game.Fireman",
        "System.String AndroidPlugin.Core::get_AppVersionName()" => "1.0.4",
        "System.Int32 AndroidPlugin.Core::get_AppVersionCode()" => 104,
        "System.Single AndroidPlugin.Core::get_ScreenDensity()" => 1f,
        "AndroidPlugin.Inapp/State AndroidPlugin.Inapp::get_CurrentState()" => 2, // NotAvailable
        _ => null
    };
    ReturnValue(method, fallback);
}

static void ReturnValue(MethodDefinition method, object fallback)
{
    var body = new MethodBody(method);
    method.Body = body;
    var il = body.GetILProcessor();
    switch (fallback)
    {
        case string text: il.Emit(OpCodes.Ldstr, text); break;
        case int number: il.Emit(OpCodes.Ldc_I4, number); break;
        case float number: il.Emit(OpCodes.Ldc_R4, number); break;
        default:
            var type = method.ReturnType;
            if (type.MetadataType == MetadataType.Void)
                break;
            if (type.MetadataType == MetadataType.String)
                il.Emit(OpCodes.Ldstr, "");
            else if (type.IsValueType)
            {
                var local = new VariableDefinition(type);
                body.Variables.Add(local);
                il.Emit(OpCodes.Ldloca, local);
                il.Emit(OpCodes.Initobj, type);
                il.Emit(OpCodes.Ldloc, local);
            }
            else
                il.Emit(OpCodes.Ldnull);
            break;
    }
    il.Emit(OpCodes.Ret);
}
