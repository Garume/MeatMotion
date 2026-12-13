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
import compare_protocols as controls
import compare_bindings as bindings
from stamp_sources import canonical, manifest_hash, runtime_manifest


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

    def test_stress_verifies_requests_and_completed_collections(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "pressure.csv"
            header = ("#source,pressure\n#built_backend,CoreCLR\n#timing,manual\n#config,set=agreement\n"
                      "#late_registration,expected=0.25,lit=1,fork=0.25\n")
            row = "#agreement,mix50k-run,19,41,200,5,14\n"
            with patch.object(agreement, "GC_CASES", (("run", 19),)):
                args = path, "CoreCLR", "41", 200, "pressure"
                path.write_text(header + "#gc_stress,3,4\n" + row, encoding="utf-8")
                self.assertEqual(agreement.check(*args, stress=True), (19 * 201, 5))
                for counts in ("0,3", "5,0"):
                    path.write_text(header + "#gc_stress," + counts + "\n" + row, encoding="utf-8")
                    with self.assertRaises(ValueError):
                        agreement.check(*args, stress=True)

    def test_protocols_require_equal_inputs_and_reverse_order(self):
        options = dict(tag="trial", binding="standard", frames=240, warm=.5, passes=15, samples=True,
                       backends=["IL2CPP"], workers=["default"], rows=["t1"], counts=["1000"], seeds=["9", "53"])
        plans = {name: dict(options, settle="fixed" if name == "reverse" else name, fork_first=name == "reverse")
                 for name in ("fixed", "reverse", "continuous", "legacy", "paced")}
        plans["fixed"]["seeds"] = ["9", "53", "17", "21"]
        self.assertEqual(controls.coverage(plans), ["9", "53"])
        for changes in (dict(seeds=["9"]), dict(seeds=["53", "9"]), dict(rows=["t3"]),
                        dict(binding="generated"), dict(fork_first=False), dict(settle="legacy")):
            with self.assertRaises(ValueError):
                controls.coverage({**plans, "reverse": dict(plans["reverse"], **changes)})

    def test_rerun_and_launch_position_are_distinct_comparisons(self):
        key = ("IL2CPP", "default", "t1", "1000")
        def series(a, b):
            return {(*key, seed, side): {"frame_med_us": measurement}
                    for seed, pair in zip(["9", "53"], (a, b))
                    for side, measurement in zip(["lit", "fork"], pair)}
        data = {"fixed": series((10, 4), (20, 8)), "reverse": series((15, 2), (10, 10))}
        first, second = list(controls.ratios(key, data, ["9", "53"], "frame_med_us"))
        self.assertEqual(first["fork_rerun"], .5)
        self.assertEqual(first["fork_second_over_first"], 2)
        self.assertEqual(second["lit_rerun"], .5)
        self.assertEqual(second["lit_second_over_first"], 2)
        self.assertEqual(second["fork_second_over_first"], 1.25)

    def test_stamps_reject_diagnostic_and_unverified_import_settings(self):
        digest = "0" * 64
        body = (f"backend CoreCLR\nlitmotion url {audit.PIN} runtime {audit.REFERENCE}\n"
                f"defines ''\nartifact {digest}\ngenerator {digest} importer {digest}\n"
                f"litmotionfiles {audit.CANONICAL}\nassemblies {digest}\npackages {digest}\nbulk {digest}\n"
                "burst 2.0.0 project no-override-file\n")
        audit.validate_stamp(body, "CoreCLR", require_imports=True, generated=True)
        for change in (body + "defines 'EXPERIMENT'\n", body.replace("''", "'EXPERIMENT'"),
                       body.replace(audit.CANONICAL, digest), body.replace("CoreCLR", "IL2CPP"),
                       body.replace("assemblies ", "ignored "), body.replace("generator ", "ignored ")):
            with self.assertRaises(ValueError):
                audit.validate_stamp(change, "CoreCLR", require_imports=True, generated=True)

    def test_runtime_manifest_includes_import_settings_and_normalizes_eol(self):
        with tempfile.TemporaryDirectory() as folder:
            rt = Path(folder) / "Runtime"
            rt.mkdir()
            code = rt / "Tween.cs"
            code.write_bytes(b"source\r\n")
            expected = {"Runtime/Tween.cs": canonical(b"source\n")}
            self.assertEqual(runtime_manifest(folder), expected)
            (rt / "Tests.asmdef").write_bytes(b"{}")
            self.assertNotEqual(manifest_hash(runtime_manifest(folder)), manifest_hash(expected))

    def test_real_loop_and_creation_variations(self):
        self.assertIn(("hybrid", 5041), agreement.cases_for("generated", player_loop=True))
        self.assertNotIn(("hybrid", 5041), agreement.cases_for("standard", player_loop=True))
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "loop.csv"
            header = "#source,loop\n#built_backend,IL2CPP\n#timing,loop\n#config,set=agreement,loop=1\n"
            record = "#agreement,mix-two-properties,5041,37,185,11,5030\n"
            with patch.object(agreement, "PLAYER_CASES", (("two", 5041),)):
                args = path, "IL2CPP", "37", 185, "loop"
                path.write_text(header + record, encoding="utf-8")
                self.assertEqual(agreement.check(*args, player_loop=True), (5041 * 186, 11))
                with self.assertRaises(ValueError):
                    agreement.check(*args)
                path.write_text(header.replace("loop=1", "loop=0") + record, encoding="utf-8")
                with self.assertRaises(ValueError):
                    agreement.check(*args, player_loop=True)
        variants = Namespace(mode="mix", rows=["ease3", "loops", "events", "two", "hybrid"], binding="generated")
        audit.validate_binding(variants)
        variants.binding = "standard"
        with self.assertRaises(ValueError):
            audit.validate_binding(variants)

    def test_generated_bindings_only_run_their_own_workloads(self):
        for mode, rows in (("mix", ["run", "t1", "churn", "00025"]), ("pairs", ["t3"]),
                           ("alloc", ["run"]), ("info", ["transform-shared", "transform-roots"]),
                           ("scale", ["transform-mixed", "color-mixed", "type-natural"]),
                           ("mem", ["uniform", "v3-ui", "ui-mixed", "t1", "t3", "run"]),
                           ("ui", ["ui-fade", "ui-move", "ui-screen", "ui-pulse", "ui-move-scale"])):
            audit.validate_binding(Namespace(binding="generated", mode=mode, rows=rows))
        for mode, alias in (("mix", "partial"), ("mix", "curve"), ("pairs", "s2"), ("alloc", "s3"),
                            ("mem", "s2"), ("mem", "partial"), ("mem", "curve"),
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

    def test_seeded_memory_uses_the_input_table_and_compares_the_targets(self):
        args = Namespace(mode="mem", binding="standard", backends=["IL2CPP"], rows=["partial", "s3", "t3"],
                         counts=["1237"], workers=["default"], seeds=["31"], frames=240, warm=0.5,
                         passes=0, output=Path("compare"))
        for group, (_, _, alias, seed), calls in audit.scenarios(args):
            for call in calls.values():
                self.assertEqual(call["MIX_SEED"], seed)
                self.assertEqual(call["MEMORY"], alias)
                self.assertEqual(call["ONLY"], alias)

            def result(check):
                return {(alias, "1237"): {"mem_managed_per_tween_B": 112, "check30": check}}, []

            pair = {"lit": result(7.8), "fork": result(7.8)}
            self.assertEqual(audit.verify_snapshots(None, group, pair, "mem"), [])
            with self.assertRaises(ValueError):
                audit.verify_snapshots(None, group, dict(pair, fork=result(-1)), "mem")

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

    def test_long_allocation_windows_keep_inputs_and_both_lengths_explicit(self):
        args = Namespace(mode="alloc", binding="generated", backends=["IL2CPP"], rows=["run"],
                         counts=["1193"], workers=["default"], seeds=["17"], frames=240, warm=0.5,
                         alloc_frames=16384, passes=0, output=Path("long"))
        ((_, _, calls),) = audit.scenarios(args)
        self.assertEqual(len(calls), 2)
        for call in calls.values():
            self.assertEqual(call["ALLOC_FRAMES"], "16384")
            self.assertEqual(call["ALLOC"], "1")
            self.assertEqual(call["FRAMES"], "240")
            self.assertEqual(call["MIX_SEED"], "17")

    def test_only_the_small_control_can_have_an_overlapping_early_warmup(self):
        args = dict(SET="mix", SOURCE="control", BACKEND="CoreCLR", LIB="meat", ONLY="mix50k-run",
                    N="31", SEED="1", MIX_SEED="71", FRAMES="240", WARMFRAMES="30", LOOP="1", WARM="0.5")
        header = ("#built_backend,CoreCLR\n#source,control\n#timing,loop\n#warmup,nowait\n"
                  "#config,set=mix,loop=1,seed=1,frames=240,warmframes=30,warm_s=0.5\n"
                  "#mix,seed=71,types=default\n#runtime,CoreCLR,alloc=total,alloc_small_step=24,alloc_small_objects=1\n")
        values = dict(cold_create_first_us=1, frame_med_us=1, steady_frame_med_us=1, steady_frame_p95_us=1,
                      create_first_steady_us=1, create_steady_us=1, steady_frames_before=330,
                      overlaps=0, overlaps_late=0, late_active=31, warmup_done_before_create=0,
                      alloc_warmup_overlap=1, alloc_late_step_objects=1, alloc_late_warmup_overlap=0,
                      alloc_late_per_frame_B=0)
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "test.csv"

            def write():
                path.write_text(header + "".join(f"meat,CoreCLR,mix50k-run,31,{k},{v}\n"
                                                 for k, v in values.items()), encoding="utf-8")

            write()
            audit.parse(path, args, small_control=True)
            with self.assertRaises(ValueError):
                audit.parse(path, args)
            with self.assertRaises(ValueError):
                audit.parse(path, dict(args, LIB="fork"), small_control=True)
            values["alloc_late_frames"] = 239
            write()
            with self.assertRaises(ValueError):
                audit.parse(path, args, small_control=True)
            values["alloc_late_frames"] = 240
            values["alloc_late_warmup_overlap"] = 1
            write()
            with self.assertRaises(ValueError):
                audit.parse(path, args, small_control=True)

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
        raw["samples_steady_wall_us"] = [6] * 240
        values.update(steady_wall_med_us=6, steady_wall_p95_us=6)
        audit.check_samples(raw, values, 3)
        raw["samples_steady_wall_us"][-1] = 4
        with self.assertRaises(ValueError):
            audit.check_samples(raw, values, 3)
        raw["samples_steady_wall_us"][-1] = 6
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

    def test_cli_defaults_to_equal_player_updates(self):
        for mode, expected in (("mix", "fixed"), ("alloc", "fixed"), ("pairs", None)):
            with patch("sys.argv", ["run_bulk.py", "trial", "--mode", mode]):
                a = audit.arguments()
            self.assertEqual(a.settle, expected)
            for args in next(audit.scenarios(a))[-1].values():
                self.assertEqual(args.get("SETTLE"), expected)

    def test_wait_validates_count_even_if_simulated_time_matches(self):
        common = dict(steady_paused_frames=0, steady_ticks_before=330, steady_wall_before_us=2000100,
                      steady_process_cycles=10, steady_wall_med_us=1.3)
        for style in ("fixed", "continuous", "legacy"):
            args = {"SETTLE": style}
            headers = {"settle": [style]}
            audit.verify_settle(headers, args, common)
            for changes in (dict(steady_ticks_before=331), dict(steady_paused_frames=1),
                            dict(steady_process_cycles=-1)):
                with self.assertRaises(ValueError):
                    audit.verify_settle(headers, args, {**common, **changes})
            with self.assertRaises(ValueError):
                audit.verify_settle({}, args, common)
            with self.assertRaises(ValueError):
                audit.verify_settle(headers, dict(args, SAMPLES="1"), common)
            extra = dict(common, steady_ticks_before=8630, steady_paused_frames=8300)
            short = dict(common, steady_wall_before_us=19000)
            if style == "legacy":
                audit.verify_settle(headers, args, extra)
            else:
                with self.assertRaises(ValueError):
                    audit.verify_settle(headers, args, extra)
            if style == "continuous":
                audit.verify_settle(headers, args, short)
            else:
                with self.assertRaises(ValueError):
                    audit.verify_settle(headers, args, short)

    def test_paced_uses_the_same_update_count_and_includes_wait_in_wall_time(self):
        args = {"SETTLE": "paced"}
        headers = {"settle": ["paced"]}
        good = dict(steady_paused_frames=0, steady_ticks_before=330, steady_wall_before_us=2500000,
                    steady_process_cycles=10, steady_wall_med_us=16700)
        audit.verify_settle(headers, args, good)
        for changes in (dict(steady_wall_med_us=98), dict(steady_ticks_before=331, steady_paused_frames=1)):
            with self.assertRaises(ValueError):
                audit.verify_settle(headers, args, {**good, **changes})
        with patch("sys.argv", ["audit", "trial", "--mode", "alloc", "--settle", "paced"]):
            with self.assertRaises(ValueError):
                audit.arguments()

    @staticmethod
    def jit_series(passes=True):
        values = dict(process_jit_initial_n=90, process_jit_initial_100ns=1000, steady_jit_start_n=100,
                      steady_jit_start_100ns=2000, steady_jit_end_n=103, steady_jit_end_100ns=2045,
                      steady_jit_n=3, steady_jit_us=4.5)
        if passes:
            values.update(repeat_jit_start_n=110, repeat_jit_start_100ns=2210, repeat_jit_end_n=110,
                          repeat_jit_end_100ns=2210, repeat_jit_n=0, repeat_jit_us=0)
        return values

    def test_process_jit_observations_keep_nonzero_changes_and_reject_missing_or_invalid_counters(self):
        header = dict(jit=["process"])
        args = dict(JIT="1", BACKEND="CoreCLR", CREATE_PASSES="15")
        values = self.jit_series()
        audit.verify_jit(header, args, values)
        for k, v in (("process_jit_initial_n", 0), ("steady_jit_start_n", 100.5), ("steady_jit_us", 0),
                     ("steady_jit_end_100ns", 1800), ("steady_jit_n", 0), ("repeat_jit_start_n", 92),
                     ("repeat_jit_end_n", 111), ("repeat_jit_count", 0)):
            with self.assertRaises(ValueError):
                audit.verify_jit(header, args, {**values, k: v})
        for h in ({}, {"jit": ["thread"]}):
            with self.assertRaises(ValueError):
                audit.verify_jit(h, args, values)
        self.assertRaises(ValueError, audit.verify_jit, header, args, self.jit_series(False))
        self.assertRaises(ValueError, audit.verify_jit, header, {}, values)
        unsupported = dict.fromkeys(values, -1)
        self.assertRaises(ValueError, audit.verify_jit, header, args, unsupported)
        for be in ("IL2CPP", "Mono2x"):
            audit.verify_jit(header, dict(args, BACKEND=be), unsupported)
            self.assertRaises(ValueError, audit.verify_jit, header, dict(args, BACKEND=be), values)
        del args["CREATE_PASSES"]
        audit.verify_jit(header, args, self.jit_series(False))
        self.assertRaises(ValueError, audit.verify_jit, header, args, values)

    def test_long_warmups_match_both_sides_and_require_active_ticks_before_the_original_series(self):
        for policy in audit.WARMED:
            with patch("sys.argv", ["audit", "trial", "--settle", policy, "--backends", "CoreCLR"]):
                a = audit.arguments()
            calls = next(audit.scenarios(a))[-1]
            self.assertEqual({call["LIB"] for call in calls.values()}, {"lit", "fork"})
            self.assertEqual({call["JIT"] for call in calls.values()}, {"1"})
            self.assertEqual({call["SETTLE"] for call in calls.values()}, {policy})
            with patch("sys.argv", ["audit", "trial", "--settle", policy, "--mode", "alloc"]):
                self.assertRaises(ValueError, audit.arguments)
            headers = dict(jit=["process"], settle=[policy], samples_steady_wall_us=[17000] * 240)
            values = dict(self.jit_series(), steady_paused_frames=0, steady_ticks_before=330,
                          steady_wall_before_us=2540000, steady_process_cycles=510, steady_wall_med_us=17000,
                          warm_ticks=4096, warm_cleanup_ticks=8, warm_simulated_s=4096/60, warm_wall_us=1400000,
                          warm_check=42, warm_overlaps=0)
            for call in calls.values():
                audit.verify_settle(headers, call, values)
                measured = dict(values, warm_work_us=78000)
                audit.verify_settle(headers, call, measured)
                for invalid in (-1, 0, 1400001, float("nan"), float("inf")):
                    self.assertRaises(ValueError, audit.verify_settle, headers, call,
                                      dict(measured, warm_work_us=invalid))
                for k, wrong in (("warm_ticks", 4095), ("warm_cleanup_ticks", 9), ("warm_simulated_s", 0),
                                 ("warm_wall_us", 1000000), ("warm_wall_us", 2600000), ("warm_overlaps", 1),
                                 ("steady_ticks_before", 4426), ("steady_paused_frames", 1)):
                    self.assertRaises(ValueError, audit.verify_settle, headers, call, {**values, k: wrong})
                if policy == "warmed-paced":
                    self.assertRaises(ValueError, audit.verify_settle, headers, call, dict(values, steady_wall_med_us=1))
                self.assertRaises(ValueError, audit.verify_warm_series, {"SETTLE": "fixed"}, values)
                self.assertRaises(ValueError, audit.verify_warm_series, call, self.jit_series())

    def test_long_warmup_requires_bitwise_matching_extra_snapshot(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            dest = root / "D-input"
            dest.mkdir()
            values = {("table", "1"): {"warm_ticks": 4096, "warm_check": 10}}
            dumps = [("table", "1", p, "18") for p in ("warm", "30", "end", "steady")]
            sides = {}
            for lib in ("lit", "fork"):
                sides[lib] = (values, dumps)
                for _, _, phase, _ in dumps:
                    (dest / f"{lib}_table_1_{phase}.bin").write_bytes(bytes(72))
            self.assertEqual(len(audit.verify_snapshots(root, "input", sides, "mix")), 4)
            (dest / "fork_table_1_warm.bin").write_bytes(struct.pack("<f", 0.1) + bytes(68))
            self.assertRaises(ValueError, audit.verify_snapshots, root, "input", sides, "mix")
            del dumps[0]
            self.assertRaises(ValueError, audit.verify_snapshots, root, "input", sides, "mix")

    def test_compilation_report_keeps_zero_and_nonzero_windows_for_each_launch(self):
        with tempfile.TemporaryDirectory() as folder:
            base = Path(folder)
            info = dict(passes=15, binding="standard", settle="fixed")
            rows = ["be,workers,alias,seed,count,lib,field,value"]
            for be in ("CoreCLR", "IL2CPP"):
                for lib in ("lit", "fork"):
                    rows.extend(f"{be},default,t1,42,1000,{lib},{k},{v}" for k, v in self.jit_series().items())
            (base / "series.csv").write_text("\n".join(rows), encoding="utf-8")
            windows = list(report.compilation_windows(base, info))
            self.assertEqual([(r["lib"], r["phase"], r["compiled"], r["time_us"]) for r in windows],
                             [(lib, phase, n, us) for lib in ("lit", "fork")
                              for phase, n, us in (("steady", 3, 4.5), ("repeat", 0, 0))])

    def test_reversed_comparison_preserves_every_input(self):
        args = Namespace(mode="mix", backends=["IL2CPP", "CoreCLR"], rows=["run", "t1"], counts=["997", "1031"],
                         workers=["default"], seeds=["117", "2341", "12345", "510665"], frames=240,
                         warm=0.5, passes=15, settle="fixed", output=Path("check"))
        normal = list(audit.scenarios(args))
        args.fork_first = True
        reverse = list(audit.scenarios(args))
        self.assertEqual(len(normal), len(reverse))
        firsts = {}
        for (name, who, calls), (name2, who2, calls2) in zip(normal, reverse):
            self.assertEqual((name, who), (name2, who2))
            self.assertEqual(list(calls.items()), list(reversed(calls2.items())))
            self.assertEqual({c["SETTLE"] for c in calls.values()}, {"fixed"})
            first = next(iter(calls.values()))
            firsts.setdefault((*who[:3], first["N"]), []).append(first["LIB"])
        self.assertEqual(len(firsts), 8)
        for sides in firsts.values():
            self.assertEqual(sides, ["lit", "fork", "lit", "fork"])

    def test_compare_calls_are_paired_and_balanced_in_every_workload(self):
        def trial(n, seed, side):
            return dict(name=f"{n}_{seed}_{side}", exe="same", env=dict(
                BACKEND="Mono2x", LIB=side, N=n, ONLY="mix50k-run", MIX_SEED=seed, CSV=side))

        calls = [trial("13", "101", side) for side in ("lit", "fork")]
        calls += [trial("13", "103", side) for side in ("fork", "lit")]
        self.assertEqual(list(bindings.launch_keys(calls)), ["13_101", "13_103"])
        with self.assertRaises(ValueError):
            bindings.launch_keys(calls[:2] + list(reversed(calls[2:])))
        with self.assertRaises(ValueError):
            bindings.launch_keys(calls[:2] + [trial("14", "103", side) for side in ("fork", "lit")])
        calls[-1]["env"]["WARM"] = "1"
        with self.assertRaises(ValueError):
            bindings.launch_keys(calls)

    def test_observed_type_counts_preserve_zero_targets_and_reject_spurious_writes(self):
        def target(*indices):
            return struct.pack("<18f", *(1.0 if i in indices else 0.0 for i in range(18)))

        rows = [target(0), target(1, 2), target(5), target(6, 9), target(11, 13), target(17), target()]
        self.assertEqual(list(bindings.observed_types(b"".join(rows)).values()), [1] * 7)
        with self.assertRaises(ValueError):
            bindings.observed_types(target(1, 3))

    def test_reference_repeat_does_not_cancel_noise_of_opposite_signs(self):
        self.assertEqual(bindings.ratios([2, 4], [1, 6]), (1, 0.5))
        self.assertEqual(bindings.ratios([0, 4], [1, 6]), ("", ""))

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
