"""Check Mach-O code pages and bundle metadata for our local ad-hoc build."""
import hashlib
import struct


def verify_binary(binary, contents=None):
    # An ad-hoc signature has no CMS certificate. Validate its CodeDirectory
    # directly, including the Info.plist and CodeResources special slots.
    blob = binary.read_bytes()
    if blob[:8] != bytes.fromhex("cffaedfe07000001"):
        raise ValueError(f"Expected x86_64 Mach-O: {binary}")
    offset = 32
    for _ in range(struct.unpack_from("<I", blob, 16)[0]):
        cmd, size = struct.unpack_from("<II", blob, offset)
        if cmd == 0x1d:  # LC_CODE_SIGNATURE
            start, length = struct.unpack_from("<II", blob, offset + 8)
            break
        offset += size
    else:
        raise ValueError(f"Unsigned: {binary}")
    signature = blob[start:start + length]
    magic, _, count = struct.unpack_from(">III", signature)
    if magic != 0xfade0cc0:
        raise ValueError(f"Invalid signature: {binary}")
    slots = dict(struct.iter_unpack(">II", signature[12:12 + count * 8]))
    directory = signature[slots[0]:]
    magic, _, _, flags, hashes, _, special, pages, limit, width, algo, _, exponent = struct.unpack_from(
        ">9I4B", directory)
    page_size = 1 << exponent
    if (magic != 0xfade0c02 or not (flags & 2) or limit != start or
            pages != (limit + page_size - 1) // page_size):
        raise ValueError(f"Unexpected CodeDirectory: {binary}")
    digest = {1: hashlib.sha1, 2: hashlib.sha256}[algo]

    def check(index, data):
        pos = hashes + index * width
        if digest(data).digest() != directory[pos:pos + width]:
            raise ValueError(f"Signature mismatch in {binary}, slot {index}")

    for i in range(pages):
        check(i, blob[i * page_size:min(limit, (i + 1) * page_size)])
    if contents is not None:
        if special < 3:
            raise ValueError("Missing bundle metadata")
        check(-1, (contents / "Info.plist").read_bytes())
        check(-3, (contents / "_CodeSignature/CodeResources").read_bytes())
