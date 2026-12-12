using System;
using System.Collections;
using System.Globalization;
using System.Linq;

namespace Audit
{
    public sealed partial class AuditProbe
    {
        // A separate run with no performance measurements. Check the effects of
        // individual calls too, not only the values left at the end of a run.
        IEnumerator RunAgreement(Lib candidate)
        {
            if (Lib.Loop || !(candidate is ForkLib) || MixSeeded.DrawTypes != null)
                throw new InvalidOperationException("Use manual fork with the standard type sets.");

            var reference = new LitLib();
            string[] names = Environment.GetEnvironmentVariable("AUDIT_ROWS").Split(',');
            int[] counts = Environment.GetEnvironmentVariable("AUDIT_COUNTS").Split(',')
                .Select(t => int.Parse(t, CultureInfo.InvariantCulture)).ToArray();
            if (counts.Length != names.Length || counts.Any(c => c < 1) || measureFrames < 1)
                throw new ArgumentException("Expected a positive count for each workload, and a positive frame count.");
            reference.Init(counts.Max());
            candidate.Init(counts.Max());
            for (int i = 0; i < names.Length; i++)
            {
                reference.Reset();
                candidate.Reset();
                var left = CreatePairWork(names[i], counts[i]);
                var right = CreatePairWork(names[i], counts[i]);
                if (left.Recreate)
                {
                    left.PrepareReplacementTypes(reference);
                    right.PrepareReplacementTypes(candidate);
                }
                left.Create(reference);
                right.Create(candidate);
                int active = CheckFrame(reference, left, candidate, right, -1);
                if (active != counts[i]) throw new InvalidOperationException("Inactive motion at creation.");
                int changes = 0;
                for (int frame = 0; frame < measureFrames; ++frame)
                {
                    if (!left.Recreate && frame % 37 == 5)
                    {
                        int op = (frame / 37) % 5;
                        for (int slot = (frame / 185) % 17; slot < counts[i]; slot += 17)
                        {
                            if (!reference.Active(slot)) continue;
                            Change(reference, slot, op);
                            Change(candidate, slot, op);
                            changes++;
                        }
                        CheckFrame(reference, left, candidate, right, frame);
                    }
                    left.Frame(reference, frame);
                    right.Frame(candidate, frame);
                    active = CheckFrame(reference, left, candidate, right, frame);
                    if (frame % 128 == 127) yield return null;
                }
                csv.Append("#agreement,").Append(names[i]).Append(',').Append(counts[i])
                    .Append(',').Append(MixSeeded.InputSeed).Append(',').Append(measureFrames)
                    .Append(',').Append(changes).Append(',').Append(active).Append('\n');
                reference.Reset();
                candidate.Reset();
                left.Cleanup();
                right.Cleanup();
            }
            CheckLateRegistration();
        }

        static void Change(Lib lib, int slot, int op)
        {
            switch (op)
            {
                case 0: lib.Speed(slot, 0f); break;
                case 1: lib.Speed(slot, 1.75f); break;
                case 2: lib.Seek(slot, 0.125 + slot % 15); break;
                case 3: lib.Seek(slot, (slot % 3) * 0.25); break;
                case 4: lib.Cancel(slot); break;
            }
        }

        static int CheckFrame(Lib a, MixSeeded left, Lib b, MixSeeded right, int frame)
        {
            if (left.Overlaps != 0 || right.Overlaps != 0)
                throw new InvalidOperationException($"Overlapping replacements at {left.Name}/{left.N}/{frame}");

            int active = 0;
            for (int i = 0; i < left.N; ++i)
            {
                bool expected = a.Active(i);
                if (expected != b.Active(i))
                    throw new InvalidOperationException($"Active mismatch at {left.Name}/{left.N}/{frame}/{i}");
                if (expected) ++active;
                if (!Equal(left.M[i], right.M[i]))
                    throw new InvalidOperationException($"Value mismatch at {left.Name}/{left.N}/{frame}/{i}");
            }
            return active;
        }

        static bool Equal(MixTarget x, MixTarget y)
        {
            return Same(x.F, y.F)
                && Same(x.V2.x, y.V2.x) && Same(x.V2.y, y.V2.y)
                && Same(x.V3.x, y.V3.x) && Same(x.V3.y, y.V3.y) && Same(x.V3.z, y.V3.z)
                && Same(x.V4.x, y.V4.x) && Same(x.V4.y, y.V4.y) && Same(x.V4.z, y.V4.z) && Same(x.V4.w, y.V4.w)
                && Same(x.C.r, y.C.r) && Same(x.C.g, y.C.g) && Same(x.C.b, y.C.b) && Same(x.C.a, y.C.a)
                && Same(x.Q.x, y.Q.x) && Same(x.Q.y, y.Q.y) && Same(x.Q.z, y.Q.z) && Same(x.Q.w, y.Q.w);
        }

        static bool Same(float x, float y) => !float.IsNaN(x) && !float.IsInfinity(x)
            && BitConverter.SingleToInt32Bits(x) == BitConverter.SingleToInt32Bits(y);
    }
}
