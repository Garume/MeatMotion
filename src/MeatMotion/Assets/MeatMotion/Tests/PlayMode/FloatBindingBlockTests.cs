using System;
using MeatMotion;
using NUnit.Framework;
using UnityEngine;

namespace MeatMotion.Tests.PlayMode
{
    public sealed class FloatBindingBlockTests
    {
        sealed class Target
        {
            internal int Calls;
            internal float Value;
            internal Action OnWrite;
        }

        static void Write(float value, Target target)
        {
            target.Value = value;
            target.Calls++;
            target.OnWrite?.Invoke();
        }

        [Test]
        public void SeekCancelAndGrowFromInsideSharedClock()
        {
            const int count = 512;
            using var world = new MotionWorld(count);
            var states = new Target[count];
            var handles = new MotionHandle[count];
            Action<float, Target> setter = Write;
            for (int i = 0; i < count; i++)
            {
                states[i] = new Target();
                handles[i] = MMotion.Create((float)i, i + 4, 4).WithScheduler(world).Bind(states[i], setter);
            }

            world.Tick(0.25);
            world.Tick(0.25);
            double observed = -1;
            states[3].OnWrite = () =>
            {
                observed = handles[100].Time;
                handles[100].Time = 1.25;
                handles[101].Cancel();
                world.EnsureCapacity(count * 2);
                MMotion.Create(1000f, 0, 1).WithScheduler(world).WithImmediateBind(false).Bind(states[101], setter);
            };
            world.Tick(0.25);

            Assert.AreEqual(0.5, observed);
            for (int i = 0; i < count; i++)
            {
                float t = i == 100 ? 1.5f : i == 101 ? 0.5f : 0.75f;
                Assert.AreEqual(i + t, states[i].Value);
                Assert.AreEqual(i == 100 ? 5 : i == 101 ? 3 : 4, states[i].Calls);
            }
        }

        [Test]
        public void CancelAndSeekWhileUpdatingSparsePage()
        {
            const int count = 600;
            using var world = new MotionWorld(count);
            var states = new Target[count];
            var handles = new MotionHandle[count];
            for (int i = 0; i < count; i++)
            {
                states[i] = new Target();
                handles[i] = MMotion.Create(0f, 8, 8).WithScheduler(world).Bind(states[i], Write);
            }

            world.Tick(.25);
            world.Tick(.25);
            handles[0].Cancel();
            handles[255].Cancel();
            handles[256].Cancel();
            var newborn = new Target();
            states[1].OnWrite = () =>
            {
                Assert.AreEqual(.5, handles[8].Time);
                handles[8].Cancel();
                handles[300].Time = 2;
                world.EnsureCapacity(count * 2);
                MMotion.Create(0f, 8, 8).WithScheduler(world).WithImmediateBind(false).Bind(newborn, Write);
            };
            world.Tick(.25);
            states[1].OnWrite = null;
            Assert.Zero(newborn.Calls);
            world.Tick(.25);
            Assert.AreEqual(.25f, newborn.Value);
            for (int i = 0; i < count; i++)
            {
                bool canceled = i == 0 || i == 8 || i == 255 || i == 256;
                Assert.AreEqual(canceled ? .5f : i == 300 ? 2.5f : 1f, states[i].Value, $"value at {i}");
                Assert.AreEqual(canceled ? 3 : i == 300 ? 6 : 5, states[i].Calls, $"calls at {i}");
            }
        }

        [Test]
        public void AppendWhileUpdatingBeforePartiallyFilledPage()
        {
            using var world = new MotionWorld(512);
            var states = new Target[401];
            for (int i = 0; i < 400; i++)
            {
                states[i] = new Target();
                MMotion.Create(0f, 8, 8).WithScheduler(world).Bind(states[i], Write);
            }
            states[400] = new Target();
            world.Tick(.25);
            states[1].OnWrite = () => MMotion.Create(0f, 8, 8).WithScheduler(world)
                .WithImmediateBind(false).Bind(states[400], Write);
            world.Tick(.25);
            states[1].OnWrite = null;
            Assert.Zero(states[400].Calls);
            world.Tick(.25);
            for (int i = 0; i < 400; i++) Assert.AreEqual(.75f, states[i].Value);
            Assert.AreEqual(.25f, states[400].Value);
            Assert.AreEqual(1, states[400].Calls);
        }

        [Test]
        public void VariedClocksCrossEndpointsInRegistrationOrder()
        {
            using var world = new MotionWorld();
            var states = new Target[520];
            for (int i = 0; i < states.Length; i++)
            {
                states[i] = new Target();
                MMotion.Create((float)i, -i, 1 + i % 7).WithScheduler(world)
                    .WithEase(i % 2 == 0 ? Easing.Linear : Easing.OutQuad)
                    .Bind(states[i], (x, target) => Write(x, target));
            }

            for (int frame = 1; frame <= 16; frame++)
            {
                world.Tick(0.5);
                for (int i = 0; i < states.Length; i++)
                {
                    int duration = 1 + i % 7;
                    float t = Mathf.Min(1, frame * 0.5f / duration);
                    if (i % 2 == 1) t *= 2 - t;
                    Assert.That(states[i].Value, Is.EqualTo(Mathf.LerpUnclamped(i, -i, t)).Within(1e-4));
                    Assert.AreEqual(1 + Math.Min(frame, duration * 2), states[i].Calls);
                }
            }
        }
    }
}
