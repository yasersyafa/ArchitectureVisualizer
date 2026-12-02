import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory


def verify(executable, core_library, snapshot_path):
    fixtures = Path(__file__).resolve().parent.parent / "PatternFixtures"
    with TemporaryDirectory(prefix="av-patterns-", dir=os.environ["TMPDIR"]) as scratch:
        project = Path(scratch)
        assets = project / "Assets"
        shutil.copytree(fixtures, assets)
        settings = project / "ProjectSettings" / "ArchitectureVisualizerPatterns.json"
        settings.parent.mkdir()
        request = {
            "SchemaVersion": 5,
            "ProjectRoot": scratch,
            "ContextId": "Pattern fixture",
            "Assemblies": [{
                "Name": "Patterns", "LanguageVersion": "9.0", "MetadataReferences": [core_library],
                "Defines": [], "CompilerArguments": [], "ResponseFiles": [], "SourceReferences": [],
                "DeclaredReferences": [],
                "Sources": [{"Path": str(file), "AssetPath": f"Assets/{file.name}"} for file in sorted(assets.glob("*.cs"))]
            }],
        }

        def run():
            result = subprocess.run([executable], input=json.dumps(request), capture_output=True, text=True, timeout=30)
            assert result.returncode == 0, result.stderr
            return json.loads(result.stdout)

        def relations(scan, kind):
            names = {item["Id"]: item["MetadataName"] for item in scan["_types"]}
            return {(names[edge["SourceTypeId"]], names.get(edge["TargetTypeId"]), len(edge["_evidence"]))
                    for edge in scan["_relationships"] if edge["Kind"] == kind}

        disabled = run()
        assert not any(edge["Kind"] >= 27 for edge in disabled["_relationships"])
        assert run()["ReusedAssemblyCount"] == 1
        settings.write_text(json.dumps({
            "ServiceLookups": ["M:AvPatterns.Locator.Get``1"],
            "ServiceRegistrations": ["M:AvPatterns.Locator.Register``2"],
            "EventPublishers": ["M:AvPatterns.Bus.Publish``1(``0)", "M:AvPatterns.Bus.Publish(System.Type)"],
            "EventSubscribers": ["M:AvPatterns.Bus.Subscribe``1(System.Action{``0})"],
            "SingletonAnalysis": True,
            "StateTransitions": ["M:AvPatterns.Machine.Set(AvPatterns.IMode)", "M:AvPatterns.Machine.Set``1"],
        }), encoding="utf-8")
        enabled = run()
        assert enabled["ReusedAssemblyCount"] == 0 and enabled["InputFingerprint"] != disabled["InputFingerprint"]
        assert not enabled["IsPartial"], enabled["_diagnostics"]
        lookup = relations(enabled, 27)
        registration = relations(enabled, 28)
        binding = relations(enabled, 29)
        assert lookup == {("AvPatterns.Consumer", "AvPatterns.IService", 1), ("AvPatterns.Consumer", None, 1)}, lookup
        assert registration == {("AvPatterns.Composition", "AvPatterns.Service", 1), ("AvPatterns.Composition", None, 1)}, registration
        assert binding == {("AvPatterns.IService", "AvPatterns.Service", 1)}, binding
        publish = relations(enabled, 30)
        subscribe = relations(enabled, 31)
        assert {(owner, target) for owner, target, _ in publish | subscribe} == {
            ("AvPatterns.Publisher", "AvPatterns.Updated"), ("AvPatterns.Publisher", None),
            ("AvPatterns.Subscriber", "AvPatterns.Updated"), ("AvPatterns.Subscriber", None),
        }, (publish, subscribe)
        assert publish == {("AvPatterns.Publisher", "AvPatterns.Updated", 2), ("AvPatterns.Publisher", None, 1)}, publish
        assert subscribe == {("AvPatterns.Subscriber", "AvPatterns.Updated", 1), ("AvPatterns.Subscriber", None, 1)}, subscribe
        assert sum(len(edge["_evidence"]) for edge in enabled["_relationships"] if edge["Kind"] == 30) == 4
        access = relations(enabled, 32)
        role = relations(enabled, 33)
        contracts = relations(enabled, 34)
        transition = relations(enabled, 35)
        assert access == {("AvPatterns.StoreClient", "AvPatterns.SharedStore", 2)}, access
        assert role == {("AvPatterns.SharedStore", "AvPatterns.SharedStore", 2)}, role
        assert contracts == {("AvPatterns.Driver", "AvPatterns.IMode", 7)}, contracts
        assert transition == {("AvPatterns.Driver", "AvPatterns.IdleMode", 1),
                              ("AvPatterns.Driver", "AvPatterns.ActiveMode", 2), ("AvPatterns.Driver", None, 1)}, transition
        assert sum(len(edge["_evidence"]) for edge in enabled["_relationships"] if edge["Kind"] == 35) == 7
        warm = run()
        assert warm["ReusedAssemblyCount"] == 1 and warm["_relationships"] == enabled["_relationships"]
        Path(snapshot_path).write_text(json.dumps(enabled), encoding="utf-8")
        settings.write_text("{", encoding="utf-8")
        invalid = run()
        assert invalid["ReusedAssemblyCount"] == 0 and any(d["Code"] == "AVPATTERN" for d in invalid["_diagnostics"])
        assert not any(edge["Kind"] >= 27 for edge in invalid["_relationships"])
        print("PASS: opt-in locator roles, inferred binding, unresolved generics, lookalikes, cache and invalid configuration")
        print("PASS: event publishers and subscribers point to the event type, with generic and runtime targets unresolved")
        print("PASS: singleton static access and distinct inference, state contract and explicit transitions, unknown targets")


if __name__ == "__main__":
    verify(*[str(Path(argument).resolve()) for argument in sys.argv[1:]])
