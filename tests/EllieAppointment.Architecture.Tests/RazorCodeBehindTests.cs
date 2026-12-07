using System.Text.RegularExpressions;

namespace EllieAppointment.Architecture.Tests;

/// <summary>
/// A component's .razor file holds markup and page directives only; its C# (fields, parameters, injected services,
/// lifecycle methods, handlers) lives in the matching .razor.cs partial class.
/// </summary>
public sealed partial class RazorCodeBehindTests
{
    [Fact]
    public void Razor_files_have_no_code_blocks_or_injections()
    {
        var sourceDirectory = Path.Combine(Solution.RootDirectory.FullName, "src");

        var violations = Directory.EnumerateFiles(sourceDirectory, "*.razor", SearchOption.AllDirectories)
            .Where(file => !file.Split(Path.DirectorySeparatorChar).Any(segment => segment is "bin" or "obj"))
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (file, line, lineNumber: index + 1)))
            .Where(entry => CodeDirective().IsMatch(entry.line))
            .Select(entry => $"{Path.GetRelativePath(sourceDirectory, entry.file)}:{entry.lineNumber}: {entry.line.Trim()}");

        violations.Should().BeEmpty("C# goes in the component's .razor.cs file, with [Inject] properties for services");
    }

    [GeneratedRegex(@"^\s*@(code|functions|inject)\b")]
    private static partial Regex CodeDirective();
}
