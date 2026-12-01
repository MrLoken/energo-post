using System.Xml.Linq;
using Xunit;
namespace Energo.Architecture.Tests;
public sealed class DependencyRules
{
    private static string Root
    {
        get { var dir = new DirectoryInfo(AppContext.BaseDirectory); while (dir is not null && !File.Exists(Path.Combine(dir.FullName,"Directory.Packages.props"))) dir=dir.Parent; return dir?.FullName ?? throw new InvalidOperationException("Solution root not found"); }
    }
    private static XDocument Project(string name) => XDocument.Load(Path.Combine(Root,"src", "Energo."+name,"Energo."+name+".csproj"));
    private static readonly Dictionary<string,string[]> Allowed = new()
    {
        ["Domain"]=[],["Application"]=["Domain"],["Contracts"]=[],["ScriptProtocol"]=[],
        ["Persistence"]=[],["Infrastructure"]=["Application","ScriptProtocol","Persistence"],["Presentation"]=["Application","Contracts"],
        ["Api"]=["Presentation","Infrastructure"],["Worker"]=["Application","Infrastructure"],
        ["Migrator"]=["Infrastructure"],["ScriptRunner"]=["ScriptProtocol"]
    };
    [Fact] public void Project_graph_points_inward_only()
    {
        var actualProjects = Directory.EnumerateDirectories(Path.Combine(Root,"src"),"Energo.*")
            .Select(Path.GetFileName).Select(n=>n!.Replace("Energo.","",StringComparison.Ordinal)).Order().ToArray();
        Assert.Equal(Allowed.Keys.Order().ToArray(),actualProjects);
        foreach (var (name,allowed) in Allowed)
        {
            var refs=Project(name).Descendants("ProjectReference").Select(e=>Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value).Replace("Energo.","",StringComparison.Ordinal)).Order().ToArray();
            Assert.Equal(allowed.Order().ToArray(),refs);
        }
    }
    [Theory][InlineData("Api")][InlineData("Worker")][InlineData("Migrator")]
    public void Only_composition_roots_import_infrastructure(string host)
    {
        foreach(var file in Directory.EnumerateFiles(Path.Combine(Root,"src","Energo."+host),"*.cs",SearchOption.AllDirectories)
            .Where(f=>Path.GetFileName(f)!="Program.cs" && !f.Contains(Path.DirectorySeparatorChar+"obj"+Path.DirectorySeparatorChar)))
            Assert.DoesNotContain("Energo.Infrastructure",File.ReadAllText(file));
    }
    [Theory][InlineData("Domain")][InlineData("Application")][InlineData("Contracts")][InlineData("ScriptProtocol")]
    public void Inner_and_transport_projects_have_no_framework_or_package_dependencies(string name)
    {
        Assert.Empty(Project(name).Descendants("PackageReference"));
        Assert.Empty(Project(name).Descendants("FrameworkReference"));
    }
    [Fact] public void Orm_and_interpreter_are_confined_to_adapters()
    {
        foreach(var name in Allowed.Keys)
        foreach(var package in Project(name).Descendants("PackageReference").Select(p=>p.Attribute("Include")!.Value))
        {
            if(package.Contains("EntityFrameworkCore",StringComparison.Ordinal))Assert.Contains(name, new[] { "Infrastructure", "Persistence" });
            if(package=="MoonSharp")Assert.Equal("ScriptRunner",name);
        }
    }
    [Fact] public void Presentation_does_not_import_infrastructure_even_transitively()
    {
        foreach(var name in new[]{"Domain","Application","Presentation","Contracts","ScriptProtocol"})
        foreach(var file in Directory.EnumerateFiles(Path.Combine(Root,"src","Energo."+name),"*.cs",SearchOption.AllDirectories).Where(f=>!f.Contains(Path.DirectorySeparatorChar+"obj"+Path.DirectorySeparatorChar)))
        {
            var content=File.ReadAllText(file);
            Assert.DoesNotContain("using Energo.Infrastructure",content);
            Assert.DoesNotContain("using Energo.Persistence",content);
            Assert.DoesNotContain("using Microsoft.EntityFrameworkCore",content);
            Assert.DoesNotContain("using MoonSharp",content);
        }
    }
}
