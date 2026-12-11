namespace TypeView;

/// <summary>One project and the .cs files it owns.</summary>
public sealed record ProjectSources(string Name, string Dir, IReadOnlyList<string> Files);

/// <summary>
/// A row in a box: a property, record parameter or enum value (typeview), or a column (typeview-db).
/// Change is "added", "modified" or "removed" when a migration step changed it.
/// Summary is the member's XML doc summary (typeview) or column comment (typeview-db).
/// Kind is property, parameter, value, field, constructor, method or event; Access holds the
/// modifiers as written (public static…). Both are null for typeview-db columns.
/// </summary>
public sealed record Member(
    string Name,
    string Type,
    bool IsCollection,
    bool IsNullable,
    bool IsKey = false,
    bool IsForeignKey = false,
    string? Change = null,
    string? Summary = null,
    string? Kind = null,
    string? Access = null);

/// <summary>
/// A box in the diagram: a type declared in the scanned code, an external type (ghost box),
/// or a table (typeview-db). Subtitle overrides the default line under the name.
/// Summary is the type's XML doc summary. Members are the rows drawn in the box (public
/// properties, record parameters, enum values); Extra holds the rest (fields, constructors,
/// methods, events, other properties), listed only in the details panel.
/// </summary>
public sealed record TypeNode(
    string Id,
    string Name,
    string Namespace,
    string Project,
    string Kind,
    IReadOnlyList<string> Bases,
    IReadOnlyList<Member> Members,
    string? File,
    bool IsExternal,
    string? Subtitle = null,
    string? Change = null,
    string? Summary = null,
    IReadOnlyList<Member>? Extra = null);

/// <summary>
/// A line between two boxes. Kind: inherits, implements, composition, collection, typedId (typeview);
/// manyToOne, oneToOne, manyToMany, owned, inherits (typeview-db).
/// </summary>
public sealed record Link(
    string From,
    string To,
    string Kind,
    string? Member,
    bool IsRequired = false,
    string? Change = null);

/// <summary>One point of a DbContext timeline: a migration, pending snapshot changes, or the current model.</summary>
public sealed record Step(
    string Id,
    string Label,
    string? Timestamp,
    string Kind,
    IReadOnlyList<TypeNode> Types,
    IReadOnlyList<Link> Links,
    int ChangeCount);

/// <summary>A DbContext and its model over time (typeview-db).</summary>
public sealed record DbContextView(string Name, string? Provider, string? ModelSource, IReadOnlyList<Step> Steps);

/// <summary>
/// Everything the viewer needs, serialized as JSON into the HTML. typeview fills Types and Links;
/// typeview-db fills Contexts, and the viewer shows the selected context and step.
/// </summary>
public sealed record DiagramData(
    string Tool,
    string GeneratedAt,
    string Root,
    IReadOnlyList<TypeNode> Types,
    IReadOnlyList<Link> Links,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<DbContextView>? Contexts = null);
