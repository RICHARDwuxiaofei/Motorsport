"""Check local Markdown links, screenshot inventory, file hashes and PNG chunks."""
import hashlib
import json
from pathlib import Path
import re
import struct
import zlib

ROOT = Path(__file__).resolve().parents[1]
DOCS = ROOT / "docs"
SCREENSHOTS = DOCS / "screenshots"


def check_links(file):
    content = file.read_text(encoding="utf-8-sig")
    if content.count("```") % 2:
        raise ValueError(f"{file.name} has an unclosed code fence")
    checked = 0
    for href in re.findall(r"\]\(([^) ]+)\)", content):
        if href.startswith(("https://", "http://")):
            continue
        checked += 1
        rel, _, anchor = href.partition("#")
        target = (file.parent / rel).resolve() if rel else file
        if not target.is_relative_to(ROOT) or not target.is_file():
            raise ValueError(f"Broken local link in {file.name}: {href}")
        if anchor:
            heads = re.findall(r"^#+ (.*)$", target.read_text(encoding="utf-8-sig"), re.M)
            slugs = {re.sub(r"[^\w -]", "", h.lower()).replace(" ", "-") for h in heads}
            if anchor not in slugs:
                raise ValueError(f"Broken heading in {file.name}: {href}")
    return checked


def check_png(path, expected):
    data = path.read_bytes()
    if hashlib.sha256(data).hexdigest() != expected or not data.startswith(b"\x89PNG\r\n\x1a\n"):
        raise ValueError(f"Unreviewed screenshot: {path.name}")
    offset = 8
    while offset < len(data):
        size, kind = struct.unpack_from(">I4s", data, offset)
        if kind in (b"tEXt", b"eXIf", b"zTXt", b"iTXt"):
            raise ValueError(f"Metadata in {path.name}")
        end = offset + size + 8
        if zlib.crc32(data[offset+4:end]) != struct.unpack_from(">I", data, end)[0]:
            raise ValueError(f"Invalid PNG chunk in {path.name}")
        offset = end + 4
        if kind == b"IEND" and size == 0 and offset == len(data):
            return
    raise ValueError(f"Invalid PNG termination in {path.name}")


def main():
    files = [ROOT / name for name in ("README.md", "CHANGELOG.md", "CONTRIBUTING.md")]
    files.extend(DOCS.rglob("*.md"))
    links = sum(check_links(f) for f in files)
    images = json.loads((SCREENSHOTS / "reviewed.json").read_text(encoding="utf-8"))
    if set(images) != {p.relative_to(ROOT).as_posix() for p in SCREENSHOTS.glob("*.png")}:
        raise ValueError("Screenshot manifest and files differ")
    for name, digest in images.items():
        check_png(ROOT / name, digest)
    print(f"PASS {len(files)} documents, {links} local links and {len(images)} reviewed PNGs")


if __name__ == "__main__":
    main()
