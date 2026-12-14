using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class DesktopPatch
{
    public static void Install(string managed, string extension)
    {
        string path = Path.Combine(managed, "Assembly-CSharp.dll");
        using var game = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { InMemory = true });
        using var desktop = AssemblyDefinition.ReadAssembly(extension, new ReaderParameters { InMemory = true });
        var module = game.MainModule;
        var hooks = desktop.MainModule.GetType("FiremanDesktop.Hooks");

        // The stripped runtime lacks the attributes needed for the C# compiler
        // to emit P/Invoke metadata, although Mono can execute those methods.
        var libc = new ModuleReference("libc.so.6");
        desktop.MainModule.ModuleReferences.Add(libc);
        foreach (var native in desktop.MainModule.GetType("FiremanDesktop.LanSocket").Methods)
        {
            var marker = native.CustomAttributes.SingleOrDefault(attribute =>
                attribute.AttributeType.FullName == "FiremanDesktop.LibcAttribute");
            if (marker == null) continue;
            string entry = marker.ConstructorArguments.Count == 0
                ? native.Name : (string)marker.ConstructorArguments[0].Value;
            native.IsPInvokeImpl = true;
            native.IsPreserveSig = true;
            native.PInvokeInfo = new PInvokeInfo(PInvokeAttributes.CallConvCdecl | PInvokeAttributes.SupportsLastError,
                entry, libc);
            native.CustomAttributes.Remove(marker);
        }

        string installed = Path.Combine(managed, "FiremanDesktop.dll");
        if (module.AssemblyReferences.Any(reference => reference.Name == desktop.Name.Name))
        {
            desktop.Write(installed);
            return;
        }

        MethodDefinition Method(string type, string name) =>
            module.GetType(type).Methods.Single(method => method.Name == name);
        MethodReference Hook(string name) =>
            module.ImportReference(hooks.Methods.Single(method => method.Name == name));

        void AtStart(MethodDefinition method, string name, params OpCode[] arguments)
        {
            var il = method.Body.GetILProcessor();
            var first = method.Body.Instructions[0];
            foreach (var arg in arguments)
                il.InsertBefore(first, il.Create(arg));
            il.InsertBefore(first, il.Create(OpCodes.Call, Hook(name)));
        }

        void ReplaceCall(MethodDefinition method, string declaring, string name, string hook,
                         bool instanceArgument = false)
        {
            var il = method.Body.GetILProcessor();
            foreach (var instruction in method.Body.Instructions.ToArray())
            {
                if (instruction.Operand is not MethodReference target ||
                    target.DeclaringType.FullName != declaring || target.Name != name)
                    continue;
                if (instanceArgument)
                    il.InsertBefore(instruction, il.Create(OpCodes.Ldarg_0));
                instruction.OpCode = OpCodes.Call;
                instruction.Operand = Hook(hook);
            }
        }

        void WhenHandled(MethodDefinition method, string hook, params OpCode[] arguments)
        {
            var il = method.Body.GetILProcessor();
            var first = method.Body.Instructions[0];
            AtStart(method, hook, arguments);
            il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
            il.InsertBefore(first, il.Create(OpCodes.Ret));
        }

        void BeforeReturn(MethodDefinition method, string hook, bool instanceArgument = false)
        {
            var il = method.Body.GetILProcessor();
            foreach (var ret in method.Body.Instructions.Where(item => item.OpCode == OpCodes.Ret).ToArray())
            {
                // Branches targeting the original return must run the hook as well.
                ret.OpCode = instanceArgument ? OpCodes.Ldarg_0 : OpCodes.Call;
                ret.Operand = instanceArgument ? null : Hook(hook);
                var last = ret;
                if (instanceArgument)
                {
                    last = il.Create(OpCodes.Call, Hook(hook));
                    il.InsertAfter(ret, last);
                }
                il.InsertAfter(last, il.Create(OpCodes.Ret));
            }
        }

        BeforeReturn(Method("VarsManager", "Start"), "Install");
        ReplaceCall(Method("MenusManager", "Update"), "Input", "GetKeyUp", "MenuKeyUp");
        WhenHandled(Method("MenusManager", "OnClickBtnSettings"), "OpenSettings");
        WhenHandled(Method("MenusManager", "btnShowSettings"), "OpenSettings");
        ReplaceCall(Method("GameManager", "Update"), "Input", "GetKeyDown", "GameKeyDown");
        WhenHandled(Method("GameManager", "btnPause"), "OpenPause", OpCodes.Ldarg_0);
        WhenHandled(Method("GameManager", "OnApplicationPause"), "FocusPause", OpCodes.Ldarg_0, OpCodes.Ldarg_1);
        WhenHandled(Method("UICamera", "Update"), "BlockNativeInput");
        BeforeReturn(Method("GameManager", "showControls"), "TouchOverlay", true);

        var language = Method("TextManager", "SetCurrentLanguage");
        var languageIl = language.Body.GetILProcessor();
        var languageStart = language.Body.Instructions[0];
        languageIl.InsertBefore(languageStart, languageIl.Create(OpCodes.Ldsflda,
            language.DeclaringType.Fields.Single(field => field.Name == "_lang")));
        languageIl.InsertBefore(languageStart, languageIl.Create(OpCodes.Call, Hook("SetLanguage")));
        languageIl.InsertBefore(languageStart, languageIl.Create(OpCodes.Brfalse, languageStart));
        languageIl.InsertBefore(languageStart, languageIl.Create(OpCodes.Ret));

        var audio = module.GetType("UnityEngine.AudioPlayerEx");
        foreach (var method in audio.Methods.Where(method => method.HasBody))
        {
            string scale = method.Name == "playSound" ? "ScaleSound" : "ScaleMusic";
            if (method.Name == "Initialize") continue;
            var il = method.Body.GetILProcessor();
            foreach (var instruction in method.Body.Instructions.ToArray())
                if (instruction.Operand is MethodReference call && call.DeclaringType.FullName == "UnityEngine.AudioSource"
                    && call.Name == "set_volume")
                    il.InsertBefore(instruction, il.Create(OpCodes.Call, Hook(scale)));
        }
        var initializeAudio = Method("UnityEngine.AudioPlayerEx", "Initialize");
        var audioIl = initializeAudio.Body.GetILProcessor();
        var audioSources = audio.Fields.Single(field => field.Name == "listAudio");
        foreach (var ret in initializeAudio.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToArray())
        {
            ret.OpCode = OpCodes.Ldsfld;
            ret.Operand = audioSources;
            var call = audioIl.Create(OpCodes.Call, Hook("StoreSources"));
            audioIl.InsertAfter(ret, call);
            audioIl.InsertAfter(call, audioIl.Create(OpCodes.Ret));
        }
        WhenHandled(Method("GameManager", "finishLevel"), "Finish", OpCodes.Ldarg_0);
        BeforeReturn(Method("GameManager", "Start"), "LevelStarted", true);
        var loader = Method("LevelLoader", "loadLevel");
        ReplaceCall(loader, "UnityEngine.TextAsset", "get_bytes", "LevelBytes");

        foreach (var method in module.GetType("LevelLoader").Methods.Where(method => method.HasBody))
        {
            ReplaceCall(method, "VarsManager", "getSecret", "HasSecret");
            ReplaceCall(method, "VarsManager", "getPetSkin", "PetSkin");
        }
        ReplaceCall(Method("GameManager", "Start"), "VarsManager", "getPetSkin", "PetSkin");

        var player = Method("Pompier", "Update");
        var playerIl = player.Body.GetILProcessor();
        var telemetryFields = new[] { "reserveWater", "dead", "useTheWater" }.Select(name =>
            player.DeclaringType.Fields.Single(field => field.Name == name)).ToArray();
        foreach (var ret in player.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToArray())
        {
            ret.OpCode = OpCodes.Ldarg_0;
            var last = ret;
            foreach (var field in telemetryFields)
            {
                var load = playerIl.Create(OpCodes.Ldarg_0);
                var get = playerIl.Create(OpCodes.Ldfld, field);
                playerIl.InsertAfter(last, load);
                playerIl.InsertAfter(load, get);
                last = get;
            }
            var call = playerIl.Create(OpCodes.Call, Hook("PlayerTelemetry"));
            playerIl.InsertAfter(last, call);
            playerIl.InsertAfter(call, playerIl.Create(OpCodes.Ret));
        }
        WhenHandled(player, "GuestWorld");
        ReplaceCall(player, "Input", "GetKey", "PlayerKey", true);
        ReplaceCall(player, "Pompier", "GetActionKey", "PlayerKeyWithAlias", true);
        ReplaceCall(player, "GameManager", "restart", "PlayerDeath", true);
        var spray = Method("Pompier", "Pistolet");
        var nextPerPlayer = new FieldDefinition("desktopNextShoot", FieldAttributes.Private, module.TypeSystem.Single);
        spray.DeclaringType.Fields.Add(nextPerPlayer);
        var sprayIl = spray.Body.GetILProcessor();
        foreach (var instruction in spray.Body.Instructions.ToArray())
        {
            if (instruction.Operand is not FieldReference field || field.Name != "nextShoot")
                continue;
            if (instruction.OpCode == OpCodes.Ldsfld)
            {
                instruction.OpCode = OpCodes.Ldarg_0;
                instruction.Operand = null;
                sprayIl.InsertAfter(instruction, sprayIl.Create(OpCodes.Ldfld, nextPerPlayer));
            }
            else
            {
                var value = new VariableDefinition(module.TypeSystem.Single);
                spray.Body.Variables.Add(value);
                instruction.OpCode = OpCodes.Stloc;
                instruction.Operand = value;
                var loadThis = sprayIl.Create(OpCodes.Ldarg_0);
                var loadValue = sprayIl.Create(OpCodes.Ldloc, value);
                sprayIl.InsertAfter(instruction, loadThis);
                sprayIl.InsertAfter(loadThis, loadValue);
                sprayIl.InsertAfter(loadValue, sprayIl.Create(OpCodes.Stfld, nextPerPlayer));
            }
        }

        string[] replicas = { "BaseEntity", "Borne", "Exit", "Victim", "Coin", "Tank", "Ennemi1",
            "Ennemi2", "Ennemi3", "Ennemi4", "Ennemi5", "Ennemi6", "Boss1", "BubbleBlast",
            "BubbleBlastBubble", "Goutte", "Projectile", "Projectile2", "Teleporter", "Pic",
            "EventBloc", "ObjetCache", "BlocSwitch", "UpDown", "Truc" };
        foreach (string type in replicas)
        {
            foreach (var method in module.GetType(type).Methods.Where(method =>
                method.HasBody && !method.IsStatic && !method.IsConstructor).ToArray())
            {
                if (method.Name == "Update" || method.Name.StartsWith("OnCollision", StringComparison.Ordinal)
                    || method.Name.StartsWith("OnTrigger", StringComparison.Ordinal))
                    WhenHandled(method, "GuestWorld");
                if (type != "UpDown" && type != "Truc")
                    ReplaceCall(method, "GameManager", "get_Player1", "NearestPlayer", true);
                var il = method.Body.GetILProcessor();
                foreach (var instruction in method.Body.Instructions.ToArray())
                {
                    if (instruction.Operand is MethodReference getter &&
                        getter.DeclaringType.FullName == "UnityEngine.Transform" && getter.Name == "get_position" &&
                        method.Body.Instructions.Take(method.Body.Instructions.IndexOf(instruction)).Reverse().Take(9)
                            .Any(item => item.Operand is FieldReference field && field.Name == "mainCamera"))
                    {
                        var subject = il.Create(OpCodes.Ldarg_0);
                        il.InsertAfter(instruction, subject);
                        il.InsertAfter(subject, il.Create(OpCodes.Call, Hook("SimulationCamera")));
                        break;
                    }
                }
            }
        }

        WhenHandled(Method("UpDown", "OnCollisionStay"), "PlatformContact", OpCodes.Ldarg_0, OpCodes.Ldarg_1, OpCodes.Ldc_I4_1);
        WhenHandled(Method("UpDown", "OnCollisionExit"), "PlatformContact", OpCodes.Ldarg_0, OpCodes.Ldarg_1, OpCodes.Ldc_I4_0);

        foreach (string name in new[] { "setAchievement", "setSecret", "setObjetCache", "setProgression", "setStars",
                                       "addCoins", "addXp" })
            WhenHandled(Method("VarsManager", name), "IsSideRound");

        string temporary = path + ".desktop";
        game.Write(temporary);
        desktop.Write(installed);
        File.Move(temporary, path, true);
    }
}
