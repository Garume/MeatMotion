"""Check the published mix tables against their input pairs. Requires Python 3.10+."""
import csv
import hashlib
from itertools import product
import math
from pathlib import Path
import re
from statistics import median

HERE = Path(__file__).resolve().parent
PACKAGE = "f63807d5990fc70a55596ef4f332d57015ec0ba722d3d51623b992487aba8619"
WORKLOADS = ("run", "t3", "t1", "churn", "two")
METRICS = ("steady", "p95", "cold", "create_once", "repeat", "create", "first")
SIZES = ("1000", "4096", "50000")
BOTH = ("IL2CPP", "CoreCLR")
RUNS = {
    "bu1fixed": (BOTH, SIZES),
}


def require(test, context):
    if not test:
        raise ValueError(context)


def seed(i):
    content = f"MeatMotion.Bulk standalone v1\n{PACKAGE}\n{i}\n".encode("ascii")
    number = int.from_bytes(hashlib.sha256(content).digest()[:8], "big")
    return str(1 + number % 2147483646)


def read(name, keys):
    result = {}
    with (HERE / (name + ".csv")).open(encoding="utf-8-sig", newline="") as f:
        for row in csv.DictReader(f):
            key = tuple(row[k] for k in keys)
            require(key not in result, (name, key))
            result[key] = row
    return result


def verify(name, engines, sizes, outputs):
    seeds = [seed(i) for i in range(1, 9)]
    index = ("be", "alias", "count")
    stats = read(name, index)
    pairs = read(name + "-pairs", index + ("seed",))
    require(set(stats) == set(product(engines, WORKLOADS, sizes)), name)
    wins = 0
    for key, row in stats.items():
        data = [pairs.pop((*key, s)) for s in seeds]
        require(int(row["inputs"]) == len(seeds), key)
        for i, item in enumerate(data):
            require(item["launched_first"] == ("lit", "bulk")[i % 2], (name, key, i))
            for phase in ("30", "300", "570", "warm"):
                digest = item["sha256_" + phase]
                if phase == "warm" and not name.endswith(("warmed", "wp")):
                    require(not digest, name)
                    continue
                require(re.fullmatch("[0-9a-f]{64}", digest), (name, key, phase))
                # Match the same workload and schedule between Bind and generated Play.
                slot = name[1:], key, seeds[i], phase
                require(outputs.setdefault(slot, digest) == digest, slot)
        for metric in METRICS:
            values = []
            for side in ("lit", "bulk"):
                field = side + "_" + metric + "_us"
                times = [float(x[field]) for x in data]
                require(all(0 < t < math.inf for t in times), (name, key, field))
                require(math.isclose(float(row[field]), median(times)), (name, key, field))
                values.append(times)
            ratios = [b / a for a, b in zip(*values)]
            require(math.isclose(float(row[metric + "_ratio"]), median(ratios)), (name, key, metric))
            require(int(row[metric + "_faster"]) == sum(r < 1 for r in ratios), (name, key, metric))
        wins += float(row["steady_ratio"]) < 1
    require(not pairs, name)
    print(f"{name} verified {len(stats)} conditions across {len(seeds)} inputs, {wins} shorter steady medians")


if __name__ == "__main__":
    outputs = {}
    for run, (engines, sizes) in RUNS.items():
        verify(run, engines, sizes, outputs)
