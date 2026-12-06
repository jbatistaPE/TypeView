using System.Reflection;
using System.Text.Json;

namespace TypeView;

/// <summary>
/// Writes the final self-contained HTML file: template, styles, viewer app and
/// JSON data inlined, so it opens offline. Adapted from EFViz's Emitter (MIT).
/// </summary>
public static class Emitter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string EmitHtml(DiagramData data, string title)
    {
        // The calling tool's version (typeview or typeview-db), not this shared library's.
        var version = (Assembly.GetEntryAssembly() ?? typeof(Emitter).Assembly).GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0] ?? "0.0.0";
        // </script> inside the JSON payload would end the script block early.
        var json = JsonSerializer.Serialize(data, Json).Replace("<", "\\u003c");

        return ReadResource("viewer.template.html")
            .Replace("__TITLE__", EscapeHtml(title))
            .Replace("__VERSION__", version)
            .Replace("__STYLES__", ReadResource("viewer.styles.css"))
            .Replace("__DATA__", json)
            .Replace("__APP__", ReadResource("viewer.app.js"));
    }

    private static string ReadResource(string logicalName)
    {
        using var stream = typeof(Emitter).Assembly.GetManifestResourceStream(logicalName)
            ?? throw new InvalidOperationException($"Missing embedded resource: {logicalName}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string EscapeHtml(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}
