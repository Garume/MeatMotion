using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Audit
{
    public sealed partial class AuditProbe
    {
        // Paired diagnostic. The ordinary PlayerLoop runs in separate launches remain the end-to-end check.
        // Recreate each side from the same input and manual clock, including the frames before measurement.
        // In particular, do not advance one library through the other side's frames.
        IEnumerator RunPairs(Lib candidate)
        {
            if (Lib.Loop || !(candidate is ForkLib)) throw new InvalidOperationException("pairs needs AUDIT_LIB=fork and manual updates");
            string row = Environment.GetEnvironmentVariable("AUDIT_ONLY") ?? "mix50k-run";
            int[] counts = (Environment.GetEnvironmentVariable("AUDIT_COUNTS") ?? "1000").Split(',')
                .Select(t => int.Parse(t, CultureInfo.InvariantCulture)).ToArray();
            int repeats = int.Parse(Environment.GetEnvironmentVariable("AUDIT_REPEATS") ?? "8", CultureInfo.InvariantCulture);
            if (counts.Any(v => v < 1) || counts.Distinct().Count() != counts.Length ||
                repeats < 2 || repeats % 2 != 0 || warmFrames < 1 || measureFrames < 2)
                throw new ArgumentException("Use positive unique counts, even repeats and nonempty windows.");
            int reverse = int.Parse(Environment.GetEnvironmentVariable("AUDIT_REVERSE") ?? "0", CultureInfo.InvariantCulture);
            if (Environment.GetEnvironmentVariable("AUDIT_AB_THRESHOLD") is string threshold)
            {
                MeatMotion.Bulk.BulkExperiments.RunThreshold = int.Parse(threshold, CultureInfo.InvariantCulture);
                csv.Append("#threshold,").Append(threshold).Append('\n');
            }
            csv.Append("#mix,seed=").Append(MixSeeded.InputSeed).Append(",types=")
                .Append(Environment.GetEnvironmentVariable("AUDIT_MIX_TYPES") ?? "default")
                .Append(",repeats=").Append(repeats).Append(",reverse=").Append(reverse).Append('\n');
            var reference = new LitLib();
            Lib[] sides = { reference, candidate };
            foreach (var side in sides) side.Init(Math.Max(64000, counts.Max()));
            foreach (int n in counts)
            {
                MixSeeded w = row switch
                {
                    "mix50k-run" => new MixSeeded(),
                    "mix50k-recreate" => new MixSeeded { Recreate = true },
                    "mix50k-run-t1" => new MixSeeded { Types = 1 },
                    "mix50k-run-t3" => new MixSeeded { Types = 3 },
                    "mix-states-2" => new StateMix { States = 2 },
                    "mix-states-3" => new StateMix { States = 3 },
                    _ => throw new ArgumentException("Unknown pair workload " + row)
                };
                w.N = n;
                w.Name = row;
                w.Prepare();
                var data = new[] { new double[measureFrames], new double[measureFrames] };
                using var check = new MemoryStream(checked(72 * n));
                using var writer = new BinaryWriter(check);
                var expected = new byte[checked(72 * n)];
                var begin = Stopwatch.GetTimestamp();
                for (int rep = -2; rep < repeats; rep++)
                {
                    for (int turn = 0; turn < 2; turn++)
                    {
                        int index = (turn ^ rep ^ reverse) & 1;
                        var lib = sides[index];
                        lib.Reset();
                        w.Restart();
                        w.CallTicks = 0;
                        w.Overlaps = 0;
                        long start = Stopwatch.GetTimestamp();
                        w.Create(lib);
                        long created = Stopwatch.GetTimestamp();
                        w.Frame(lib, 0);
                        long first = w.CallTicks;
                        for (int f = 1; f < warmFrames; f++) w.Frame(lib, f);
                        double[] ticks = data[index];
                        long before = w.CallTicks;
                        for (int f = 0; f < measureFrames; f++)
                        {
                            long last = w.CallTicks;
                            w.Frame(lib, warmFrames + f);
                            ticks[f] = Us(w.CallTicks - last);
                        }
                        if (w.Overlaps != 0) throw new InvalidOperationException("Recreated an active slot.");
                        check.Position = 0;
                        w.Dump(writer);
                        writer.Flush();
                        if (check.Position != expected.Length) throw new InvalidOperationException("Truncated output");
                        byte[] values = check.GetBuffer();
                        if (turn == 0) Buffer.BlockCopy(values, 0, expected, 0, expected.Length);
                        else if (!expected.AsSpan().SequenceEqual(values.AsSpan(0, expected.Length)))
                            throw new InvalidOperationException($"Output differed at {row}/{n}/{rep}.");
                        double sum = w.Check();
                        if (double.IsNaN(sum) || double.IsInfinity(sum) || sum == 0)
                            throw new InvalidOperationException($"Invalid output at {row}/{n}/{rep}.");
                        if (rep < 0) continue;
                        Array.Sort(ticks);
                        libName = lib.Name;
                        Row(row, n, "frame_" + rep, MedianOf(ticks));
                        // For a handful of motions the median can be only one clock tick.
                        Row(row, n, "mean_" + rep, Us(w.CallTicks - before) / measureFrames);
                        Row(row, n, "p95_" + rep, ticks[(int)Math.Ceiling(measureFrames * 0.95) - 1]);
                        Row(row, n, "create_" + rep, Us(created - start));
                        Row(row, n, "first_" + rep, Us(created - start + first));
                        Row(row, n, "value_" + rep, sum);
                    }
                    if (rep == -1)
                        while (Us(Stopwatch.GetTimestamp() - begin) < warm * 1e6) yield return null;
                    yield return null;
                }
                foreach (var side in sides) side.Reset();
                w.Cleanup();
            }
        }
    }
}
