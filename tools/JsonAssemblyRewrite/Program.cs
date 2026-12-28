using Mono.Cecil;

if (args.Length != 3)
{
    Console.Error.WriteLine("Usage: JsonAssemblyRewrite <input.dll> <output.dll> <new-assembly-name>");
    return 2;
}

var input = Path.GetFullPath(args[0]);
var output = Path.GetFullPath(args[1]);
var newName = args[2].Trim();
if (!File.Exists(input)) throw new FileNotFoundException("Input assembly not found.", input);
if (string.IsNullOrWhiteSpace(newName) || newName.Contains('.') == false)
    throw new ArgumentException("The new assembly name must be a dotted identifier.", nameof(newName));

Directory.CreateDirectory(Path.GetDirectoryName(output)!);
using var assembly = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { ReadSymbols = false });
var oldName = assembly.Name.Name;
assembly.Name.Name = newName;
assembly.Name.PublicKey = Array.Empty<byte>();
assembly.MainModule.Attributes &= ~ModuleAttributes.StrongNameSigned;
assembly.MainModule.Name = Path.GetFileName(output);

foreach (var reference in assembly.MainModule.AssemblyReferences.Where(reference => reference.Name == oldName))
{
    reference.Name = newName;
    reference.PublicKey = Array.Empty<byte>();
}

assembly.Write(output, new WriterParameters { WriteSymbols = false });
Console.WriteLine($"Rewrote {oldName} as {newName}: {output}");
return 0;
