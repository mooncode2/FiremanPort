#!/usr/bin/env python3
"""Build Fireman Linux x86-64 from the iOS data and compatible Mono assemblies."""

import argparse
import os
import re
import shutil
import struct
import subprocess
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZipFile

import lz4.block
import UnityPy
from UnityPy.enums import TextureFormat
from UnityPy.export.Texture2DConverter import parse_image_data


IOS_DATA = "Payload/Fireman.app/Data/"
APK_DATA = "assets/bin/Data/"
DESKTOP_VERSION = b"5.3.8p2\0"
SPRITE_SHADER = 'Shader "EBArtSoft/Sprite - Colored Vertex"'
GL_SYMBOLS = {
    "_glesVertex": "gl_Vertex",
    "_glesColor": "gl_Color",
    "_glesNormal": "gl_Normal",
    "_glesMultiTexCoord0": "gl_MultiTexCoord0",
    "_glesMultiTexCoord1": "gl_MultiTexCoord1",
    "_glesTANGENT": "gl_MultiTexCoord4",
    "glstate_matrix_mvp": "gl_ModelViewProjectionMatrix",
    "glstate_matrix_modelview0": "gl_ModelViewMatrix",
    "glstate_matrix_invtrans_modelview0": "gl_ModelViewMatrixInverseTranspose",
}


def align4(size):
    return (size + 3) & ~3


def uint(data, offset):
    return struct.unpack_from("<I", data, offset)[0]


def desktop_program(program):
    if uint(program, 4) != 5:  # Unity's GLES combined vertex/fragment program
        return program
    offset = 24
    for _ in range(uint(program, 20)):
        offset += 4 + align4(uint(program, offset))
    size = uint(program, offset)
    start = offset + 4
    source = program[start:start + size].decode("utf-8")
    source = source.replace("#version 100", "#version 120")
    source = re.sub(r"(?m)^\s*precision [^;]+;", "", source)
    source = re.sub(r"\b(?:highp|mediump|lowp)\s+", "", source)
    source = re.sub(r"(?m)^#extension GL_EXT_shadow_samplers : enable\s*$", "", source)
    source = re.sub(r"\bshadow2DEXT\s*\(([^,]+),\s*([^)]+)\)", r"shadow2D(\1, \2).r", source)
    source = source.replace("GL_EXT_shader_texture_lod", "GL_ARB_shader_texture_lod")
    source = source.replace("texture2DLodEXT", "texture2DLod").replace("textureCubeLodEXT", "textureCubeLod")
    for mobile, desktop in GL_SYMBOLS.items():
        source = re.sub(rf"(?m)^(?:attribute|uniform) \w+ {mobile};\n", "", source)
        source = re.sub(rf"\b{mobile}\b", desktop, source)
    code = source.encode("utf-8")
    return (
        program[:4] + struct.pack("<I", 1) + program[8:offset]
        + struct.pack("<I", len(code)) + code + bytes(align4(len(code)) - len(code))
        + program[start + align4(size):]
    )


def convert_shader(shader):
    original = lz4.block.decompress(bytes(shader["m_SubProgramBlob"]),
                                    uncompressed_size=shader["decompressedSize"])
    count = uint(original, 0)
    output = bytearray(original[:4 + 8 * count])
    for index in range(count):
        entry = 4 + 8 * index
        start, size = struct.unpack_from("<II", original, entry)
        program = desktop_program(original[start:start + size])
        struct.pack_into("<II", output, entry, len(output), len(program))
        output.extend(program)
    shader["m_SubProgramBlob"] = lz4.block.compress(bytes(output), store_size=False)
    shader["decompressedSize"] = len(output)
    shader["m_Script"] = shader["m_Script"].replace('SubProgram "gles ', 'SubProgram "opengl ')


