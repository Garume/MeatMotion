"""Compare fixed-count, reverse-order, continuous, paced and legacy runs on the exact same inputs."""
import argparse
import csv
import json
from pathlib import Path
from statistics import median
import subprocess
import sys

import run_bulk as audit
from run_bulk import require


METRICS = ("steady_frame_med_us", "steady_frame_p95_us", "frame_med_us", "frame_p95_us",
           "cold_create_first_us", "create_first_repeat_med_us", "steady_process_cycles",
           "steady_wall_med_us", "steady_wall_p95_us")


def read(base):
    subprocess.run([sys.executable, "-B", str(Path(audit.__file__)), str(base), "--verify"], check=True)
    plan = json.loads((base / "plan.json").read_text(encoding="utf-8"))
    require(plan["mode"] == "mix", "use independent PlayerLoop mix measurements")
    values = {}
    with (base / "series.csv").open(encoding="utf-8", newline="") as f:
        for r in csv.DictReader(f):
            key = r["be"], r["workers"], r["alias"], r["count"], r["seed"], r["lib"]
            fields = values.setdefault(key, {})
            require(r["field"] not in fields, f"duplicate metric {key}")
            fields[r["field"]] = float(r["value"])
    return plan, values


def coverage(plans):
    primary = plans["fixed"]
    control = plans["reverse"]
    seeds = control["seeds"]
    require(seeds and len(set(seeds)) == len(seeds) and len(seeds) % 2 == 0,
            "need an even number of distinct control seeds")
    require(primary["seeds"][:len(seeds)] == seeds, "controls must use the first inputs of the primary run")
    for name, plan in plans.items():
        require(plan["settle"] == ("fixed" if name == "reverse" else name), "wrong wait policy")
        require(plan["fork_first"] == (name == "reverse"), "wrong starting order")
        for k in ("tag", "binding", "frames", "warm", "passes", "samples"):
            require(plan[k] == primary[k], f"{k} differs between control and primary")
        if name == "fixed":
            continue
        require(plan["seeds"] == seeds, "mismatched control inputs")
        for k in ("backends", "rows", "workers", "counts"):
            require(plan[k] == control[k] and set(plan[k]) <= set(primary[k]), f"{k} coverage")
    return seeds


def ratios(keys, data, seeds, metric):
    be, workers, alias, n = keys
    a = dict(be=be, workers=workers, alias=alias, count=n, metric=metric)
    for i, seed in enumerate(seeds):
        row = dict(a, seed=seed, primary_first="fork" if i % 2 else "lit")
        for name, table in data.items():
            lit, fork = [table[(*keys, seed, lib)][metric] for lib in ("lit", "fork")]
            require(min(lit, fork) > 0, f"invalid timer in control {name} {keys} {seed}")
            row[name + "_lit"] = lit
            row[name + "_fork"] = fork
            row[name + "_ratio"] = fork / lit
            if metric == "steady_frame_med_us":
                for lib in ("lit", "fork"):
                    row[name + "_updates_" + lib] = int(table[(*keys, seed, lib)]["steady_ticks_before"])
        for lib in ("lit", "fork"):
            normal, reverse = row["fixed_" + lib], row["reverse_" + lib]
            row[lib + "_rerun"] = reverse / normal
            row[lib + "_second_over_first"] = reverse / normal if lib == row["primary_first"] else normal / reverse
        yield row


def summarize(keys, samples):
    be, workers, alias, n = keys
    result = dict(be=be, workers=workers, alias=alias, count=n, metric=samples[0]["metric"], seeds=len(samples))
    names = [k for k in samples[0] if k.endswith("_ratio")]
    for k in names + ["lit_rerun", "fork_rerun", "lit_second_over_first", "fork_second_over_first"]:
        xs = [s[k] for s in samples]
        result[k] = median(xs)
        result[k + "_min"] = min(xs)
        result[k + "_max"] = max(xs)
    return result


def write(path, rows):
    with path.open("x", encoding="utf-8-sig", newline="") as f:
        columns = list(dict.fromkeys(k for row in rows for k in row))
        w = csv.DictWriter(f, fieldnames=columns)
        w.writeheader()
        w.writerows(rows)


def compare(dest, paths):
    paths = {k: v for k, v in paths.items() if v is not None}
    plans, data = {}, {}
    for name, path in paths.items():
        plans[name], data[name] = read(path)
    seeds = coverage(plans)
    for be in plans["reverse"]["backends"]:
        require(len({(p / ("sources-" + be + ".txt")).read_bytes() for p in paths.values()}) == 1,
                "all runs must use the same player")
    keys = set(data["reverse"])
    require(keys <= set(data["fixed"]) and all(keys == set(table) for k, table in data.items() if k != "fixed"),
            "input mismatch")
    details, summaries = [], []
    for key in sorted({k[:4] for k in keys}):
        for metric in METRICS:
            samples = list(ratios(key, data, seeds, metric))
            details.extend(samples)
            summaries.append(summarize(key, samples))
    require(len(summaries) * len(seeds) * 2 == len(keys) * len(METRICS), "incomplete controls")
    dest.mkdir(parents=True)
    write(dest / "measurements.csv", details)
    write(dest / "summary.csv", summaries)
    (dest / "sources.json").write_text(json.dumps({k: p.name for k, p in paths.items()}, indent=2), encoding="utf-8")
    print("PASS", dest.name, len(keys) // 2, "input pairs per protocol")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    for key in ("fixed", "reverse", "continuous", "legacy"):
        parser.add_argument("--" + key, type=Path, required=True)
    parser.add_argument("--paced", type=Path, help="optional fixed-count run with a 16 ms sleep per steady frame")
    args = vars(parser.parse_args())
    compare(args.pop("output"), args)
