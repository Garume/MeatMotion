"""Compare stamped Windows Audit players. Python 3.10+, standard library only.

Only this runner knows benchmark settings. Both candidates run in a single build.
The main comparison uses isolated PlayerLoop launches. "pairs" is a warmed,
manual-clock diagnostic and is never combined with the PlayerLoop samples.
"""
import argparse
import csv
import hashlib
import itertools
import json
import math
import os
from pathlib import Path, PureWindowsPath
import random
import re
import statistics
import subprocess
import sys
import time


PROJECT = Path(__file__).resolve().parent
PIN = "61a199226bffc2aa9645c9d6b266028381b0ac95"
REFERENCE = "6eb1214e27bba17e59965fe3a2e0c3a157e0316ec3c8ef5d4a28365292a3690d"
CANONICAL = "2790cad8c060ebe82272275acd70e191c82aaaba15e1da8a8fdc495be5994137"
MIX = {
    "run": "mix50k-run", "t3": "mix50k-run-t3", "t1": "mix50k-run-t1",
    "curve": "mix-curves", "churn": "mix50k-recreate", "s2": "mix-states-2", "s3": "mix-states-3",
    "partial": "mix-partial-curves",
    "ease3": "mix-three-eases", "loops": "mix-repeated-loops", "events": "mix-sparse-completion",
    "two": "mix-two-properties", "hybrid": "mix-play-and-bind",
}
MEMORY_MIX = {"run", "t1", "t3", "curve", "partial", "s2", "s3"}
PAIR_FIELDS = ("frame", "mean", "p95", "create", "first")
PLAYER_TIMEOUT = 240
WARMED = ("warmed", "warmed-paced")
SETTLE = ("fixed", "continuous", "legacy", "paced", *WARMED)


def require(condition, message):
    if not condition:
        raise ValueError(message)


def items(text):
    values = text.split(",")
    if not all(re.fullmatch("[a-zA-Z0-9_-]+", v) for v in values) or len(values) != len(set(values)):
        raise argparse.ArgumentTypeError("Expected unique comma-separated names or numbers")
    return values


def arguments():
    p = argparse.ArgumentParser(description=__doc__)
    p.set_defaults(samples=True)
    p.add_argument("output", type=Path, help="new directory, or an existing run with --verify")
    p.add_argument("--verify", action="store_true", help="recheck raw CSV and snapshots without running a player")
    p.add_argument("--project", type=Path, default=PROJECT, help="Audit project with stamped builds")
    p.add_argument("--tag", default="", help="build suffix without the leading hyphen")
    p.add_argument("--mode", default="mix", choices=("mix", "pairs", "alloc", "mem", "info", "ui", "scale", "validation"))
    p.add_argument("--binding", choices=("standard", "generated"), default="standard",
                   help="compare ordinary Bind or generated property Play calls")
    p.add_argument("--backends", type=items, default="IL2CPP,CoreCLR")
    p.add_argument("--workers", type=items, default="default")
    p.add_argument("--seeds", type=items, default="69083,858319,1908907,14891,81289,320161")
    p.add_argument("--counts", type=items, default="1000")
    p.add_argument("--rows", type=items, default="run,t3,t1,churn")
    p.add_argument("--settle", choices=SETTLE,
                   help="mix and alloc only. Fixed holds the main thread until 2 s, continuous never waits, "
                        "paced adds a 16 ms gap per steady frame, legacy polls with timeScale=0. "
                        "Warmed and warmed-paced add 4096 active updates before fixed or paced (mix only)")
    p.add_argument("--fork-first", action="store_true", help="reverse the starting side on each seed")
    p.add_argument("--alloc-frames", type=int, default=240, help="length of the late allocation window, alloc only")
    p.add_argument("--passes", type=int, default=15, help="additional create/first samples, mix only")
    p.add_argument("--repeats", type=int, default=8, help="even number of matched trials in pairs")
    p.add_argument("--frames", type=int, default=240, help="timed frames outside the fixed mix series")
    p.add_argument("--warm", type=float, default=0.5)
    a = p.parse_args()
    a.output = a.output.resolve()
    a.project = a.project.resolve()
    if a.verify:
        return a
    require(re.fullmatch("[a-zA-Z0-9_-]*", a.tag), "bad tag")
    require(set(a.backends) <= {"IL2CPP", "CoreCLR", "Mono2x"}, "unknown backend")
    require(all(x == "default" or (x.isdecimal() and str(int(x)) == x) for x in a.workers), "invalid workers")
    require(all(x.isdecimal() and 0 < int(x) <= 2147483647 and str(int(x)) == x
                for x in a.seeds + a.counts), "expected positive integer seeds and counts")
    require(2 <= a.repeats and a.repeats % 2 == 0, "use an even number of repeats")
    require(a.frames > 1 and a.warm >= 0 and math.isfinite(a.warm), "invalid timing")
    require(1 <= a.alloc_frames <= 2147483647 - 1800 and (a.mode == "alloc" or a.alloc_frames == 240),
            "use --alloc-frames with alloc and a positive window")
    require(a.mode != "pairs" or not a.fork_first, "pairs already alternates within each launch")
    require(a.mode in ("mix", "alloc") or a.settle is None, "use --settle with mix or alloc")
    require(a.mode == "mix" or a.settle not in ("paced", *WARMED), "paced and long warmups require mix")
    if a.mode in ("mix", "alloc") and a.settle is None:
        a.settle = "fixed"
    if a.mode == "mix":
        a.jit = True
    require(a.mode not in ("mix", "alloc") or a.frames == 240, "the mix series uses 240 timed frames")
    require(a.passes >= 0, "passes cannot be negative")
    if a.mode in ("mix", "pairs", "alloc"):
        require(all(r in MIX or re.fullmatch("[0-5]+", r) for r in a.rows), "unknown mix row")
    validate_binding(a)
    if a.mode == "mem":
        supported = MEMORY_MIX | {"v3-ui", "ui-mixed", "uniform"}
        require(a.workers == ["default"] and set(a.rows) <= supported,
                "memory comparisons need a supported memory row and default workers")
    require(re.fullmatch("[a-zA-Z0-9_-]+", a.output.name), "use a plain run name")
    return a


