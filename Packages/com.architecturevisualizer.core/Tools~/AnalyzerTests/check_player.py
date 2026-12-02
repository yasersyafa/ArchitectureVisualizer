import hashlib
from pathlib import Path
import sys


def check_player(app, worker):
    player = next(path for path in (app / "Contents/MacOS").iterdir() if path.is_file())
    files = [path for path in app.rglob("*") if path.is_file()]
    managed = [path for path in files if path.suffix == ".dll"]
    worker_binaries = {
        path.name
        for path in worker.iterdir()
        if path.is_file() and (path.suffix == ".dll" or path.name.startswith("ArchitectureVisualizer.Analyzer"))
    }
    assert "ArchitectureVisualizer.Analyzer.dll" in worker_binaries, "Expected the published analyzer output."
    assert any(path.name == "Assembly-CSharp.dll" for path in managed), "Expected the project's runtime assembly."
    forbidden = [
        path.name for path in files
        if path.name in worker_binaries
        or path.name.startswith(("ArchitectureVisualizer.", "Microsoft.CodeAnalysis"))
        or path.name in ("Assembly-CSharp-Editor.dll", "AvFixture.Client.dll")
    ]
    assert not forbidden, forbidden
    with player.open("rb") as executable:
        print(f"Player executable: {player} SHA256 {hashlib.file_digest(executable, 'sha256').hexdigest()}")
    print(f"PASS: inspected {len(managed)} managed player assemblies and {len(files)} files. "
          "Runtime assembly present and Editor/analyzer binaries absent.")


if __name__ == "__main__":
    check_player(Path(sys.argv[1]), Path(sys.argv[2]))
