using System.Xml.Linq;

namespace OpenCity.Sim.Tests.Core;

/// <summary>What keeps the modules apart is what their projects refer to, so that is what is checked here.</summary>
public class ModuleBoundaryTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (at is not null && !File.Exists(Path.Combine(at.FullName, "opencity.slnx"))) at = at.Parent;
        return at?.FullName ?? throw new DirectoryNotFoundException("opencity.slnx");
    }

    /// <summary>Every project one level below a folder, by name, with the names of the projects it refers to.</summary>
    private static Dictionary<string, string[]> Projects(string folder)
    {
        var at = Path.Combine(Root, folder);
        if (!Directory.Exists(at)) return [];
        return Directory.GetDirectories(at).SelectMany(d => Directory.GetFiles(d, "*.csproj")).ToDictionary(
            p => Path.GetFileNameWithoutExtension(p),
            p => XDocument.Load(p).Descendants("ProjectReference").Select(r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value.Replace('\\', '/'))).Order().ToArray());
    }

    [Fact]
    public void AModule_KnowsNothingButCore()
    {
        var modules = Projects("modules");
        Assert.Equal(13, modules.Count);
        foreach (var (name, uses) in modules) Assert.Equal((name, name == "OpenCity.Core" ? "" : "OpenCity.Core"), (name, string.Join(' ', uses)));
    }

    [Fact]
    public void TheTestsOfAModule_NeedNoOtherModule()
    {
        var tests = Projects("modules.tests");
        Assert.Equal(Projects("modules").Keys.Select(m => m + ".Tests").Order(), tests.Keys.Order());
        foreach (var (name, uses) in tests)
        {
            var own = name[..^".Tests".Length];
            Assert.Contains(own, uses);
            Assert.All(uses, u => Assert.True(u == own || u == "OpenCity.Core", $"{name} refers to {u}"));
        }
    }
}
