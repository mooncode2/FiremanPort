#!/usr/bin/env python3
"""Build and install the desktop features into a Fireman Linux player."""

import argparse
from pathlib import Path
import shutil
import subprocess
from tempfile import TemporaryDirectory


def install(managed, dotnet):
    tools = Path(__file__).resolve().parent
    with TemporaryDirectory(prefix="fireman-desktop-") as temporary:
        artifacts = Path(temporary)
        for project in ("LinuxManaged", "FiremanDesktop"):
            subprocess.run([
                dotnet, "build", str(tools / project / (project + ".csproj")),
                "-c", "Release", "--artifacts-path", str(artifacts),
                "-p:GameManaged=" + str(managed), "-p:NuGetAudit=false",
            ], check=True)
        patcher = artifacts / "bin/LinuxManaged/release/LinuxManaged.dll"
        extension = artifacts / "bin/FiremanDesktop/release/FiremanDesktop.dll"
        subprocess.run([dotnet, str(patcher), "--desktop", str(managed), str(extension)], check=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player", type=Path, nargs="?",
                        default=Path(__file__).resolve().parents[1] / "dist/linux-x86_64")
    parser.add_argument("--dotnet", default=shutil.which("dotnet") or str(Path.home() / ".dotnet/dotnet"))
    args = parser.parse_args()
    install((args.player / "Fireman_Data/Managed").resolve(), args.dotnet)
