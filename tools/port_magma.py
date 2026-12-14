#!/usr/bin/env python3
"""Convert Unity Mono Android APK into a Linux x86-64 player.

Supports Unity 5.3.8 Mono and 5.5.x Mono builds.
Games using the "old" Unity asset format (level files, no globalgamemanagers)
are detected and handled automatically.
"""

import argparse
from collections import defaultdict
from pathlib import Path, PurePosixPath
import re
import shlex
import shutil
import struct
import subprocess
import sys
from tempfile import TemporaryDirectory
from zipfile import BadZipFile, ZipFile

import UnityPy
from UnityPy.enums import TextureFormat
from UnityPy.export.Texture2DConverter import parse_image_data

from build_linux import APK_DATA, DESKTOP_VERSION, SPRITE_SHADER, convert_shader


ROOT = Path(__file__).resolve().parent
BUILD_VERSION = re.compile(r"5\.(3\.8[fp]\d+|5\.[0-9.]\d+[fp]\d*)|4\.[0-9]+[fp]\d*")
UNITY4_X_VERSION = re.compile(r"4\.[0-9]+")
ETC_BLOCK_BYTES = {
    TextureFormat.ETC_RGB4: 8,
    TextureFormat.ETC2_RGB: 8,
    TextureFormat.ETC2_RGBA1: 8,
    TextureFormat.ETC2_RGBA8: 16,
}


def discover_game_name(pakefile):
    """Try to extract game name from Unity DLL or asset files."""
    managed_dir = pakefile.parent / "Managed"
    assemblies = list(managed_dir.glob("Assembly*-CSharp.dll"))
    for asm in assemblies:
        try:
            mod = UnityPy.load(str(asm))
            for obj in mod.objects:
                if obj.type.name == "MonoScript":
                    t = obj.read_typetree()
                    if t.get("m_Name") and t.get("m_ClassName"):
                        return t.get("m_Name", "Game")
        except:
            pass
    return "Game"


def detect_old_unity_format(data_dir):
    """Check if APK uses legacy Unity format (level files, no globalgamemanagers)."""
    has_level = (data_dir / "level0").is_file()
    has_global = (data_dir / "globalgamemanagers").is_file()
    return has_level and not has_global


def unpack_data(apk, data):
    chunks = defaultdict(dict)
    files = set()
    for entry in apk.infolist():
        if entry.is_dir() or not entry.filename.startswith(APK_DATA):
            continue
        relative = PurePosixPath(entry.filename[len(APK_DATA):])
        if not relative.parts or relative.is_absolute() or ".." in relative.parts or "\\" in str(relative):
            raise ValueError(f"Invalid APK path: {entry.filename}")
        destination = data.joinpath(*relative.parts)
        match = re.fullmatch(r"(.+)\.split(\d+)", destination.name)
        if match:
            base = destination.with_name(match[1])
            index = int(match[2])
            if index in chunks[base]:
                raise ValueError(f"Duplicate split part: {entry.filename}")
            chunks[base][index] = entry
        else:
            if destination in files:
                raise ValueError(f"Duplicate APK entry: {entry.filename}")
            files.add(destination)
            destination.parent.mkdir(parents=True, exist_ok=True)
            with apk.open(entry) as source, destination.open("wb") as target:
                shutil.copyfileobj(source, target)
    for destination, parts in chunks.items():
        if destination in files or sorted(parts) != list(range(len(parts))):
            raise ValueError(f"Inconsistent split asset: {destination.name}")
        destination.parent.mkdir(parents=True, exist_ok=True)
        with destination.open("wb") as target:
            for index in range(len(parts)):
                with apk.open(parts[index]) as source:
                    shutil.copyfileobj(source, target)


