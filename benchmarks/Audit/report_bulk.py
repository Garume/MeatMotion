"""Export verified default-player runs as a standalone local report. Python 3.10+."""
import argparse
from collections import defaultdict
import csv
from hashlib import sha256
import json
from pathlib import Path
import re
import subprocess
import sys

import run_bulk


ROOT = Path(__file__).resolve().parent
METRICS = {
    "mix": {
        "steady_frame_med_us": "定常更新の中央値", "steady_frame_p95_us": "定常更新の95パーセンタイル",
        "create_first_repeat_med_us": "作成と初回更新の中央値", "create_first_repeat_p95_us": "作成と初回更新の95パーセンタイル",
        "create_first_steady_us": "定常後の作成と初回更新（1回）", "cold_create_first_us": "起動直後の作成と初回更新",
        "create_repeat_med_us": "作成だけの中央値", "first_repeat_med_us": "初回更新だけの中央値",
        "cold_frame_us": "最初の60フレームの中央値", "frame_med_us": "60〜299フレーム目の中央値",
        "frame_p95_us": "60〜299フレーム目の95パーセンタイル",
        "steady_wall_med_us": "定常時のプレイヤー全体の中央値",
        "steady_wall_p95_us": "定常時のプレイヤー全体の95パーセンタイル",
        "steady_process_cycles": "定常時の全スレッドのCPUサイクル（240フレーム）",
        "running_managed_B": "動作中のマネージドメモリ", "cold_cpu_cycles": "起動直後のCPUサイクル",
    },
    "pairs": {"frame": "更新時間の中央値", "mean": "更新時間の平均", "p95": "更新時間の95パーセンタイル",
              "first": "作成と初回更新", "create": "作成だけ"},
    "component": {"frame_med_us": "更新時間の中央値", "frame_mean_us": "更新時間の平均",
                  "frame_p95_us": "更新時間の95パーセンタイル", "create_first_us": "起動後の作成と初回更新",
                  "create_warm_us": "再作成"},
    "mem": {"mem_managed_per_tween_B": "1件当たりのマネージドメモリ",
            "mem_native_per_tween_B": "1件当たりの Unity 内部の使用量", "mem_private_per_tween_B": "1件当たりのプライベートバイト",
            "retained_managed_B": "終了後のマネージドメモリ", "retained_native_B": "終了後の Unity 内部の使用量",
            "retained_private_B": "終了後のプライベートバイト"},
    "alloc": {"alloc_late_per_frame_B": "1,800フレーム後の割り当て", "alloc_per_frame_B": "60〜299フレーム目の割り当て"},
}


def read_rows(base, mode, metrics):
    samples = defaultdict(lambda: defaultdict(lambda: defaultdict(list)))
    pairs = mode == "pairs"
    with (base / ("pairs.csv" if pairs else "series.csv")).open(encoding="utf-8", newline="") as f:
        for r in csv.DictReader(f):
            keys = metrics if pairs else [r["field"]]
            for k in keys:
                if k in metrics:
                    value = float(r[k if pairs else "value"])
                    key = r["be"], r["workers"], r["alias"], int(r["count"]), k
                    samples[key][int(r["seed"])][r["lib"]].append(value)
    return samples


def paired_details(data):
    return [[seed, *run_bulk.matched(samples["lit"], samples["fork"])] for seed, samples in data.items()]


def memory_changes(samples):
    """Pair the two process sizes within a seed. Preserve negative or zero deltas."""
    keys = sorted(samples)
    for be, workers, alias, high, field in keys:
        if not field.endswith("_per_tween_B"):
            continue
        smaller = [n for b, w, a, n, f in keys if (b, w, a, f) == (be, workers, alias, field) and n < high]
        if not smaller:
            continue
        low = max(smaller)
        a = samples[be, workers, alias, low, field]
        b = samples[be, workers, alias, high, field]
        run_bulk.require(a.keys() == b.keys(), "unmatched memory runs")
        for seed in a:
            def slope(lib):
                run_bulk.require(len(b[seed][lib]) == len(a[seed][lib]) == 1, "unexpected memory repeats")
                delta = high * b[seed][lib][0] - low * a[seed][lib][0]
                return delta / (high - low)
            lit, fork, ratio = run_bulk.matched([slope("lit")], [slope("fork")])
            yield dict(be=be, workers=workers, alias=alias, lower=low, upper=high, metric=field,
                       seed=seed, lit=lit, fork=fork, ratio=ratio)


