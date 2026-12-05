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
            yield return new TypeNode(id, display, ns, project, KindOf(decl), bases, MembersOf(decl), file, IsExternal: false);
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
            return e.Members.Select(m => new Member(m.Identifier.Text, m.EqualsValue?.Value.ToString() ?? "", false, false)).ToList();

        var type = (TypeDeclarationSyntax)decl;
        var members = new List<Member>();

        if (type.ParameterList is { } parameters)
            foreach (var p in parameters.Parameters.Where(p => p.Type is not null))
                members.Add(ToMember(p.Identifier.Text, p.Type!));

        var isInterface = decl is InterfaceDeclarationSyntax;
        foreach (var prop in type.Members.OfType<PropertyDeclarationSyntax>())
        {
            if (prop.Modifiers.Any(SyntaxKind.StaticKeyword)) continue;
            if (!isInterface && !prop.Modifiers.Any(SyntaxKind.PublicKeyword)) continue;
            members.Add(ToMember(prop.Identifier.Text, prop.Type));
        }
        return members;
    }

    private static Member ToMember(string name, TypeSyntax type) =>
        new(name, type.ToString(), LinkBuilder.CollectionElement(type) is not null, type is NullableTypeSyntax);

    /// <summary>Partial types: one box, members and bases from all parts.</summary>
    private static TypeNode MergePartial(TypeNode a, TypeNode b) => a with
    {
        Bases = a.Bases.Concat(b.Bases).Distinct().ToList(),
        Members = a.Members.Concat(b.Members).DistinctBy(m => m.Name).ToList(),
    };
}
