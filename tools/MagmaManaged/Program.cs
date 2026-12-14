using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 3)
    throw new ArgumentException("Usage: MagmaManaged <Managed directory> <package name> <game version>");

string managed = args[0];
string package = args[1];
string version = args[2];

string enginePath = Path.Combine(managed, "UnityEngine.dll");
using (var engine = ModuleDefinition.ReadModule(enginePath, new ReaderParameters { InMemory = true }))
{
    // The desktop engine contains an unused WebPlayer call absent from Android mscorlib.
    var initializer = Find(engine.GetType("UnityEngine.ClassLibraryInitializer"), "Init");
    var webOnly = initializer?.Body.Instructions.SingleOrDefault(instruction =>
        instruction.Operand is MethodReference call && call.Name == "set_DefaultSurrogateSelector"
        && call.Parameters.Count == 1 && !call.HasThis);
    if (webOnly != null)
    {
        webOnly.OpCode = OpCodes.Pop;
        webOnly.Operand = null;
        engine.Write(enginePath);
    }
}

foreach (var assembly in Directory.EnumerateFiles(managed, "Assembly-*.dll").Order())
{
    using var module = ModuleDefinition.ReadModule(assembly, new ReaderParameters { InMemory = true });
    int stubs = 0;
    foreach (var type in module.GetTypes())
    {
        foreach (var method in type.Methods.Where(UsesAndroid))
        {
            bool promoLookup = method.FullName == "System.Boolean mmusia::isPackageNameInDevice(System.String)";
            if (method.IsConstructor ||
                (!promoLookup && !type.FullName.StartsWith("AndroidPlugin.", StringComparison.Ordinal)))
            {
                Console.Error.WriteLine($"Unpatched Android call: {method.FullName}");
                continue;
            }
            StubAndroid(method, package, version);
            stubs++;
        }
    }
    if (module.GetType("MagmaLoading") is { } loading)
        SkipPromoScene(loading);
    EnableMouse(module.GetType("UICamera"));
    InstallPlatformerKeys(module);
    DisableOptionalServices(module);
    module.Write(assembly);
    Console.WriteLine($"{Path.GetFileName(assembly)}: {stubs} Android wrapper(s) adapted");
}

static MethodDefinition? Find(TypeDefinition? type, string name) =>
    type?.Methods.SingleOrDefault(method => method.Name == name && method.Parameters.Count == 0 && method.HasBody);

static bool UsesAndroid(MethodDefinition method) =>
    method.HasBody && method.Body.Instructions.Any(instruction =>
        instruction.Operand is MethodReference call
        && (call.DeclaringType.FullName == "UnityEngine.AndroidJNI"
            || call.DeclaringType.FullName.StartsWith("UnityEngine.AndroidJava", StringComparison.Ordinal)));

static void StubAndroid(MethodDefinition method, string package, string version)
{
    var il = ReplaceBody(method);
    switch (method.Name)
    {
        case "get_PackageName": il.Emit(OpCodes.Ldstr, package); break;
        case "get_AppVersionName": il.Emit(OpCodes.Ldstr, version); break;
        case "get_ScreenDensity": il.Emit(OpCodes.Ldc_R4, 1f); break;
        case "get_Locale": il.Emit(OpCodes.Ldstr, "en_US"); break;
        case "getLocale": il.Emit(OpCodes.Ldstr, "en"); break;
        case "get_Language": case "getLanguage": il.Emit(OpCodes.Ldstr, "en"); break;
        case "get_Country": case "getCountry": il.Emit(OpCodes.Ldstr, "US"); break;
        case "get_CurrentState" when method.ReturnType.FullName == "AndroidPlugin.Inapp/State":
            il.Emit(OpCodes.Ldc_I4_2); // NotAvailable
            break;
        default: EmitDefault(method, il); break;
    }
    il.Emit(OpCodes.Ret);
}

static void EmitDefault(MethodDefinition method, ILProcessor il)
{
    var type = method.ReturnType;
    if (type.MetadataType == MetadataType.Void)
        return;
    if (type.MetadataType == MetadataType.String)
        il.Emit(OpCodes.Ldstr, "");
    else if (type.IsValueType)
    {
        var local = new VariableDefinition(type);
        method.Body.Variables.Add(local);
        il.Emit(OpCodes.Ldloca, local);
        il.Emit(OpCodes.Initobj, type);
        il.Emit(OpCodes.Ldloc, local);
    }
    else
        il.Emit(OpCodes.Ldnull);
}

static ILProcessor ReplaceBody(MethodDefinition method)
{
    method.Body = new MethodBody(method);
    return method.Body.GetILProcessor();
}