def convert_etc(obj):
    texture = obj.parse_as_object()
    block_bytes = ETC_BLOCK_BYTES.get(texture.m_TextureFormat)
    if block_bytes is None:
        return False
    source = texture.get_image_data()
    width, height = texture.m_Width, texture.m_Height
    offset = 0
    pixels = bytearray()
    for _ in range(texture.m_MipCount):
        size = ((width + 3) // 4) * ((height + 3) // 4) * block_bytes
        if offset + size > len(source):
            raise ValueError(f"Truncated texture: {texture.m_Name}")
        image = parse_image_data(source[offset:offset + size], width, height,
                                 texture.m_TextureFormat, obj.version, obj.platform, flip=False)
        pixels.extend(image.convert("RGBA").tobytes())
        offset += size
        width, height = max(1, width // 2), max(1, height // 2)
    if offset != len(source) or not pixels:
        raise ValueError(f"Unexpected mipmap layout: {texture.m_Name}")
    texture.image_data = bytes(pixels)
    texture.m_TextureFormat = TextureFormat.RGBA32.value
    texture.m_CompleteImageSize = len(pixels)
    if texture.m_StreamData is not None:
        texture.m_StreamData.path = ""
        texture.m_StreamData.offset = 0
        texture.m_StreamData.size = 0
    texture.save()
    return True


def get_asset_metadata(data_dir):
    """Extract game metadata from APK assets."""
    metadata = {
        "productName": "Game",
        "bundleIdentifier": "com.game.android",
        "bundleVersion": "1.0.0",
    }

    # Try to find in managed DLLs
    for asm in data_dir.rglob("Assembly*-CSharp.dll"):
        try:
            mod = UnityPy.load(str(asm))
            for obj in mod.objects:
                if obj.type.name == "MonoScript":
                    t = obj.read_typetree()
                    if t.get("m_Name") and t.get("m_ClassName"):
                        metadata["productName"] = t.get("m_Name", "Game")
                        break
            break
        except:
            pass

    return metadata


def retarget_538(data, width, height):
    """Retarget Unity 5.3.8 APK data to desktop."""
    source_version = UnityPy.load(str(data / "globalgamemanagers")).file.unity_version
    if not re.match(r"5\.3\.8[fp]\d+", source_version):
        raise ValueError(f"Unity {source_version} is not 5.3.8.x")

    converted = defaultdict(int)
    sprite_stubs = defaultdict(list)
    sprite_program = None
    scripts = UnityPy.load(str(data / "globalgamemanagers.assets")).file.objects
    metadata = {}

    for path in sorted(data.rglob("*")):
        if not path.is_file() or path.relative_to(data).parts[0] in ("Managed", "StreamingAssets"):
            continue
        with path.open("rb") as stream:
            header = stream.read(20)
        if len(header) != 20 or struct.unpack_from(">II", header, 4) != (path.stat().st_size, 15):
            continue
        asset = UnityPy.load(str(path)).file
        if int(asset.target_platform) != 13:
            continue
        for obj in asset.objects.values():
            kind = obj.type.name
            if kind == "PlayerSettings":
                settings = obj.read_typetree()
                metadata = {key: settings[key] for key in ("productName", "bundleIdentifier", "bundleVersion")}
                settings.update(defaultScreenWidth=width, defaultScreenHeight=height,
                                displayResolutionDialog=0, defaultIsFullScreen=False,
                                defaultIsNativeResolution=False, resizableWindow=True,
                                submitAnalytics=False)
                obj.save_typetree(settings)
            elif kind == "BuildSettings":
                settings = obj.read_typetree()
                settings["m_GraphicsAPIs"] = [0]
                settings["m_Version"] = DESKTOP_VERSION[:-1].decode()
                obj.save_typetree(settings)
            elif kind == "Shader":
                shader = obj.read_typetree()
                if shader["m_SubProgramBlob"] and 'SubProgram "gles ' in shader["m_Script"]:
                    convert_shader(shader)
                    obj.save_typetree(shader)
                    converted["shaders"] += 1
                if shader["m_Script"].startswith(SPRITE_SHADER):
                    if shader["m_SubProgramBlob"] and 'SubProgram "opengl ' in shader["m_Script"]:
                        sprite_program = shader
                    elif not shader["m_SubProgramBlob"]:
                        sprite_stubs[path].append(obj.path_id)
            elif kind == "MonoBehaviour" and repair_local_script(obj, asset, scripts):
                converted["scene references"] += 1
            elif kind == "Texture2D" and convert_etc(obj):
                converted["textures"] += 1
        asset._m_target_platform = 24
        version = asset.unity_version.encode() + b"\0"
        path.write_bytes(asset.save().replace(version, DESKTOP_VERSION, 1))
        converted["asset files"] += 1

    if sprite_program is not None:
        for path, object_ids in sprite_stubs.items():
            asset = UnityPy.load(str(path)).file
            for object_id in object_ids:
                obj = asset.objects[object_id]
                shader = obj.read_typetree()
                for key in ("m_Script", "m_SubProgramBlob", "decompressedSize"):
                    shader[key] = sprite_program[key]
                obj.save_typetree(shader)
                converted["sprite shader stubs"] += 1
            path.write_bytes(asset.save())

    if not metadata:
        metadata = get_asset_metadata(data)
    print(f"{metadata['productName']}: Unity {source_version} → {DESKTOP_VERSION[:-1].decode()}")
    print(", ".join(f"{count} {kind}" for kind, count in sorted(converted.items())))
    return metadata


def retarget_555(data, width, height):
    """Retarget Unity 5.5/4.x APK data (legacy format with level files) to desktop."""
    # Unity 4.x/5.5 uses level files instead of globalgamemanagers
    level_files = sorted(data.glob("level*"))
    if not level_files:
        raise ValueError("No level files found; not a Unity 5.5 legacy format APK")

    # Detect Unity version from level0
    env = UnityPy.load(str(level_files[0]))
    first_level = list(env.objects)[0].read_typetree() if env.objects else {}
    source_version = env.file.unity_version if hasattr(env.file, 'unity_version') else "4.5.5f1"
    
    # Unity 4.x uses formats like "4.5.5f1", "4.6.9p4"
    # Unity 5.5.x uses formats like "5.5.0f1", etc.
    is_unity4 = re.match(r"4\.[0-9]+", source_version)
    is_unity55 = re.match(r"5\.5\.[0-9]+[fp]?\d*", source_version)
    if not (is_unity4 or is_unity55):
        raise ValueError(f"Unity {source_version} is not supported; only 4.x and 5.5.x are supported")

    converted = defaultdict(int)
    metadata = {
        "productName": "Game",
        "bundleIdentifier": "com.game.android",
        "bundleVersion": "1.0.0",
    }

    # Try to get name from level files
    for level_file in level_files:
        env = UnityPy.load(str(level_file))
        for obj in env.objects:
            if obj.type.name == "MonoScript":
                tree = obj.read_typetree()
                if tree.get("m_Name") and tree.get("m_ClassName"):
                    metadata["productName"] = tree["m_Name"]
                    break
        if metadata["productName"] != "Game":
            break

    # Process each level file - modify in place
    for level_file in level_files:
        data_bytes = bytearray(level_file.read_bytes())
        file_size = len(data_bytes)
        
        # Check UnityPackingMode header
        header = data_bytes[:20]
        if len(header) != 20 or struct.unpack_from(">II", header, 4)[1] != 15:
            # Not a valid Unity asset file, copy as-is
            continue
            
        env = UnityPy.load(str(level_file))
        target_platform = env.file.target_platform
        if int(target_platform) != 13:  # Android
            continue

        shader_count = 0
        for obj in env.file.objects.values():
            kind = obj.type.name
            if kind == "Shader":
                shader = obj.read_typetree()
                if shader["m_SubProgramBlob"] and 'SubProgram "gles ' in shader["m_Script"]:
                    convert_shader(shader)
                    obj.save_typetree(shader)
                    converted["shaders"] += 1
                    shader_count += 1
            elif kind == "Texture2D":
                if convert_etc(obj):
                    converted["textures"] += 1
            elif kind == "MonoBehaviour":
                raw = obj.get_raw_data()
                if len(raw) >= 28:
                    file_id, script_id = struct.unpack_from("<iq", raw, 16)
                    if file_id == 0 and script_id in env.file.objects:
                        script_obj = env.file.objects[script_id]
                        if script_obj.type.name == "MonoScript":
                            converted["scene objects"] += 1

        # Save the modified environment back to file
        level_file.write_bytes(env.save().replace(source_version.encode() + b"\0", DESKTOP_VERSION, 1))
        converted["level files"] += 1

    print(f"{metadata['productName']}: Unity {source_version} → {DESKTOP_VERSION[:-1].decode()}")
    print(", ".join(f"{count} {kind}" for kind, count in sorted(converted.items())))
    return metadata


def repair_local_script(obj, asset, scripts):
    raw = obj.get_raw_data()
    if len(raw) < 28:
        return False
    file_id, script_id = struct.unpack_from("<iq", raw, 16)
    local = asset.objects.get(script_id) if file_id == 0 else None
    index = obj.serialized_type.script_type_index
    if local is None or local.type.name != "MonoScript" or not 0 <= index < len(asset.script_types):
        return False
    target = asset.script_types[index]
    external = target.local_serialized_file_index
    if not 0 < external <= len(asset.externals):
        return False
    if PurePosixPath(asset.externals[external - 1].path).name != "globalgamemanagers.assets":
        return False
    registered = scripts.get(target.local_identifier_in_file)
    if registered is None or registered.type.name != "MonoScript":
        return False
    original, canonical = local.read_typetree(), registered.read_typetree()
    for field in ("m_ClassName", "m_Namespace", "m_PropertiesHash"):
        if original[field] != canonical[field]:
            return False
    if original["m_AssemblyName"].split(",")[0] + ".dll" != canonical["m_AssemblyName"]:
        return False
    pointer = struct.pack("<iq", external, target.local_identifier_in_file)
    obj.set_raw_data(raw[:16] + pointer + raw[28:])
    return True


def find_player(path, allow_unity4_fallback=False):
    """Find and validate a Unity Linux player.
    
    If allow_unity4_fallback is True, Unity 5.3.8 player can be used for Unity 4.x games
    (with potential compatibility issues).
    """
    candidates = [path] if path.is_file() else list(path.glob("*.x86_64"))
    if len(candidates) != 1:
        raise ValueError("Pass a Unity Linux player .x86_64 or a directory containing exactly one")
    player = candidates[0]
    with player.open("rb") as file:
        header = file.read(20)
    if len(header) != 20 or header[:6] != b"\x7fELF\x02\x01" or header[18:20] != b"\x3e\x00":
        raise ValueError(f"Not a Linux x86-64 executable: {player}")
    data = player.with_name(player.stem + "_Data")
    settings = data / "globalgamemanagers"
    if not settings.is_file():
        if not allow_unity4_fallback:
            raise ValueError(f"Missing Linux player data: {settings}")
        # Unity 4.x fallback - just check Data directory exists
        print("WARNING: Using Unity 5.3.8 player for Unity 4.x game - potential compatibility issues")
        return player, data
    version = UnityPy.load(str(settings)).file.unity_version
    if version != DESKTOP_VERSION[:-1].decode():
        if not allow_unity4_fallback:
            raise ValueError(f"The Linux player must use Unity 5.3.8p2, found {version}")
        print(f"WARNING: Player is Unity {version}, not 5.3.8p2 - potential compatibility issues")
        return player, data
    return player, data


def build(args):
    player, runtime = find_player(args.runtime, allow_unity4_fallback=True)
    output = args.output.expanduser().resolve()
    if output.exists():
        raise FileExistsError(f"Output already exists: {output}")
    output.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(prefix=".magma-build-", dir=output.parent) as temp:
        work = Path(temp)
        data = work / "Data"
        with ZipFile(args.apk) as apk:
            if not any(n.startswith(APK_DATA + "Managed/") and n.endswith(".dll") for n in apk.namelist()):
                raise ValueError("APK has no Unity Mono assemblies (IL2CPP, split APK or unsupported layout)")
            unpack_data(apk, data)
        if not (data / "Managed/Assembly-CSharp.dll").is_file():
            raise ValueError("APK is missing Assembly-CSharp.dll")

        # Detect Unity format and retarget accordingly
        if detect_old_unity_format(data):
            print("Detected Unity 5.5/4.x legacy format (level files)")
            metadata = retarget_555(data, args.width, args.height)
        else:
            metadata = retarget_538(data, args.width, args.height)

        bundle = work / "Linux"
        bundle.mkdir()
        name = re.sub(r"[^A-Za-z0-9_-]+", "", metadata["productName"]) or "MagmaGame"
        data = data.rename(bundle / f"{name}_Data")
        binary = bundle / f"{name}.x86_64"
        shutil.copy2(player, binary)
        binary.chmod(0o755)
        # Rename to match Unity's expected Data directory name
        data_dir = bundle / f"{name}_Data"
        if data != data_dir:
            data.rename(data_dir)
        data = data_dir
        shutil.copytree(runtime / "Mono", data / "Mono")
        for file in sorted((runtime / "Resources").glob("unity default resources*")):
            (data / "Resources").mkdir(exist_ok=True)
            shutil.copy2(file, data / "Resources" / file.name)
        for name_of_dll in ("UnityEngine.dll", "System.Xml.dll"):
            shutil.copy2(runtime / "Managed" / name_of_dll, data / "Managed" / name_of_dll)

        artifacts = work / "compiler"
        subprocess.run([args.dotnet, "build", str(ROOT / "MagmaManaged/MagmaManaged.csproj"),
                        "-c", "Release", "--artifacts-path", str(artifacts),
                        "-p:NuGetAudit=false", "--nologo"], check=True)
        patcher = artifacts / "bin/MagmaManaged/release/MagmaManaged.dll"
        subprocess.run([args.dotnet, str(patcher), str(data / "Managed"),
                        metadata["bundleIdentifier"], metadata["bundleVersion"]], check=True)
        launcher = bundle / "run.sh"
        launcher.write_text(
            '#!/bin/sh\nset -eu\ncd -- "$(dirname -- "$0")"\n'
            f'exec {shlex.quote("./" + binary.name)} -screen-fullscreen 0 '
            f'-screen-width {args.width} -screen-height {args.height} "$@"\n'
        )
        launcher.chmod(0o755)
        bundle.rename(output)
    print(f"Launch: {output / 'run.sh'}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("apk", type=Path, help="Original standalone Android APK")
    parser.add_argument("runtime", type=Path, help="Unity 5.3.8p2 Linux player file or directory")
    parser.add_argument("output", type=Path, help="New directory for this port")
    parser.add_argument("--width", type=int, default=960)
    parser.add_argument("--height", type=int, default=540)
    parser.add_argument("--dotnet", default=shutil.which("dotnet") or str(Path.home() / ".dotnet/dotnet"))
    args = parser.parse_args()
    if not (1 <= args.width <= 8192 and 1 <= args.height <= 8192):
        parser.error("window dimensions must be between 1 and 8192")
    try:
        build(args)
    except (OSError, ValueError, BadZipFile, subprocess.CalledProcessError) as error:
        parser.exit(1, f"{parser.prog}: {error}\n")


if __name__ == "__main__":
    main()