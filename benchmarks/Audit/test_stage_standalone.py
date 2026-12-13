"""The isolated player must differ only at the old MMotion boundaries."""
import json
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest

import stage_standalone as isolated
import run_bulk

sys.path.insert(0, str(isolated.HERE.parents[1] / "tools"))
try:
    import pack_bulk
finally:
    sys.path.pop(0)


class StandaloneAuditTests(unittest.TestCase):
    def setUp(self):
        self.original_path = sys.path.copy()
        self.temp = TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.addCleanup(setattr, sys, "path", self.original_path)
        self.root = Path(self.temp.name) / "audit"
        self.pkg = Path(self.temp.name) / "bulk.tgz"
        self.project = self.root / isolated.AUDIT_PATH

    def stage(self, verify=False):
        isolated.stage(isolated.HERE, self.root, self.pkg, verify)

    def test_mismatched_generator_rejected_before_creating_workspace(self):
        files, _, _ = pack_bulk.contents()
        files[pack_bulk.GENERATOR] += b"changed"
        pack_bulk.write(self.pkg, files)
        with self.assertRaisesRegex(ValueError, "mismatch"):
            self.stage()
        self.assertFalse(self.root.exists())

    def test_build_uses_only_the_expected_sources_and_refuses_reuse(self):
        files, _, _ = pack_bulk.contents()
        pack_bulk.write(self.pkg, files)
        self.stage()
        self.stage(True)
        with self.assertRaises(FileExistsError):
            self.stage()
        run_bulk.verify_calls(self.project / "Assets/Audit")
        self.assertFalse((self.project / "Assets/Audit/MeatLib.cs").exists())
        a = json.loads((isolated.HERE / "Packages/manifest.json").read_bytes())["dependencies"]
        b = json.loads((self.project / "Packages/manifest.json").read_bytes())["dependencies"]
        self.assertEqual(a.pop(isolated.COMBINED), b.pop(pack_bulk.NAME))
        self.assertEqual(a, b)
        for source in (isolated.HERE / "Assets").rglob("*.cs"):
            if source.name not in ("MeatLib.cs", "AuditProbe.cs"):
                self.assertEqual(source.read_bytes(), (self.project / source.relative_to(isolated.HERE)).read_bytes())
        # Reject stale player sources even if the original tarball still verifies.
        stray = self.project / "Assets/Audit/Extra.cs"
        stray.write_text("// extra", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "extra harness sources"):
            self.stage(True)
        stray.unlink()
        generator = self.root / isolated.LOCAL_PATH / pack_bulk.GENERATOR
        generator.write_bytes(b"altered")
        with self.assertRaisesRegex(ValueError, "changed file"):
            self.stage(True)
        self.assertEqual(generator.read_bytes(), b"altered")

    def test_probe_change_leaves_every_timing_loop_intact(self):
        raw = (isolated.HERE / "Assets/Audit/AuditProbe.cs").read_bytes()
        changed = isolated.standalone_probe(raw)
        self.assertNotIn(b"new MeatLib(", changed)
        self.assertIn(b"Unexpected legacy package", changed)
        self.assertEqual(len(raw.splitlines()), len(changed.splitlines()))
        substitutions = [(x, y) for x, y in zip(raw.splitlines(), changed.splitlines()) if x != y]
        self.assertTrue(substitutions)
        for old, _ in substitutions:
            self.assertTrue(any(s in old for s in (
                b"new MeatLib(", b"MeatMotion.MotionLoopRunners.Update", b"warmupField == null")))
        for token in (b"w.Create(lib);", b"w.Frame(lib, fr++);", b"ProcessJit.Read()", b"TickSince(lib, c)"):
            self.assertGreater(raw.count(token), 0)
            self.assertEqual(changed.count(token), raw.count(token))
        with self.assertRaisesRegex(ValueError, "review changed Audit startup"):
            isolated.standalone_probe(raw.replace(b"new MeatLib(true)", b"new MeatLib(false)"))
        with self.assertRaisesRegex(ValueError, "review changed Audit startup"):
            isolated.standalone_probe(raw + raw)


if __name__ == "__main__":
    unittest.main()
