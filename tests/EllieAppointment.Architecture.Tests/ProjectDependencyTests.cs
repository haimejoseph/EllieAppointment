using System.Reflection;
using System.Xml.Linq;
using NetArchTest.Rules;

namespace EllieAppointment.Architecture.Tests;

/// <summary>
/// Checks the dependency direction twice: project references catch a reference before any code uses it,
/// and the compiled code catches framework namespaces that arrive through transitive packages.
/// </summary>
public sealed class ProjectDependencyTests
{
    public static TheoryData<string> Projects => new(Solution.Projects);

    [Theory]
    [MemberData(nameof(Projects))]
    public void Project_references_point_only_inward(string project)
    {
        var projectFile = Path.Combine(Solution.RootDirectory.FullName, "src", project, $"{project}.csproj");

        var references = XDocument.Load(projectFile)
            .Descendants("ProjectReference")
            .Select(reference => (string?)reference.Attribute("Include") ?? "")
            .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')));

        references.Should().BeSubsetOf(Solution.AllowedProjectReferences[project]);
    }

    [Theory]
    [MemberData(nameof(Projects))]
    public void Code_uses_only_allowed_projects_and_frameworks(string project)
    {
        var forbidden = Solution.Projects
            .Where(other => other != project)
            .Except(Solution.AllowedProjectReferences[project])
            .Concat(Solution.ForbiddenFrameworks[project])
            .ToArray();

        var result = Types.InAssembly(Assembly.Load(project))
            .ShouldNot()
            .HaveDependencyOnAny(forbidden)
            .GetResult();

        (result.FailingTypeNames ?? []).Should().BeEmpty();
    }
}
