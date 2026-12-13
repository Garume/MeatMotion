"""Stage an Audit project with just LitMotion and a verified standalone Bulk package.

The destination is a fresh workspace, with projects at benchmarks/Audit and
src/MeatMotion/Assets/MeatMotion, matching build.ps1 and stamp.sh's local paths.
Never install or execute code obtained by unpacking an unverified archive.
"""
import argparse
from hashlib import sha256
import json
from pathlib import Path
import shutil
import sys

HERE = Path(__file__).resolve().parent
COMBINED = 'com.garume.meat-motion'
LOCAL_PATH = 'src/MeatMotion/Assets/MeatMotion'
AUDIT_PATH = 'benchmarks/Audit'


def require(condition, message):
    if not condition:
        raise ValueError(message)


def standalone_probe(source):
    """Remove only the legacy library selector and its startup dependency."""
    replacements = [
        ('libName == "meatw" ? new MeatLib(true) : ', ''),
        ('(Lib)new MeatLib();', 'throw new NotSupportedException("Missing library in standalone comparison");'),
        ('typeof(MeatMotion.MotionLoopRunners.Update);', 'throw new NotSupportedException("Unknown loop runner");'),
        ('warmupField == null ? long.MinValue : (long)warmupField.GetValue(null);',
         'warmupField == null ? -1 : throw new InvalidOperationException("Unexpected legacy package");'),
    ]
    for old, new in replacements:
        require(source.count(old.encode()) == 1, 'review changed Audit startup: ' + old)
        source = source.replace(old.encode(), new.encode())
    return source


def manifest(source, name):
    plan = json.loads(source.read_text(encoding='utf-8-sig'))
    deps = plan['dependencies']
    require(name not in deps and deps[COMBINED] == 'file:../../../' + LOCAL_PATH, 'unknown dependency layout')
    deps[name] = deps.pop(COMBINED)
    return (json.dumps(plan, ensure_ascii=False, indent=2) + '\n').encode()


def inputs(src, name):
    yield 'Packages/manifest.json', manifest(src/'Packages/manifest.json', name)
    for relative in ('build.ps1', 'stamp.sh', 'stamp_sources.py'):
        yield relative, (src/relative).read_bytes()
    for path in sorted((src/'Assets').rglob('*.cs')):
        if path.name == 'MeatLib.cs':
            continue
        contents = path.read_bytes()
        if path.name == 'AuditProbe.cs':
            contents = standalone_probe(contents)
        yield path.relative_to(src).as_posix(), contents
        meta = path.with_name(path.name + '.meta')
        if meta.is_file():
            yield meta.relative_to(src).as_posix(), meta.read_bytes()


def write_or_compare(path, contents, verify):
    if verify:
        require(path.is_file() and path.read_bytes() == contents, 'changed file: ' + str(path))
    else:
        path.parent.mkdir(parents=True, exist_ok=True)
        with path.open('xb') as f:
            f.write(contents)


def stage(src, root, archive, verify):
    sys.path.insert(0, str(src.parents[1]/'tools'))
    sys.path.insert(0, str(src))
    import pack_bulk
    import run_bulk
    import stamp_sources
    files, digest, version = pack_bulk.contents()
    pack_bulk.verify(archive, files)
    package, project = root/LOCAL_PATH, root/AUDIT_PATH
    source = dict(inputs(src, pack_bulk.NAME))
    if not verify:
        root.mkdir(parents=True)
        shutil.copytree(src/'ProjectSettings', project/'ProjectSettings')
    for key, contents in files.items():
        write_or_compare(package/key, contents, verify)
    for key, contents in source.items():
        write_or_compare(project/key, contents, verify)
    require(stamp_sources.bulk_hash(str(package)) == digest, 'standalone Runtime/Bulk changed')
    require({p.relative_to(package).as_posix() for p in package.rglob('*.cs')} ==
            {key for key in files if key.endswith('.cs')}, 'extra package sources')
    require({p.relative_to(project).as_posix() for p in (project/'Assets').rglob('*.cs')} ==
            {key for key in source if key.endswith('.cs')}, 'extra harness sources')
    run_bulk.verify_calls(project/'Assets/Audit')
    lock = project/'Packages/packages-lock.json'
    if lock.is_file():
        deps = json.loads(lock.read_text(encoding='utf-8-sig'))['dependencies']
        require(COMBINED not in deps and deps[pack_bulk.NAME]['source'] == 'local' and
                deps['com.annulusgames.lit-motion']['hash'] == run_bulk.PIN, 'unexpected installed packages')
    meta = dict(archive=archive.name, sha256=sha256(archive.read_bytes()).hexdigest(),
                version=version, bulk=digest, standalone=pack_bulk.NAME,
                source={p: sha256(b).hexdigest() for p, b in sorted(source.items())})
    write_or_compare(root/'standalone.json', (json.dumps(meta, indent=2) + '\n').encode(), verify)
    print('Verified', version, digest, project)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('workspace', type=Path)
    parser.add_argument('archive', type=Path)
    parser.add_argument('--verify', action='store_true', help='check previously staged sources without rewriting files')
    parser.add_argument('--source', type=Path, default=HERE, help='Audit source directory in the checkout')
    args = parser.parse_args()
    stage(args.source.resolve(), args.workspace.resolve(), args.archive.resolve(), args.verify)
