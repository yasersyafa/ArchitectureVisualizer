using System;
using System.Linq;
using ArchitectureVisualizer.Analysis.RoslynProbe;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

const string sourcePath = "Assets/A.cs";
const string source = """
    using Chosen = Api.B;

    public class A
    {
    #if FEATURE
        public Chosen Dependency = new Chosen();
    #endif
        public Unknown Missing;
    }
    """;

var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp9);
var runtime = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
var declarations = CSharpSyntaxTree.ParseText(
    "namespace Api { public class B {} } namespace Other { public class B {} }",
    parseOptions,
    "Assets/B.cs");
var library = CSharpCompilation.Create("Library", new[] { declarations }, new[] { runtime }, options);
Require(!library.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "The referenced assembly failed to bind.");
var references = new MetadataReference[] { runtime, library.ToMetadataReference() };

var enabled = CreateConsumer(parseOptions.WithPreprocessorSymbols("FEATURE"));
var dependencies = FieldDependencyProbe.Analyze(enabled).ToArray();
var resolved = dependencies.Single(dependency => dependency.IsResolved);
var expectedSource = $"{enabled.Assembly.Identity}::A";
var expectedTarget = $"{library.Assembly.Identity}::Api.B";
Require(resolved == new FieldDependency(expectedSource, expectedTarget, "Chosen", sourcePath, 6, 12),
    $"Expected A → Api.B at {sourcePath}:6:12. Actual {resolved}.");
Console.WriteLine("PASS: A → Api.B through an alias and assembly reference at Assets/A.cs:6:12");

var unresolved = dependencies.Single(dependency => !dependency.IsResolved);
Require(unresolved == new FieldDependency(expectedSource, null, "Unknown", sourcePath, 8, 12),
    $"Expected unresolved Unknown at {sourcePath}:8:12. Actual {unresolved}.");
var error = enabled.GetDiagnostics().Single(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
Require(error.Id == "CS0246" && error.Location.GetLineSpan().StartLinePosition.Line == 7,
    $"Expected Roslyn to report CS0246 on line 8. Actual {error}.");
Console.WriteLine("PASS: Unknown is unresolved at Assets/A.cs:8:12 and Roslyn reports CS0246");

var disabled = CreateConsumer(parseOptions);
Require(FieldDependencyProbe.Analyze(disabled).SequenceEqual(new[] { unresolved }),
    "Disabling FEATURE should exclude the conditional relationship and retain the unresolved field.");
Console.WriteLine("PASS: disabling FEATURE removes the conditional relationship");

CSharpCompilation CreateConsumer(CSharpParseOptions consumerOptions)
{
    var syntax = CSharpSyntaxTree.ParseText(source, consumerOptions, sourcePath);
    return CSharpCompilation.Create("Consumer", new[] { syntax }, references, options);
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
