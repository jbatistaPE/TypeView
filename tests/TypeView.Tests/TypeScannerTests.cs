using TypeView;

public class TypeScannerTests
{
    [Fact]
    public void Reads_kinds_members_bases_and_merges_partials()
    {
        const string source = """
            namespace Shop.Domain;
            public readonly record struct PersonId(System.Guid Value) : ITypedId;
            public sealed partial class Person : AggregateRoot<PersonId>
            {
                public string Name { get; private set; } = "";
                private int Secret { get; set; }
                public static int Count { get; set; }
            }
            public sealed partial class Person { public IReadOnlyList<Order> Orders => []; }
            public enum Status { Open, Closed = 5 }
            public interface IClock { System.DateTime Now { get; } }
            """;

        var dir = Directory.CreateTempSubdirectory("typeview-").FullName;
        List<TypeNode> merged;
        try
        {
            var file = Path.Combine(dir, "Person.cs");
            File.WriteAllText(file, source);
            merged = TypeScanner.Scan([new ProjectSources("Shop", dir, [file])], dir);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        var id = merged.Single(t => t.Name == "PersonId");
        Assert.Equal("record struct", id.Kind);
        Assert.Equal(["ITypedId"], id.Bases);
        Assert.Equal("Value", id.Members.Single().Name);

        var person = merged.Single(t => t.Name == "Person");
        Assert.Equal("Shop.Domain.Person", person.Id);
        Assert.Equal("Person.cs", person.File);
        Assert.Equal(["AggregateRoot<PersonId>"], person.Bases);
        Assert.Equal(["Name", "Orders"], person.Members.Select(m => m.Name));
        Assert.True(person.Members.Single(m => m.Name == "Orders").IsCollection);

        Assert.Equal(["Open", "Closed"], merged.Single(t => t.Kind == "enum").Members.Select(m => m.Name));
        Assert.Equal("Now", merged.Single(t => t.Kind == "interface").Members.Single().Name);
    }
}
