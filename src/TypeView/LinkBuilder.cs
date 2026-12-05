using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TypeView;

/// <summary>
/// Resolves type names used in bases and members to boxes, by simple name
/// (no semantic model), and builds the lines between them.
/// </summary>
public static class LinkBuilder
{
    private static readonly HashSet<string> Collections = new(StringComparer.Ordinal)
    {
        "List", "IList", "IReadOnlyList", "ICollection", "IReadOnlyCollection", "IEnumerable",
        "HashSet", "ISet", "IReadOnlySet", "SortedSet", "Collection", "ReadOnlyCollection",
        "ImmutableArray", "ImmutableList", "ImmutableHashSet", "IImmutableList", "Queue", "Stack",
        "Dictionary", "IDictionary", "IReadOnlyDictionary", "SortedDictionary", "ImmutableDictionary",
    };

    public sealed record Result(List<TypeNode> Types, List<Link> Links);

    public static Result Build(IReadOnlyList<TypeNode> declared, List<string> warnings)
    {
        var byName = declared.ToLookup(t => SimpleName(t.Name), StringComparer.Ordinal);
        var warned = new HashSet<string>(StringComparer.Ordinal);

        TypeNode? Resolve(string name, TypeNode from)
        {
            var candidates = byName[name].ToList();
            if (candidates.Count <= 1) return candidates.FirstOrDefault();
            var pick = candidates.FirstOrDefault(c => c.Namespace == from.Namespace)
                ?? candidates.FirstOrDefault(c => c.Project == from.Project);
            if (pick is not null) return pick;
            if (warned.Add(name))
                warnings.Add($"'{name}' is declared {candidates.Count} times ({string.Join(", ", candidates.Select(c => c.Id))}); linked to {candidates[0].Id}.");
            return candidates[0];
        }

        // Decision B: a typed id (PersonId) is not drawn when its entity (Person) exists; links go to the entity.
        TypeNode? EntityOfId(string name, TypeNode from) =>
            name.Length > 2 && name.EndsWith("Id", StringComparison.Ordinal) ? Resolve(name[..^2], from) : null;

        var hidden = declared.Where(t => EntityOfId(SimpleName(t.Name), t) is not null).Select(t => t.Id).ToHashSet();
        var kept = declared.Where(t => !hidden.Contains(t.Id)).ToList();

        var externals = new Dictionary<string, TypeNode>(StringComparer.Ordinal);
        string External(string name)
        {
            var id = "external:" + name;
            externals.TryAdd(id, new TypeNode(id, name, "", "(external)", "external", [], [], null, IsExternal: true));
            return id;
        }

        var links = new List<Link>();
        foreach (var type in kept)
        {
            var typeParameters = TypeParameters(type.Name);
            for (var i = 0; i < type.Bases.Count; i++)
            {
                var name = SimpleName(type.Bases[i]);
                var target = Resolve(name, type);
                var isInterface = target is not null
                    ? target.Kind == "interface"
                    // shortcut: external bases are classified by the I-prefix convention; a semantic model would be exact.
                    : i > 0 || (type.Kind != "class" && type.Kind != "record") || LooksLikeInterface(name);
                var kind = isInterface && type.Kind != "interface" ? "implements" : "inherits";
                links.Add(new Link(type.Id, target?.Id ?? External(name), kind, null));
            }

            if (type.Kind == "enum") continue;
            foreach (var member in type.Members)
            {
                var syntax = SyntaxFactory.ParseTypeName(member.Type);
                var element = CollectionElement(syntax);
                var core = Unwrap(element ?? syntax);
                if (core is PredefinedTypeSyntax || core is TupleTypeSyntax) continue;
                var name = SimpleName(core.ToString());
                if (name.Length == 0 || typeParameters.Contains(name)) continue;

                if (EntityOfId(name, type) is { } entity)
                    links.Add(new Link(type.Id, entity.Id, "typedId", member.Name));
                else
                    links.Add(new Link(type.Id, Resolve(name, type)?.Id ?? External(name), element is null ? "composition" : "collection", member.Name));
            }
        }

        var used = links.Select(l => l.To).ToHashSet();
        return new Result(kept.Concat(externals.Values.Where(e => used.Contains(e.Id))).ToList(), links);
    }

    /// <summary>Element type of a collection (List&lt;X&gt;, X[], Dictionary&lt;K, X&gt;), or null if not a collection.</summary>
    public static TypeSyntax? CollectionElement(TypeSyntax type) => Unwrap(type) switch
    {
        ArrayTypeSyntax array => array.ElementType,
        GenericNameSyntax g when Collections.Contains(g.Identifier.Text) => g.TypeArgumentList.Arguments.Last(),
        QualifiedNameSyntax { Right: GenericNameSyntax g } when Collections.Contains(g.Identifier.Text) => g.TypeArgumentList.Arguments.Last(),
        _ => null,
    };

    private static TypeSyntax Unwrap(TypeSyntax type) => type is NullableTypeSyntax n ? n.ElementType : type;

    /// <summary>"System.Collections.Generic.List&lt;Foo&gt;?" → "List".</summary>
    public static string SimpleName(string typeName)
    {
        var s = typeName.TrimEnd('?');
        var generic = s.IndexOf('<');
        if (generic >= 0) s = s[..generic];
        var dot = s.LastIndexOf('.');
        return (dot >= 0 ? s[(dot + 1)..] : s).Trim();
    }

    /// <summary>"Entity&lt;TId, TKey&gt;" → { "TId", "TKey" }.</summary>
    private static HashSet<string> TypeParameters(string displayName)
    {
        var open = displayName.IndexOf('<');
        return open < 0
            ? []
            : displayName[(open + 1)..].TrimEnd('>').Split(',').Select(p => p.Trim()).ToHashSet(StringComparer.Ordinal);
    }

    private static bool LooksLikeInterface(string name) =>
        name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]);
}
