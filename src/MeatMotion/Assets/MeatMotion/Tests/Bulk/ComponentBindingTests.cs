using System;
using MeatMotion.Bulk.Extensions;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeatMotion.Bulk.Tests.Runtime
{
    public class ComponentBindingTests
    {
        [Test]
        public void TransformAndRectTransformUseTheConfiguredScheduler()
        {
            var dispatcher = new ManualMotionDispatcher();
            var go = new GameObject("World");
            var panel = new GameObject("Panel", typeof(RectTransform));
            try
            {
                var rect = (RectTransform)panel.transform;
                LMotion.Create(Vector3.one, Vector3.one * 3, 1f)
                    .WithScheduler(dispatcher.Scheduler).BindToPosition(go.transform);
                LMotion.Create(Vector3.zero, Vector3.one * 4, 1f)
                    .WithScheduler(dispatcher.Scheduler).BindToLocalScale(go.transform);
                var move = LMotion.Create(Vector2.one, Vector2.one * 5, 1f)
                    .WithScheduler(dispatcher.Scheduler).BindToAnchoredPosition(rect);
                Assert.That(go.transform.position, Is.EqualTo(Vector3.one));
                Assert.That(go.transform.localScale, Is.EqualTo(Vector3.zero));
                Assert.That(rect.anchoredPosition, Is.EqualTo(Vector2.one));

                dispatcher.Update(0.5);
                Assert.That(go.transform.position, Is.EqualTo(Vector3.one * 2));
                Assert.That(go.transform.localScale, Is.EqualTo(Vector3.one * 2));
                Assert.That(rect.anchoredPosition, Is.EqualTo(Vector2.one * 3));

                move.Cancel();
                dispatcher.Update(0.5);
                Assert.That(go.transform.position, Is.EqualTo(Vector3.one * 3));
                Assert.That(go.transform.localScale, Is.EqualTo(Vector3.one * 4));
                Assert.That(rect.anchoredPosition, Is.EqualTo(Vector2.one * 3));
            }
            finally
            {
                dispatcher.Reset();
                Object.DestroyImmediate(panel);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void NullComponentsAreRejectedBeforeScheduling()
        {
            var builder = LMotion.Create(Vector3.zero, Vector3.one, 1f);
            Assert.Throws<ArgumentNullException>(() => builder.BindToPosition(null));
            Assert.Throws<ArgumentNullException>(() => builder.BindToLocalScale(null));
            Assert.Throws<ArgumentNullException>(() => LMotion.Create(Vector2.zero, Vector2.one, 1f).BindToAnchoredPosition(null));
        }
    }
}
