using System.Reflection;

namespace EllieAppointment.Migrations;

/// <summary>
/// Lets the composition root tell EF Core where migrations live, so Infrastructure never names this assembly.
/// </summary>
public static class MigrationsAssembly
{
    public static Assembly Instance { get; } = typeof(MigrationsAssembly).Assembly;
}