def validate_binding(a):
    binding = getattr(a, "binding", "standard")
    require(binding in ("standard", "generated"), "unknown binding implementation")
    if binding == "standard":
        require("hybrid" not in a.rows, "hybrid requires --binding generated")
        return
    # All other scenarios would silently pick up an inherited, ordinary Bind.
    if a.mode in ("mix", "pairs", "alloc"):
        valid = all(r in ("run", "t1", "t3", "churn", "ease3", "loops", "events", "two", "hybrid")
                    or re.fullmatch("[0-5]+", r) for r in a.rows)
    else:
        valid = set(a.rows) <= {
            "ui": {"ui-fade", "ui-move", "ui-pulse", "ui-screen", "ui-move-scale"},
            "info": {"transform-roots", "transform-shared", "uniform", "delay-loop-cancel",
                     "interactive", "natural-end", "ui-mixed", "v3-ui"},
            "scale": {"transform-mixed", "ui-mixed", "natural-end", "v3-natural", "color-mixed", "type-natural"},
            "mem": {"v3-ui", "ui-mixed", "uniform", "run", "t1", "t3"},
        }.get(a.mode, set())
    require(valid, "generated bindings require one-state numeric, UI or Transform workloads")


def verify_binding(headers, args):
    expected = (["generated", "generated" if args["LIB"] == "fork" else "lit"]
                if args.get("BINDING") == "generated" else None)
    require(headers.get("binding") == expected, "wrong property binding implementation")


def verify_calls(folder):
    """Only namespace imports, the class name and the output label may differ."""
    def source(name):
        return (folder / name).read_text(encoding="utf-8-sig").splitlines()

    def code(lines):
        return [line.strip() for line in lines if line.strip() and not line.lstrip().startswith("//")]

    expected = code(source("LitLib.cs"))
    fork = code(source("ForkLib.cs"))
    declaration = "public sealed class" if "public sealed class ForkLib : Lib" in fork else "public class"
    rename = {
        declaration + " ForkLib : Lib": declaration + " LitLib : Lib",
        'public override string Name => "fork";': 'public override string Name => "lit";',
    }
    actual = [re.sub(r"^using MeatMotion\.Bulk(?=[.;])", "using LitMotion", rename.get(line, line))
              for line in fork]
    require(all(line in fork for line in rename) and actual == expected,
            "ForkLib and LitLib no longer make identical API calls")


def validate_stamp(text, backend, require_imports=False, generated=False):
    """Recheck identity, not just the digest of the recorded stamp, on offline verification."""
    def one(prefix):
        matches = [line for line in text.splitlines() if line.startswith(prefix + " ")]
        require(len(matches) == 1, f"expected a single {prefix} record in the build stamp")
        return matches[0]

    require(one("backend") == f"backend {backend}" and
            one("litmotion").endswith(f" {PIN} runtime {REFERENCE}"),
            "expected the pinned LitMotion source tree and requested backend")
    require(one("defines") == "defines ''", "benchmark the default runtime without diagnostic defines")
    require(re.fullmatch(r"artifact [a-f0-9]{64}", one("artifact")), "missing player digest")
    if generated:
        require(re.fullmatch(r"generator [a-f0-9]{64} importer [a-f0-9]{64}", one("generator")),
                "generated comparison requires a stamped compiler extension")
    if require_imports or "litmotionfiles " in text:
        require(one("litmotionfiles") == f"litmotionfiles {CANONICAL}", "unexpected reference import settings")
        for field in ("assemblies", "packages", "bulk"):
            require(re.fullmatch(field + r" [a-f0-9]{64}", one(field)), f"missing {field} digest")
        require(re.fullmatch(r"burst \S+ project (?:no-override-file|[a-f0-9]{64})", one("burst")),
                "missing Burst configuration")


