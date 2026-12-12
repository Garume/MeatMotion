"""Compare all 18 components and activity on every tick. No timing samples."""
import argparse
import csv
import json
from pathlib import Path

import run_bulk
from run_bulk import require


CASES = (
    ("run", 31), ("run", 983), ("run", 4333), ("t3", 3413),
    ("t1", 377), ("t1", 631), ("t1", 2029), ("t1", 2219),
    ("s2", 961), ("s3", 1019), ("partial", 1331), ("curve", 701),
    ("churn", 149), ("churn", 1243), ("churn", 4133),
)


def check(path, backend, seed, frames, source):
    rows = []
    headers = {}
    with path.open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.reader(stream):
            if not row:
                continue
            require(row[0] != "#error", f"error in {path.name}: {row}")
            if row[0] == "#agreement":
                rows.append(row[1:])
            else:
                headers[row[0]] = row[1:]
    require(headers["#source"] == [source] and headers["#built_backend"] == [backend], "wrong player")
    require(headers["#timing"] == ["manual"] and "set=agreement" in headers["#config"], "unexpected mode")
    require("fork=0.25" in headers["#late_registration"], "manual clock regression")
    require(len(rows) == len(CASES), "incomplete comparison")
    checked = 0
    changes = 0
    for (name, count), row in zip(CASES, rows):
        require(row[:4] == [run_bulk.MIX[name], str(count), seed, str(frames)] and len(row) == 6,
                f"unexpected row {row}")
        actions, active = map(int, row[4:])
        require((actions == 0 if name == "churn" else actions > 0) and 0 <= active <= count,
                "unexpected number of changes or active motions")
        checked += count * (frames + 1)
        changes += actions
    return checked, changes


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("output", type=Path, help="a new directory")
    p.add_argument("--project", type=Path, default=run_bulk.PROJECT)
    p.add_argument("--tag", default="")
    p.add_argument("--seeds", type=run_bulk.items, default="117")
    p.add_argument("--backends", type=run_bulk.items, default="IL2CPP,CoreCLR")
    p.add_argument("--frames", type=int, default=1500)
    a = p.parse_args()
    require(a.frames >= 185 and all(s.isdecimal() and 0 <= int(s) < 2**31 for s in a.seeds),
            "use at least 185 frames and 32-bit nonnegative seeds")
    out = a.output.resolve()
    out.mkdir(parents=True)
    rows = ",".join(run_bulk.MIX[name] for name, _ in CASES)
    counts = ",".join(str(n) for _, n in CASES)
    summary = []
    for be in a.backends:
        exe = run_bulk.stamp(a.project, a.tag, be, out)
        for seed in a.seeds:
            stem = f"{be}_{seed}"
            path = out / (stem + ".csv")
            params = dict(LIB="fork", BACKEND=be, SET="agreement", SOURCE=out.name,
                          ROWS=rows, COUNTS=counts, MIX_SEED=seed, FRAMES=str(a.frames), CSV=str(path))
            run_bulk.launch(exe, out, stem, params)
            total, changes = check(path, be, seed, a.frames, out.name)
            print(f"PASS {stem}: {len(CASES)} scenarios, {total} target checks + {changes} operations", flush=True)
            summary.append(dict(backend=be, seed=seed, target_checks=total, operations=changes))
    (out / "agreement.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