def convert_texture(obj):
    texture = obj.parse_as_object()
    if texture.m_TextureFormat != TextureFormat.PVRTC_RGBA4:
        return
    if texture.m_MipCount != 1:
        raise ValueError(f"Unexpected mipmaps in {texture.m_Name}")
    image = parse_image_data(texture.get_image_data(), texture.m_Width, texture.m_Height,
                             texture.m_TextureFormat, obj.version, obj.platform, flip=False)
    texture.image_data = image.convert("RGBA").tobytes()
    texture.m_TextureFormat = TextureFormat.RGBA32.value
    texture.m_CompleteImageSize = len(texture.image_data)
    texture.m_StreamData.path = ""
    texture.m_StreamData.offset = 0
    texture.m_StreamData.size = 0
    texture.save()


def retarget(path, apk_settings, sprite_shader=None):
    with path.open("rb") as stream:
        header = stream.read(20)
    if len(header) < 20 or struct.unpack_from(">II", header, 4) != (path.stat().st_size, 15):
        return
    asset = UnityPy.load(str(path)).file
    platform = int(asset.target_platform)
    if platform not in (9, 13):  # iOS and Android serialized player data
        return
    for obj in asset.objects.values():
        kind = obj.type.name
        if kind == "PlayerSettings":
            # 5.3.8 added fields to the 5.3.4 PlayerSettings binary layout.
            settings = apk_settings.objects[obj.path_id].read_typetree()
            settings.update(displayResolutionDialog=0, defaultScreenWidth=1280,
                            defaultScreenHeight=720, defaultIsFullScreen=False,
                            defaultIsNativeResolution=False, visibleInBackground=True,
                            runInBackground=True, submitAnalytics=False)
            obj.save_typetree(settings, nodes=apk_settings.objects[obj.path_id]._get_typetree_node())
        elif kind == "RuntimeInitializeOnLoadManager":
            obj.set_raw_data(apk_settings.objects[obj.path_id].get_raw_data())
        elif kind == "BuildSettings":
            settings = obj.read_typetree()
            settings["m_GraphicsAPIs"] = [0]
            settings["m_Version"] = DESKTOP_VERSION[:-1].decode()
            obj.save_typetree(settings)
        elif kind == "MonoManager":
            settings = obj.read_typetree()
            assemblies = settings["m_AssemblyNames"]
            assemblies[assemblies.index("UnityEngine.Advertisements.iOS.dll")] = (
                "UnityEngine.Advertisements.Android.dll"
            )
            obj.save_typetree(settings)
        elif kind == "MonoScript":
            script = obj.read_typetree()
            assembly = script["m_AssemblyName"]
            if assembly.startswith("Assembly-CSharp, Version="):
                script["m_AssemblyName"] = "Assembly-CSharp.dll"
                obj.save_typetree(script)
        elif kind == "MonoBehaviour" and path.name == "level4":
            # Resolve the scene-local UIPanel/UICamera stubs to their registered scripts.
            raw = obj.get_raw_data()
            file_id, script_id = struct.unpack_from("<iq", raw, 16)
            if file_id == 0 and script_id in asset.objects and asset.objects[script_id].type.name == "MonoScript":
                script = asset.script_types[obj.serialized_type.script_type_index]
                pointer = struct.pack("<iq", script.local_serialized_file_index,
                                      script.local_identifier_in_file)
                obj.set_raw_data(raw[:16] + pointer + raw[28:])
        elif kind == "Shader":
            shader = obj.read_typetree()
            if shader["m_SubProgramBlob"] and 'SubProgram "gles ' in shader["m_Script"]:
                convert_shader(shader)
                obj.save_typetree(shader)
            elif sprite_shader and shader["m_Script"].startswith(SPRITE_SHADER):
                for key in ("m_Script", "m_SubProgramBlob", "decompressedSize"):
                    shader[key] = sprite_shader[key]
                obj.save_typetree(shader)
        elif kind == "Texture2D":
            convert_texture(obj)
    asset._m_target_platform = 24
    source_version = asset.unity_version.encode() + b"\0"
    path.write_bytes(asset.save().replace(source_version, DESKTOP_VERSION, 1))


