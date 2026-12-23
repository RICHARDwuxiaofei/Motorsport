"""Fail closed on private files, unexpected binaries and personal metadata."""
import hashlib
import io
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
os.chdir(ROOT)
TEXT = set("cs csproj slnx props targets ps1 psd1 cmd sh py ts tsx js mjs cjs css html svg md txt example yml yaml toml json editorconfig gitignore gitattributes".split())
FIXED = {".githooks/pre-commit", ".githooks/pre-push", ".env.example", "LICENSE"}
PRIVATE = re.compile(r"(^|/)(?:\.local|\.tools|\.env(?:\..*)?|data|telemetry|recordings|secrets?|private|vendor|node_modules|bin|obj|dist|target|logs?|[.]vscode|[.]idea|[.]vs|captures|exports|artifacts|packages|sdk|\.aws|\.ssh)(?:/|$)|(?:^|[.])local[.]|(?:credentials|appsettings|\.private|\.min)\.", re.I)
RULES = {
    "absolute path": r"(?i)(?<![a-z0-9])(?:[a-z]:[\\/]|/(?:home|Users|root|mnt)/[\w.-]+|\\\\[a-z\d][\w.-]+\\[a-z])",
    "personal address": r"(?i)\b[\w.+-]+@(?!users\.noreply\.github\.com\b)[\w.-]+\.[a-z]{2,}\b",
    "network address": r"(?<![\w.])(?!(?:127\.0\.0\.1|0\.0\.0\.0)(?![\d.]))(?:[0-9]{1,3}\.){3}[0-9]{1,3}(?![\w.])",
    "internal host": r"(?i)(?<![\w.])[\w-]+\.(?:internal|corp|lan|home\.arpa)\b",
    "private account": r"(?<!\d)(?:7656\d{13}|1[3-9]\d{9})(?!\d)",
    "stream target": r"(?i)rtmps?://",
    "authentication": r"(?i)(?:\b(?:api[_-]?key|access[_-]?token|password|passwd|cookie|authorization|stream[_-]?key)\b['\x22]?\s*[:=]\s*['\x22]?[^\s'\x22,{}]{5,}|://[^/\s]+:[^/\s]+@)",
}
RULES = {key: re.compile(value) for key, value in RULES.items()}
NOREPLY = re.compile(r"^[\w.+-]+@users\.noreply\.github\.com$")
errors = set()
seen = set()
objects = {}


def git(*args):
    return subprocess.check_output(["git", *args])


def scan_text(path, text):
    for key, pattern in RULES.items():
        match = pattern.search(text)
        if match:
            errors.add(f"{path} line {text.count(chr(10), 0, match.start()) + 1} ({key})")


def inspect(path, oid, mode, approved):
    if mode not in ("100644", "100755"):
        errors.add(f"{path} (link or submodule)")
        return
    if (path, oid) in seen and not path.endswith(".png"):
        return
    seen.add((path, oid))
    scan_text("filename", path)
    image = re.fullmatch(r"docs/screenshots/[a-z0-9-]+\.png", path)
    if not image and path not in FIXED and (PRIVATE.search(path) or path.rsplit(".", 1)[-1] not in TEXT):
        errors.add(f"{path} (not on public source allowlist)")
        return
    data = objects[oid]
    if image:
        if (not data.startswith(b"\x89PNG\r\n\x1a\n") or
                hashlib.sha256(data).hexdigest() != approved.get(path) or
                any(field in data for field in (b"eXIf", b"iTXt", b"tEXt", b"zTXt"))):
            errors.add(f"{path} (unreviewed screenshot or embedded metadata)")
        return
    if len(data) > 2_000_000 or b"\x00" in data:
        errors.add(f"{path} (oversize or binary)")
        return
    try:
        text = data.decode("utf-8-sig")
    except UnicodeDecodeError:
        errors.add(f"{path} (non UTF-8)")
        return
    scan_text(path, text)
    if path.endswith("package-lock.json"):
        for name, pkg in json.loads(text)["packages"].items():
            if not name:
                continue
            if not pkg.get("integrity") or not pkg.get("resolved", "").startswith("https://registry.npmjs.org/"):
                errors.add(f"{name} (unverified package source)")
            if not pkg.get("license") or re.search(r"(?i)\bA?GPL|UNLICENSED|SEE LICENSE", pkg["license"]):
                errors.add(f"{name} (dependency requires license review)")


