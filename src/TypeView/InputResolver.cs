using System.Xml.Linq;

namespace TypeView;

/// <summary>Turns the command-line input (a folder or a .slnx file) into projects with their .cs files.</summary>
public static class InputResolver
{
    private static readonly string[] IgnoredDirs = ["bin", "obj", ".git", ".vs", "node_modules"];

    public static IReadOnlyList<ProjectSources> Resolve(string input)
    {
        var full = Path.GetFullPath(input);
        List<string> projectFiles;
        string root;

        if (File.Exists(full) && full.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
        {
            root = Path.GetDirectoryName(full)!;
            projectFiles = XDocument.Load(full)
                .Descendants("Project")
                .Select(p => (string?)p.Attribute("Path"))
                .OfType<string>()
                .Where(p => p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                .Select(p => Path.GetFullPath(Path.Combine(root, p.Replace('\\', Path.DirectorySeparatorChar))))
                .Where(File.Exists)
                .ToList();
        }
        else if (Directory.Exists(full))
        {
            root = full;
            projectFiles = Directory.EnumerateFiles(full, "*.csproj", SearchOption.AllDirectories)
                .Where(p => !IsIgnored(root, p))
                .ToList();
        }
        else
        {
            throw new ArgumentException($"Not a folder or .slnx file: {full}");
        }

        var projects = projectFiles
            .Select(p => (Name: Path.GetFileNameWithoutExtension(p), Dir: Path.GetDirectoryName(p)!))
            .ToList();

        // A plain folder of .cs files with no .csproj is still a valid input.
        if (projects.Count == 0 && Directory.Exists(full))
            projects.Add((new DirectoryInfo(full).Name, full));

        var result = new List<ProjectSources>();
        foreach (var (name, dir) in projects.OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            var nested = projects.Where(p => p.Dir != dir && IsUnder(p.Dir, dir)).Select(p => p.Dir).ToList();
            var files = Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !IsIgnored(dir, f) && !nested.Any(n => IsUnder(f, n)))
                .Order(StringComparer.Ordinal)
                .ToList();
            result.Add(new ProjectSources(name, dir, files));
        }
        return result;
    }

    private static bool IsIgnored(string root, string path) =>
        Path.GetRelativePath(root, path)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(segment => IgnoredDirs.Contains(segment, StringComparer.OrdinalIgnoreCase));

    private static bool IsUnder(string path, string dir) =>
        path.StartsWith(dir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
