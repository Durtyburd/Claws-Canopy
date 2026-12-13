"""Compile the real host brain with isolated test doubles using the installed Unity compiler."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import sys


def main():
    here = Path(__file__).resolve().parent
    root = here.parents[1]
    version = (root / "ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split()[-1]
    default = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Unity/Hub/Editor" / version / "Editor/Data"
    data = Path(os.environ.get("UNITY_EDITOR_DATA", default))
    runtime = data / "NetCoreRuntime"
    compiler = data / "DotNetSdkRoslyn"
    dotnet = runtime / "dotnet.exe"
    libraries = next((runtime / "shared/Microsoft.NETCore.App").iterdir())
    with tempfile.TemporaryDirectory() as folder:
        output = Path(folder) / "Offline.dll"
        shutil.copyfile(compiler / "csc.runtimeconfig.json", output.with_suffix(".runtimeconfig.json"))
        refs = [f"-r:{libraries / name}" for name in ("System.Private.CoreLib.dll", "System.Runtime.dll",
                "System.Console.dll", "System.Collections.dll", "System.Linq.dll", "System.Diagnostics.Process.dll", "System.ComponentModel.Primitives.dll")]
        subprocess.run([dotnet, compiler / "csc.dll", "/noconfig", "/nostdlib", "/optimize+", *refs, f"/out:{output}",
                        here / "NightBenchmark.cs", here / "OfflineStubs.cs", here / "WildlifeTests.cs",
                        root / "Assets/Scripts/Prototype/ForestHabitat.cs",
                        root / "Assets/Scripts/Prototype/Wildlife.cs"], check=True)
        subprocess.run([dotnet, output, *sys.argv[1:]], check=True)


if __name__ == "__main__":
    main()