def stamp(project, tag, backend, out):
    verify_calls(project / "Assets" / "Audit")
    build = project / (f"Build-{backend}" + ("-" + tag if tag else ""))
    text = (build / "sources.txt").read_text(encoding="utf-8")
    validate_stamp(text, backend)
    script = [sys.executable, str(project / "stamp_sources.py")]
    digest = subprocess.check_output(script + ["--artifact", str(build)], text=True).strip()
    require(f"artifact {digest}\n" in text, "the player does not match its stamp")
    package = project / "Packages/com.garume.meat-motion"
    if not package.is_dir():
        package = project.parent.parent / "src/MeatMotion/Assets/MeatMotion"
    sources = subprocess.check_output(script + [str(package)], text=True)
    require(text.startswith(sources), "sources or settings differ from build, rebuild first")
    (out / f"sources-{backend}.txt").write_text(text, encoding="utf-8")
    return build / "Audit.exe"


def scenarios(a):
    """Shuffle workloads within each seed, keeping the two sides adjacent."""
    pairs = a.mode == "pairs"
    mode = "mix" if a.mode == "alloc" else a.mode
    sizes = [None] if pairs else a.counts
    grid = list(itertools.product(a.backends, a.workers, a.rows, sizes))
    for index, seed in enumerate(a.seeds):
        order = grid.copy()
        random.Random(int(seed)).shuffle(order)
        for be, workers, alias, count in order:
            row = MIX.get(alias, "mix50k-run") if mode in ("mix", "pairs") else alias
            group = "_".join([be, workers, alias, count or "default", seed])
            args = {
                "BACKEND": be, "SET": mode, "ONLY": row, "SEED": index + 1,
                "WARM": a.warm, "WARMFRAMES": 32 if pairs else 30, "FRAMES": a.frames,
                "SOURCE": a.output.name, "NOPEAK": 1,
            }
            if getattr(a, "binding", "standard") == "generated":
                args["BINDING"] = "generated"
            if workers != "default":
                args["WORKERS"] = workers
            if mode in ("mix", "pairs"):
                args["MIX_SEED"] = seed
                if alias.isdecimal():
                    args["MIX_TYPES"] = alias
            if pairs:
                counts = list(reversed(a.counts)) if index % 2 else a.counts
                args.update(REPEATS=a.repeats, REVERSE=index % 2, COUNTS=",".join(counts))
                sides = ["fork"]
            else:
                args.update(N=count, LOOP=1)
                if mode == "mem":
                    args["MEMORY"] = alias
                    if alias in MEMORY_MIX:
                        args["MIX_SEED"] = seed
                else:
                    args["DUMP"] = a.output / ("D-" + group)
                if a.mode == "alloc":
                    args["ALLOC"] = "1"
                    if getattr(a, "alloc_frames", 240) != 240:
                        args["ALLOC_FRAMES"] = a.alloc_frames
                if mode == "mix" and getattr(a, "settle", None):
                    args["SETTLE"] = a.settle
                if a.mode == "mix" and getattr(a, "jit", False):
                    args["JIT"] = 1
                if a.mode == "mix" and a.passes:
                    args["CREATE_PASSES"] = a.passes
                if mode == "mix" and getattr(a, "samples", False):
                    args["SAMPLES"] = 1
                fork_first = bool(index % 2) != getattr(a, "fork_first", False)
                sides = ["fork", "lit"] if fork_first else ["lit", "fork"]
            calls = {}
            for lib in sides:
                stem = group if pairs else group + "_" + lib
                params = dict(args, LIB=lib, CSV=a.output / (stem + ".csv"))
                calls[stem] = {k: str(v) for k, v in params.items()}
            yield group, (be, workers, alias, seed), calls


