using System.Text.RegularExpressions;

namespace EllieAppointment.Architecture.Tests;

/// <summary>
/// CLAUDE.md allows no TODO noise in code: open work is tracked in docs/PLAN.md instead.
/// </summary>
public sealed partial class SourceCommentTests
{
    private static readonly string[] _sourceExtensions = [".cs", ".razor", ".css", ".js"];

    [Fact]
    public void Source_code_has_no_todo_markers()
    {
        var sourceDirectory = Path.Combine(Solution.RootDirectory.FullName, "src");

        var markers = Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories)
            .Where(IsSourceFile)
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (file, line, lineNumber: index + 1)))
            .Where(entry => TodoMarker().IsMatch(entry.line))
            .Select(entry => $"{Path.GetRelativePath(sourceDirectory, entry.file)}:{entry.lineNumber}: {entry.line.Trim()}");

        markers.Should().BeEmpty();
    }

    private static bool IsSourceFile(string path)
    {
        var segments = path.Split(Path.DirectorySeparatorChar);
        var isBuildOutput = segments.Contains("bin") || segments.Contains("obj");
        return !isBuildOutput && _sourceExtensions.Contains(Path.GetExtension(path));
    }

    [GeneratedRegex(@"\b(TODO|FIXME|HACK)\b")]
    private static partial Regex TodoMarker();
}
