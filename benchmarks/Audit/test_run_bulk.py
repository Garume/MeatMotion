"""Fairness and integrity checks for the adaptive tween comparison."""
from argparse import Namespace
import json
from pathlib import Path
import struct
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import run_bulk as audit
import report_bulk as report
import check_bulk as agreement


class BulkAuditTests(unittest.TestCase):
    def test_agreement_covers_every_scenario_and_rejects_lost_operations(self):
        with tempfile.TemporaryDirectory() as folder:
            output = Path(folder) / "agreement.csv"
            header = ("#source,agree\n#built_backend,IL2CPP\n#timing,manual\n#config,set=agreement\n"
                      "#late_registration,expected=0.25,lit=1,fork=0.25\n")
            with patch.object(agreement, "CASES", (("t1", 23), ("churn", 29))):
                first = "#agreement,mix50k-run-t1,23,19,200,5,14\n"
                second = "#agreement,mix50k-recreate,29,19,200,0,29\n"
                args = output, "IL2CPP", "19", 200, "agree"
                output.write_text(header + first + second, encoding="utf-8")
                self.assertEqual(agreement.check(*args), (52 * 201, 5))
                for bad in (first, first * 2, first.replace(",5,", ",0,") + second,
                            first + second + "#error,failed\n", first + second.replace("29,19", "23,19")):
                    output.write_text(header + bad, encoding="utf-8")
                    with self.assertRaises(ValueError):
                        agreement.check(*args)

    def test_generated_bindings_only_run_their_own_workloads(self):
        for mode, rows in (("mix", ["run", "t1", "churn", "00025"]), ("pairs", ["t3"]),
                           ("alloc", ["run"]), ("info", ["transform-shared", "transform-roots"]),
                           ("scale", ["transform-mixed", "color-mixed", "type-natural"]),
                           ("mem", ["uniform", "v3-ui", "ui-mixed"]),
                           ("ui", ["ui-fade", "ui-move", "ui-screen", "ui-pulse", "ui-move-scale"])):
            audit.validate_binding(Namespace(binding="generated", mode=mode, rows=rows))
        for mode, alias in (("mix", "partial"), ("mix", "curve"), ("pairs", "s2"), ("alloc", "s3"),
                            ("info", "ui-fade"), ("mem", "sequence"), ("ui", "ui-mixed"), ("scale", "sequence")):
            a = Namespace(binding="generated", mode=mode, rows=[alias])
            with self.assertRaises(ValueError):
                audit.validate_binding(a)
            a.binding = "standard"
            audit.validate_binding(a)

    def test_generated_measurement_checks_both_sides_and_cannot_mix_in_report(self):
        args = Namespace(mode="mix", binding="generated", backends=["IL2CPP"], rows=["t1"],
                         counts=["1229"], workers=["default"], seeds=["7"], frames=240, warm=0.5,
                         passes=15, output=Path("compare"))
        ((_, _, calls),) = audit.scenarios(args)
        self.assertEqual(len(calls), 2)
        for lib, call in zip(("lit", "fork"), calls.values()):
            self.assertEqual(call["BINDING"], "generated")
            self.assertEqual(call["LIB"], lib)
            expected = ["generated", "lit" if lib == "lit" else "generated"]
            audit.verify_binding({"binding": expected}, call)
            with self.assertRaises(ValueError):
                audit.verify_binding({}, call)
            with self.assertRaises(ValueError):
                audit.verify_binding({"binding": ["generated", "fork"]}, call)
            del call["BINDING"]
            audit.verify_binding({}, call)
            with self.assertRaises(ValueError):
                audit.verify_binding({"binding": expected}, call)

        plans = dict(a={}, b={"binding": "standard"})
        self.assertEqual(report.binding_for(plans), "standard")
        generated = {"binding": "generated"}
        self.assertEqual(report.binding_for(dict(g=generated)), "generated")
        with self.assertRaises(ValueError):
            report.binding_for(dict(**plans, g=generated))

    def test_adapters_issue_identical_calls(self):
        folder = audit.PROJECT / "Assets" / "Audit"
        audit.verify_calls(folder)
        with tempfile.TemporaryDirectory() as tmp:
            dest = Path(tmp)
            for name in ("LitLib.cs", "ForkLib.cs"):
                (dest / name).write_bytes((folder / name).read_bytes())
            path = dest / "ForkLib.cs"
            text = path.read_text(encoding="utf-8")
            path.write_text(text.replace("h.Time = time;", "h.Time = time / 2;"), encoding="utf-8")
            with self.assertRaises(ValueError):
                audit.verify_calls(dest)

    def test_memory_slope_uses_the_same_backend_and_seed(self):
        a = {19: dict(lit=[6], fork=[4]), 41: dict(lit=[7], fork=[3])}
        b = {41: dict(lit=[6], fork=[1]), 19: dict(lit=[5], fork=[3])}
        samples = {("IL2CPP", "default", "v3-ui", n, "mem_managed_per_tween_B"): values
                   for n, values in ((64, a), (128, b))}
        first, second = report.memory_changes(samples)
        self.assertEqual((first["seed"], first["lit"], first["fork"], first["ratio"]), (19, 4, 2, 0.5))
        self.assertEqual((second["seed"], second["lit"], second["fork"], second["ratio"]), (41, 5, -1, None))
        del a[19]
        with self.assertRaises(ValueError):
            list(report.memory_changes(samples))

    def test_report_shows_all_inputs_and_paired_measurements(self):
        data = {
            72: dict(lit=[8, 10, 1], fork=[2, 3, 2]),
            35: dict(lit=[1], fork=[2]),
            46: dict(lit=[0, 1], fork=[1, 2]),
        }
        self.assertEqual(report.paired_details(data), [
            [72, 8, 2, 0.3], [35, 1, 2, 2], [46, 0.5, 1.5, None],
        ])
        data[46]["lit"].pop()
        with self.assertRaises(ValueError):
            report.paired_details(data)

    @patch.object(subprocess, "CREATE_NO_WINDOW", 0, create=True)
    def test_timeout_keeps_failed_artifacts_and_retries_only_if_no_data(self):
        with tempfile.TemporaryDirectory() as dest:
            root = Path(dest)
            dump = root / "D-compare"
            dump.mkdir()
            for lib in ("lit", "fork"):
                (dump / f"{lib}_row.bin").write_bytes(b"partial")
            args = dict(LIB="fork", DUMP=str(dump), CSV=str(root / "fork.csv"))
            stalled = subprocess.TimeoutExpired("test", audit.PLAYER_TIMEOUT)
            done = subprocess.CompletedProcess("test", 0)
            with patch.object(subprocess, "run", side_effect=[stalled, done]) as runner, patch("builtins.print"):
                audit.launch(root / "Audit.exe", root, "fork", args)
                self.assertEqual(runner.call_args_list[0], runner.call_args_list[1])
            self.assertTrue((dump / "lit_row.bin").is_file())
            self.assertFalse((dump / "fork_row.bin").exists())
            self.assertTrue((root / "timeouts/fork/fork_row.bin").is_file())
            (root / "fork.csv").write_text("#error,bad frame\n", encoding="utf-8")
            with patch.object(subprocess, "run", side_effect=stalled) as runner:
                with self.assertRaises(subprocess.TimeoutExpired):
                    audit.launch(root / "Audit.exe", root, "fork", args)
                self.assertEqual(runner.call_count, 1)

    def test_raw_frames_include_outliers_and_match_creation_pairs(self):
        raw = dict(samples_frame_us=[2] * 60 + [4] * 239 + [100], samples_update_us=[2] * 300,
                   samples_steady_frame_us=[4] * 228 + [5] * 12, samples_steady_update_us=[2] * 240,
                   samples_create_us=[1, 7, 2], samples_first_us=[3, 2, 4], samples_create_first_us=[4, 9, 6])
        values = dict(cold_frame_us=2, frame_med_us=4, frame_p95_us=4, frame_max_us=100, update_med_us=2,
                      steady_frame_med_us=4, steady_frame_p95_us=4, steady_update_med_us=2,
                      create_repeat_med_us=2, first_repeat_med_us=3, create_first_repeat_med_us=6,
                      create_first_repeat_p95_us=9)
        audit.check_samples(raw, values, 3)
        for key, wrong in (("frame_max_us", 4), ("steady_frame_p95_us", 5), ("create_first_repeat_med_us", 5)):
            with self.assertRaises(ValueError):
                audit.check_samples(raw, {**values, key: wrong}, 3)
        raw["samples_create_first_us"].reverse()
        with self.assertRaises(ValueError):
            audit.check_samples(raw, values, 3)

    def test_trace_rejects_tuned_or_missing_runs(self):
        with tempfile.TemporaryDirectory() as dest:
            args = Namespace(mode="mix", backends=["IL2CPP"], rows=["t1"], counts=["12"],
                             workers=["2"], seeds=["813"], frames=240, warm=0.5,
                             passes=15, output=Path(dest), tag="trial")
            calls = next(audit.scenarios(args))[-1]
            entries = [dict(name=key, env=params, exe="Build-IL2CPP-trial/Audit.exe")
                       for key, params in calls.items()]
            trace = args.output / "runs.jsonl"

            def write(rows):
                trace.write_text("".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8")

            write(entries)
            audit.check_trace(args)
            for bad in (entries[::-1], entries[:1], entries + entries[1:]):
                write(bad)
                with self.assertRaises(ValueError):
                    audit.check_trace(args)
            entries[1]["env"]["AB_THRESHOLD"] = "12"
            write(entries)
            with self.assertRaises(ValueError):
                audit.check_trace(args)

    def test_launch_order_alternates_and_inputs_match(self):
        args = Namespace(mode="mix", backends=["IL2CPP"], rows=["00024"], counts=["997"],
                         workers=["default"], seeds=["12", "61"], frames=240, warm=0.5,
                         passes=15, output=Path("check"))
        first, second = list(audit.scenarios(args))
        for run, expected in ((first, ["lit", "fork"]), (second, ["fork", "lit"])):
            calls = list(run[-1].values())
            self.assertEqual([c["LIB"] for c in calls], expected)
            inputs = [{k: v for k, v in c.items() if k not in ("LIB", "CSV")} for c in calls]
            self.assertEqual(*inputs)
            self.assertEqual(inputs[0]["MIX_TYPES"], "00024")
            self.assertEqual(inputs[0]["MIX_SEED"], run[1][-1])

    def test_median_of_matched_ratios_includes_slow_seeds(self):
        values = {}
        for i, (a, b) in enumerate([(10, 5), (1, 8), (30, 12)]):
            values["IL2CPP", "default", "t1", i, "500", "frame"] = {"lit": [a], "fork": [b]}
        [summary] = audit.summarize(values)
        self.assertEqual(summary[5:], [3, 10, 8, 0.5, 0.4, 8, 2, 0])

    def test_zero_reference_keeps_absolute_times_and_disables_ratio(self):
        key = "CoreCLR", "default", "run", "seed", "1", "create"
        [summary] = audit.summarize({key: {"lit": [0, 1], "fork": [1, 1]}})
        self.assertEqual(summary[5:11], [1, 0.5, 1, "", "", ""])

    def test_snapshots_are_checked_bit_for_bit(self):
        dumps = [("work", "1", phase, "1") for phase in ("30", "end")]
        pair = {lib: ({("work", "1"): {}}, dumps) for lib in ("lit", "fork")}
        positive = struct.pack("<f", 0.0)
        for first, second in [(positive, struct.pack("<f", -0.0)), (positive, positive[:3]),
                              (positive, struct.pack("<f", 1.0)), (struct.pack("<f", float("nan")),) * 2]:
            with self.subTest(second=second):
                with patch.object(Path, "read_bytes", side_effect=[first, second]):
                    with self.assertRaises(ValueError):
                        audit.verify_snapshots(Path("run"), "data", pair, "ui")
        with patch.object(Path, "read_bytes", return_value=positive):
            self.assertEqual(len(audit.verify_snapshots(Path("run"), "data", pair, "ui")), 2)
        with self.assertRaises(ValueError):
            audit.verify_snapshots(Path("run"), "data", pair, "mix")


if __name__ == "__main__":
    unittest.main()
