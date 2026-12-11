using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace MeatMotion.Bulk.Tests.Runtime
{
    // BulkExperiments.OverlappedApply must give what the ordinary update gives. The setter order within a frame is
    // not part of the contract (compaction already permutes it), so each frame's calls are compared as a sorted list.
    // Everything a setter or callback does here depends only on its own motion, its frame, or a second dispatcher
    // that is not updated, so the result does not depend on that order.
    public class OverlappedApplyTests
    {
        bool savedOverlap;
        int savedChunk;
        Action<Exception> savedHandler;

        [SetUp]
        public void SetUp()
        {
            savedOverlap = BulkExperiments.OverlappedApply;
            savedChunk = BulkExperiments.OverlapChunkSize;
            savedHandler = MotionDispatcher.GetUnhandledExceptionHandler();
        }

        [TearDown]
        public void TearDown()
        {
            BulkExperiments.OverlappedApply = savedOverlap;
            BulkExperiments.OverlapChunkSize = savedChunk;
            MotionDispatcher.RegisterUnhandledExceptionHandler(savedHandler);
        }

        sealed class Log
        {
            readonly List<string> frame = new();
            public readonly StringBuilder All = new();
            public void Add(string s) => frame.Add(s);

            public void EndFrame(int f)
            {
                frame.Sort(StringComparer.Ordinal);
                All.Append("frame ").Append(f).Append(' ').Append(frame.Count).Append('\n');
                foreach (var s in frame) All.Append(s).Append('\n');
                frame.Clear();
            }
        }

        static int Bits(float v) => BitConverter.SingleToInt32Bits(v);

        static string Run(bool overlap, int chunk, bool reentrant, out int overlappedFrames)
        {
            BulkExperiments.OverlappedApply = overlap;
            BulkExperiments.OverlapChunkSize = chunk;
            var main = new ManualMotionDispatcher();
            var side = new ManualMotionDispatcher();
            var log = new Log();
            int exceptions = 0;
            MotionDispatcher.RegisterUnhandledExceptionHandler(_ => exceptions++);
            var sideHandles = new MotionHandle[64];
            for (int i = 0; i < sideHandles.Length; i++)
                sideHandles[i] = LMotion.Create(0f, 1f, 100f).WithScheduler(side.Scheduler).Bind(static _ => { });

            const int Floats = 3000, Vectors = 600, Colors = 600;
            var handles = new MotionHandle[Floats + Vectors + Colors];
            int frame = 0;
            bool poking = false;

            // What a setter does besides logging, from its motion and frame only. Not again from a setter it runs
            // (Complete and SetTime call the motion's own setter).
            void Poke(int k)
            {
                // Bind calls the setter once at creation (frame 0): only from updates.
                if (!reentrant || poking || frame == 0) return;
                poking = true;
                try { PokeOnce(k); }
                finally { poking = false; }
            }

            void PokeOnce(int k)
            {
                switch ((k * 31 + frame * 7) % 53)
                {
                    case 0: sideHandles[k % 64].IsActive(); break;
                    case 1: sideHandles[(k + frame) % 64].TryCancel(); break;
                    case 2:
                        int f0 = frame;
                        LMotion.Create(0f, 1f, 0.3f).WithScheduler(main.Scheduler).Bind(v => log.Add($"N {k} {f0} {Bits(v)}"));
                        break;
                    case 3: handles[k].TryCancel(); break;
                    case 4: handles[k].TryComplete(); break;
                    case 5: throw new InvalidOperationException("setter " + k);
                    case 6: if (handles[k].IsActive()) handles[k].Time = Math.Max(0, handles[k].Time - 0.05); break;
                }
            }

            for (int i = 0; i < Floats; i++)
            {
                int k = i;
                var b = LMotion.Create(0f, 100f, 0.2f + (k % 7) * 0.05f).WithScheduler(main.Scheduler)
                    .WithLoops(k % 3 == 0 ? -1 : 2, k % 2 == 0 ? LoopType.Yoyo : LoopType.Restart)
                    .WithOnLoopComplete(n => log.Add($"L {k} {n}"))
                    .WithOnComplete(() =>
                    {
                        log.Add($"C {k}");
                        if (reentrant && k % 5 == 0)
                            LMotion.Create(1f, 2f, 0.2f).WithScheduler(main.Scheduler).Bind(v => log.Add($"R {k} {Bits(v)}"));
                    });
                if (k % 11 == 0) b = b.WithDelay(0.1f);
                if (k % 4 == 0) b = b.WithCancelOnError();
                handles[k] = b.Bind(v => { log.Add($"F {k} {Bits(v)}"); Poke(k); });
            }
            for (int i = 0; i < Vectors; i++)
            {
                int k = Floats + i;
                handles[k] = LMotion.Create(Vector3.zero, new Vector3(1, 2, 3), 0.25f + (i % 5) * 0.05f).WithScheduler(main.Scheduler)
                    .WithLoops(i % 2 == 0 ? -1 : 1, LoopType.Yoyo)
                    .WithOnComplete(() => log.Add($"C {k}"))
                    .Bind(v => { log.Add($"V {k} {Bits(v.x)} {Bits(v.y)} {Bits(v.z)}"); Poke(k); });
            }
            for (int i = 0; i < Colors; i++)
            {
                int k = Floats + Vectors + i;
                handles[k] = LMotion.Create(Color.black, Color.white, 0.3f + (i % 3) * 0.1f).WithScheduler(main.Scheduler)
                    .WithLoops(i % 2 == 0 ? 3 : -1, LoopType.Restart)
                    .WithOnLoopComplete(n => log.Add($"L {k} {n}"))
                    .Bind(v => { log.Add($"K {k} {Bits(v.r)} {Bits(v.a)}"); Poke(k); });
            }

            int before = MotionOverlap.Frames;
            for (frame = 1; frame <= 40; frame++)
            {
                main.Update(1 / 30.0);
                log.EndFrame(frame);
            }
            overlappedFrames = MotionOverlap.Frames - before;
            log.All.Append("exceptions ").Append(exceptions).Append('\n');
            foreach (var h in sideHandles) log.All.Append(h.IsActive() ? '1' : '0');
            main.Reset();
            side.Reset();
            return log.All.ToString();
        }

        static void AssertSame(string expected, string actual)
        {
            if (expected == actual) return;
            // The first frame that differs, and the lines only one run has.
            var e = expected.Split("frame ");
            var a = actual.Split("frame ");
            for (int f = 0; f < Math.Min(e.Length, a.Length); f++)
            {
                if (e[f] == a[f]) continue;
                var only = new List<string>();
                var el = new List<string>(e[f].Split('\n'));
                var al = new List<string>(a[f].Split('\n'));
                foreach (var l in el) if (!al.Remove(l)) only.Add("ordinary only:   " + l);
                foreach (var l in al) only.Add("overlapped only: " + l);
                Assert.Fail("frame {0} differs:\n{1}", e[f].Split(' ')[0], string.Join("\n", only.GetRange(0, Math.Min(40, only.Count))));
            }
            Assert.Fail("the runs differ in length: {0} and {1} frames", e.Length, a.Length);
        }

        [TestCase(16)]
        [TestCase(256)]
        [TestCase(100000)]
        public void Plain_GivesTheOrdinaryResult(int chunk)
        {
            var expected = Run(false, chunk, false, out int none);
            var actual = Run(true, chunk, false, out int overlapped);
            Assert.That(none, Is.Zero);
            Assert.That(overlapped, Is.EqualTo(40));
            AssertSame(expected, actual);
        }

        [TestCase(16)]
        [TestCase(256)]
        public void Reentrant_GivesTheOrdinaryResult(int chunk)
        {
            var expected = Run(false, chunk, true, out _);
            var actual = Run(true, chunk, true, out int overlapped);
            Assert.That(overlapped, Is.EqualTo(40));
            Assert.That(expected, Does.Contain("\nN "), "a setter created a motion");
            Assert.That(expected, Does.Contain("\nR "), "a completion created a motion");
            AssertSame(expected, actual);
        }

        [Test]
        public void NestedUpdateFromASetter_SupersedesTheOuterOne()
        {
            foreach (bool overlap in new[] { false, true })
            {
                BulkExperiments.OverlappedApply = overlap;
                BulkExperiments.OverlapChunkSize = 16;
                var main = new ManualMotionDispatcher();
                var values = new float[2000];
                bool nested = false, armed = false;
                for (int i = 0; i < values.Length; i++)
                {
                    int k = i;
                    LMotion.Create(0f, 1f, 1f).WithScheduler(main.Scheduler).Bind(v =>
                    {
                        values[k] = v;
                        if (k == 700 && armed && !nested) { nested = true; main.Update(0.25); }
                    });
                }
                armed = true;
                main.Update(0.25);
                Assert.That(nested, Is.True);
                Assert.That(values[700], Is.EqualTo(0.5f), "overlap {0}", overlap);
                main.Update(0.5);
                for (int i = 0; i < values.Length; i++) Assert.That(values[i], Is.EqualTo(1f), "overlap {0}, motion {1}", overlap, i);
                main.Reset();
            }
        }

        [Test]
        public void ResetFromACallback_StopsTheUpdate()
        {
            BulkExperiments.OverlappedApply = true;
            BulkExperiments.OverlapChunkSize = 16;
            var main = new ManualMotionDispatcher();
            int calls = 0;
            bool armed = false;
            for (int i = 0; i < 2000; i++)
            {
                int k = i;
                LMotion.Create(0f, 1f, 1f).WithScheduler(main.Scheduler).Bind(_ => { if (!armed) return; calls++; if (k == 0) main.Reset(); });
            }
            armed = true;
            main.Update(0.25);
            Assert.That(calls, Is.EqualTo(1));
            main.Update(0.25);
            Assert.That(calls, Is.EqualTo(1));
            main.Reset();
        }
    }
}
