using System.Diagnostics;
using TypeView;
using TypeView.Db;

const string Help = """

    TypeView DB — interactive database diagrams for EF Core, with a migration timeline.

    Usage
      typeview-db <folder | file.slnx> [-o <output>] [-c <DbContext>]

    Options
      -o, --output <path>     Output folder or .html file (default: typeview-db/index.html)
      -c, --context <name>    Only this DbContext (default: all found)
      -h, --help              Show this help

    """;

string? input = null;
string? contextFilter = null;
var output = Path.Combine("typeview-db", "index.html");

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
        case "-c" or "--context":
            if (++i >= args.Length) return Fail("Missing value for -c.");
            contextFilter = args[i];
            break;
        default:
            if (args[i].StartsWith('-')) return Fail($"Unknown option: {args[i]}{Help}");
            input = args[i];
            break;
    }
}

if (input is null) return Fail(Help);

var full = Path.GetFullPath(input);
// A .slnx is scanned through its folder: EF contexts and migrations are found by content, not by project.
var root = Directory.Exists(full) ? full
    : File.Exists(full) && full.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(full)!
    : null;
if (root is null) return Fail($"Not a folder or .slnx file: {full}");

var started = Stopwatch.StartNew();
var ef = EFViz.DiagramBuilder.Build(root, contextFilter);
if (ef.Contexts.Count == 0)
    return Fail("No DbContext found (classes deriving from DbContext, migration designer files or model snapshots)." +
        (contextFilter is null ? "" : $" Filter: '{contextFilter}'."));

var data = EfMapper.Map(ef);
var outPath = Path.GetFullPath(output.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ? output : Path.Combine(output, "index.html"));
Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
var html = Emitter.EmitHtml(data, $"{new DirectoryInfo(root).Name} — TypeView DB");
File.WriteAllText(outPath, html);

foreach (var w in data.Warnings) Console.Error.WriteLine($"warning: {w}");
foreach (var c in data.Contexts!)
{
    var last = c.Steps[^1];
    Console.WriteLine($"{c.Name}: {last.Types.Count} tables, {c.Steps.Count(s => s.Kind == "migration")} migration(s), model from {c.ModelSource}" +
        (c.Provider is null ? "" : $" ({c.Provider})"));
}
Console.WriteLine($"Diagram written to {outPath} ({html.Length / 1024} kB) in {started.ElapsedMilliseconds} ms");
return 0;

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
