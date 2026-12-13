"""Compare the complete Unity reference runtime to Git blobs from an independent checkout."""
import argparse
import io
from pathlib import Path
import subprocess

from run_bulk import PIN, CANONICAL, REFERENCE, PROJECT, require
from stamp_sources import canonical, manifest_hash, runtime_manifest, tree_hash


def git_manifest(checkout):
    def git(*args, data=None):
        return subprocess.check_output(["git", "--no-replace-objects", "-C", str(checkout), *args], input=data)

    folder = "src/LitMotion/Assets/LitMotion"
    listing = git("ls-tree", "-r", PIN + ":" + folder + "/Runtime").decode().splitlines()
    files = {}
    for line in listing:
        meta, path = line.split("\t", 1)
        mode, kind, oid = meta.split()
        require(mode in ("100644", "100755") and kind == "blob", "expected regular source files")
        files["Runtime/" + path] = oid
    require(files, "empty reference checkout")
    data = "".join(oid + "\n" for oid in files.values()).encode("ascii")
    stream = io.BytesIO(git("cat-file", "--batch", data=data))
    result = {}
    for path, oid in files.items():
        actual, kind, size = stream.readline().decode().split()
        require(actual == oid and kind == "blob", "unexpected Git object")
        content = stream.read(int(size))
        require(len(content) == int(size) and stream.read(1) == b"\n", "incomplete Git object")
        result[path] = canonical(content)
    return result


def compare(checkout, project):
    caches = [p for p in (project / "Library/PackageCache").glob("com.annulusgames.lit-motion@*") if p.is_dir()]
    require(len(caches) == 1, "resolve the Audit project's packages first")
    ref, actual = git_manifest(checkout), runtime_manifest(caches[0])
    different = sorted(k for k in ref.keys() | actual.keys() if ref.get(k) != actual.get(k))
    require(not different, "reference differs in " + ", ".join(different))
    require(manifest_hash(ref) == CANONICAL, "unexpected upstream revision")
    require(tree_hash(caches[0]) == REFERENCE, "unexpected reference bytes on Windows")
    print(f"PASS {PIN}  {len(ref)} runtime files including assembly definitions and import settings")
    print(f"canonical {CANONICAL}\nWindows C# {REFERENCE}")


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("checkout", type=Path, help="independent clone of annulusgames/LitMotion containing the pinned commit")
    p.add_argument("--project", type=Path, default=PROJECT)
    a = p.parse_args()
    compare(a.checkout, a.project)
