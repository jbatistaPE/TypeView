using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TypeView;

/// <summary>
/// Reads type declarations from .cs files with the Roslyn parser only:
/// no compilation, no project load, no symbol binding.
/// </summary>
public static class TypeScanner
{
    public static List<TypeNode> Scan(IEnumerable<ProjectSources> projects, string root)
    {
        var byId = new Dictionary<string, TypeNode>(StringComparer.Ordinal);
        foreach (var project in projects)
            foreach (var file in project.Files)
                foreach (var node in ScanSource(File.ReadAllText(file), project.Name, Path.GetRelativePath(root, file)))
                    byId[node.Id] = byId.TryGetValue(node.Id, out var existing) ? MergePartial(existing, node) : node;
        return byId.Values.OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
    }

    public static IEnumerable<TypeNode> ScanSource(string source, string project, string? file)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        foreach (var decl in tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
        {
            var ns = string.Join('.', decl.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString()));
            var outer = decl.Ancestors().OfType<TypeDeclarationSyntax>().Reverse().Select(t => t.Identifier.Text);
            var name = string.Join('.', outer.Append(decl.Identifier.Text));
            var display = name + ((decl as TypeDeclarationSyntax)?.TypeParameterList?.ToString() ?? "");
            var id = ns.Length > 0 ? $"{ns}.{name}" : name;
            var bases = decl.BaseList?.Types.Select(t => t.Type.ToString()).ToList() ?? [];
            yield return new TypeNode(id, display, ns, project, KindOf(decl), bases, MembersOf(decl), file, IsExternal: false, Summary: Doc(decl, "summary"));
        }
    }

    private static string KindOf(BaseTypeDeclarationSyntax decl) => decl switch
    {
        RecordDeclarationSyntax r when r.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) => "record struct",
        RecordDeclarationSyntax => "record",
        ClassDeclarationSyntax => "class",
        StructDeclarationSyntax => "struct",
        InterfaceDeclarationSyntax => "interface",
        EnumDeclarationSyntax => "enum",
        _ => "type",
    };

    private static List<Member> MembersOf(BaseTypeDeclarationSyntax decl)
    {
        if (decl is EnumDeclarationSyntax e)
            return e.Members.Select(m => new Member(m.Identifier.Text, m.EqualsValue?.Value.ToString() ?? "", false, false, Summary: Doc(m, "summary"))).ToList();

        var type = (TypeDeclarationSyntax)decl;
        var members = new List<Member>();

        if (type.ParameterList is { } parameters)
            foreach (var p in parameters.Parameters.Where(p => p.Type is not null))
                members.Add(ToMember(p.Identifier.Text, p.Type!, Doc(decl, "param", p.Identifier.Text)));

        var isInterface = decl is InterfaceDeclarationSyntax;
        foreach (var prop in type.Members.OfType<PropertyDeclarationSyntax>())
        {
            if (prop.Modifiers.Any(SyntaxKind.StaticKeyword)) continue;
            if (!isInterface && !prop.Modifiers.Any(SyntaxKind.PublicKeyword)) continue;
            members.Add(ToMember(prop.Identifier.Text, prop.Type, Doc(prop, "summary")));
        }
        return members;
    }

    private static Member ToMember(string name, TypeSyntax type, string? summary) =>
        new(name, type.ToString(), LinkBuilder.CollectionElement(type) is not null, type is NullableTypeSyntax, Summary: summary);

    /// <summary>
    /// Plain text of a /// tag on the node (summary, or the param named paramName), with
    /// see/paramref/c written as their name or text; null when there is none.
    /// </summary>
    internal static string? Doc(SyntaxNode node, string tag, string? paramName = null)
    {
        var element = node.GetLeadingTrivia()
            .Select(t => t.GetStructure())
            .OfType<DocumentationCommentTriviaSyntax>()
            .SelectMany(d => d.Content.OfType<XmlElementSyntax>())
            .FirstOrDefault(e => e.StartTag.Name.LocalName.Text == tag
                && (paramName is null || e.StartTag.Attributes.OfType<XmlNameAttributeSyntax>().Any(a => a.Identifier.Identifier.Text == paramName)));
        if (element is null) return null;
        var text = string.Join(' ', DocText(element.Content).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length > 0 ? text : null;
    }

    private static string DocText(SyntaxList<XmlNodeSyntax> content) => string.Concat(content.Select(n => n switch
    {
        XmlTextSyntax t => string.Concat(t.TextTokens.Select(k => k.IsKind(SyntaxKind.XmlTextLiteralNewLineToken) ? " " : k.ValueText)),
        XmlElementSyntax e => DocText(e.Content),
        // <see cref="X"/>, <paramref name="x"/>, <see langword="null"/>
        XmlEmptyElementSyntax e => e.Attributes.Select(a => a switch
        {
            XmlCrefAttributeSyntax c => c.Cref.ToString(),
            XmlNameAttributeSyntax nm => nm.Identifier.Identifier.Text,
            XmlTextAttributeSyntax tx => string.Concat(tx.TextTokens.Select(k => k.ValueText)),
            _ => "",
        }).FirstOrDefault() ?? "",
        _ => "",
    }));

    /// <summary>Partial types: one box, members and bases from all parts.</summary>
    private static TypeNode MergePartial(TypeNode a, TypeNode b) => a with
    {
        Bases = a.Bases.Concat(b.Bases).Distinct().ToList(),
        Members = a.Members.Concat(b.Members).DistinctBy(m => m.Name).ToList(),
        Summary = a.Summary ?? b.Summary,
    };
}