static void SkipPromoScene(TypeDefinition loading)
{
    var start = Find(loading, "Start");
    var intro = loading.Fields.SingleOrDefault(field => field.Name == "IntroSceneIndex" &&
                                                       field.FieldType.MetadataType == MetadataType.Int32);
    var main = loading.Fields.SingleOrDefault(field => field.Name == "MainGameSceneIndex" &&
                                                      field.FieldType.MetadataType == MetadataType.Int32);
    if (start == null || intro == null || main == null)
        return;
    var il = start.Body.GetILProcessor();
    var entry = start.Body.Instructions[0];
    il.InsertBefore(entry, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(entry, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(entry, il.Create(OpCodes.Ldfld, main));
    il.InsertBefore(entry, il.Create(OpCodes.Stfld, intro));
}

static void EnableMouse(TypeDefinition? camera)
{
    var awake = Find(camera, "Awake");
    var useMouse = camera?.Fields.SingleOrDefault(field => field.Name == "useMouse" &&
                                                           field.FieldType.MetadataType == MetadataType.Boolean);
    if (awake == null || useMouse == null)
        return;
    var il = awake.Body.GetILProcessor();
    foreach (var ret in awake.Body.Instructions.Where(instruction => instruction.OpCode == OpCodes.Ret).ToArray())
    {
        // Overwrite the actual branch target so early returns enable mouse input as well.
        ret.OpCode = OpCodes.Ldarg_0;
        var enable = il.Create(OpCodes.Ldc_I4_1);
        var store = il.Create(OpCodes.Stfld, useMouse);
        il.InsertAfter(ret, enable);
        il.InsertAfter(enable, store);
        il.InsertAfter(store, il.Create(OpCodes.Ret));
    }
}

static void InstallPlatformerKeys(ModuleDefinition module)
{
    var input = module.GetType("PlayerInputs");
    var update = Find(input, "UpdateKeys");
    if (input == null || update?.ReturnType.MetadataType != MetadataType.Boolean)
        return;
    var opcodes = update.Body.Instructions.Select(instruction => instruction.OpCode.Code).ToArray();
    if (opcodes is not ([Code.Ldc_I4_0, Code.Ret] or
                        [Code.Ldc_I4_0, Code.Stloc_0, Code.Ldloc_0, Code.Ret]))
        return;

    var bindings = new (string Handler, int Key, string Query)[]
    {
        ("OnReleaseButtonLeft", 276, "GetKeyUp"),
        ("OnReleaseButtonRight", 275, "GetKeyUp"),
        ("OnReleaseButtonJump", 32, "GetKeyUp"),
        ("OnPressButtonLeft", 276, "GetKey"),
        ("OnPressButtonRight", 275, "GetKey"),
        ("OnPressButtonJump", 32, "GetKeyDown"),
        ("OnPressButtonFire", 306, "GetKeyDown"),
    };
    if (bindings.Any(binding => Find(input, binding.Handler)?.ReturnType.MetadataType != MetadataType.Void))
        return;
    var unity = module.AssemblyReferences.First(reference => reference.Name == "UnityEngine");
    var unityInput = new TypeReference("UnityEngine", "Input", module, unity);
    var keyCode = new TypeReference("UnityEngine", "KeyCode", module, unity, true);
    var il = ReplaceBody(update);
    foreach (var (handler, key, query) in bindings)
    {
        var readKey = new MethodReference(query, module.TypeSystem.Boolean, unityInput);
        readKey.Parameters.Add(new ParameterDefinition(keyCode));
        var next = il.Create(OpCodes.Nop);
        il.Emit(OpCodes.Ldc_I4, key);
        il.Emit(OpCodes.Call, readKey);
        il.Emit(OpCodes.Brfalse, next);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, Find(input, handler)!);
        il.Append(next);
    }
    il.Emit(OpCodes.Ldc_I4_0);
    il.Emit(OpCodes.Ret);
    Console.WriteLine("PlayerInputs: arrows, Space and Left Ctrl enabled.");
}

static void DisableOptionalServices(ModuleDefinition module)
{
    foreach (var (type, name) in new[]
    {
        ("UnityAdsHelper", "get_IsSupported"), ("UnityAdsHelper", "get_IsReady"),
        ("UnityAdsHelper", "Show"), ("UnityAdsHelper", "Initialize"),
        ("Ask4RateScreen", "CanShow"), ("MagmaIntroScreen", "StartMMUSIA"),
    })
    {
        var method = Find(module.GetType(type), name);
        if (method != null)
        {
            var il = ReplaceBody(method);
            EmitDefault(method, il);
            il.Emit(OpCodes.Ret);
        }
    }
}
