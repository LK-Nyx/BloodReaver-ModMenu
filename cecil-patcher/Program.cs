using System;
using System.IO;
using System.Linq;
using Mono.Cecil;

class Program
{
    static void Main(string[] args)
    {
        string input = args[0], output = args.Length > 1 ? args[1] : input;
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(input));
        string gameDir = Environment.GetEnvironmentVariable("GAME_DIR") ?? "";
        if (!string.IsNullOrEmpty(gameDir))
        {
            resolver.AddSearchDirectory(Path.Combine(gameDir, "BepInEx", "core"));
            resolver.AddSearchDirectory(Path.Combine(gameDir, "BloodReaver_Data", "Managed"));
        }

        using (var asm = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { AssemblyResolver = resolver }))
        {
            var mod = asm.MainModule;
            var boot = mod.Types.FirstOrDefault(t => t.Name == "BRConfigBootstrap");
            if (boot == null) { Console.Error.WriteLine("Type not found"); return; }

            var bepinRef = AssemblyNameReference.Parse("BepInEx.Unity.Mono");
            if (!mod.AssemblyReferences.Any(r => r.Name == "BepInEx.Unity.Mono"))
                mod.AssemblyReferences.Add(bepinRef);

            var be = resolver.Resolve(bepinRef);
            var bup = be.MainModule.Types.FirstOrDefault(t => t.Name == "BaseUnityPlugin");
            boot.BaseType = mod.ImportReference(bup);
            Console.WriteLine("Base → BaseUnityPlugin");

            var bcRef = AssemblyNameReference.Parse("BepInEx.Core");
            if (!mod.AssemblyReferences.Any(r => r.Name == "BepInEx.Core"))
                mod.AssemblyReferences.Add(bcRef);

            var bc = resolver.Resolve(bcRef);
            var attr = bc.MainModule.Types.FirstOrDefault(t => t.FullName == "BepInEx.BepInPlugin");
            var ctor = attr.Methods.First(m => m.IsConstructor && m.Parameters.Count == 3);
            var ca = new CustomAttribute(mod.ImportReference(ctor));
            ca.ConstructorArguments.Add(new CustomAttributeArgument(mod.TypeSystem.String, "dev.kittens.bloodreaver.config"));
            ca.ConstructorArguments.Add(new CustomAttributeArgument(mod.TypeSystem.String, "BRC Mod Menu"));
            ca.ConstructorArguments.Add(new CustomAttributeArgument(mod.TypeSystem.String, "1.0.0"));
            boot.CustomAttributes.Add(ca);
            Console.WriteLine("Added [BepInPlugin]");

            asm.Write(output);
            Console.WriteLine($"OK: {output}");
        }
    }
}
