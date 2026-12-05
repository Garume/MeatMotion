using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.TestTools;

namespace MeatMotion.Tests.EditMode
{
    // With "Reload Domain" off, static state outlives Play Mode. Motions and clocks must not
    // reach the next session; schedulers and the exception handler are settings and stay.
    public class PlayModeTransitionTests
    {
        bool optionsEnabled;
        EnterPlayModeOptions options;
        float automatic, manual;

        [SetUp]
        public void SetUp()
        {
            optionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            options = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
            EditorSettings.enterPlayModeOptionsEnabled = optionsEnabled;
            EditorSettings.enterPlayModeOptions = options;
        }

        [UnityTest]
        public IEnumerator MotionsEndWithTheSessionThatCreatedThem()
        {
            yield return new EnterPlayMode(expectDomainReload: false);
            var first = MMotion.Create(0f, 1f, 1000f).Bind(value => automatic = value);
            var second = MMotion.Create(0f, 1f, 1000f).WithScheduler(ManualMotionDispatcher.Default.Scheduler)
                .Bind(value => manual = value);
            ManualMotionDispatcher.Default.Update(10);
            yield return null;
            yield return null;
            Assert.IsTrue(first.IsActive());
            Assert.IsTrue(second.IsActive());
            Assert.Greater(automatic, 0f);
            Assert.AreEqual(.01f, manual, 1e-6f);

            yield return new ExitPlayMode();
            Assert.IsFalse(first.IsActive());
            Assert.IsFalse(second.IsActive());
            Assert.AreEqual(0, ManualMotionDispatcher.Default.Time);

            yield return new EnterPlayMode(expectDomainReload: false);
            automatic = manual = -1;
            ManualMotionDispatcher.Default.Update(10);
            yield return null;
            yield return null;
            Assert.AreEqual(-1f, automatic);
            Assert.AreEqual(-1f, manual);
            Assert.AreEqual(10, ManualMotionDispatcher.Default.Time);
            Assert.AreEqual(1, CountRunners(PlayerLoop.GetCurrentPlayerLoop(), typeof(MotionLoopRunners.Update)));

            // The next session starts its own motions from time zero.
            var third = MMotion.Create(0f, 1f, 1000f).WithScheduler(ManualMotionDispatcher.Default.Scheduler)
                .Bind(value => manual = value);
            ManualMotionDispatcher.Default.Update(10);
            Assert.AreEqual(.01f, manual, 1e-6f);
            third.Cancel();
        }

        [UnityTest]
        public IEnumerator SettingsStayAcrossSessions()
        {
            var scheduler = MotionScheduler.DefaultScheduler;
            var handler = MotionDispatcher.GetUnhandledExceptionHandler();
            System.Action<System.Exception> custom = _ => { };
            try
            {
                MotionScheduler.DefaultScheduler = MotionScheduler.PreLateUpdate;
                MotionDispatcher.RegisterUnhandledExceptionHandler(custom);
                yield return new EnterPlayMode(expectDomainReload: false);
                Assert.AreSame(MotionScheduler.PreLateUpdate, MotionScheduler.DefaultScheduler);
                Assert.AreSame(custom, MotionDispatcher.GetUnhandledExceptionHandler());
                yield return new ExitPlayMode();
                Assert.AreSame(MotionScheduler.PreLateUpdate, MotionScheduler.DefaultScheduler);
                Assert.AreSame(custom, MotionDispatcher.GetUnhandledExceptionHandler());
            }
            finally
            {
                MotionScheduler.DefaultScheduler = scheduler;
                MotionDispatcher.RegisterUnhandledExceptionHandler(handler);
            }
        }

        static int CountRunners(PlayerLoopSystem system, System.Type marker)
        {
            int count = system.type == marker ? 1 : 0;
            if (system.subSystemList != null)
                foreach (var child in system.subSystemList) count += CountRunners(child, marker);
            return count;
        }
    }
}
