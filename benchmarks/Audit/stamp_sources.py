"""Prints what a player of this project is built from, one line each (stamp.sh writes them to sources.txt):
MeatMotion's and LitMotion's runtime trees, the harness, the build script, the project settings without the blocks
the build writes for each player, the editor version and the defines. Exits 1 with a message, printing nothing,
if anything cannot be read: a partial stamp is never written.
  py stamp_sources.py <MeatMotion package directory> [defines]
  py stamp_sources.py --artifact <build directory>     the sha256 of every file of a build but sources.txt
"""
import glob, hashlib, json, os, re, sys
from pathlib import Path


def fail(message):
    sys.stderr.write(message + '\n')
    sys.exit(1)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def read(path):
    with open(path, 'rb') as f:
        return f.read()


def tree_hash(root):
    """sha256 over 'sha256 path' lines of Runtime/**/*.cs, sorted by path (separators as /)."""
    files = sorted(os.path.relpath(p, root).replace(os.sep, '/') for p in glob.glob(os.path.join(root, 'Runtime', '**', '*.cs'), recursive=True))
    if not files: fail('no Runtime/**/*.cs under ' + root)
    return sha(''.join('%s  %s\n' % (sha(read(os.path.join(root, f))), f) for f in files).encode())


def runtime_manifest(root):
    """Canonical list for comparing Git blobs with the Unity package cache on Windows."""
    paths = sorted(p for p in Path(root, "Runtime").rglob("*") if p.is_file())
    if not paths: fail("empty runtime under " + str(root))
    return {p.relative_to(root).as_posix(): canonical(p.read_bytes()) for p in paths}


def canonical(data):
    # The pinned LitMotion Runtime tree contains only text sources, .tt, .asmdef and .meta.
    return sha(data if b'\0' in data else data.replace(b'\r\n', b'\n'))


def manifest_hash(manifest):
    return sha(''.join('%s  %s\n' % (manifest[p], p) for p in sorted(manifest)).encode())


def import_settings(meat, lit):
    """Assembly boundaries, response files, project-level Burst overrides and package versions."""
    result = {}
    for prefix, root in (("meat", Path(meat, "Runtime")), ("lit", Path(lit, "Runtime")), ("audit", Path("Assets"))):
        for p in root.rglob("*"):
            if p.is_file() and p.name.endswith((".asmdef", ".asmref", ".rsp", ".asmdef.meta", ".asmref.meta")):
                result[prefix + "/" + p.relative_to(root).as_posix()] = sha(p.read_bytes())
    settings = {p.as_posix(): sha(p.read_bytes()) for p in Path("ProjectSettings").rglob("*")
                if p.is_file() and "burst" in p.as_posix().lower()}
    deps = json.loads(read("Packages/packages-lock.json").decode("utf-8-sig"))["dependencies"]
    return ["assemblies " + manifest_hash(result),
            "packages " + sha(read("Packages/packages-lock.json")),
            "burst " + deps["com.unity.burst"]["version"] + " project " +
            (manifest_hash(settings) if settings else "no-override-file")]


def bulk_hash(root):
    """Same byte-for-byte file list as the standalone UPM package, including Unity import settings."""
    files = sorted(os.path.relpath(os.path.join(d, f), root).replace(os.sep, '/')
                   for d, _, fs in os.walk(os.path.join(root, 'Runtime', 'Bulk')) for f in fs)
    if not files: fail('empty Bulk runtime')
    return sha(''.join('%s  %s\n' % (sha(read(os.path.join(root, f))), f) for f in files).encode())


def files_hash(pattern):
    files = sorted(glob.glob(pattern))
    if not files: fail('nothing matches ' + pattern)
    return sha(b''.join(read(f) for f in files))


def artifact(build):
    if not os.path.isdir(build): fail('no build directory ' + build)
    files = sorted(os.path.relpath(os.path.join(d, f), build).replace(os.sep, '/') for d, _, fs in os.walk(build) for f in fs)
    files = [f for f in files if f != 'sources.txt']
    if not files: fail('empty build directory ' + build)
    return sha(''.join('%s  %s\n' % (sha(read(os.path.join(build, f))), f) for f in files).encode())


