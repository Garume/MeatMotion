"""Build or verify a local UPM tarball containing MeatMotion.Bulk only.

Run with Python 3.10+ from a Git checkout. No network or Unity installation
is required. Pass --stamp Build-.../sources.txt once per measured player to
check the exact runtime files, assembly definitions and compiler extension.
"""
import argparse
import gzip
from hashlib import sha256
import io
import json
from pathlib import Path
import re
import subprocess
import tarfile


ROOT = Path(__file__).resolve().parents[1] / "src/MeatMotion/Assets/MeatMotion"
NAME = "com.garume.meat-motion-bulk"
PREFIX = "Runtime/Bulk/"
GENERATOR = PREFIX + "Generators/MeatMotion.Generator.dll"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def tree(files):
    lines = (f"{sha256(files[k]).hexdigest()}  {k}\n" for k in sorted(files))
    return sha256("".join(lines).encode()).hexdigest()


def runtime():
    # Only package tracked assets. Check for missing files and duplicate paths.
    tracked = subprocess.check_output(["git", "ls-files", "-z", "--", PREFIX], cwd=ROOT)
    files = {}
    for name in tracked.decode().split("\0"):
        if not name:
            continue
        source = ROOT / name
        require(name.startswith(PREFIX) and source.resolve().is_relative_to((ROOT / PREFIX).resolve()),
                f"asset outside Bulk: {name}")
        require(name not in files and source.is_file(), f"missing or duplicate asset: {name}")
        files[name] = source.read_bytes()
    for asset in [PREFIX + "LICENSE-LitMotion.md", PREFIX + "MeatMotion.Bulk.asmdef", GENERATOR]:
        require(asset in files, "missing " + asset)
    for name in files:
        if not name.endswith(".meta"):
            require(name + ".meta" in files, "missing importer for " + name)
    require(b"RoslynAnalyzer" in files[GENERATOR + ".meta"], "compiler extension is not enabled")
    return files


def root_meta(asset, original):
    # The old MMotion-only package may already own the parent folder GUIDs.
    guid = sha256((NAME + "/" + asset).encode()).hexdigest().encode()
    raw, count = re.subn(rb"(?m)^guid: [0-9a-f]{32}", b"guid: " + guid[:32], (ROOT / original).read_bytes())
    require(count == 1, "missing asset GUID in " + original)
    return raw


def contents(stamps=()):
    files = runtime()
    digest = tree(files)
    for stamp in stamps:
        lines = stamp.read_text(encoding="utf-8").splitlines()
        require("defines ''" in lines and "bulk " + digest in lines, f"wrong Bulk tree or defines in {stamp}")

    files["Runtime/Bulk.meta"] = (ROOT / "Runtime/Bulk.meta").read_bytes()
    files["LICENSE.md"] = (ROOT / "LICENSE.md").read_bytes()
    files["README.md"] = (ROOT / "BULK.md").read_bytes()
    for asset, original in (("Runtime", "Runtime"), ("package.json", "package.json"),
                            ("README.md", "BULK.md"), ("LICENSE.md", "LICENSE.md")):
        files[asset + ".meta"] = root_meta(asset, original + ".meta")

    source = json.loads((ROOT / "package.json").read_text(encoding="utf-8"))
    manifest = {key: source[key] for key in ("unity", "license", "author", "dependencies")}
    manifest.update(name=NAME, displayName="MeatMotion Bulk", keywords=["tween", "animation", "burst"],
                    description="Standalone Unity tweens with optional generated property bindings. Local preview.",
                    version=source["version"].split("-")[0])
    # Include the manifest and guides in the local pre-release version.
    files["package.json"] = json.dumps(manifest, sort_keys=True).encode()
    manifest["version"] += "-adaptive.b" + tree(files)[:12]
    files["package.json"] = (json.dumps(manifest, indent=2, ensure_ascii=False) + "\n").encode()
    return files, digest, manifest["version"]


def write(path, files):
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("xb") as f, gzip.GzipFile(fileobj=f, filename="", mode="wb", mtime=0) as stream:
        with tarfile.open(mode="w|", fileobj=stream, format=tarfile.PAX_FORMAT) as archive:
            for name, data in sorted(files.items()):
                entry = tarfile.TarInfo("package/" + name)
                entry.size = len(data)
                entry.mode = 0o644
                archive.addfile(entry, io.BytesIO(data))


def verify(path, files):
    expected = {"package/" + name: data for name, data in files.items()}
    with tarfile.open(path, "r:gz") as archive:
        for entry in archive:
            require(entry.isfile() and entry.name in expected, "unexpected entry " + entry.name)
            data = expected.pop(entry.name)
            require(entry.size == len(data) and archive.extractfile(entry).read() == data,
                    "mismatch in " + entry.name)
    require(not expected, "missing entries " + ", ".join(expected))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("output", type=Path, help="output directory, or an existing archive with --verify")
    p.add_argument("--verify", action="store_true", help="compare an existing archive against the checkout")
    p.add_argument("--stamp", type=Path, action="append", default=[], help="also require this player stamp")
    a = p.parse_args()
    files, digest, version = contents(a.stamp)
    path = a.output.resolve()
    if not a.verify:
        path /= f"{NAME}-{version}.tgz"
        write(path, files)
    verify(path, files)
    print(json.dumps(dict(path=str(path), size=path.stat().st_size, sha256=sha256(path.read_bytes()).hexdigest(),
                          files=len(files), name=NAME, version=version, bulk=digest,
                          runtime=tree({k: data for k, data in files.items() if k.endswith(".cs")}),
                          generator=sha256(files[GENERATOR]).hexdigest(),
                          importer=sha256(files[GENERATOR + ".meta"]).hexdigest()), indent=2))


if __name__ == "__main__":
    main()