def save_timeout(out, stem, params, record):
    # subprocess.run has already killed and waited for this child. Keep its files,
    # including partial snapshots, without disturbing the other side of the pair.
    folder = out / "timeouts" / stem
    require(folder.resolve().is_relative_to(out.resolve()) and re.fullmatch("[a-zA-Z0-9_-]+", stem),
            "invalid timeout directory")
    folder.mkdir(parents=True)
    (folder / "attempt.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
    paths = [out / (stem + suffix) for suffix in (".csv", ".log")]
    if "DUMP" in params:
        paths.extend(Path(params["DUMP"]).glob(params["LIB"] + "_*.bin"))
    for path in paths:
        if path.is_file():
            require(path.resolve().is_relative_to(out.resolve()) and not path.is_symlink(), "unexpected output")
            path.rename(folder / path.name)


def launch(exe, out, stem, params):
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith("AUDIT_")}
    env.update({"AUDIT_" + k: v for k, v in params.items()})
    cmd = [str(exe), "-batchmode", "-nographics", "-logFile", str(out / (stem + ".log"))]
    for attempt in range(2):
        record = dict(name=stem, env=params, exe=str(exe), at=time.time())
        start = time.monotonic()
        try:
            result = subprocess.run(cmd, env=env, cwd=exe.parent, timeout=PLAYER_TIMEOUT,
                                    stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                                    stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
            break
        except subprocess.TimeoutExpired:
            path = out / (stem + ".csv")
            # Never replace a completed timing or retry a correctness failure.
            if attempt or (path.is_file() and path.stat().st_size):
                (out / "failed.json").write_text(json.dumps(dict(record, timeout=PLAYER_TIMEOUT)) + "\n",
                                                 encoding="utf-8")
                raise
            save_timeout(out, stem, params, dict(record, timeout=PLAYER_TIMEOUT))
            print(f"TIMEOUT {stem} without CSV, retrying once with identical arguments", flush=True)
    with (out / "runs.jsonl").open("a", encoding="utf-8") as f:
        f.write(json.dumps(record) + "\n")
    require(result.returncode == 0, f"{stem} exited {result.returncode}, see its log and CSV")
    with (out / "progress.txt").open("a", encoding="utf-8") as f:
        f.write(f"{time.strftime('%H:%M:%S')} {stem} {time.monotonic() - start:.2f}s\n")


def check_trace(a, calls=None):
    """Compare every launch in order, including options which have no timing column."""
    if calls is None:
        calls = ((stem, params) for _, _, group in scenarios(a) for stem, params in group.items())
    with (a.output / "runs.jsonl").open(encoding="utf-8") as f:
        for line, call in itertools.zip_longest(f, calls):
            require(line and call, "trace does not cover the planned launches")
            actual = json.loads(line)
            stem, params, *override = call
            # The small-engine control alternates two builds of the same library.
            tag = override[0] if override else a.tag
            params = dict(params)
            exe = PureWindowsPath(actual["exe"])
            build = "Build-" + params["BACKEND"] + ("-" + tag if tag else "")
            require(actual["name"] == stem and exe.parent.name == build and exe.name == "Audit.exe",
                    f"unexpected player or launch order at {stem}")
            previous = a.output / "timeouts" / stem / "attempt.json"
            if previous.exists():
                stopped = json.loads(previous.read_text(encoding="utf-8"))
                require(all(stopped[key] == actual[key] for key in ("name", "exe", "env"))
                        and stopped["timeout"] == PLAYER_TIMEOUT and stopped["at"] <= actual["at"],
                        f"mismatched retry for {stem}")
            inputs = actual["env"]
            # The raw directory may have moved to a different machine for verification.
            for key in ("CSV", "DUMP"):
                if key in params:
                    require(PureWindowsPath(inputs.pop(key)).parts[-2:] == Path(params.pop(key)).parts[-2:],
                            f"wrong output path for {stem}")
            require(inputs == params, f"unexpected launch parameters for {stem}")


def check_samples(headers, values, passes):
    """Recalculate order statistics from all frames without discarding spikes or ties."""
    def samples(key, size):
        xs = [float(x) for x in headers["samples_" + key]]
        require(len(xs) == size and all(x >= 0 and math.isfinite(x) for x in xs), f"bad samples: {key}")
        return xs

    def matches(field, actual):
        require(math.isclose(values[field], actual, rel_tol=1e-12, abs_tol=1e-8), f"inconsistent {field}")

    def p95(xs):
        return sorted(xs)[math.ceil(len(xs) * 0.95) - 1]

    warm, update = samples("frame_us", 300), samples("update_us", 300)
    steady, tick = samples("steady_frame_us", 240), samples("steady_update_us", 240)
    require(all(x >= y for x, y in zip(warm + steady, update + tick)), "update longer than total frame")
    matches("cold_frame_us", statistics.median(warm[:60]))
    matches("frame_med_us", statistics.median(warm[60:]))
    matches("frame_p95_us", p95(warm[60:]))
    matches("frame_max_us", max(warm[60:]))
    matches("update_med_us", statistics.median(update[60:]))
    matches("steady_frame_med_us", statistics.median(steady))
    matches("steady_frame_p95_us", p95(steady))
    matches("steady_update_med_us", statistics.median(tick))
    if "samples_steady_wall_us" in headers:
        wall = samples("steady_wall_us", 240)
        require(all(x >= y for x, y in zip(wall, steady)), "frame longer than wall time")
        matches("steady_wall_med_us", statistics.median(wall))
        matches("steady_wall_p95_us", p95(wall))
    if passes:
        create, first = samples("create_us", passes), samples("first_us", passes)
        total = samples("create_first_us", passes)
        require(all(math.isclose(x + y, z, abs_tol=1e-8) for x, y, z in zip(create, first, total)),
                "unmatched creation and first frame")
        matches("create_repeat_med_us", statistics.median(create))
        matches("first_repeat_med_us", statistics.median(first))
        matches("create_first_repeat_med_us", statistics.median(total))
        matches("create_first_repeat_p95_us", p95(total))


def verify_jit(headers, args, values):
    """Keep every observation. A nonzero delta is evidence, not a reason to drop a run."""
    prefixes = ("process_jit_", "steady_jit_", "repeat_jit_")
    observed = {key for key in values if key.startswith(prefixes)}
    if args.get("JIT") is None:
        require("jit" not in headers and not observed, "unexpected JIT observation")
        return
    require(args["JIT"] == "1" and headers.get("jit") == ["process"], "missing process JIT observation")
    expected = {"process_jit_initial_n", "process_jit_initial_100ns"}
    phases = ("steady", "repeat") if "CREATE_PASSES" in args else ("steady",)
    for phase in phases:
        expected.update(phase + "_jit_" + suffix
                        for suffix in ("start_n", "start_100ns", "end_n", "end_100ns", "n", "us"))
    require(observed == expected, "unexpected JIT fields")
    if args["BACKEND"] != "CoreCLR":
        require(all(values[k] == -1 for k in expected), "JIT observation on unsupported runtime")
        return
    last = [values["process_jit_initial_" + unit] for unit in ("n", "100ns")]
    require(all(x > 0 and x == int(x) for x in last), "inactive CoreCLR process JIT counters")
    for phase in phases:
        for i, (unit, field, scale) in enumerate((("n", "n", 1), ("100ns", "us", 10))):
            prefix = phase + "_jit_"
            a, b = values[prefix + "start_" + unit], values[prefix + "end_" + unit]
            require(last[i] <= a <= b and a == int(a) and b == int(b), "invalid process JIT counter")
            require(values[prefix + field] == (b - a) / scale, "inconsistent process JIT delta")
            last[i] = b


def verify_warm_series(args, values):
    expected = {"warm_ticks", "warm_cleanup_ticks", "warm_simulated_s", "warm_wall_us",
                "warm_check", "warm_overlaps"}
    active = args.get("SETTLE") in WARMED
    # The initial JIT probe recorded only wall time. Later probes also used
    # the frame timers during active preparation. Keep both archives verifiable.
    if "warm_work_us" in values:
        expected.add("warm_work_us")
        require(active and "warm_wall_us" in values and 0 < values["warm_work_us"] <= values["warm_wall_us"],
                "unexpected active warm workload time")
    require({k for k in values if k.startswith("warm_")} == (expected if active else set()),
            "unexpected active warm series")
    if active:
        require(args.get("JIT") == "1" and "ALLOC" not in args, "invalid long warmup configuration")
        require(values["warm_ticks"] == 4096 and values["warm_cleanup_ticks"] == 8 and
                values["warm_overlaps"] == 0, "unexpected active warm updates")
        require(abs(values["warm_simulated_s"] - 4096 / 60) <= 4096e-6, "unexpected warm simulation time")
        require(1e6 < values["warm_wall_us"] <= values["steady_wall_before_us"], "unexpected warm duration")


def verify_settle(headers, args, values):
    """A stopped main thread adds no PlayerLoop updates. Check actual markers, not just simulated time."""
    verify_jit(headers, args, values)
    verify_warm_series(args, values)
    settle = args.get("SETTLE")
    if settle is None:
        require("settle" not in headers, "unexpected wait policy")
        return  # Earlier players reported simulated frames only.
    require(settle in SETTLE and headers.get("settle") == [settle],
            "unexpected wait policy")
    paused = values["steady_paused_frames"]
    require(int(paused) == paused and paused >= 0 and values["steady_ticks_before"] == 330 + paused,
            "unexpected PlayerLoop count")
    require(settle == "legacy" or paused == 0, "additional updates during wait")
    require(settle == "continuous" or values["steady_wall_before_us"] >= 2e6,
            "measurement began before the specified minimum wait")
    require(values["steady_process_cycles"] > 0 and values["steady_wall_med_us"] > 0, "missing process timings")
    if settle in ("paced", "warmed-paced"):
        require(values["steady_wall_med_us"] >= 12000, "missing frame spacing")
    if "SAMPLES" in args:
        require("samples_steady_wall_us" in headers, "missing wall time samples")


def parse(path, args, settings=None, *, small_control=False):
    headers, rows, dumps = {}, {}, []
    with path.open(encoding="utf-8-sig", newline="") as f:
        for r in csv.reader(f):
            if not r:
                continue
            require(r[0] != "#error", f"{path.name} {r}")
            if r[0] == "#dump":
                dumps.append(tuple(r[1:]))
            elif r[0].startswith("#"):
                if r[0].startswith("#samples_") or r[0] in ("#binding", "#settle", "#jit"):
                    require(r[0][1:] not in headers, f"duplicate raw series {r[0]}")
                headers[r[0][1:]] = r[1:]
            else:
                require(len(r) == 6 and r[1] == args["BACKEND"], f"malformed record {r}")
                values = rows.setdefault((r[0], r[2], r[3]), {})
                require(r[4] not in values and math.isfinite(float(r[5])), f"invalid metric {r}")
                values[r[4]] = float(r[5])

    def fields(name):
        return dict(s.split("=", 1) for s in headers[name] if "=" in s)

    mode = args["SET"]
    cfg = fields("config")
    require(headers["built_backend"] == [args["BACKEND"]] and headers["source"] == [args["SOURCE"]],
            f"wrong backend or source in {path.name}")
    require(cfg["set"] == mode and int(cfg["loop"]) == int("LOOP" in args), "unexpected loop")
    require(cfg["seed"] == args["SEED"] and headers["timing"] == ["loop" if "LOOP" in args else "manual"],
            "unexpected seed or timing mode")
    verify_binding(headers, args)
    require("ab" not in headers and "threshold" not in headers, "unexpected diagnostic settings")
    require(cfg["frames"] == args["FRAMES"] and cfg["warmframes"] == args["WARMFRAMES"] and
            math.isclose(float(cfg["warm_s"]), float(args["WARM"]), rel_tol=1e-6), "timing parameters")
    if small_control:
        require(args["LIB"] == "meat" and mode == "mix" and "LOOP" in args and "ALLOC" not in args,
                "only the small-engine control includes background warmup")
        require(headers["warmup"][0] in ("nowait", "finished", "nothread"), "unknown warmup mode")
    else:
        require(headers["warmup"][0] in ("finished", "nothread"), "incomplete warmup")
    if "WORKERS" in args:
        require(headers["workers"] == [args["WORKERS"]], "worker mismatch")
    if settings is not None:
        key = args["BACKEND"], args.get("WORKERS", "default")
        workers = headers["workers"] if mode != "mem" else None
        actual = workers, cfg["gc"], headers["runtime"][0], fields("runtime")["alloc"]
        require(settings.setdefault(key, actual) == actual, f"runtime settings changed in {path.name}")
    if mode in ("mix", "pairs") or (mode == "mem" and args["MEMORY"] in MEMORY_MIX):
        mix = fields("mix")
        require(mix["seed"] == args["MIX_SEED"] and mix["types"] == args.get("MIX_TYPES", "default"),
                "wrong input table")
    if mode == "pairs":
        require(not dumps, "unexpected paired-run snapshots")
        require(mix["repeats"] == args["REPEATS"] and mix["reverse"] == args["REVERSE"], "pair order")
        expected = "registered-at-zero" if args["ONLY"] == MIX["churn"] else "n/a"
        require(headers["replacement_types"] == [expected], "type registration")
        late = fields("late_registration")
        require(float(late["fork"]) == float(late["expected"]) == 0.25, "manual clock regression")
        counts = args["COUNTS"].split(",")
        require(len(rows) == 2 * len(counts), "paired-run coverage")
        for n in counts:
            ref, test = [rows[(lib, args["ONLY"], n)] for lib in ("lit", "fork")]
            for i in range(int(args["REPEATS"])):
                require(ref[f"value_{i}"] == test[f"value_{i}"], "different paired values")
                for field in PAIR_FIELDS:
                    low = min(ref[f"{field}_{i}"], test[f"{field}_{i}"])
                    # A single construction can round to zero ticks. Preserve the sample as-is.
                    require(low > 0 or (field == "create" and int(n) <= 8 and low == 0), "invalid timer")
        return rows, dumps
    key = args["LIB"], args["ONLY"], args["N"]
    require(list(rows) == [key], f"unexpected output coverage in {path.name}")
    values = rows[key]
    if mode not in ("mem", "mix"):
        require(values["frames"] == int(args["FRAMES"]) and values["overlaps"] == 0 and
                values["frame_mean_us"] > 0 and values["frame_p95_us"] > 0, "incomplete frame series")
    if mode == "mix":
        verify_settle(headers, args, values)
        if "SAMPLES" in args:
            check_samples(headers, values, int(args.get("CREATE_PASSES", 0)))
        require(all(values[k] > 0 for k in ("cold_create_first_us", "frame_med_us", "steady_frame_med_us",
                    "steady_frame_p95_us", "create_first_steady_us", "create_steady_us")), "invalid timing")
        require(values["steady_frames_before"] == 330 and values["overlaps"] == values["overlaps_late"] == 0,
                "unexpected clock or active replacement")
        require(values["late_active"] > 0 or int(args["N"]) < 16, "all slots retired")
        if args["ONLY"] == MIX["events"]:
            require(values["callback_count"] == (int(args["N"]) + 99) // 100, "missing completion callbacks")
        if "CREATE_PASSES" in args:
            require(values["repeat_passes"] == int(args["CREATE_PASSES"]), "repeat count")
            require(all(values[k] > 0 for k in ("create_repeat_med_us", "first_repeat_med_us",
                        "create_first_repeat_med_us", "create_first_repeat_p95_us")), "repeat timing")
        if "ALLOC_FRAMES" in args or "alloc_late_frames" in values:
            require(values.get("alloc_late_frames") == int(args.get("ALLOC_FRAMES", 240)), "allocation window length")
        if "ALLOC" in args or args["BACKEND"] == "CoreCLR":
            runtime = fields("runtime")
            require(runtime["alloc"] == "total" or
                    (runtime["alloc"] == "monoused" and cfg["gc"] == "Manual"), "allocation counter")
            require(int(runtime["alloc_small_step"]) > 0 and int(runtime["alloc_small_objects"]) > 0,
                    "allocation control did not move")
            for prefix in ("alloc_", "alloc_late_"):
                if small_control and prefix == "alloc_" and values["alloc_warmup_overlap"] == 1:
                    require(headers["warmup"][0] == "nowait" and values["warmup_done_before_create"] == 0,
                            "unexpected small-engine warmup")
                    continue
                require(values[prefix + "step_objects"] >= 1 and values[prefix + "warmup_overlap"] == 0 and
                        values[prefix + "per_frame_B"] >= 0, "invalid allocation window")
    return rows, dumps


def verify_snapshots(out, group, entries, mode):
    ref, rd = entries["lit"]
    test, td = entries["fork"]
    require(set(ref) == set(test) and len(ref) == 1, "different workloads")
    row, count = next(iter(ref))
    if mode == "mem":
        for values in (ref[row, count], test[row, count]):
            require(values["mem_managed_per_tween_B"] > 0, "missing memory measurement")
        if row in MEMORY_MIX or "check30" in ref[row, count] or "check30" in test[row, count]:
            require(ref[row, count]["check30"] == test[row, count]["check30"], f"memory check differs for {group}")
        require(not rd and not td, "unexpected memory snapshots")
        return []
    phases = {"30", "end", "steady"} if mode == "mix" else {"30", "end"}
    if "warm_ticks" in ref[row, count]:
        phases.add("warm")
    require(sorted(rd) == sorted(td) and len(rd) == len(phases) and {d[2] for d in rd} == phases,
            f"snapshot coverage for {group}")
    a, b = ref[row, count], test[row, count]
    for field in ("check30", "check_end", "check_repeat", "overlaps", "overlaps_late",
                  "late_active", "callback_count", "warm_check", "warm_ticks", "warm_cleanup_ticks"):
        if field in a or field in b:
            require(a[field] == b[field], f"{field} differs for {group}")
    checks = []
    for work, n, phase, length in rd:
        require((work, n) == (row, count) and int(length) > 0, "unexpected dump")
        if mode == "mix":
            require(int(length) == 18 * int(n), "incomplete mix snapshot")
        if row in ("ui-fade", "ui-move", "ui-pulse", "ui-screen", "ui-move-scale"):
            width = 14 if row == "ui-move-scale" else 11
            require(int(length) == width * int(n), "incomplete UI snapshot")
        data = [(out / ("D-" + group) / f"{lib}_{row}_{n}_{phase}.bin").read_bytes()
                for lib in ("lit", "fork")]
        require(all(len(x) == 4 * int(length) for x in data), "wrong dump size")
        require(data[0] == data[1], f"{group}/{phase} differs, retain both files for inspection")
        require(all(math.isfinite(x) for x in memoryview(data[0]).cast("f")), "non-finite value")
        checks.append([group, row, n, phase, length, hashlib.sha256(data[0]).hexdigest()])
    return checks


def collect(a, players):
    rows, samples, verified = {}, [], []
    settings = {}
    for group, who, calls in scenarios(a):
        sides = {}
        for stem, args in calls.items():
            if not a.verify:
                print(time.strftime("%H:%M:%S"), stem, flush=True)
                launch(players[args["BACKEND"]], a.output, stem, args)
            values, dumps = parse(a.output / (stem + ".csv"), args, settings)
            if a.mode == "pairs":
                for (lib, _, n), fields in values.items():
                    for i in range(a.repeats):
                        v = [fields[f"{field}_{i}"] for field in PAIR_FIELDS]
                        samples.append([*who[:3], "default", who[-1], n, i, lib, *v])
                        for k, value in zip(PAIR_FIELDS, v):
                            key = (*who, n, k)
                            rows.setdefault(key, {}).setdefault(lib, []).append(value)
            else:
                lib = args["LIB"]
                sides[lib] = ({(row, n): fields for (_, row, n), fields in values.items()}, dumps)
                for (_, _, n), fields in values.items():
                    for field, value in fields.items():
                        samples.append([*who, n, lib, field, value])
                        rows.setdefault((*who, n, field), {})[lib] = [value]
        if sides:
            verified.extend(verify_snapshots(a.output, group, sides, args["SET"]))
    require(rows, "no comparisons")
    check_trace(a)
    return rows, samples, verified


def matched(ref, test):
    require(ref and len(ref) == len(test), "replicate counts differ")
    ratios = [y / x for x, y in zip(ref, test) if x > 0 and y >= 0]
    # A zero reference timer or negative memory delta has no useful ratio.
    ratio = statistics.median(ratios) if len(ratios) == len(ref) else None
    return statistics.median(ref), statistics.median(test), ratio


def summarize(rows):
    # First match repeats in one process, then give each independent input equal weight.
    groups = {}
    for (be, workers, alias, seed, n, metric), libs in rows.items():
        observation = matched(libs["lit"], libs["fork"])
        groups.setdefault((be, workers, alias, int(n), metric), []).append(observation)
    for key, values in sorted(groups.items()):
        a, b, ratios = zip(*values)
        valid = [x for x in ratios if x is not None]
        stats = [statistics.median(valid), min(valid), max(valid)] if len(valid) == len(values) else [""] * 3
        yield [*key, len(values), statistics.median(a), statistics.median(b), *stats,
               sum(y < x for x, y in zip(a, b)), sum(x == y for x, y in zip(a, b))]


def save(path, columns, records, verify, delimiter=","):
    if verify:
        with path.open(encoding="utf-8", newline="") as f:
            actual = csv.reader(f, delimiter=delimiter)
            want = (list(map(str, row)) for row in itertools.chain([columns], records))
            for idx, (x, y) in enumerate(itertools.zip_longest(actual, want), start=1):
                require(x == y, f"{path.name} row {idx} differs from raw samples")
    else:
        with path.open("x", encoding="utf-8", newline="") as f:
            writer = csv.writer(f, delimiter=delimiter)
            writer.writerow(columns)
            writer.writerows(records)


def fingerprints(directory):
    # Keep a separate record of the inputs to verification, including untouched raw samples.
    paths = [directory / "plan.json", directory / "runs.jsonl"]
    for pattern in ("sources-*.txt", "*.csv", "*.tsv", "D-*/*.bin"):
        paths.extend(directory.glob(pattern))
    paths.extend(path for path in (directory / "timeouts").rglob("*") if path.is_file())
    for path in sorted(paths):
        yield [hashlib.sha256(path.read_bytes()).hexdigest(), path.relative_to(directory).as_posix()]


def main():
    a = arguments()
    out = a.output
    plan = out / "plan.json"
    if a.verify:
        stored = json.loads(plan.read_text(encoding="utf-8"))
        a = argparse.Namespace(**stored, output=out, verify=True)
        validate_binding(a)
        require(all(re.fullmatch("[a-zA-Z0-9_-]+", item)
                    for item in a.backends + a.workers + a.rows + a.counts + a.seeds), "unsafe plan name")
        players = {}
    else:
        require(os.name == "nt", "launch a Windows player on Windows")
        out.mkdir(parents=True)
        stored = {k: v for k, v in vars(a).items() if k not in ("project", "output", "verify")}
        plan.write_text(json.dumps(stored, indent=2) + "\n", encoding="utf-8")
        players = {be: stamp(a.project, a.tag, be, out) for be in a.backends}
    for be in a.backends:
        info = (out / f"sources-{be}.txt").read_text(encoding="utf-8")
        validate_stamp(info, be, require_imports=bool(getattr(a, "settle", None)),
                       generated=getattr(a, "binding", "standard") == "generated")
    rows, samples, checks = collect(a, players)
    if a.mode == "pairs":
        columns = ["be", "workers", "alias", "threshold", "seed", "count", "rep", "lib", *PAIR_FIELDS]
        save(out / "pairs.csv", columns, samples, a.verify)
    else:
        columns = ["be", "workers", "alias", "seed", "count", "lib", "field", "value"]
        save(out / "series.csv", columns, samples, a.verify)
        if checks:
            columns = ["group", "work", "count", "phase", "floats", "sha256"]
            save(out / "verified.tsv", columns, checks, a.verify, "\t")
    columns = ["be", "workers", "alias", "count", "metric", "seeds", "lit", "fork",
               "ratio", "min_ratio", "max_ratio", "faster", "equal"]
    save(out / "summary.csv", columns, summarize(rows), a.verify)
    save(out / "checksums.txt", ["sha256", "file"], fingerprints(out), a.verify, "\t")
    timeouts = len(list((out / "timeouts").glob("*/attempt.json")))
    print(f"PASS {out.name}, {sum(len(c) for _, _, c in scenarios(a))} completed launches, "
          f"{len(checks)} snapshot pairs, {timeouts} timeouts")


if __name__ == "__main__":
    main()
