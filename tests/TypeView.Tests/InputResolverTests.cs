using TypeView;

public class InputResolverTests
{
    [Fact]
    public void Folder_and_slnx_give_each_project_its_own_files_without_bin_obj()
    {
        var root = Directory.CreateTempSubdirectory("typeview-").FullName;
        try
        {
            void Write(string relative, string content = "")
            {
                var path = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, content);
            }
            Write("A/A.csproj");
            Write("A/One.cs");
            Write("A/obj/Generated.cs");
            Write("A/Inner/B.csproj");
            Write("A/Inner/Two.cs");
            Write("All.slnx", """<Solution><Project Path="A\A.csproj" /><Project Path="A/Inner/B.csproj" /></Solution>""");

            foreach (var input in new[] { root, Path.Combine(root, "All.slnx") })
            {
                var projects = InputResolver.Resolve(input);
                Assert.Equal(["A", "B"], projects.Select(p => p.Name));
                Assert.Equal(["One.cs"], projects[0].Files.Select(Path.GetFileName));
                Assert.Equal(["Two.cs"], projects[1].Files.Select(Path.GetFileName));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
