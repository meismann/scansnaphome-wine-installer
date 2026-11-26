// Patches PfuSshMain.exe so that FoldersManager.GetUncPath no longer asks WMI:
//   original: new ManagementObject { Path = new ManagementPath("Win32_LogicalDisk='<path>'") } ...
//   patched:  return path;
// Wine's WMI rejects that object path, set_Path throws ArgumentOutOfRangeException outside the
// method's try block, and ScanSnap Home shows "An unexpected error has occurred" and quits, e.g.
// when the mouse rests on a folder in the folder list. On Windows the method returns the path
// unchanged for every drive that is not a network drive, which is all Wine has.
//
// Usage: UncPathPatch.exe <in> <out>
//   exit code 0 = patched, 1 = already patched, other = error
// Build: csc /r:Mono.Cecil.dll /out:UncPathPatch.exe UncPathPatch.cs
using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class UncPathPatch
{
    const string TypeName = "Pfu.ScanSnap.Home.UI.Models.FoldersManager";
    const string MethodName = "GetUncPath";

    static int Main(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("usage: <in> <out>");
            return 2;
        }
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0])));
        var mod = ModuleDefinition.ReadModule(args[0], new ReaderParameters { AssemblyResolver = resolver });
        var method = mod.GetType(TypeName).Methods.Single(m => m.Name == MethodName
            && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.String"
            && m.ReturnType.FullName == "System.String");
        var body = method.Body;
        if (!body.Instructions.Any(i => i.Operand is MethodReference
            && ((MethodReference)i.Operand).DeclaringType.FullName == "System.Management.ManagementObject"))
        {
            Console.WriteLine("already patched");
            return 1;
        }

        body.ExceptionHandlers.Clear();
        body.Instructions.Clear();
        body.Variables.Clear();
        body.InitLocals = false;
        var il = body.GetILProcessor();
        il.Append(il.Create(method.IsStatic ? OpCodes.Ldarg_0 : OpCodes.Ldarg_1));
        il.Append(il.Create(OpCodes.Ret));
        mod.Write(args[1]);
        Console.WriteLine("patched");
        return 0;
    }
}
