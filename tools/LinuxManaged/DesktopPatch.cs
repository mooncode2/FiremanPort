using Mono.Cecil;
using Mono.Cecil.Cil;

static class DesktopPatch
{
    public static void Apply(string managed, string desktop, bool mac)
    {
        string path = Path.Combine(managed, "Assembly-CSharp.dll");
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(managed);
        using var game = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { InMemory = true, AssemblyResolver = resolver });
        using var extension = AssemblyDefinition.ReadAssembly(desktop);
        var native = extension.MainModule.GetType("Native");
        // libSystem is already loaded by the Mac player. __Internal also works
        // when system dylibs are only present in the dyld shared cache.
        if (mac != native.Methods.Any(m => m.Name == "accept"))
            throw new InvalidDataException("Wrong desktop platform for native bindings");
        var libc = new ModuleReference(mac ? "__Internal" : "libc.so.6");
        extension.MainModule.ModuleReferences.Add(libc);
        foreach (var method in native.Methods.Where(m => m.IsStatic && !m.IsConstructor))
        {
            string symbol = method.Name;
            if (mac && symbol is "opendir" or "readdir") symbol += "$INODE64";
            method.PInvokeInfo = new PInvokeInfo(PInvokeAttributes.CallConvCdecl, symbol, libc);
            method.IsPInvokeImpl = true;
            method.IsPreserveSig = true;
        }
        extension.Write(Path.Combine(managed, "FiremanDesktop.dll.tmp"));
        File.Move(Path.Combine(managed, "FiremanDesktop.dll.tmp"), Path.Combine(managed, "FiremanDesktop.dll"), true);
        var module = game.MainModule;
        bool installed = module.AssemblyReferences.Any(r => r.Name == extension.Name.Name);
        MethodReference Hook(string name) => module.ImportReference(
            extension.MainModule.GetType("FiremanDesktop").Methods.Single(m => m.Name == name));
        MethodDefinition Get(string type, string name) => module.GetType(type).Methods.Single(m => m.Name == name);
        void Before(string type, string name, string hook, bool guard = true)
        {
            var body = Get(type, name).Body;
            var first = body.Instructions[0];
            var il = body.GetILProcessor();
            il.InsertBefore(first, il.Create(OpCodes.Call, Hook(hook)));
            if (!guard) return;
            il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
            il.InsertBefore(first, il.Create(OpCodes.Ret));
        }
        var locale = Get("TextManager", "SetCurrentLanguage");
        bool addLocale = !locale.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "LanguageCode" });
        if (addLocale)
        {
            locale.Body = new MethodBody(locale);
            var il = locale.Body.GetILProcessor();
            il.Emit(OpCodes.Call, Hook("LanguageCode"));
            il.Emit(OpCodes.Stsfld, locale.DeclaringType.Fields.Single(f => f.Name == "_lang"));
            il.Emit(OpCodes.Ret);
            var init = Get("TextManager", ".cctor").Body;
            var store = init.Instructions.Single(i => i.OpCode == OpCodes.Stsfld && i.Operand is FieldReference { Name: "_current" });
            init.GetILProcessor().InsertBefore(store, Instruction.Create(OpCodes.Call, Hook("LocalizeTable")));
            var translated = Get("UILabelTranslation", "Start").Body;
            var begin = translated.Instructions[0];
            translated.GetILProcessor().InsertBefore(begin, Instruction.Create(OpCodes.Ldarg_0));
            translated.GetILProcessor().InsertBefore(begin, Instruction.Create(OpCodes.Call, Hook("RememberLabel")));
            var caption = Get("UILabel", "set_text");
            var body = caption.Body;
            var startLabel = body.Instructions[0];
            var writer = body.GetILProcessor();
            writer.InsertBefore(startLabel, writer.Create(OpCodes.Ldarg_0));
            writer.InsertBefore(startLabel, writer.Create(OpCodes.Ldarg_1));
            writer.InsertBefore(startLabel, writer.Create(OpCodes.Call, Hook("LocalCaption")));
            writer.InsertBefore(startLabel, writer.Create(OpCodes.Starg, caption.Parameters[0]));
            var fonts = Get("ManagerFont", "Awake").Body;
            var first = fonts.Instructions[0];
            fonts.GetILProcessor().InsertBefore(first, Instruction.Create(OpCodes.Ldarg_0));
            fonts.GetILProcessor().InsertBefore(first, Instruction.Create(OpCodes.Call, Hook("RegisterFonts")));
        }
        // Upgrade previously shipped desktop builds without duplicating the original hooks.
        var update = Get("Pompier", "Update").Body;
        if (Get("GameManager", "newProjectile").Body.Instructions.Any(i =>
                i.Operand is MethodReference { Name: "TrackEffect" })) { if (addLocale) Save(); return; }
        // Each firefighter owns their cooldown, including local co-op.
        var gun = Get("Pompier", "Pistolet");
        var shot = new FieldDefinition("nextDesktopShot", FieldAttributes.Private | FieldAttributes.NotSerialized, module.TypeSystem.Single);
        gun.DeclaringType.Fields.Add(shot);
        var temp = new VariableDefinition(module.TypeSystem.Single);
        gun.Body.Variables.Add(temp);
        var gunIL = gun.Body.GetILProcessor();
        foreach (var op in gun.Body.Instructions.Where(i => i.Operand is FieldReference { Name: "nextShoot" }).ToArray())
        {
            if (op.OpCode == OpCodes.Ldsfld)
            {
                op.OpCode = OpCodes.Ldarg_0;
                op.Operand = null;
                gunIL.InsertAfter(op, gunIL.Create(OpCodes.Ldfld, shot));
            }
            else if (op.OpCode == OpCodes.Stsfld)
            {
                var next = op.Next;
                op.OpCode = OpCodes.Stloc;
                op.Operand = temp;
                gunIL.InsertBefore(next, gunIL.Create(OpCodes.Ldarg_0));
                gunIL.InsertBefore(next, gunIL.Create(OpCodes.Ldloc, temp));
                gunIL.InsertBefore(next, gunIL.Create(OpCodes.Stfld, shot));
            }
            else throw new InvalidDataException("Unknown cooldown access");
        }
        foreach (var method in module.GetType("LevelLoader").Methods.Where(m => m.HasBody))
            foreach (var op in method.Body.Instructions)
                if (op.Operand is MethodReference { Name: "getSecret" }) op.Operand = Hook("RoomSecret");
        foreach (var factory in new[] { Get("GameManager", "newProjectile"), Get("LevelLoader", "add_Projectile2"), Get("Fire", "create") })
        {
            var il = factory.Body.GetILProcessor();
            var ret = factory.Body.Instructions.Last();
            il.InsertBefore(ret, il.Create(OpCodes.Dup));
            il.InsertBefore(ret, il.Create(OpCodes.Call, Hook("TrackEffect")));
        }
        Before("Pompier", "laMort", "BlockLocalDeath");
        foreach (var type in "Projectile Projectile2 Ennemi1 Ennemi2 Ennemi3 Ennemi4 Ennemi5 Ennemi6 Boss1 BubbleBlast".Split(' '))
            foreach (var method in module.GetType(type).Methods.Where(m => m.HasBody && !m.IsStatic &&
                         m.Name is "Update" or "Die" or "OnCollisionEnter" or "OnCollisionStay" or "OnGoutteHit"))
            {
                if (method.Name != "OnGoutteHit") { Before(type, method.Name, "GuestWorld"); continue; }
                var first = method.Body.Instructions[0];
                var il = method.Body.GetILProcessor();
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_1));
                il.InsertBefore(first, il.Create(OpCodes.Call, Hook("PreviewHit")));
                il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
                il.InsertBefore(first, il.Create(OpCodes.Ret));
            }
        if (Get("GameManager", "newCoin").Body.Instructions.Any(i =>
                i.Operand is MethodReference { Name: "RegisterDrop" })) { Save(); return; }
        foreach (string factory in new[] { "newCoin", "newTank" })
        {
            var method = Get("GameManager", factory);
            var il = method.Body.GetILProcessor();
            var ret = method.Body.Instructions.Last();
            il.InsertBefore(ret, il.Create(OpCodes.Dup));
            il.InsertBefore(ret, il.Create(OpCodes.Ldarg, method.Parameters[4]));
            il.InsertBefore(ret, il.Create(OpCodes.Call, Hook("RegisterDrop")));
        }
        // The factory already initializes the item. Coin.Start would reset the
        // first pooled bonus to a single coin and re-enable guest physics.
        Before("Coin", "Start", "Networked");
        Before("Coin", "Update", "GuestWorld");
        Before("Tank", "Update", "GuestWorld");
        Before("GameManager", "GiveBonus", "GuestWorld");
        Before("UpDown", "Update", "GuestWorld");
        Before("Victim", "Update", "GuestWorld");
        Before("ObjetCache", "Update", "GuestWorld");
        if (update.Instructions.Any(i => i.Operand is MethodReference { Name: "SkipCamera" }))
        {
            Save();
            return;
        }
        var index = update.Instructions.Single(i => i.Operand is FieldReference { Name: "mainCamera" }).Previous.Previous;
        if (index.Operand is not FieldReference { Name: "playerIndex" } ||
            index.Next.OpCode.FlowControl != FlowControl.Cond_Branch)
            throw new InvalidDataException("Unexpected Pompier camera branch");
        update.GetILProcessor().InsertAfter(index, Instruction.Create(OpCodes.Call, Hook("SkipCamera")));

        var exit = Get("Exit", "Update").Body;
        var start = exit.Instructions[0];
        var exitIL = exit.GetILProcessor();
        exitIL.InsertBefore(start, exitIL.Create(OpCodes.Ldarg_0));
        exitIL.InsertBefore(start, exitIL.Create(OpCodes.Call, Hook("TeamExit")));
        exitIL.InsertBefore(start, exitIL.Create(OpCodes.Brfalse, start));
        exitIL.InsertBefore(start, exitIL.Create(OpCodes.Ret));

        var origin = Hook("ActivityOrigin");
        foreach (var type in "BaseEntity Borne Boss1 BubbleBlast Coin Ennemi2 Ennemi3 Ennemi4 Ennemi5 Ennemi6 EventBloc Goutte ObjetCache Tank Teleporter Victim".Split(' '))
        {
            var body = Get(type, type == "BaseEntity" ? "Cull" : "Update").Body;
            var transform = body.Instructions.Single(i => i.Operand is FieldReference { Name: "mainCamera" }).Next;
            if (transform.Operand is not MethodReference { Name: "get_transform" })
                throw new InvalidDataException("Unexpected visibility check in " + type);
            body.GetILProcessor().InsertBefore(transform, Instruction.Create(OpCodes.Ldarg_0));
            transform.OpCode = OpCodes.Call;
            transform.Operand = origin;
        }
        var decor = Get("GameManager", "LateUpdate").Body;
        var range = Hook("DecorRange");
        foreach (var ins in decor.Instructions.ToArray())
            if (ins.Operand is FieldReference { Name: "tailleZoneX" or "tailleZoneY" })
                decor.GetILProcessor().InsertAfter(ins, Instruction.Create(OpCodes.Call, range));

        void Save()
        {
            game.Write(path + ".tmp");
            File.Move(path + ".tmp", path, true);
        }
        if (installed) { Save(); return; }
        Before("MenusManager", "Start", "Menu", false);
        Before("MenusManager", "OnClickBtnSettings", "OpenSettings");
        Before("MenusManager", "btnShowSettings", "OpenSettings");
        Before("MenusManager", "Update", "Blocked");
        Before("UICamera", "Update", "Blocked");
        Before("GameManager", "Update", "BlockGame");
        Before("GameManager", "finishLevel", "Finish");
        Before("GameManager", "btnHome", "Home");
        Before("GameManager", "btnRetry", "Retry");
        Before("GameManager", "btnNext", "Next");
        Before("GameManager", "btnShop", "Special");
        Before("GameManager", "OnApplicationPause", "Networked");
        Before("VarsManager", "setSecret", "Sandbox");
        Before("VarsManager", "setObjetCache", "Sandbox");
        var load = Get("LevelLoader", "loadLevel").Body;
        var bytes = load.Instructions.Single(i => i.Operand is MethodReference m && m.Name == "get_bytes");
        load.GetILProcessor().InsertAfter(bytes, Instruction.Create(OpCodes.Call, Hook("MapBytes")));
        var input = Hook("Key");
        foreach (var ins in update.Instructions.ToArray())
        {
            if (ins.Operand is not MethodReference call) continue;
            if (call.FullName == Get("Input", "GetKey").FullName) ins.Operand = input;
            if (call.Name == "GetActionKey") ins.Operand = Hook("Alias");
            if (call.Name == "restart")
            {
                update.GetILProcessor().InsertBefore(ins, Instruction.Create(OpCodes.Ldarg_0));
                ins.OpCode = OpCodes.Call;
                ins.Operand = Hook("Respawn");
            }
        }
        // Fireman's original proximity tests hardcode the lead player.
        var nearest = Hook("Nearest");
        foreach (var type in "Coin Tank Victim Exit Teleporter BlocSwitch Pic Projectile Projectile2 Ennemi1 Ennemi2 Ennemi3 Ennemi4 Ennemi5 Ennemi6 Boss1 EventBloc ObjetCache".Split(' '))
            foreach (var method in module.GetType(type).Methods.Where(m => m.HasBody && !m.IsStatic))
            {
                var il = method.Body.GetILProcessor();
                foreach (var ins in method.Body.Instructions.ToArray())
                {
                    if (ins.Operand is not MethodReference { Name: "get_Player1" }) continue;
                    il.InsertBefore(ins, il.Create(OpCodes.Ldarg_0));
                    ins.OpCode = OpCodes.Call;
                    ins.Operand = nearest;
                }
            }
        foreach (var method in module.GetType("UnityEngine.AudioPlayerEx").Methods.Where(m => m.HasBody))
            foreach (var ins in method.Body.Instructions)
            {
                if (ins.Operand is not MethodReference { Name: "set_volume" }) continue;
                ins.OpCode = OpCodes.Call;
                ins.Operand = Hook(method.Name == "playSound" ? "EffectsVolume" : "MusicVolume");
            }
        Save();
    }
}
