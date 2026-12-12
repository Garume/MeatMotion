"""Compare all 18 components and activity on every tick. No timing samples."""
import argparse
import csv
import json
import re
from pathlib import Path

import run_bulk
from run_bulk import require


CASES = (
    ("run", 31), ("run", 983), ("run", 4333), ("t3", 3413),
    ("t1", 377), ("t1", 631), ("t1", 2029), ("t1", 2219),
    ("s2", 961), ("s3", 1019), ("partial", 1331), ("curve", 701),
    ("churn", 149), ("churn", 1243), ("churn", 4133),
)


def cases_for(binding):
    if binding == "generated":
        return tuple(case for case in CASES if case[0] in ("run", "t1", "t3", "churn"))
    return CASES


def check(path, backend, seed, frames, source, binding="standard"):
    cases = cases_for(binding)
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
                require(row[0] not in headers, f"duplicate header {row[0]}")
                headers[row[0]] = row[1:]
    require(headers["#source"] == [source] and headers["#built_backend"] == [backend], "wrong player")
    require(headers["#timing"] == ["manual"] and "set=agreement" in headers["#config"], "unexpected mode")
    require("fork=0.25" in headers["#late_registration"], "manual clock regression")
    expected = ["generated", "generated"] if binding == "generated" else None
    require(headers.get("#binding") == expected, "wrong agreement binding")
    require(len(rows) == len(cases), "incomplete comparison")
    checked = 0
    changes = 0
    for (name, count), row in zip(cases, rows):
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
    p.add_argument("output", type=Path, help="a new directory or a saved run for --verify")
    p.add_argument("--verify", action="store_true", help="recheck records and scenario coverage offline")
    p.add_argument("--project", type=Path, default=run_bulk.PROJECT)
    p.add_argument("--tag", default="")
    p.add_argument("--seeds", type=run_bulk.items, default="117")
    p.add_argument("--backends", type=run_bulk.items, default="IL2CPP,CoreCLR")
    p.add_argument("--binding", choices=("standard", "generated"), default="standard")
    p.add_argument("--frames", type=int, default=1500)
    a = p.parse_args()
    out = a.output.resolve()
    plan = out / "plan.json"
    if a.verify:
        a = argparse.Namespace(**json.loads(plan.read_text(encoding="utf-8")), output=out, verify=True)
    else:
        a.output = out
    require(a.binding in ("standard", "generated") and set(a.backends) <= {"IL2CPP", "CoreCLR", "Mono2x"},
            "unknown binding or backend")
    require(re.fullmatch("[a-zA-Z0-9_-]*", a.tag), "invalid build tag")
    require(a.frames >= 185 and all(s.isdecimal() and 0 <= int(s) < 2**31 for s in a.seeds),
            "use at least 185 frames and 32-bit nonnegative seeds")
    if not a.verify:
        out.mkdir(parents=True)
        options = {k: v for k, v in vars(a).items() if k not in ("project", "output", "verify")}
        plan.write_text(json.dumps(options, indent=2) + "\n", encoding="utf-8")
    expected = []
    cases = cases_for(a.binding)
    rows = ",".join(run_bulk.MIX[name] for name, _ in cases)
    counts = ",".join(str(n) for _, n in cases)
    summary = []
    for be in a.backends:
        if not a.verify:
            exe = run_bulk.stamp(a.project, a.tag, be, out)
        for seed in a.seeds:
            stem = f"{be}_{seed}"
            path = out / (stem + ".csv")
            params = dict(LIB="fork", BACKEND=be, SET="agreement", SOURCE=out.name,
                          ROWS=rows, COUNTS=counts, MIX_SEED=seed, FRAMES=str(a.frames), CSV=str(path))
            if a.binding == "generated":
                params["BINDING"] = a.binding
            expected.append((stem, params))
            if not a.verify:
                run_bulk.launch(exe, out, stem, params)
            total, changes = check(path, be, seed, a.frames, out.name, a.binding)
            print(f"PASS {stem}: {len(cases)} scenarios, {total} target checks + {changes} operations", flush=True)
            summary.append(dict(backend=be, binding=a.binding, seed=seed, target_checks=total, operations=changes))
    run_bulk.check_trace(a, expected)
    report = out / "agreement.json"
    if a.verify:
        require(json.loads(report.read_text(encoding="utf-8")) == summary, "agreement summary differs from raw data")
    else:
        report.write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    run_bulk.save(out / "checksums.txt", ["sha256", "file"], run_bulk.fingerprints(out), a.verify, "\t")


if __name__ == "__main__":
    main()
