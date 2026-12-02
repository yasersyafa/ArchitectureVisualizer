import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory


def main(executable, core_library, snapshot_path=None):
    with TemporaryDirectory(prefix="av-analyzer-", dir=os.environ["TMPDIR"]) as scratch:
        root = Path(scratch)

        def source(name, text):
            relative = f"Assets/{name}.cs"
            path = root / relative
            path.parent.mkdir(exist_ok=True)
            path.write_text(text, encoding="utf-8")
            return {"Path": str(path), "AssetPath": relative, "AssetGuid": None}

        def assembly(name, sources, references=(), defines=(), response_files=()):
            return {
                "Name": name,
                "DefinitionPath": None,
                "DefinitionGuid": None,
                "EditorOnly": name == "Consumer",
                "LanguageVersion": "9.0",
                "AllowUnsafe": False,
                "Defines": list(defines),
                "CompilerArguments": [],
                "ResponseFiles": list(response_files),
                "SourceReferences": list(references),
                "DeclaredReferences": list(references),
                "MetadataReferences": [core_library],
                "Sources": sources,
                "HasCompilerExtensions": False,
            }

        library = assembly("Library", [
            source("B", """namespace Api
{
    public partial class B
    {
        public static void Go() { }
        public event System.Action Changed;
        public void Raise() => Changed?.Invoke();
    }
    public interface I { }
    public class Parent { public class Inner<T> { } }
    public class Holder<T> { }
    public static class Extensions { public static void Touch(this B value) { } }
}
namespace Other { public class B { } }
"""),
            source("B.Part", "namespace Api { public partial class B { } }"),
            source("Cycles", """public class CycleA { public CycleB Neighbor; }
public class CycleB { public CycleA Neighbor; }
public class Isolated { }
"""),
        ])
        response = root / "consumer.rsp"
        response.write_text("-define:RESPONSE\n", encoding="utf-8")
        consumer = assembly("Consumer", [source("A", """using Api;
using Pick = Api.B;
public class A : Parent, I
{
#if FEATURE && RESPONSE
    public Pick First;
    public Pick Second;
#endif
    public Missing Unknown;
    public void Run(Pick target)
    {
        Pick.Go();
        target.Changed += OnChanged;
        target.Changed -= OnChanged;
        target.Touch();
        var holder = new Holder<Pick>();
        var nested = typeof(Parent.Inner<int>);
    }
    static void OnChanged() { }
}
""")], references=["Library"], defines=["FEATURE"], response_files=[str(response)])
        independent = assembly("Independent", [source("Spare", "namespace CacheFixture { public class Spare { } }")])
        reference_copy = root / "Framework.dll"
        reference_copy.write_bytes(Path(core_library).read_bytes() + b"\0")
        independent["MetadataReferences"] = [str(reference_copy)]
        request = {
            "SchemaVersion": 5,
            "ProjectRoot": str(root),
            "ContextId": "Fixture | Editor",
            "Assemblies": [consumer, library, independent],
        }

        def run():
            result = subprocess.run([executable], cwd=scratch, input=json.dumps(request),
                                    capture_output=True, text=True, check=False, timeout=30)
            assert result.returncode == 0, result.stderr
            return json.loads(result.stdout)

        snapshot = run()
        assert snapshot["ReusedAssemblyCount"] == 0
        if snapshot_path is not None:
            Path(snapshot_path).write_text(json.dumps(snapshot), encoding="utf-8")
        assert snapshot["SchemaVersion"] == 5 and snapshot["ContextId"] == request["ContextId"]
        assert len(snapshot["InputFingerprint"]) == 64
        identities = {record["MetadataName"]: record["Id"] for record in snapshot["_types"]}
        assert {"A", "Api.B", "Other.B", "Api.Parent+Inner`1"} <= identities.keys()
        assert any(record["MetadataName"] == "System.Action" and record["IsBoundary"] for record in snapshot["_types"])
        assert any(record["IsBoundary"] for record in snapshot["_assemblies"])
        edges = snapshot["_relationships"]

        def related(source_name, target_name, kind):
            return next(edge for edge in edges
                        if edge["SourceTypeId"] == identities[source_name]
                        and edge["TargetTypeId"] == identities[target_name] and edge["Kind"] == kind)

        field = related("A", "Api.B", 2)
        assert [(e["Source"]["AssetPath"], e["Source"]["Line"], e["Source"]["Column"])
                for e in field["_evidence"]] == [("Assets/A.cs", 6, 12), ("Assets/A.cs", 7, 12)]
        assert all({loc["AssetPath"] for loc in e["_targets"]} == {"Assets/B.cs", "Assets/B.Part.cs"}
                   for e in field["_evidence"])
        call = related("A", "Api.B", 7)
        assert [loc["AssetPath"] for loc in call["_evidence"][0]["_targets"]] == ["Assets/B.cs"]
        print("PASS: directed alias, two deduplicated occurrences, partial target ambiguity, concrete method target")

        for target, kind in [("Api.Parent", 0), ("Api.I", 1), ("Api.B", 5), ("Api.B", 10),
                             ("Api.B", 13), ("Api.B", 14), ("Api.Extensions", 16),
                             ("Api.Holder`1", 8), ("Api.Parent+Inner`1", 19)]:
            assert related("A", target, kind)["_evidence"]
        assert related("Api.B", "Api.B", 15)["_evidence"]
        print("PASS: semantic kinds for bases, signatures, calls, extensions, generics, typeof, and events")

        assert snapshot["IsPartial"]
        assert any(diagnostic["Code"] == "CS0246" for diagnostic in snapshot["_diagnostics"])
        assert any(edge["SourceTypeId"] == identities["A"] and edge["TargetTypeId"] is None
                   and edge["UnresolvedTarget"] == "Missing" for edge in edges)
        warm = run()
        assert warm["ReusedAssemblyCount"] == 3
        assert warm["InputFingerprint"] == snapshot["InputFingerprint"]
        for key in ("_files", "_types", "_assemblies", "_relationships", "_diagnostics"):
            assert warm[key] == snapshot[key], key
        consumer["Defines"] = []
        consumer["MetadataReferences"].append(str(root / "missing.dll"))
        changed = run()
        assert changed["ReusedAssemblyCount"] == 2
        assert changed["InputFingerprint"] != snapshot["InputFingerprint"]
        assert changed["IsPartial"] and any(d["Code"] == "AV1005" for d in changed["_diagnostics"])
        assert not any(edge["Kind"] == 2 and edge["TargetTypeId"] == identities["Api.B"]
                       for edge in changed["_relationships"])
        print("PASS: unresolved symbols, missing metadata, stable fingerprint, and effective compiler defines")

        cache = root / "Library/ArchitectureVisualizer/Cache"
        library_key = hashlib.sha256(b"Library").hexdigest().upper()
        (cache / f"{library_key}.avcache").write_bytes(b"incomplete record")
        repaired = run()
        assert repaired["ReusedAssemblyCount"] == 2 and repaired["_relationships"] == changed["_relationships"]
        assert run()["ReusedAssemblyCount"] == 3

        library_source = Path(library["Sources"][0]["Path"])
        stamp = library_source.stat()
        library_source.write_text(library_source.read_text().replace("void Go()", "void Gx()"), encoding="utf-8")
        os.utime(library_source, ns=(stamp.st_atime_ns, stamp.st_mtime_ns))
        dependent_change = run()
        assert library_source.stat().st_size == stamp.st_size
        assert dependent_change["ReusedAssemblyCount"] == 1
        assert any(d["Code"] == "CS0117" for d in dependent_change["_diagnostics"])

        stamp = reference_copy.stat()
        with reference_copy.open("r+b") as metadata:
            metadata.seek(-1, os.SEEK_END)
            metadata.write(b"\x01")
        os.utime(reference_copy, ns=(stamp.st_atime_ns, stamp.st_mtime_ns))
        assert run()["ReusedAssemblyCount"] == 2
        print("PASS: intact reuse, cold recovery, same-size source and metadata changes, reverse dependents")

        nested = root / "nested.rsp"
        nested.write_text("-define:NESTED\n", encoding="utf-8")
        response.write_text(f'@"{nested}"\n', encoding="utf-8")
        assert run()["ReusedAssemblyCount"] == 2
        assert run()["ReusedAssemblyCount"] == 2
        request["ContextId"] = "Fixture | Changed context"
        assert run()["ReusedAssemblyCount"] == 0
        print("PASS: untracked response options bypass reuse and context changes are a full miss")


if __name__ == "__main__":
    main(str(Path(sys.argv[1]).resolve()), str(Path(sys.argv[2]).resolve()), *sys.argv[3:])
