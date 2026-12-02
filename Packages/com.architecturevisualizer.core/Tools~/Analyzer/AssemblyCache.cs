using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using ArchitectureVisualizer.Core.Models;

namespace ArchitectureVisualizer.Analyzer
{
    [DataContract]
    internal sealed class AssemblyEvidence
    {
        [DataMember] public string Fingerprint;
        [DataMember] public AssemblyRecord Assembly;
        [DataMember] public FileRecord[] Files;
        [DataMember] public TypeRecord[] Types;
        [DataMember] public TypeRecord[] BoundaryTypes;
        [DataMember] public Dictionary<string, string> BoundaryIdentities;
        [DataMember] public DependencyRelationship[] Relationships;
        [DataMember] public AnalysisDiagnostic[] Diagnostics;
    }

    internal sealed class AssemblyCache
    {
        private const int ChecksumSize = 32;
        private readonly string _root;

        public AssemblyCache(string projectRoot)
        {
            _root = Path.Combine(projectRoot, "Library", "ArchitectureVisualizer", "Cache");
        }

        public AssemblyEvidence Read(AssemblyCompilation assembly)
        {
            if (!assembly.Cacheable)
                return null;

            try
            {
                var bytes = File.ReadAllBytes(EntryPath(assembly));
                if (bytes.Length <= ChecksumSize ||
                    !SHA256.HashData(bytes.AsSpan(ChecksumSize)).AsSpan().SequenceEqual(bytes.AsSpan(0, ChecksumSize)))
                    return null;

                using var payload = new MemoryStream(bytes, ChecksumSize, bytes.Length - ChecksumSize);
                var cached = ScanProtocol.Read<AssemblyEvidence>(payload);
                return cached?.Fingerprint == assembly.Fingerprint && cached.Assembly?.Name == assembly.Input.Name &&
                       cached.Files != null && cached.Types != null && cached.BoundaryTypes != null &&
                       cached.BoundaryIdentities != null && cached.Relationships != null && cached.Diagnostics != null
                    ? cached : null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                or SerializationException or XmlException or FormatException or ArgumentException)
            {
                return null;
            }
        }

        public void Write(AssemblyCompilation assembly, AssemblyEvidence evidence)
        {
            if (!assembly.Cacheable)
                return;

            var path = EntryPath(assembly);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(_root);
                using var payload = new MemoryStream();
                ScanProtocol.Write(payload, evidence);
                var bytes = payload.GetBuffer().AsSpan(0, checked((int)payload.Length));
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(SHA256.HashData(bytes));
                    output.Write(bytes);
                }
                File.Move(temporary, path, overwrite: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SerializationException)
            {
                // Cache storage is optional. The freshly analyzed evidence is still usable.
            }
            finally
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            }
        }

        private string EntryPath(AssemblyCompilation assembly) =>
            Path.Combine(_root, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(assembly.Input.Name))) + ".avcache");
    }
}
