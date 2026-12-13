"""Check whether the containing player changes timing for the original MMotion runtime.

Build both revisions first, using distinct suffixes. Keep the newer sources
checked out when launching the comparison. Use --verify for archived runs.
"""

import argparse
from collections import defaultdict
import hashlib
import json
import math
from pathlib import Path
import re
import subprocess
import sys

import run_bulk as audit
from run_bulk import require


def players(a):
    """The older project tree is no longer staged. Check its build by artifact hash."""
    exes = {}
    for be in a.backends:
        for tag in (a.before, a.after):
            record = a.output / f"sources-{be}-{tag}.txt"
            if not a.verify:
                if tag == a.after:
                    exe = audit.stamp(a.project, tag, be, a.output)
                    (a.output / f"sources-{be}.txt").rename(record)
                else:
                    folder = a.project / f"Build-{be}-{tag}"
                    info = (folder / "sources.txt").read_text(encoding="utf-8")
                    cmd = [sys.executable, str(a.project / "stamp_sources.py"), "--artifact", str(folder)]
                    digest = subprocess.check_output(cmd, text=True).strip()
                    require(f"artifact {digest}\n" in info, "old player differs from its stamp")
                    record.write_text(info, encoding="utf-8")
                    exe = folder / "Audit.exe"
                exes[be, tag] = exe
            info = record.read_text(encoding="utf-8")
            require(f"backend {be}\n" in info and "defines ''\n" in info and
                    f"{audit.PIN} runtime {audit.REFERENCE}\n" in info, "unexpected player")
    return exes


def compare(a, exes):
    trace, samples, checks, unavailable = [], [], [], []
    observations = defaultdict(dict)
    settings = {}
    # Keep the two builds adjacent and reverse their order on alternate inputs.
    for group, (be, workers, alias, seed), calls in audit.scenarios(a):
        expected = None
        for params in calls.values():
            side = params["LIB"]
            tag = a.before if side == "lit" else a.after
            stem = f"{group}_{tag}"
            dump = a.output / ("D-" + stem)
            csv = a.output / (stem + ".csv")
            params.update(LIB="meat", DUMP=str(dump), CSV=str(csv))
            trace.append((stem, params, tag))
            if not a.verify:
                audit.launch(exes[be, tag], a.output, stem, params)
            data, files = audit.parse(csv, params, settings, small_control=True)
            n, row = params["N"], params["ONLY"]
            values = data["meat", row, n]
            for metric, value in values.items():
                if metric == "alloc_per_frame_B" and values["alloc_warmup_overlap"]:
                    unavailable.append([stem, metric, "warmup"])
                    continue
                samples.append([be, workers, alias, seed, n, tag, metric, value])
                observations[be, workers, alias, seed, n, metric][side] = [value]
            require(len(files) == 3 and {f[2] for f in files} == {"30", "end", "steady"}, "snapshot coverage")
            actual = {}
            for work, count, phase, length in files:
                require((work, count) == (row, n) and int(length) == 18 * int(n), "snapshot dimensions")
                raw = (dump / f"meat_{row}_{n}_{phase}.bin").read_bytes()
                require(len(raw) == 4 * int(length) and all(math.isfinite(v) for v in memoryview(raw).cast("f")),
                        "invalid snapshot")
                actual[phase] = hashlib.sha256(raw).hexdigest()
            if expected is not None:
                require(actual == expected, "small-engine output differs")
                for phase in sorted(actual):
                    checks.append([group, row, n, phase, actual[phase]])
            expected = actual

    audit.check_trace(a, trace)
    # Only timing fields common to both releases enter the summary. Export
    # all raw fields, including allocation controls, in the separate series.
    metrics = {"steady_frame_med_us", "steady_frame_p95_us", "create_first_steady_us", "cold_create_first_us"}
    rows = {key: pair for key, pair in observations.items() if key[-1] in metrics}
    require(2 * len(rows) == len(trace) * len(metrics), "missing control metrics")
    audit.save(a.output / "series.csv", "be workers alias seed count lib field value".split(), samples, a.verify)
    fields = "be workers alias count metric seeds before after ratio min_ratio max_ratio faster equal".split()
    audit.save(a.output / "summary.csv", fields, audit.summarize(rows), a.verify)
    audit.save(a.output / "unavailable.tsv", ["launch", "field", "reason"], unavailable, a.verify, "\t")
    audit.save(a.output / "verified.tsv", ["group", "row", "count", "phase", "sha256"], checks, a.verify, "\t")
    audit.save(a.output / "checksums.txt", ["sha256", "file"], audit.fingerprints(a.output), a.verify, "\t")
    print(f"PASS {a.output.name}, {len(trace)} launches, {len(checks)} snapshot pairs, "
          f"{len(unavailable)} early allocation windows overlapping warmup")


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("output", type=Path)
    p.add_argument("--verify", action="store_true")
    p.add_argument("--project", type=Path, default=audit.PROJECT)
    p.add_argument("--before")
    p.add_argument("--after")
    p.add_argument("--rows", type=audit.items, default="run,t1")
    p.add_argument("--counts", type=audit.items, default="64,1000")
    p.add_argument("--seeds", type=audit.items, default="117,2341")
    p.add_argument("--backends", type=audit.items, default="IL2CPP,CoreCLR")
    a = p.parse_args()
    a.output = a.output.resolve()
    path = a.output / "plan.json"
    if a.verify:
        a = argparse.Namespace(**json.loads(path.read_text(encoding="utf-8")), output=a.output, verify=True)
    require(a.before != a.after and all(re.fullmatch(r"[\w-]+", tag or "") for tag in (a.before, a.after)),
            "use distinct --before and --after suffixes")
    require(re.fullmatch(r"[\w-]+", a.output.name) and set(a.backends) <= {"IL2CPP", "CoreCLR", "Mono2x"},
            "bad name or backend")
    require(set(a.rows) <= {"run", "t3", "t1"} and
            all(s.isdecimal() and 0 < int(s) < 2**31 for s in a.counts + a.seeds), "unsupported input")
    if not a.verify:
        a.project = a.project.resolve()
        a.output.mkdir(parents=True)
        options = {k: v for k, v in vars(a).items() if k not in ("verify", "output", "project")}
        path.write_text(json.dumps(options, indent=2) + "\n", encoding="utf-8")
    a.mode, a.frames, a.passes, a.warm, a.workers = "mix", 240, 0, 0.5, ["default"]
    compare(a, players(a))


if __name__ == "__main__":
    main()
