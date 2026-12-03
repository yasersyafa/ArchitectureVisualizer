using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using ArchitectureVisualizer.Core.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace ArchitectureVisualizer.Analyzer
{
    internal sealed record AssemblyCompilation(AssemblyInput Input, CSharpCompilation Compilation,
        string Fingerprint, bool Cacheable);

    internal sealed class CompilationBuilder
    {
        private readonly ScanRequest _request;
        private readonly List<AnalysisDiagnostic> _diagnostics;
        private readonly Dictionary<string, AssemblyInput> _inputs;
        private readonly Dictionary<string, AssemblyCompilation> _compiled = new(StringComparer.Ordinal);
        private readonly HashSet<string> _building = new(StringComparer.Ordinal);
        private readonly Dictionary<(string, MetadataReferenceProperties), PortableExecutableReference> _references = new();
        private readonly Dictionary<string, AssemblyName> _identities = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (ImmutableArray<byte> Bytes, byte[] Hash)> _metadata = new(StringComparer.Ordinal);
        private readonly byte[] _context;
        private readonly byte[] _patternFingerprint;

        public CompilationBuilder(ScanRequest request, List<AnalysisDiagnostic> diagnostics, byte[] patternFingerprint)
        {
            _request = request;
            _diagnostics = diagnostics;
            _patternFingerprint = patternFingerprint;
            _inputs = request.Assemblies.ToDictionary(input => input.Name, StringComparer.Ordinal);
            using var requestBytes = new MemoryStream();
            ScanProtocol.Write(requestBytes, new ScanRequest
            {
                ContextId = request.ContextId,
                ProjectRoot = request.ProjectRoot,
                BoundaryAssemblies = request.BoundaryAssemblies
            });
            _context = requestBytes.ToArray();
        }

        public AssemblyCompilation[] Build()
        {
            return _inputs.Keys.OrderBy(name => name, StringComparer.Ordinal).Select(BuildAssembly).ToArray();
        }

        private AssemblyCompilation BuildAssembly(string name)
        {
            if (_compiled.TryGetValue(name, out var ready))
                return ready;
            if (!_building.Add(name))
                throw new InvalidDataException($"Cyclic Unity assembly context at {name}.");

            var input = _inputs[name];
            using var fingerprint = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            fingerprint.AppendData(_context);
            fingerprint.AppendData(_patternFingerprint);
            fingerprint.AppendData(Encoding.UTF8.GetBytes(SemanticAnalyzer.Version));
            using (var inputBytes = new MemoryStream())
            {
                ScanProtocol.Write(inputBytes, input);
                fingerprint.AppendData(inputBytes.ToArray());
            }
            var cacheable = !input.CompilerArguments.Any(argument => argument.TrimStart().StartsWith("@", StringComparison.Ordinal));
            var languageVersion = string.IsNullOrWhiteSpace(input.LanguageVersion) ? "9.0" : input.LanguageVersion;
            var arguments = new List<string> { "/target:library", $"/langversion:{languageVersion}" };
            arguments.Add(input.AllowUnsafe ? "/unsafe+" : "/unsafe-");
            foreach (var response in input.ResponseFiles)
            {
                if (File.Exists(response))
                {
                    arguments.Add("@" + response);
                    var responseText = File.ReadAllText(response);
                    fingerprint.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes(responseText)));
                    // Nested response files may introduce options outside the captured context.
                    cacheable &= !responseText.Contains('@');
                }
                else
                {
                    fingerprint.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes($"missing response:{response}\n")));
                    Report(input, "AV1001", $"Compiler response file is missing: {Relative(response)}.");
                }
            }

            arguments.AddRange(input.CompilerArguments);
            arguments.Add(input.Sources.FirstOrDefault()?.Path ?? "Empty.cs");
            var parsed = CSharpCommandLineParser.Default.Parse(arguments, _request.ProjectRoot, sdkDirectory: null);
            foreach (var error in parsed.Errors.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
                Report(input, error.Id, error.GetMessage());
            if (input.HasCompilerExtensions)
            {
                Report(input, "AV1002",
                    "Compiler extensions were present. Source generated by Unity's compiler extensions may be absent.");
            }

            var defines = parsed.ParseOptions.PreprocessorSymbolNames.Concat(input.Defines)
                .Distinct(StringComparer.Ordinal);
            var parseOptions = parsed.ParseOptions.WithPreprocessorSymbols(defines);
            var trees = ReadSources(input, parseOptions, fingerprint).ToArray();
            var references = new List<MetadataReference>();
            var sourceAssemblies = new HashSet<string>(StringComparer.Ordinal);
            foreach (var dependency in input.SourceReferences)
            {
                if (!_inputs.ContainsKey(dependency))
                {
                    Report(input, "AV1003", $"Assembly context is missing: {dependency}.");
                    continue;
                }

                var upstream = BuildAssembly(dependency);
                references.Add(upstream.Compilation.ToMetadataReference());
                fingerprint.AppendData(Convert.FromHexString(upstream.Fingerprint));
                cacheable &= upstream.Cacheable;
                sourceAssemblies.Add(dependency);
            }

            var identities = new HashSet<(string, MetadataReferenceProperties)>();
            foreach (var path in input.MetadataReferences)
                AddMetadata(input, path, MetadataReferenceProperties.Assembly, identities, sourceAssemblies, references, fingerprint);
            foreach (var reference in parsed.MetadataReferences)
            {
                var nameOrPath = reference.Reference;
                var paths = new[] { _request.ProjectRoot }.Concat(parsed.ReferencePaths)
                    .Select(root => Path.GetFullPath(Path.Combine(root, nameOrPath)));
                var path = paths.FirstOrDefault(File.Exists) ??
                    input.MetadataReferences.FirstOrDefault(candidate => Path.GetFileName(candidate) == nameOrPath);
                AddMetadata(input, path ?? nameOrPath, reference.Properties, identities, sourceAssemblies, references, fingerprint);
            }

            var compilation = CSharpCompilation.Create(input.Name, trees, references,
                parsed.CompilationOptions.WithOutputKind(OutputKind.DynamicallyLinkedLibrary));
            var result = new AssemblyCompilation(input, compilation, Convert.ToHexString(fingerprint.GetHashAndReset()), cacheable);
            _building.Remove(name);
            _compiled.Add(name, result);
            return result;
        }

        private IEnumerable<SyntaxTree> ReadSources(AssemblyInput input, CSharpParseOptions options, IncrementalHash fingerprint)
        {
            foreach (var source in input.Sources)
            {
                SourceText text;
                try
                {
                    using var stream = File.OpenRead(source.Path);
                    text = SourceText.From(stream, checksumAlgorithm: SourceHashAlgorithm.Sha256);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    fingerprint.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes($"missing source:{source.AssetPath}\n")));
                    Report(input, "AV1004", $"Could not read source {source.AssetPath}: {exception.GetType().Name}.");
                    continue;
                }

                fingerprint.AppendData(text.GetChecksum().AsSpan());
                yield return CSharpSyntaxTree.ParseText(text, options, source.AssetPath);
            }
        }

        private void AddMetadata(AssemblyInput input, string path, MetadataReferenceProperties properties,
            HashSet<(string, MetadataReferenceProperties)> identities, HashSet<string> sourceAssemblies,
            List<MetadataReference> references, IncrementalHash fingerprint)
        {
            try
            {
                if (!_identities.TryGetValue(path, out var assembly))
                {
                    assembly = AssemblyName.GetAssemblyName(path);
                    _identities.Add(path, assembly);
                }

                if (sourceAssemblies.Contains(assembly.Name) && properties.Aliases.IsDefaultOrEmpty)
                    return;
                if (!identities.Add((assembly.FullName, properties)))
                    return;
                if (!_metadata.TryGetValue(path, out var metadata))
                {
                    var bytes = File.ReadAllBytes(path);
                    metadata = (ImmutableCollectionsMarshal.AsImmutableArray(bytes), SHA256.HashData(bytes));
                    _metadata.Add(path, metadata);
                }
                fingerprint.AppendData(metadata.Hash);
                if (!_references.TryGetValue((path, properties), out var reference))
                {
                    reference = MetadataReference.CreateFromImage(metadata.Bytes, properties, filePath: path);
                    _references.Add((path, properties), reference);
                }

                references.Add(reference);
            }
            catch (Exception exception) when (
                exception is IOException or BadImageFormatException or UnauthorizedAccessException or ArgumentException)
            {
                fingerprint.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes($"missing reference:{path}\n")));
                Report(input, "AV1005", $"Could not load assembly reference {Relative(path)}: {exception.GetType().Name}.");
            }
        }

        private void Report(AssemblyInput input, string code, string message) =>
            _diagnostics.Add(new AnalysisDiagnostic(code, message, input.Name));

        private string Relative(string path) =>
            Path.IsPathRooted(path) ? Path.GetFileName(path) : path;
    }
}
