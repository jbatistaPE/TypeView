using TypeView;

public class LinkBuilderTests
{
    private static List<TypeNode> Scan(string source) => TypeScanner.ScanSource(source, "P", null).ToList();

    [Fact]
    public void Builds_each_link_kind_and_hides_typed_id_structs()
    {
        var declared = Scan("""
            namespace D;
            public readonly record struct PersonId(System.Guid Value) : ITypedId;
            public interface IAudited { }
            public abstract class Base<TId> { public TId Id { get; } }
            public sealed class Person : Base<PersonId>, IAudited { public Address Home { get; } }
            public sealed record Address(string Street);
            public sealed class Order : Base<OrderId>
            {
                public PersonId? CustomerId { get; }
                public List<Line> Lines { get; } = [];
                public DateOnly Date { get; }
                public int Count { get; }
            }
            public sealed record Line(decimal Qty);
            public readonly record struct OrderId(System.Guid Value);
            """);

        var warnings = new List<string>();
        var (types, links) = LinkBuilder.Build(declared, warnings);
        string Kind(string from, string to) => links.Single(l => l.From == from && l.To == to).Kind;

        Assert.DoesNotContain(types, t => t.Name is "PersonId" or "OrderId");
        Assert.Equal("inherits", Kind("D.Person", "D.Base"));
        Assert.Equal("implements", Kind("D.Person", "D.IAudited"));
        Assert.Equal("composition", Kind("D.Person", "D.Address"));
        Assert.Equal("typedId", Kind("D.Order", "D.Person"));
        Assert.Equal("collection", Kind("D.Order", "D.Line"));
        Assert.Equal("composition", Kind("D.Order", "external:DateOnly"));
        Assert.Contains(types, t => t.Id == "external:DateOnly" && t.IsExternal);
        Assert.DoesNotContain(links, l => l.To == "external:TId" || l.Member is "Count" or "Street");
        Assert.Empty(warnings);
    }
}
