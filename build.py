#!/usr/bin/env python3
"""Build Direct Quick Start against KSP 1.12.5 and run the startup selection checks."""
import argparse
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--ksp-root", type=Path, required=True)
game = parser.parse_args().ksp_root
project = Path(__file__).resolve().parent
managed = game / "KSP_x64_Data/Managed"
output = project / "dist/GameData/DirectQuickStart"
flags = ["mcs", "-sdk:4.8", "-langversion:7.2", "-warnaserror", "-optimize+"]
references = ["Assembly-CSharp", "UnityEngine.CoreModule", "UnityEngine.IMGUIModule",
              "UnityEngine.InputLegacyModule", "UnityEngine.TextRenderingModule", "UnityEngine.UIModule"]
with tempfile.TemporaryDirectory(prefix="direct-quick-start-") as scratch:
    scratch = Path(scratch)
    tests = scratch / "StartupTests.exe"
    subprocess.run([*flags, f"-out:{tests}", project / "src/StartupOptions.cs",
                    project / "tests/StartupTests.cs"], check=True)
    subprocess.run(["mono", tests], check=True)
    dll = scratch / "DirectQuickStart.dll"
    subprocess.run([*flags, "-target:library", f"-out:{dll}",
                    *(f"-r:{managed / (name + '.dll')}" for name in references),
                    *sorted((project / "src").glob("*.cs"))], check=True)
    (output / "Plugins").mkdir(parents=True, exist_ok=True)
    shutil.copy2(dll, output / "Plugins" / dll.name)
    shutil.copytree(project / "GameData/DirectQuickStart/PluginData", output / "PluginData", dirs_exist_ok=True)
print(output)

subprocess.run([sys.executable, project / "scripts/package.py"], check=True)
