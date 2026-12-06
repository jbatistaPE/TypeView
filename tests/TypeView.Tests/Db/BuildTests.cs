// Ported from EFViz (MIT, https://github.com/thedigitaljedi86/EFViz).
using Xunit;

namespace EFViz.Tests;

public class BuildTests
{
    [Fact]
    public void BuildsCompleteDataForWebShop()
    {
        var data = DiagramBuilder.Build(TestPaths.WebShop);
        var ctx = Assert.Single(data.Contexts);
        Assert.Equal("ShopContext", ctx.Name);
        Assert.Equal("SQL Server", ctx.Provider);
        Assert.Equal(4, ctx.Migrations.Count);
        Assert.Equal("snapshot", ctx.ModelSource);
        Assert.Equal(8, ctx.CurrentModel!.Entities.Count);
        var ids = ctx.Migrations.Select(m => m.Id).ToList();
        Assert.Equal(ids.OrderBy(x => x, StringComparer.Ordinal), ids);
        Assert.All(ctx.Migrations, m => Assert.NotNull(m.Diff));
        Assert.Null(ctx.PendingChanges);
    }

    [Fact]
    public void ScanningExamplesFolderFindsBothContexts()
    {
        var data = DiagramBuilder.Build(TestPaths.Examples);
        Assert.Equal(new[] { "ShopContext", "TodoContext" },
            data.Contexts.Select(c => c.Name).OrderBy(n => n));
        var todo = data.Contexts.First(c => c.Name == "TodoContext");
        Assert.Equal("source", todo.ModelSource);
        Assert.Empty(todo.Migrations);
    }

    [Fact]
    public void ContextFilterNarrowsOutput()
    {
        var data = DiagramBuilder.Build(TestPaths.Examples, "TodoContext");
        var ctx = Assert.Single(data.Contexts);
        Assert.Equal("TodoContext", ctx.Name);
    }

}
