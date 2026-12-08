using Foreman.Application.JsonGenerator;
using Foreman.Application.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Foreman.Application.Tests;

/// <summary>
/// The source generator run in memory with Roslyn's generator driver: a class it can write compiles, and a class it
/// cannot write is a build error (not a silent gap in the JSON).
/// </summary>
public class SourceGeneratorTests
{
    private const string Attribute = """
        namespace Foreman.Application.Json
        {
            [System.AttributeUsage(System.AttributeTargets.Class, AllowMultiple = true)]
            internal sealed class JsonWriterRootsAttribute : System.Attribute
            {
                public JsonWriterRootsAttribute(params System.Type[] roots) { }
            }
        }
        """;

    [Fact]
    public void SupportedClassCompiles()
    {
        IReadOnlyList<Diagnostic> errors = Run("""
            using System.Collections.Generic;
            namespace Sample
            {
                public enum Level { Ok, Watch }
                public sealed class Row { public string Name { get; set; } = ""; public double? Rate { get; set; } }
                public sealed class Response
                {
                    public int Count { get; set; }
                    public Level Level { get; set; }
                    public List<Row> Rows { get; set; } = new List<Row>();
                    public Dictionary<string, int> States { get; set; } = new Dictionary<string, int>();
                }
                [Foreman.Application.Json.JsonWriterRoots(typeof(Response))]
                public static partial class Roots { }
            }
            """);

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("System.DateTime", "public System.DateTime When { get; set; }")]
    [InlineData("System.Guid", "public System.Guid Id { get; set; }")]
    [InlineData("decimal", "public decimal Price { get; set; }")]
    [InlineData("bool", "public System.Collections.Generic.Dictionary<bool, int> ByFlag { get; set; } = new();")]
    public void UnsupportedTypeIsABuildError(string type, string property)
    {
        IReadOnlyList<Diagnostic> errors = Run($$"""
            namespace Sample
            {
                public sealed class Response { {{property}} }
                [Foreman.Application.Json.JsonWriterRoots(typeof(Response))]
                public static partial class Roots { }
            }
            """);

        Diagnostic error = Assert.Single(errors, e => e.Id == "CS1029");
        Assert.Contains(type, error.GetMessage());
    }

    /// <summary>Compiles the source with the attribute, runs the generator, returns the errors of the result.</summary>
    private static IReadOnlyList<Diagnostic> Run(string source)
    {
        var compilation = CSharpCompilation.Create(
            "Sample",
            new[] { CSharpSyntaxTree.ParseText(Attribute), CSharpSyntaxTree.ParseText(source) },
            References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        CSharpGeneratorDriver.Create(new JsonWriterGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out var generatorDiagnostics);

        Assert.Empty(generatorDiagnostics);
        Assert.True(output.SyntaxTrees.Count() > compilation.SyntaxTrees.Count(), "the generator added no source");
        return output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
    }

    private static IEnumerable<MetadataReference> References()
    {
        // The running .NET's own assemblies, plus Foreman.Application for JsonByteWriter, which the generated source calls.
        string trusted = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        return trusted.Split(Path.PathSeparator)
            .Append(typeof(JsonByteWriter).Assembly.Location)
            .Select(path => MetadataReference.CreateFromFile(path));
    }
}
