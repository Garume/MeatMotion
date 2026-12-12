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
        "running_managed_B": "動作中のマネージドメモリ", "cold_cpu_cycles": "起動直後のCPUサイクル",
    },
    "pairs": {"frame": "更新時間の中央値", "mean": "更新時間の平均", "p95": "更新時間の95パーセンタイル",
              "first": "作成と初回更新", "create": "作成だけ"},
    "component": {"frame_med_us": "更新時間の中央値", "frame_mean_us": "更新時間の平均",
                  "frame_p95_us": "更新時間の95パーセンタイル", "create_first_us": "起動後の作成と初回更新",
                  "create_warm_us": "再作成"},
    "mem": {"mem_managed_per_tween_B": "1件当たりのマネージドメモリ",
            "mem_native_per_tween_B": "1件当たりのネイティブメモリ", "mem_private_per_tween_B": "1件当たりのプライベートバイト",
            "retained_managed_B": "終了後のマネージドメモリ", "retained_native_B": "終了後のネイティブメモリ",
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
                plain.append(dict(run=base.name, binding=binding, mode=mode, **r))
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
    (dest / "runs.json").write_text(json.dumps(dict(plans=plan, players=players), indent=2) + "\n", encoding="utf-8")
    print(f"Exported {len(rows)} conditions from {len(plan)} verified runs into {dest}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("destination", type=Path, help="new directory")
    parser.add_argument("runs", nargs="+", type=Path, help="completed run_bulk.py directories")
    args = parser.parse_args()
    export(args.runs, args.destination)
