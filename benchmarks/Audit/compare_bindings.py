"""Cross-check the standard and generated API trials, including the two independent LitMotion runs."""
import argparse
from collections import Counter
import csv
import json
from pathlib import Path
from statistics import median
import struct

from compare_protocols import read, write
from run_bulk import require


METRICS = ("steady_frame_med_us", "steady_frame_p95_us", "frame_med_us", "frame_p95_us",
           "cold_create_first_us", "create_first_steady_us", "create_first_repeat_med_us")
SLOTS = ("float", "vector2", "vector3", "vector4", "color", "quaternion")
RANGES = ((0, 1), (1, 3), (3, 6), (6, 10), (10, 14), (14, 18))


def observed_types(raw):
    # For stable numeric mixes one motion writes just one slot per target.
    # Do not infer a type from an all-zero value. Replacements can use other slots.
    counts = dict.fromkeys((*SLOTS, "zero"), 0)
    for row in struct.iter_unpack("<18f", raw):
        groups = [label for label, (lo, hi) in zip(SLOTS, RANGES) if any(row[lo:hi])]
        require(len(groups) <= 1, "multiple slots changed in a stable mix")
        counts[groups[0] if groups else "zero"] += 1
    return counts


def launch_keys(calls):
    result = {}
    balance = Counter()
    require(calls and len(calls) % 2 == 0, "incomplete launch pairs")
    for a, b in zip(calls[::2], calls[1::2]):
        x, y = a["env"], b["env"]
        require(a["exe"] == b["exe"] and {x["LIB"], y["LIB"]} == {"lit", "fork"}, "unmatched players")
        common = {k: v for k, v in x.items() if k not in ("CSV", "LIB")}
        require(common == {k: v for k, v in y.items() if k not in ("CSV", "LIB")}, "unequal launch arguments")
        group = a["name"].removesuffix("_" + x["LIB"])
        require(group not in result and a["name"] == group + "_" + x["LIB"] and
                b["name"] == group + "_" + y["LIB"], "unexpected pair identifiers")
        workload = x["BACKEND"], x.get("WORKERS", "default"), x["ONLY"], x["N"], x.get("MIX_TYPES")
        balance[workload] += 1 if x["LIB"] == "lit" else -1
        result[group] = (x["LIB"], {k: v for k, v in common.items() if k not in ("DUMP", "SOURCE", "BINDING")})
    require(not any(balance.values()), "unbalanced launch order within a workload")
    return result


def ratios(a, b):
    require(len(a) == len(b) and len(a) > 0, "unpaired times")
    if min(a) <= 0 or min(b) < 0:
        return "", ""
    relative = [y / x for x, y in zip(a, b)]
    return median(relative), median(abs(r - 1) for r in relative)


def compare(dest, standard, generated):
    p, first = read(standard)
    q, second = read(generated)
    require(p.pop("binding") == "standard" and q.pop("binding") == "generated", "wrong API")
    require(p == q and p["passes"] and p["settle"] == "fixed" and
            set(p["rows"]) <= {"run", "t1", "t3", "churn"}, "use matching fixed-count numeric trials")
    for be in p["backends"]:
        name = "sources-" + be + ".txt"
        require((standard / name).read_bytes() == (generated / name).read_bytes(), "different players")
    plans = [launch_keys([json.loads(line) for line in (base / "runs.jsonl").read_text(
        encoding="utf-8").splitlines()]) for base in (standard, generated)]
    require(plans[0] == plans[1] and list(plans[0]) == list(plans[1]) and
            first.keys() == second.keys(), "different inputs or order")
    # Both sets of verified hashes have just been regenerated from the snapshots.
    require((standard / "verified.tsv").read_bytes() == (generated / "verified.tsv").read_bytes(),
            "snapshot mismatch between the two APIs")
    with (standard / "verified.tsv").open(encoding="utf-8", newline="") as f:
        dumps = {r["group"]: r for r in csv.DictReader(f, delimiter="\t") if r["phase"] == "end"}
    require(dumps.keys() == plans[0].keys(), "missing update 300")
    summary, inputs = [], []
    for key in sorted({k[:4] for k in first}):
        be, workers, alias, n = key
        tags = dict(be=be, workers=workers, alias=alias, count=n)
        for seed in p["seeds"]:
            group = "_".join((*key, seed))
            d = dumps[group]
            details = dict(tags, seed=seed, first=plans[0][group][0])
            for label, series in (("standard", first), ("generated", second)):
                for side in ("lit", "fork"):
                    fields = series[(*key, seed, side)]
                    require(fields["steady_ticks_before"] == 330 and fields["steady_paused_frames"] == 0,
                            "the launches are not synchronized")
                    details[label + "_" + side + "_us"] = fields["steady_frame_med_us"]
            if alias != "churn":
                path = standard / ("D-" + group) / f"lit_{d['work']}_{n}_end.bin"
                counts = observed_types(path.read_bytes())
                require(sum(counts.values()) == int(n), "wrong target count")
                details.update(counts)
            inputs.append(details)
        for metric in METRICS:
            def times(table, lib):
                return [table[(*key, s, lib)][metric] for s in p["seeds"]]

            lit, repeat = times(first, "lit"), times(second, "lit")
            bind, play = times(first, "fork"), times(second, "fork")
            ref, deviation = ratios(lit, repeat)
            summary.append(dict(tags, metric=metric, seeds=len(lit), lit=median(lit), lit_repeat=median(repeat),
                                bind=median(bind), play=median(play), lit_repeat_over_lit=ref,
                                lit_median_absolute_relative_change=deviation,
                                play_over_bind=ratios(bind, play)[0]))
    require(len(inputs) == len(dumps), "incomplete cohort")
    dest.mkdir(parents=True)
    write(dest / "inputs.csv", inputs)
    write(dest / "summary.csv", summary)
    (dest / "sources.json").write_text(json.dumps(dict(standard=standard.name, generated=generated.name),
                                                  indent=2) + "\n", encoding="utf-8")
    print(f"PASS {len(inputs)} paired workloads, identical launch options and {3 * len(inputs)} shared snapshots")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("destination", type=Path)
    parser.add_argument("--standard", type=Path, required=True)
    parser.add_argument("--generated", type=Path, required=True)
    args = parser.parse_args()
    compare(args.destination, args.standard, args.generated)
