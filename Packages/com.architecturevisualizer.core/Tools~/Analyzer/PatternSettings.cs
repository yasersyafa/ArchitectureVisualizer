using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using ArchitectureVisualizer.Core.Models;

namespace ArchitectureVisualizer.Analyzer
{
    internal sealed class PatternSettings
    {
        public const string AssetPath = "ProjectSettings/ArchitectureVisualizerPatterns.json";

        public string[] ServiceLookups { get; set; } = Array.Empty<string>();
        public string[] ServiceRegistrations { get; set; } = Array.Empty<string>();
        public string[] EventPublishers { get; set; } = Array.Empty<string>();
        public string[] EventSubscribers { get; set; } = Array.Empty<string>();
        public string[] StateTransitions { get; set; } = Array.Empty<string>();
        public bool SingletonAnalysis { get; set; }
        public byte[] Fingerprint { get; private set; } = Array.Empty<byte>();

        public static PatternSettings Load(string root, List<AnalysisDiagnostic> diagnostics)
        {
            var fingerprint = Array.Empty<byte>();
            try
            {
                var bytes = File.ReadAllBytes(Path.Combine(root, AssetPath));
                fingerprint = SHA256.HashData(bytes);
                var settings = JsonSerializer.Deserialize<PatternSettings>(bytes)
                    ?? throw new JsonException("Expected an object.");
                settings.Fingerprint = fingerprint;
                settings.ServiceLookups = ReadMethods(settings.ServiceLookups, nameof(ServiceLookups), diagnostics);
                settings.ServiceRegistrations = ReadMethods(settings.ServiceRegistrations, nameof(ServiceRegistrations), diagnostics);
                settings.EventPublishers = ReadMethods(settings.EventPublishers, nameof(EventPublishers), diagnostics);
                settings.EventSubscribers = ReadMethods(settings.EventSubscribers, nameof(EventSubscribers), diagnostics);
                settings.StateTransitions = ReadMethods(settings.StateTransitions, nameof(StateTransitions), diagnostics);
                return settings;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                Report(diagnostics, $"Could not read {AssetPath}: {exception.Message}");
            }
            return new PatternSettings { Fingerprint = fingerprint };
        }

        private static string[] ReadMethods(string[] methods, string field, List<AnalysisDiagnostic> diagnostics)
        {
            var values = methods ?? Array.Empty<string>();
            var valid = values.Where(id => id != null && id.StartsWith("M:", StringComparison.Ordinal) && id.Length > 2).ToArray();
            if (valid.Length != values.Length)
                Report(diagnostics, $"{AssetPath}: {field} requires exact Roslyn method IDs starting with M:.");
            return valid;
        }

        private static void Report(List<AnalysisDiagnostic> diagnostics, string message) =>
            diagnostics.Add(new AnalysisDiagnostic("AVPATTERN", message, null, new SourceLocation(AssetPath, 1, 1, 0, 0)));
    }
}