def build(ipa_path, apk_path, player, output, dotnet):
    player_name = next(player.glob("*.x86_64"))
    runtime = player_name.with_name(player_name.stem + "_Data")
    if output.exists():
        raise FileExistsError(f"Choose a new output directory: {output}")
    output.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(prefix=".fireman-build-", dir=output.parent) as temp:
        work = Path(temp)
        build_dir = work / "Fireman"
        data = build_dir / "Fireman_Data"
        mobile_managed = work / "Managed"
        managed = data / "Managed"
        managed.mkdir(parents=True)
        mobile_managed.mkdir()
        shutil.copy2(player_name, build_dir / "Fireman.x86_64")
        shutil.copytree(runtime / "Mono", data / "Mono")
        resources = data / "Resources"
        resources.mkdir()
        for name in ("unity default resources", "unity default resources pcgles"):
            shutil.copy2(runtime / "Resources" / name, resources / name)
        for name in ("UnityEngine.dll", "System.Xml.dll"):
            shutil.copy2(runtime / "Managed" / name, managed / name)

        with ZipFile(ipa_path) as ipa, ZipFile(apk_path) as apk:
            for name in ipa.namelist():
                if name.startswith(IOS_DATA) and "/" not in name[len(IOS_DATA):] and not name.endswith(("/", ".xml")):
                    (data / Path(name).name).write_bytes(ipa.read(name))
            (resources / "unity_builtin_extra").write_bytes(
                apk.read(APK_DATA + "Resources/unity_builtin_extra")
            )
            apk_settings_path = work / "globalgamemanagers"
            apk_settings_path.write_bytes(apk.read(APK_DATA + "globalgamemanagers"))
            apk_settings = UnityPy.load(str(apk_settings_path)).file
            for name in ("Assembly-CSharp.dll", "Assembly-CSharp-firstpass.dll",
                         "Ionic.Zlib.dll", "mscorlib.dll", "System.dll", "System.Core.dll",
                         "UnityEngine.UI.dll", "UnityEngine.Networking.dll",
                         "UnityEngine.Advertisements.Android.dll"):
                destination = mobile_managed if name.startswith("Assembly-CSharp") else managed
                (destination / name).write_bytes(apk.read(APK_DATA + "Managed/" + name))
        retarget(data / "resources.assets", apk_settings)
        resource_assets = UnityPy.load(str(data / "resources.assets")).file
        sprite_shader = next(
            shader for shader in (obj.read_typetree() for obj in resource_assets.objects.values()
                                  if obj.type.name == "Shader")
            if shader["m_Script"].startswith(SPRITE_SHADER) and shader["m_SubProgramBlob"]
        )
        for path in sorted(data.rglob("*")):
            if not path.is_file() or path.name == "resources.assets":
                continue
            if "Mono" not in path.parts and "Managed" not in path.parts:
                retarget(path, apk_settings, sprite_shader)
        project = Path(__file__).with_name("LinuxManaged") / "LinuxManaged.csproj"
        subprocess.run([dotnet, "build", str(project), "-c", "Release",
                        "--artifacts-path", str(work / "compiler"), "-p:NuGetAudit=false"], check=True)
        patcher = work / "compiler/bin/LinuxManaged/release/LinuxManaged.dll"
        subprocess.run([dotnet, str(patcher), str(mobile_managed), str(managed)], check=True)
        subprocess.run([str(Path(__file__).with_name("build_desktop.sh")), str(managed)],
                       env={**os.environ, "DOTNET": dotnet}, check=True)
        launcher = build_dir / "Fireman.sh"
        shutil.copyfile(Path(__file__).with_name("Fireman.sh"), launcher)
        launcher.chmod(0o755)
        build_dir.rename(output)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("apk", type=Path)
    parser.add_argument("linux_player", type=Path, help="Unity 5.3.8p2 Linux player directory")
    parser.add_argument("output", type=Path, help="New directory for the port")
    parser.add_argument("--dotnet", default=shutil.which("dotnet") or str(Path.home() / ".dotnet/dotnet"))
    args = parser.parse_args()
    build(args.ipa, args.apk, args.linux_player, args.output.resolve(), args.dotnet)
