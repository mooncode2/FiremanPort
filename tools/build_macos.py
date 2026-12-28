#!/usr/bin/env python3
"""Package the desktop Fireman port with Unity 5.3.8p2 for Intel Macs / Rosetta."""
import argparse
import hashlib
from pathlib import Path
import plistlib
import shutil
import struct
import subprocess
from tempfile import TemporaryDirectory
from zipfile import ZipFile, ZIP_DEFLATED
from macos.verify import verify_binary

TOOLS = Path(__file__).resolve().parent
DIST = TOOLS.parent / "dist"
PKG_SHA256 = "85119588cae1cc4a89f5a4af634b53d53de3269f5f7947db941c4e1542a42b29"
VARIANT = "Variations/macosx64_nondevelopment_mono"


def unpack(package, work):
    if hashlib.sha256(package.read_bytes()).hexdigest() != PKG_SHA256:
        raise ValueError("Expected UnitySetup-Mac-Support-for-Editor-5.3.8p2.pkg")
    # Only extract the player. Do not run the installer or its scripts.
    payload = "TargetSupport.pkg.tmp/Payload"
    subprocess.run(["bsdtar", "xf", package, payload], cwd=work, check=True)
    subprocess.run(["bsdtar", "xf", payload, "./" + VARIANT], cwd=work, check=True)
    return work / VARIANT


def copy_assets(source, data):
    # Unity 5.3 serialized files, format 15. Both players use the same little-endian
    # RGBA textures and desktop OpenGL programs. Change only the BuildTarget field.
    data.mkdir(parents=True)
    files = [p for p in source.iterdir() if p.is_file() and p.name != "unity default resources"]
    files.append(source / "Resources/unity_builtin_extra")
    for src in files:
        dst = data / src.relative_to(source)
        dst.parent.mkdir(exist_ok=True)
        if src.suffix in (".resS", ".resource"):
            shutil.copyfile(src, dst)
            continue
        blob = bytearray(src.read_bytes())
        if (struct.unpack_from(">II", blob, 4) != (len(blob), 15) or
                blob[16:32] != struct.pack("<I8sI", 0, b"5.3.8p2", 24)):
            raise ValueError(f"Unexpected Unity data in {src}")
        struct.pack_into("<I", blob, 28, 27)  # StandaloneOSXIntel64
        dst.write_bytes(blob)


def compile_desktop(source, data, player, work):
    managed = data / "Managed"
    managed.mkdir()
    for dll in (source / "Managed").glob("*.dll"):
        if dll.name not in ("UnityEngine.dll", "FiremanDesktop.dll"):
            shutil.copyfile(dll, managed / dll.name)
    shutil.copyfile(player / "Data/Managed/UnityEngine.dll", managed / "UnityEngine.dll")
    build = ["dotnet", "build", "-c", "Release", "--artifacts-path", work / "obj",
             "-p:NuGetAudit=false"]
    subprocess.run([*build, TOOLS / "Desktop", f"-p:GameManaged={managed}",
                    "-p:DefineConstants=FIREMAN_MAC"], check=True)
    subprocess.run([*build, TOOLS / "LinuxManaged"], check=True)
    output = work / "obj/bin"
    subprocess.run(["dotnet", output / "LinuxManaged/release/LinuxManaged.dll",
                    "--desktop-mac", managed, output / "FiremanDesktop/release/FiremanDesktop.dll"],
                   check=True)


def customize(contents):
    (contents / "MacOS/UnityPlayer").rename(contents / "MacOS/Fireman")
    plist = contents / "Info.plist"
    info = plistlib.loads(plist.read_bytes())
    info.update(CFBundleName="Fireman", CFBundleDisplayName="Fireman", CFBundleExecutable="Fireman",
                CFBundleIdentifier="com.magmamobile.game.Fireman.desktop", CFBundleVersion="1",
                CFBundleShortVersionString="1.0", CFBundleIconFile="Fireman.icns",
                NSLocalNetworkUsageDescription="Fireman использует локальную сеть для игры вдвоём.")
    plist.write_bytes(plistlib.dumps(info))
    resources = contents / "Resources"
    # Original res/drawable-xxhdpi-v4/app_icon.png from Fireman 1.0.9.
    chunks = bytearray()
    for kind, size in [(b"icp4", 16), (b"icp5", 32), (b"icp6", 64), (b"ic07", 128), (b"ic08", 256)]:
        png = subprocess.check_output(["magick", TOOLS / "macos/app_icon.png", "-resize",
                                       f"{size}x{size}", "-strip", "png32:-"])
        if size == 64:
            (resources / "UnityPlayerIcon.png").write_bytes(png)
        chunks.extend(struct.pack(">4sI", kind, len(png) + 8) + png)
    (resources / "Fireman.icns").write_bytes(struct.pack(">4sI", b"icns", len(chunks) + 8) + chunks)


def build(args):
    dest = args.output.resolve()
    if dest.exists():
        raise FileExistsError(f"Choose a new output directory: {dest}")
    dest.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(prefix=".fireman-build-", dir=dest.parent) as tmp:
        work = Path(tmp)
        player = unpack(args.package.resolve(), work)
        out = work / "out"
        app = out / "Fireman.app"
        shutil.copytree(player / "UnityPlayer.app", app)
        contents = app / "Contents"
        customize(contents)
        data = contents / "Resources/Data"
        copy_assets(args.data, data)
        compile_desktop(args.data, data, player, work)
        subprocess.run(["rcodesign", "sign", app], check=True)
        verify_binary(contents / "MacOS/Fireman", contents)
        for dylib in contents.rglob("*.dylib"):
            verify_binary(dylib)
        archive = out / "Fireman-macOS-x86_64-Rosetta.zip"
        with ZipFile(archive, "w", ZIP_DEFLATED) as bundle:
            for path in sorted(app.rglob("*")):
                if path.is_file():
                    bundle.write(path, path.relative_to(out))
        with ZipFile(archive) as bundle:
            if bundle.testzip() or not (bundle.getinfo("Fireman.app/Contents/MacOS/Fireman").external_attr >> 16 & 0o111):
                raise ValueError("Invalid ZIP or missing executable mode")
        out.rename(dest)
        print(dest / archive.name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path, help="Unity Mac Support 5.3.8p2 .pkg")
    parser.add_argument("--data", type=Path, default=DIST / "linux-x86_64/Fireman_Data")
    parser.add_argument("--output", type=Path, default=DIST / "macos-x86_64")
    build(parser.parse_args())
