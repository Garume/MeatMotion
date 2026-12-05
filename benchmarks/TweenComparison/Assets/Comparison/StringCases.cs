using System;
using MeatMotion;
using NUnit.Framework;
using Unity.Collections;
using Unity.PerformanceTesting;

namespace TweenPerformance
{
    public enum ManualLibrary { MeatMotion, LitMotion, MyMotion }

    internal static class ManualTiming
    {
        internal static double Measure(ManualLibrary library, ManualMotionDispatcher ours, LitMotion.ManualMotionDispatcher lit,
            MyMotion.ManualMotionDispatcher my, double step, string name)
        {
            Action<double> update = library switch
            {
                ManualLibrary.MeatMotion => ours.Update,
                ManualLibrary.LitMotion => lit.Update,
                _ => my.Update
            };
            Unity.PerformanceTesting.Measure.Method(() => update(step)).SampleGroup(new SampleGroup(name, SampleUnit.Millisecond))
                .WarmupCount(16).MeasurementCount(25).IterationsPerMeasurement(8).Run();
            return library switch
            {
                ManualLibrary.MeatMotion => ours.Time,
                ManualLibrary.LitMotion => lit.Time,
                _ => my.Time
            };
        }
    }

    public class StringCases
    {
        [Test]
        public void AllFiveFactoriesUseFixedStringAdapters()
        {
            using var world = new MotionWorld();
            FixedString32Bytes text32 = default;
            MMotion.String.Create32Bytes("あ", "い", 1).WithScheduler(world).Bind(v => text32 = v);
            FixedString64Bytes text64 = default;
            MMotion.String.Create64Bytes("あ", "い", 1).WithScheduler(world).Bind(v => text64 = v);
            FixedString128Bytes text128 = default;
            MMotion.String.Create128Bytes("あ", "い", 1).WithScheduler(world).Bind(v => text128 = v);
            FixedString512Bytes text512 = default;
            MMotion.String.Create512Bytes("あ", "い", 1).WithScheduler(world).Bind(v => text512 = v);
            FixedString4096Bytes text4096 = default;
            MMotion.String.Create4096Bytes("あ", "い", 1).WithScheduler(world).Bind(v => text4096 = v);
            world.Tick(1);
            Assert.AreEqual("い", text32.ToString());
            Assert.AreEqual("い", text64.ToString());
            Assert.AreEqual("い", text128.ToString());
            Assert.AreEqual("い", text512.ToString());
            Assert.AreEqual("い", text4096.ToString());
        }

        [TestCase(false), TestCase(true)]
        public void RuneSlicesScrambleAndSeekingMatchReference(bool rich)
        {
            var input = new[] {
                ("", ""), ("", "a日🍋"), ("長い🧪本文", "短"), ("x", ""), ("e\u0301x", "🧪yz"),
                ("<b>東<i>京</i></b>始", "<color=red>🍋月</color>"),
                ("a</b>終", "<i>未完"), ("xx<<b>z</b>", "99<q</x>"),
                ("<b>aaaaabbbbb</b>", "<i>あああ🍋🍋</i>")
            };
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            try
            {
                foreach (var pair in input)
                foreach (ScrambleMode mode in Enum.GetValues(typeof(ScrambleMode)))
                {
                    var alphabet = new FixedString64Bytes("日🍋a");
                    var builder = MMotion.String.Create32Bytes(pair.Item1, pair.Item2, 1)
                        .WithScheduler(ours.Scheduler).WithRichText(rich).WithRandomSeed(12);
                    if (mode == ScrambleMode.Custom) builder.WithScrambleChars(alphabet);
                    else builder.WithScrambleChars(mode);
                    FixedString32Bytes actual = default, expected = default;
                    var a = builder.Bind(v => actual = v);
                    var b = LitMotion.LMotion.String.Create32Bytes(pair.Item1, pair.Item2, 1)
                        .WithScheduler(lit.Scheduler).WithOptions(new LitMotion.StringOptions { ScrambleMode = (LitMotion.ScrambleMode)mode,
                            RichTextEnabled = rich, RandomSeed = 12, CustomScrambleChars = alphabet }).Bind(v => expected = v);
                    Assert.AreEqual(expected, actual);
                    foreach (double stamp in new[] { 0d, .125, .5, .875, .25, .999, 1d })
                    {
                        a.Time = b.Time = stamp;
                        Assert.AreEqual(expected, actual, $"{pair} {rich} {mode} at {stamp}");
                    }
                    ours.Reset(); lit.Reset();
                }
            }
            finally { ours.Reset(); lit.Reset(); }
        }

