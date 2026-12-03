using System;
using System.IO;
using ArchitectureVisualizer.Analyzer;
using ArchitectureVisualizer.Core.Models;

try
{
    var request = ScanProtocol.Read<ScanRequest>(Console.OpenStandardInput());
    if (request == null || request.SchemaVersion != ScanRequest.CurrentSchemaVersion ||
        !Directory.Exists(request.ProjectRoot))
    {
        throw new InvalidDataException("Expected a supported Architecture Visualizer scan request and project root.");
    }

    var snapshot = SemanticAnalyzer.Analyze(request);
    ScanProtocol.Write(Console.OpenStandardOutput(), snapshot);
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}
