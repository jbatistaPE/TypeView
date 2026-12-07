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

    [Fact]
    public void Reads_xml_doc_summaries_of_types_members_record_params_and_enum_values()
    {
        const string source = """
            namespace Shop;
            /// <summary>
            /// A customer, see <see cref="Order"/>; <paramref name="Name"/> is
            /// never <see langword="null"/>.
            /// </summary>
            /// <param name="Name">Full <c>legal</c> name.</param>
            [Serializable]
            public record Customer(string Name, int Age)
            {
                /// <summary>Only digits.</summary>
                public string? TaxId { get; init; }
                public int Points { get; init; }
            }
            public enum Status { /// <summary>Waiting.</summary>
                Open, Closed }
            """;

        var nodes = TypeScanner.ScanSource(source, "Shop", null).ToList();
        var customer = nodes.Single(t => t.Name == "Customer");
        Assert.Equal("A customer, see Order; Name is never null.", customer.Summary);
        Assert.Equal("Full legal name.", customer.Members.Single(m => m.Name == "Name").Summary);
        Assert.Null(customer.Members.Single(m => m.Name == "Age").Summary);
        Assert.Equal("Only digits.", customer.Members.Single(m => m.Name == "TaxId").Summary);
        Assert.Null(customer.Members.Single(m => m.Name == "Points").Summary);
        Assert.Equal("Waiting.", nodes.Single(t => t.Name == "Status").Members.Single(m => m.Name == "Open").Summary);
    }
}
