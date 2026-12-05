using TypeView;

public class EmitterTests
{
    [Fact]
    public void Html_is_self_contained_and_data_cannot_close_the_script_block()
    {
        var type = new TypeNode("X", "X", "", "P", "class", [], [new Member("A", "</script><b>", false, false)], null, false);
        var html = Emitter.EmitHtml(new DiagramData("TypeView", "", "root", [type], [], []), "T");

        Assert.Equal(2, html.Split("</script>").Length - 1); // only the data block and the app block close
        Assert.DoesNotContain("__DATA__", html);
        Assert.DoesNotContain("__APP__", html);
        Assert.DoesNotContain("src=\"http", html);
    }
}