        [Test]
        public void OvershootAndCapacityMatchForMultibyteStrings()
        {
            var a = new FixedString32Bytes("abcdefghijklmnopqrstuvwxyz012");
            var b = new FixedString32Bytes("🍋🍋🍋🍋🍋🍋🍋");
            var ours = new MeatMotion.Adapters.FixedString32BytesMotionAdapter();
            var other = new LitMotion.Adapters.FixedString32BytesMotionAdapter();
            foreach (bool rich in new[] { false, true })
            foreach (float progress in new[] { -.2f, 0f, .15f, .5f, 1f, 1.4f })
            {
                var settings = new StringOptions { RichTextEnabled = rich, ScrambleMode = ScrambleMode.Custom, CustomScrambleChars = "🍋a" };
                var reference = new LitMotion.StringOptions { RichTextEnabled = rich, ScrambleMode = LitMotion.ScrambleMode.Custom, CustomScrambleChars = "🍋a" };
                var ctx = new MotionEvaluationContext { Time = 1.23, Progress = progress };
                var lit = new LitMotion.MotionEvaluationContext { Time = ctx.Time, Progress = ctx.Progress };
                Assert.AreEqual(other.Evaluate(ref a, ref b, ref reference, in lit), ours.Evaluate(ref a, ref b, ref settings, in ctx));
            }
        }

        sealed class Target { internal FixedString64Bytes Value; }
        sealed class LongLabel
        {
            internal FixedString128Bytes From, To, Value;
        }

        [Test, Performance]
        public void ChangingText512([Values(false, true)] bool rich, [Values(false, true)] bool japanese, [Values] ManualLibrary library)
        {
            const int framesPerLoop = 32;
            using var my = new MyMotion.ManualMotionDispatcher();
            var labels = new LongLabel[512];
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            string source = (japanese ? new string('海', 34) : new string('a', 72)) + "出発🍋";
            string destination = "到着🍋" + (japanese ? new string('空', 34) : new string('z', 72));
            try
            {
                for (int i = 0; i < labels.Length; i++)
                {
                    var label = labels[i] = new LongLabel
                    {
                        From = rich ? $"<b>{source}{i}</b>" : source + i,
                        To = rich ? $"<i>{destination}{i}</i>" : destination + i
                    };
                    if (library == ManualLibrary.MyMotion) MyMotion.MMotion.String.Create128Bytes(label.From, label.To, 1)
                        .WithScheduler(my.Scheduler).WithLoops(-1).WithOptions(new MyMotion.StringOptions { RichTextEnabled = rich })
                        .Bind(label, (v, t) => t.Value = v);
                    else if (library == ManualLibrary.LitMotion) LitMotion.LMotion.String.Create128Bytes(label.From, label.To, 1)
                        .WithScheduler(lit.Scheduler).WithLoops(-1).WithOptions(new LitMotion.StringOptions { RichTextEnabled = rich })
                        .Bind(label, (v, t) => t.Value = v);
                    else MMotion.String.Create128Bytes(label.From, label.To, 1)
                        .WithScheduler(ours.Scheduler).WithLoops(-1).WithRichText(rich).Bind(label, (v, t) => t.Value = v);
                }
                double time = ManualTiming.Measure(library, ours, lit, my, 1d / framesPerLoop, "Changing text");
                var ctx = new LitMotion.MotionEvaluationContext { Time = time, Progress = (float)(time % 1) };
                var opt = new LitMotion.StringOptions { RichTextEnabled = rich };
                foreach (var label in labels)
                {
                    var expected = default(LitMotion.Adapters.FixedString128BytesMotionAdapter).Evaluate(ref label.From, ref label.To, ref opt, in ctx);
                    Assert.AreEqual(expected, label.Value);
                }
            }
            finally { ours.Reset(); lit.Reset(); }
        }