def tree(ref):
    entries = {}
    for row in git("ls-tree", "-rz", ref).split(b"\0"):
        if row:
            fields, path = row.split(b"\t", 1)
            mode, _, oid = fields.decode().split()
            entries[path.decode()] = (oid, mode)
    missing = {oid for oid, mode in entries.values() if oid not in objects and mode in ("100644", "100755")}
    if missing:
        request = ("\n".join(sorted(missing)) + "\n").encode()
        headers = subprocess.check_output(["git", "cat-file", "--batch-check"], input=request)
        if any(int(h.split()[2]) > 3_000_000 for h in headers.splitlines()):
            raise SystemExit("Unexpected large file. Review staged source sizes.")
        stream = io.BytesIO(subprocess.check_output(["git", "cat-file", "--batch"], input=request))
        for oid in sorted(missing):
            actual, kind, size = stream.readline().decode().split()
            if actual != oid or kind != "blob":
                raise SystemExit("Invalid source object")
            objects[oid] = stream.read(int(size))
            if stream.read(1) != b"\n":
                raise SystemExit("Incomplete source scan")
    manifest = entries.get("docs/screenshots/reviewed.json")
    approved = json.loads(objects[manifest[0]]) if manifest else {}
    for path, (oid, mode) in entries.items():
        inspect(path, oid, mode, approved)
    if any(path.endswith(("package-lock.json", "packages.lock.json")) for path in entries):
        if "docs/dependencies.md" not in entries:
            errors.add("Dependency and license inventory missing")


def main():
    kind, = sys.argv[1:]
    if kind not in ("staged", "history"):
        raise SystemExit("Expected staged or history")
    local = ROOT / ".tools/gitleaks/gitleaks.exe"
    scanner = str(local) if local.is_file() else shutil.which("gitleaks")
    if not scanner:
        raise SystemExit("Install Gitleaks first. See CONTRIBUTING.md.")
    subprocess.run(["git", "diff", "--cached", "--name-status"], check=True)
    subprocess.run(["git", "diff", "--cached", "--check"], check=True)
    if kind == "staged":
        for role in ("GIT_AUTHOR_IDENT", "GIT_COMMITTER_IDENT"):
            email = git("var", role).decode().split("<")[-1].split(">")[0]
            if not NOREPLY.fullmatch(email):
                errors.add("Configure a repository-local GitHub noreply address")
        tree(git("write-tree").decode().strip())
        options = ["--pre-commit", "--staged"]
    else:
        for commit in git("rev-list", "--all", "HEAD").decode().splitlines():
            author, committer, message = git("show", "-s", "--format=%ae%x00%ce%x00%an%n%cn%n%B", commit).decode().split("\0", 2)
            if not NOREPLY.fullmatch(author) or not NOREPLY.fullmatch(committer):
                errors.add(f"{commit[:10]} (non-noreply metadata)")
            scan_text(commit[:10], message)
            tree(commit)
        for tag in git("for-each-ref", "--format=%(refname)", "refs/tags").decode().splitlines():
            scan_text("tag", git("for-each-ref", "--format=%(refname) %(tagger) %(contents)", tag).decode())
        options = ["--log-opts=--all HEAD"]
    subprocess.run([scanner, "git", "--redact=100", "--no-banner", *options], check=True)
    if errors:
        raise SystemExit("\n".join(sorted(errors)))
    print(f"Public {kind} check passed for {len(seen)} distinct file revisions.")


if __name__ == "__main__":
    main()