def allocation_windows(base, settings):
    """Include calibration, actual frame counts and live handles with the measured deltas."""
    args = argparse.Namespace(**settings, output=base)
    for _, (be, workers, alias, seed), calls in run_bulk.scenarios(args):
        for stem, params in calls.items():
            path = base / (stem + ".csv")
            rows, _ = run_bulk.parse(path, params)
            values = rows[params["LIB"], params["ONLY"], params["N"]]
            with path.open(encoding="utf-8-sig", newline="") as f:
                runtime = next(line for line in csv.reader(f) if line and line[0] == "#runtime")
            control = dict(item.split("=", 1) for item in runtime if "=" in item)
            yield dict(run=base.name, binding=settings.get("binding", "standard"), be=be, workers=workers,
                       alias=alias, count=int(params["N"]), seed=int(seed), lib=params["LIB"],
                       counter=control["alloc"], step_B=int(control["alloc_small_step"]),
                       small_objects=int(control["alloc_small_objects"]), early_frames=240,
                       early_B_per_frame=values["alloc_per_frame_B"],
                       early_step_objects=int(values["alloc_step_objects"]),
                       late_frames=settings.get("alloc_frames", 240),
                       late_B_per_frame=values["alloc_late_per_frame_B"],
                       late_step_objects=int(values["alloc_late_step_objects"]),
                       late_active=int(values["late_active"]))


def compilation_windows(base, settings):
    """One line per CoreCLR launch and window. Keep zero and nonzero deltas."""
    inputs = {}
    with (base / "series.csv").open(encoding="utf-8", newline="") as f:
        for r in csv.DictReader(f):
            if r["be"] != "CoreCLR" or "_jit_" not in r["field"]:
                continue
            key = (r["be"], r["workers"], r["alias"], int(r["count"]), int(r["seed"]), r["lib"])
            values = inputs.setdefault(key, {})
            run_bulk.require(r["field"] not in values, "duplicate compilation counter")
            values[r["field"]] = float(r["value"])
    phases = ("steady", "repeat") if settings["passes"] else ("steady",)
    for (be, workers, alias, count, seed, lib), values in inputs.items():
        for phase in phases:
            prefix = phase + "_jit_"
            yield dict(run=base.name, binding=settings["binding"], settle=settings["settle"], be=be,
                       workers=workers, alias=alias, count=count, seed=seed, lib=lib, phase=phase,
                       initial_n=int(values["process_jit_initial_n"]),
                       initial_100ns=int(values["process_jit_initial_100ns"]),
                       start_n=int(values[prefix + "start_n"]), end_n=int(values[prefix + "end_n"]),
                       start_100ns=int(values[prefix + "start_100ns"]), end_100ns=int(values[prefix + "end_100ns"]),
                       compiled=int(values[prefix + "n"]), time_us=values[prefix + "us"])


def binding_for(plans):
    bindings = {plan.get("binding", "standard") for plan in plans.values()}
    run_bulk.require(len(bindings) == 1 and bindings <= {"standard", "generated"},
                     "export standard Bind and generated Play results separately")
    return bindings.pop()


