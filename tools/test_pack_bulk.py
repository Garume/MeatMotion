"""Run with python -B tools/test_pack_bulk.py in a checkout."""
import json
from pathlib import Path
import sys
import tempfile
import unittest

import pack_bulk as bulk

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "benchmarks/Audit"))
import stamp_sources


class PackTests(unittest.TestCase):
    def test_standalone_package_excludes_the_original_runtime(self):
        files, digest, version = bulk.contents()
        manifest = json.loads(files["package.json"])
        self.assertEqual(manifest["name"], "com.garume.meat-motion-bulk")
        self.assertEqual(manifest["version"], version)
        self.assertEqual(set(manifest["dependencies"]),
                         {"com.unity.burst", "com.unity.collections", "com.unity.mathematics"})
        self.assertEqual(digest, stamp_sources.bulk_hash(str(bulk.ROOT)))
        self.assertIn("LICENSE.md", files)
        self.assertIn("Runtime/Bulk/LICENSE-LitMotion.md", files)
        self.assertIn(bulk.GENERATOR, files)
        self.assertTrue(all(k.startswith("Runtime/Bulk/") for k in files if k.endswith(".cs")))
        self.assertEqual({json.loads(files[k])["name"] for k in files if k.endswith(".asmdef")},
                         {"MeatMotion.Bulk", "MeatMotion.Bulk.UI"})
        guids = [data.split(b"guid: ")[1][:32] for k, data in files.items() if k.endswith(".meta")]
        self.assertEqual(len(guids), len(set(guids)))

    def test_archive_is_reproducible_and_checked_against_sources_and_player(self):
        files, digest, _ = bulk.contents()
        with tempfile.TemporaryDirectory() as base:
            a, b = Path(base) / "one.tgz", Path(base) / "two.tgz"
            bulk.write(a, files)
            bulk.write(b, dict(reversed(list(files.items()))))
            self.assertEqual(a.read_bytes(), b.read_bytes())
            bulk.verify(a, files)
            with self.assertRaises(ValueError):
                bulk.verify(a, {**files, bulk.GENERATOR: b"different"})
            with self.assertRaises(FileExistsError):
                bulk.write(a, files)

            stamp = Path(base) / "sources.txt"
            stamp.write_text("defines ''\nbulk " + digest + "\n", encoding="utf-8")
            bulk.contents([stamp])
            for text in ("defines 'EXPERIMENT'\nbulk " + digest, "defines ''\nbulk other"):
                stamp.write_text(text, encoding="utf-8")
                with self.assertRaises(ValueError):
                    bulk.contents([stamp])


if __name__ == "__main__":
    unittest.main()
