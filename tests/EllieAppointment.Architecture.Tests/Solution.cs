namespace EllieAppointment.Architecture.Tests;

/// <summary>
/// The solution's projects and the direction their dependencies may point:
/// Domain ← Application ← Infrastructure ← Migrations, Application ← Api, and Web on top, composing everything.
/// </summary>
internal static class Solution
{
    public const string Domain = "EllieAppointment.Domain";
    public const string Application = "EllieAppointment.Application";
    public const string Infrastructure = "EllieAppointment.Infrastructure";
    public const string Migrations = "EllieAppointment.Migrations";
    public const string Api = "EllieAppointment.Api";
    public const string Web = "EllieAppointment.Web";

    public static readonly IReadOnlyList<string> Projects = [Domain, Application, Infrastructure, Migrations, Api, Web];

    public static readonly IReadOnlyDictionary<string, string[]> AllowedProjectReferences = new Dictionary<string, string[]>
    {
        [Domain] = [],
        [Application] = [Domain],
        [Infrastructure] = [Application, Domain],
        [Migrations] = [Infrastructure, Application, Domain],
        [Api] = [Application, Domain],
        [Web] = [Api, Application, Infrastructure, Migrations, Domain],
    };

    /// <summary>
    /// Framework namespaces a project must not use, in addition to the project direction.
    /// Matching is by prefix, so a namespace also covers its child namespaces.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> ForbiddenFrameworks = new Dictionary<string, string[]>
    {
        [Domain] = ["Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Microsoft.Extensions", "Microsoft.JSInterop", "MudBlazor", "Npgsql", "Serilog"],
        [Application] = ["Microsoft.AspNetCore.Components", "Microsoft.AspNetCore.Http", "Microsoft.AspNetCore.Mvc", "Microsoft.JSInterop", "MudBlazor", "Npgsql", "Serilog"],
        [Infrastructure] = ["Microsoft.AspNetCore.Components", "Microsoft.JSInterop", "MudBlazor"],
        [Migrations] = ["Microsoft.AspNetCore.Components", "Microsoft.JSInterop", "MudBlazor"],
        [Api] = ["Microsoft.AspNetCore.Components", "Microsoft.EntityFrameworkCore", "Microsoft.JSInterop", "MudBlazor", "Npgsql"],
        [Web] = [],
    };

    public static DirectoryInfo RootDirectory { get; } = FindRootDirectory();

    private static DirectoryInfo FindRootDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "EllieAppointment.sln")))
        {
            directory = directory.Parent;
        }

        return directory ?? throw new InvalidOperationException("EllieAppointment.sln was not found above the test output directory.");
    }
}
