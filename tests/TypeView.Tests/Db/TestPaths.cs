using System.Runtime.CompilerServices;

namespace EFViz.Tests;

/// <summary>Locates the EFViz example projects copied under tests/TypeView.Tests/fixtures.</summary>
public static class TestPaths
{
    public static string Examples { get; } = FindFixtures();
    public static string WebShop => Path.Combine(Examples, "WebShop");
    public static string WebShopMigrations => Path.Combine(WebShop, "Migrations");
    public static string MinimalTodo => Path.Combine(Examples, "MinimalTodo");

    public static string Designer(string file) => Path.Combine(WebShopMigrations, file);

    private static string FindFixtures([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "fixtures"));
}