        [Test]
        public void PackedOutputMatchesEverySampleAcrossDurationChangesAndSlotReuse()
        {
            using var world = new MotionWorld(520);
            var handles = new MotionHandle[520];
            var targets = new Target[520];
            for (int i = 0; i < targets.Length; i++)
            {
                targets[i] = new Target();
                handles[i] = Add(i);
            }
            for (int frame = 0; frame < 35; frame++)
            {
                if (frame == 12)
                {
                    handles[15].Cancel();
                    handles[15] = Add(15);
                }
                world.Tick(.125);
                for (int i = 0; i < targets.Length; i++)
                {
                    FixedString64Bytes a = Start(i), b = End(i);
                    double elapsed = handles[i].Time;
                    float t = (float)(elapsed / (12 + i % 3));
                    var ctx = new LitMotion.MotionEvaluationContext { Time = elapsed, Progress = (i % 2 == 0 ? t : t * t) };
                    var opt = new LitMotion.StringOptions { RandomSeed = (uint)i, RichTextEnabled = i % 3 == 0,
                        ScrambleMode = i % 4 == 0 ? LitMotion.ScrambleMode.Custom : LitMotion.ScrambleMode.None, CustomScrambleChars = "あxy" };
                    var value = default(LitMotion.Adapters.FixedString64BytesMotionAdapter).Evaluate(ref a, ref b, ref opt, in ctx);
                    Assert.AreEqual(value, targets[i].Value, $"frame {frame}, target {i}");
                }
            }
            MotionHandle Add(int i)
            {
                var builder = MMotion.String.Create64Bytes(Start(i), End(i), 12 + i % 3)
                    .WithScheduler(world).WithRandomSeed((uint)i).WithRichText(i % 3 == 0).WithEase(i % 2 == 0 ? Ease.Linear : Ease.InQuad);
                if (i % 4 == 0) builder.WithScrambleChars((FixedString64Bytes)"あxy");
                return builder.Bind(targets[i], (v, t) => t.Value = v);
            }

            static FixedString64Bytes Start(int i) => (i % 5) switch
            {
                0 => $"水<b>月<i>{i}🍋</i>火</b>空",
                1 => $"<color=red>開始{i}🍋山川森</color>",
                2 => $"<i>開始{i}未完",
                3 => "12345678901234567890123456789012345678901234567890",
                _ => $"開始{i}🍋"
            };
            static FixedString64Bytes End(int i) => (i % 5) switch
            {
                0 => $"<b>終</b><i>{i}</i>🍋",
                1 => $"<color=blue>末尾{i}🍋太陽</color>",
                2 => $"a</b>{i}",
                3 => "🍋🍋🍋🍋🍋🍋🍋🍋🍋🍋",
                _ => $"<b>終{i}</b>"
            };
        }

        [Test, Performance]
        public void Update1024([Values(0, 1, 2)] int mode, [Values] ManualLibrary library)
        {
            using var my = new MyMotion.ManualMotionDispatcher();
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            var targets = new Target[1024];
            FixedString64Bytes end = mode == 2 ? "<i>時刻🍋表示</i>" : "時刻🍋表示";
            try
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    FixedString64Bytes start = mode == 2 ? $"<b>番号{i}</b>" : $"番号{i}";
                    var target = targets[i] = new Target();
                    if (library == ManualLibrary.MyMotion)
                        MyMotion.MMotion.String.Create64Bytes(start, end, 4).WithScheduler(my.Scheduler)
                            .WithOptions(new MyMotion.StringOptions { RandomSeed = (uint)i, RichTextEnabled = mode == 2,
                                ScrambleMode = mode == 1 ? MyMotion.ScrambleMode.All : MyMotion.ScrambleMode.None })
                            .Bind(target, (v, t) => t.Value = v);
                    else if (library == ManualLibrary.LitMotion)
                        LitMotion.LMotion.String.Create64Bytes(start, end, 4).WithScheduler(lit.Scheduler)
                            .WithOptions(new LitMotion.StringOptions { RandomSeed = (uint)i, RichTextEnabled = mode == 2,
                                ScrambleMode = mode == 1 ? LitMotion.ScrambleMode.All : LitMotion.ScrambleMode.None })
                            .Bind(target, (v, t) => t.Value = v);
                    else MMotion.String.Create64Bytes(start, end, 4).WithScheduler(ours.Scheduler)
                        .WithRichText(mode == 2).WithRandomSeed((uint)i).WithScrambleChars(mode == 1 ? ScrambleMode.All : ScrambleMode.None)
                        .Bind(target, (v, t) => t.Value = v);
                }
                double time = ManualTiming.Measure(library, ours, lit, my, 1d / 128, "String update");
                Assert.That(time, Is.GreaterThan(0).And.LessThan(4));
                var ctx = new LitMotion.MotionEvaluationContext { Time = time, Progress = (float)(time / 4) };
                for (int i = 0; i < targets.Length; i++)
                {
                    FixedString64Bytes start = mode == 2 ? $"<b>番号{i}</b>" : $"番号{i}";
                    var options = new LitMotion.StringOptions { RichTextEnabled = mode == 2, RandomSeed = (uint)i,
                        ScrambleMode = mode == 1 ? LitMotion.ScrambleMode.All : LitMotion.ScrambleMode.None };
                    var expected = default(LitMotion.Adapters.FixedString64BytesMotionAdapter).Evaluate(ref start, ref end, ref options, in ctx);
                    Assert.AreEqual(expected, targets[i].Value);
                }
            }
            finally { ours.Reset(); lit.Reset(); }
        }
    }
}