def main():
    os.chdir(os.path.dirname(os.path.abspath(__file__)))
    if len(sys.argv) > 2 and sys.argv[1] == '--artifact':
        sys.stdout.buffer.write((artifact(sys.argv[2]) + '\n').encode())
        return
    if len(sys.argv) < 2: fail('usage: stamp_sources.py <MeatMotion package directory> [defines]')
    meat, defines = sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else ''
    lines = []
    try:
        lock = json.load(open('Packages/packages-lock.json', encoding='utf-8'))['dependencies']['com.annulusgames.lit-motion']
    except (OSError, KeyError, ValueError) as e:
        fail('could not read LitMotion from Packages/packages-lock.json (%s): open the project once so Unity resolves the packages' % e)
    manifest = open('Packages/manifest.json', encoding='utf-8').read()
    m = re.search(r'"com\.annulusgames\.lit-motion"\s*:\s*"[^"]*#([0-9a-f]+)"', manifest)
    want = m.group(1) if m else None
    if not want or want != lock.get('hash'):
        fail('Packages/manifest.json asks for LitMotion %s, the lock has %s: open the project so Unity resolves it' % (want, lock.get('hash')))
    caches = [d for d in glob.glob('Library/PackageCache/com.annulusgames.lit-motion@*') if os.path.isdir(d)]
    if len(caches) != 1: fail('expected one LitMotion in Library/PackageCache, found %s (build.ps1 resolves again)' % caches)
    version = json.load(open(os.path.join(meat, 'package.json'), encoding='utf-8'))['version']
    lines.append('meatmotion %s runtime %s' % (version, tree_hash(meat)))
    lines.append('litmotion %s %s runtime %s' % (lock['version'], lock['hash'], tree_hash(caches[0])))
    lines.append('litmotionfiles ' + manifest_hash(runtime_manifest(caches[0])))
    lines.extend(import_settings(meat, caches[0]))
    # Generated property assignments become part of the player. Record the
    # compiler extension and its importer separately from the C# tree hash.
    analyzer = os.path.join(meat, 'Runtime', 'Bulk', 'Generators', 'MeatMotion.Generator.dll')
    if os.path.isfile(analyzer) or os.path.isfile(analyzer + '.meta'):
        lines.append('generator ' + sha(read(analyzer)) + ' importer ' + sha(read(analyzer + '.meta')))
    if os.path.isdir(os.path.join(meat, 'Runtime', 'Bulk')):
        lines.append('bulk ' + bulk_hash(meat))
    lines.append('harness ' + files_hash('Assets/Audit/*.cs'))
    lines.append('buildscript ' + files_hash('Assets/Editor/*.cs'))
    # The project settings without the two entries AuditBuild.Build writes for each player (the scripting backend,
    # recorded on the backend line of sources.txt, and the define symbols, the defines line), in either form Unity
    # writes them: a block of indented lines, or an inline map such as "scriptingBackend: {}".
    s = read('ProjectSettings/ProjectSettings.asset').decode('utf-8').replace('\r\n', '\n')
    s = re.sub(r'(?m)^  (scriptingBackend|scriptingDefineSymbols):.*\n(    .*\n)*', '', s)
    lines.append('projectsettings ' + sha(s.encode()))
    v = re.search(r'(?m)^m_EditorVersion:\s*(\S+)', read('ProjectSettings/ProjectVersion.txt').decode('utf-8'))
    if not v: fail('no m_EditorVersion in ProjectSettings/ProjectVersion.txt')
    lines.append('editor ' + v.group(1))
    lines.append("defines '%s'" % defines)
    sys.stdout.buffer.write(('\n'.join(lines) + '\n').encode())  # LF on Windows too


if __name__ == '__main__':
    main()
