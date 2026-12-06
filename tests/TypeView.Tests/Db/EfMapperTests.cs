using TypeView.Db;

namespace EFViz.Tests;

public class EfMapperTests
{
    [Fact]
    public void MapsMigrationsToStepsWithTablesAndLinks()
    {
        var data = EfMapper.Map(DiagramBuilder.Build(TestPaths.WebShop));

        Assert.Equal("TypeView.Db", data.Tool);
        var ctx = Assert.Single(data.Contexts!);
        Assert.Equal("ShopContext", ctx.Name);
        Assert.Equal(4, ctx.Steps.Count);
        Assert.All(ctx.Steps, s => Assert.Equal("migration", s.Kind));

        var first = ctx.Steps[0];
        Assert.All(first.Types, t => Assert.Equal("added", t.Change));
        Assert.Contains(first.Types, t => t.Members.Any(m => m.IsKey));

        var last = ctx.Steps[^1];
        Assert.Equal(8, last.Types.Count(t => t.Change != "removed"));
        Assert.Contains(last.Links, l => l.Kind == "manyToOne");
        // Every link points at boxes present in its step.
        var ids = last.Types.Select(t => t.Id).ToHashSet();
        Assert.All(last.Links, l => Assert.True(ids.Contains(l.From) && ids.Contains(l.To), $"{l.From} -> {l.To}"));
    }

    [Fact]
    public void ContextWithoutMigrationsGetsOneCurrentStep()
    {
        var data = EfMapper.Map(DiagramBuilder.Build(TestPaths.MinimalTodo));
        var step = Assert.Single(Assert.Single(data.Contexts!).Steps);
        Assert.Equal("current", step.Kind);
        Assert.NotEmpty(step.Types);
    }
}