def export(runs, dest):
    plan = {}
    rows = {}
    players = {}
    runtime = None
    plain = []
    slopes = []
    allocation = []
    compilation = []
    for base in runs:
        run_bulk.require(re.fullmatch("[a-zA-Z0-9_][a-zA-Z0-9_.-]*", base.name), "invalid run name")
        run_bulk.require(base.name not in plan, "duplicate run name")
        subprocess.run([sys.executable, "-B", str(ROOT / "run_bulk.py"), str(base), "--verify"], check=True)
        settings = json.loads((base / "plan.json").read_text(encoding="utf-8"))
        settings["sha256"] = sha256((base / "checksums.txt").read_bytes()).hexdigest()
        settings["timeouts"] = len(list((base / "timeouts").glob("*/attempt.json")))
        settings["launches"] = len((base / "runs.jsonl").read_text(encoding="utf-8").splitlines())
        settings["snapshots"] = (len((base / "verified.tsv").read_text(encoding="utf-8").splitlines()) - 1
                                 if (base / "verified.tsv").is_file() else 0)
        plan[base.name] = settings
        binding = binding_for(plan)
        for be in settings["backends"]:
            info = (base / ("sources-" + be + ".txt")).read_text(encoding="utf-8").splitlines()
            run_bulk.require("defines ''" in info and any(x.endswith(run_bulk.PIN + " runtime " + run_bulk.REFERENCE)
                             for x in info), "unexpected reference or experimental flags")
            current = info[0].split()[-1]
            runtime = runtime or current
            run_bulk.require(runtime == current and players.setdefault(be, info) == info, "different builds")
        mode = settings["mode"]
        category = mode if mode in METRICS else "component"
        metrics = METRICS[category]
        before = len(rows)
        samples = read_rows(base, mode, metrics)
        if category == "mem":
            slopes.extend(dict(run=base.name, binding=binding, **r) for r in memory_changes(samples))
        with (base / "summary.csv").open(encoding="utf-8", newline="") as f:
            for r in csv.DictReader(f):
                plain.append(dict(run=base.name, binding=binding, mode=mode,
                                  settle=(settings.get("settle") or "legacy") if mode in ("mix", "alloc") else "",
                                  fork_first=int(settings.get("fork_first", False)), **r))
                field = r["metric"]
                if field not in metrics:
                    continue
                key = r["be"], r["workers"], r["alias"], int(r["count"])
                item = rows.setdefault((base.name,) + key, dict(run=base.name, mode=category, be=key[0],
                                       workers=key[1], alias=key[2], count=key[3], values={}))
                pairs = paired_details(samples[(*key, field)])
                run_bulk.require(len(pairs) == int(r["seeds"]), "wrong replicate count")
                nums = [float(r[k]) if r[k] else None for k in ("lit", "fork", "ratio", "min_ratio", "max_ratio")]
                item["values"][field] = [*nums, int(r["faster"]), int(r["equal"]), pairs]
        if settings.get("jit") and "CoreCLR" in settings["backends"]:
            for window in compilation_windows(base, settings):
                compilation.append(window)
                key = base.name, window["be"], window["workers"], window["alias"], window["count"]
                events = rows[key].setdefault("jit", {}).setdefault(window["phase"], {"lit": 0, "fork": 0})
                events[window["lib"]] += int(window["compiled"] > 0 or window["time_us"] > 0)
        if category == "alloc":
            for window in allocation_windows(base, settings):
                allocation.append(window)
                key = base.name, window["be"], window["workers"], window["alias"], window["count"]
                active = rows[key].setdefault("active", {})
                n = window["late_active"]
                run_bulk.require(active.setdefault(window["seed"], n) == n, "live count differs")
        run_bulk.require(len(rows) > before, "no supported measurements for " + base.name)
    run_bulk.require(rows and plain, "no rows to display")
    payload = json.dumps(dict(plans=plan, metrics=METRICS, rows=list(rows.values()), players=players,
                              runtime=runtime, binding=binding, pin=run_bulk.PIN), separators=(",", ":"), ensure_ascii=False,
                         allow_nan=False).replace("<", "\\u003c")
    template = (ROOT / "bulk-report.html").read_text(encoding="utf-8")
    run_bulk.require(template.count("__REPORT_DATA__") == 1, "unexpected template")
    dest.mkdir(parents=True)
    (dest / "index.html").write_text(template.replace("__REPORT_DATA__", payload), encoding="utf-8")
    with (dest / "summary.csv").open("x", encoding="utf-8-sig", newline="") as out:
        writer = csv.DictWriter(out, list(plain[0]))
        writer.writeheader()
        writer.writerows(plain)
    if slopes:
        with (dest / "memory-delta.csv").open("x", encoding="utf-8-sig", newline="") as out:
            writer = csv.DictWriter(out, list(slopes[0]))
            writer.writeheader()
            writer.writerows(slopes)
    if compilation:
        with (dest / "jit-windows.csv").open("x", encoding="utf-8-sig", newline="") as out:
            writer = csv.DictWriter(out, list(compilation[0]))
            writer.writeheader()
            writer.writerows(compilation)
    if allocation:
        with (dest / "allocation-windows.csv").open("x", encoding="utf-8-sig", newline="") as out:
            writer = csv.DictWriter(out, list(allocation[0]))
            writer.writeheader()
            writer.writerows(allocation)
    (dest / "runs.json").write_text(json.dumps(dict(plans=plan, players=players), indent=2) + "\n", encoding="utf-8")
    print(f"Exported {len(rows)} conditions from {len(plan)} verified runs into {dest}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("destination", type=Path, help="new directory")
    parser.add_argument("runs", nargs="+", type=Path, help="completed run_bulk.py directories")
    args = parser.parse_args()
    export(args.runs, args.destination)
