using System.Text;
using BurstImage.Core;
using BurstImage.McpServer;

// Usage: burst-image-mcp --root <folder> [--root <folder> ...]
// stdout carries protocol messages only; everything else goes to stderr.
var folders = new List<string>();
for (int i = 0; i < args.Length; i += 2)
{
    if (args[i] != "--root" || i + 1 == args.Length)
    {
        Console.Error.WriteLine("Usage: burst-image-mcp --root <folder> [--root <folder> ...]");
        return 2;
    }
    folders.Add(args[i + 1]);
}

AllowedRoots roots;
try
{
    roots = new AllowedRoots(folders);
}
catch (ArgumentException e)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}

var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
using var input = new StreamReader(Console.OpenStandardInput(), utf8);
using var output = new StreamWriter(Console.OpenStandardOutput(), utf8);
new StdioServer(new ProbeSequenceTool(roots), input, output, Console.Error).Run();
return 0;
