namespace TypeView;

/// <summary>One project and the .cs files it owns.</summary>
public sealed record ProjectSources(string Name, string Dir, IReadOnlyList<string> Files);

/// <summary>A property, record parameter or enum value shown as a row in a box.</summary>
public sealed record Member(string Name, string Type, bool IsCollection, bool IsNullable);

/// <summary>A box in the diagram: a type declared in the scanned code, or an external type (ghost box).</summary>
public sealed record TypeNode(
    string Id,
    string Name,
    string Namespace,
    string Project,
    string Kind,
    IReadOnlyList<string> Bases,
    IReadOnlyList<Member> Members,
    string? File,
    bool IsExternal);

/// <summary>A line between two boxes. Kind: inherits, implements, composition, collection, typedId.</summary>
public sealed record Link(string From, string To, string Kind, string? Member);

/// <summary>Everything the viewer needs, serialized as JSON into the HTML.</summary>
public sealed record DiagramData(
    string Tool,
    string GeneratedAt,
    string Root,
    IReadOnlyList<TypeNode> Types,
    IReadOnlyList<Link> Links,
    IReadOnlyList<string> Warnings);
