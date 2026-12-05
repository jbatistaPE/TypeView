using System.Diagnostics;
using TypeView;

const string Help = """

    TypeView — interactive class diagrams for C#, straight from the source.

    Usage
      typeview <folder | file.slnx> [-o <output>]

    Options
      -o, --output <path>   Output folder or .html file (default: typeview/index.html)
      -h, --help            Show this help

    """;

string? input = null;
var output = Path.Combine("typeview", "index.html");

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "-h" or "--help":
            Console.WriteLine(Help);
            return 0;
        case "-o" or "--output":
            if (++i >= args.Length) return Fail("Missing value for -o.");
            output = args[i];
            break;
        default:
            if (args[i].StartsWith('-')) return Fail($"Unknown option: {args[i]}{Help}");
            input = args[i];
            break;
    }
}

if (input is null) return Fail(Help);

var started = Stopwatch.StartNew();
IReadOnlyList<ProjectSources> projects;
try
{
    projects = InputResolver.Resolve(input);
}
catch (ArgumentException ex)
{
    return Fail(ex.Message);
}

var root = Directory.Exists(input) ? Path.GetFullPath(input) : Path.GetDirectoryName(Path.GetFullPath(input))!;
var warnings = new List<string>();
var declared = TypeScanner.Scan(projects, root);
if (declared.Count == 0) return Fail($"No C# types found under {root}.");

var (types, links) = LinkBuilder.Build(declared, warnings);
var data = new DiagramData("TypeView", DateTimeOffset.UtcNow.ToString("O"), root, types, links, warnings);

var outPath = Path.GetFullPath(output.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ? output : Path.Combine(output, "index.html"));
Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
var html = Emitter.EmitHtml(data, $"{new DirectoryInfo(root).Name} — TypeView");
File.WriteAllText(outPath, html);

foreach (var w in warnings) Console.Error.WriteLine($"warning: {w}");
Console.WriteLine($"{projects.Count} project(s), {declared.Count} types, {links.Count} links");
Console.WriteLine($"Diagram written to {outPath} ({html.Length / 1024} kB) in {started.ElapsedMilliseconds} ms");
return 0;

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
