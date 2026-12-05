using System;
using UnityEngine;

namespace MeatMotion.Extensions
{
    public static class TransformMotionExtensions
    {
        static Transform Check(Transform transform) => transform ? transform : throw new ArgumentNullException(nameof(transform));

        public static MotionHandle BindToPosition<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WritePosition(value, target));

        public static MotionHandle BindToPositionX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WritePositionX(value, target));

        public static MotionHandle BindToPositionX(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WritePositionX(value, target));

        public static MotionHandle BindToPositionY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WritePositionY(value, target));

        public static MotionHandle BindToPositionY(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WritePositionY(value, target));

        public static MotionHandle BindToPositionZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WritePositionZ(value, target));

        public static MotionHandle BindToPositionZ(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WritePositionZ(value, target));

        public static MotionHandle BindToPositionXY<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WritePositionXY(value, target));

        public static MotionHandle BindToPositionXZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WritePositionXZ(value, target));

        public static MotionHandle BindToPositionYZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WritePositionYZ(value, target));

        public static MotionHandle BindToLocalPosition<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalPosition(value, target));

        public static MotionHandle BindToLocalPositionX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalPositionX(value, target));

        public static MotionHandle BindToLocalPositionX(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteLocalPositionX(value, target));

        public static MotionHandle BindToLocalPositionY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalPositionY(value, target));

        public static MotionHandle BindToLocalPositionY(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteLocalPositionY(value, target));

        public static MotionHandle BindToLocalPositionZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalPositionZ(value, target));

        public static MotionHandle BindToLocalPositionZ(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteLocalPositionZ(value, target));

        public static MotionHandle BindToLocalPositionXY<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalPositionXY(value, target));

        public static MotionHandle BindToLocalPositionXZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalPositionXZ(value, target));

        public static MotionHandle BindToLocalPositionYZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalPositionYZ(value, target));

        public static MotionHandle BindToEulerAngles<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteEulerAngles(value, target));

        public static MotionHandle BindToEulerAnglesX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteEulerAnglesX(value, target));

        public static MotionHandle BindToEulerAnglesX(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteEulerAnglesX(value, target));

        public static MotionHandle BindToEulerAnglesY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteEulerAnglesY(value, target));

        public static MotionHandle BindToEulerAnglesY(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteEulerAnglesY(value, target));

        public static MotionHandle BindToEulerAnglesZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteEulerAnglesZ(value, target));

        public static MotionHandle BindToEulerAnglesZ(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteEulerAnglesZ(value, target));

        public static MotionHandle BindToEulerAnglesXY<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteEulerAnglesXY(value, target));

        public static MotionHandle BindToEulerAnglesXZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteEulerAnglesXZ(value, target));

        public static MotionHandle BindToEulerAnglesYZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteEulerAnglesYZ(value, target));

        public static MotionHandle BindToLocalEulerAngles<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalEulerAngles(value, target));

        public static MotionHandle BindToLocalEulerAnglesX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalEulerAnglesX(value, target));

        public static MotionHandle BindToLocalEulerAnglesX(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteLocalEulerAnglesX(value, target));

        public static MotionHandle BindToLocalEulerAnglesY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalEulerAnglesY(value, target));

        public static MotionHandle BindToLocalEulerAnglesY(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteLocalEulerAnglesY(value, target));

        public static MotionHandle BindToLocalEulerAnglesZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalEulerAnglesZ(value, target));

        public static MotionHandle BindToLocalEulerAnglesZ(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteLocalEulerAnglesZ(value, target));

        public static MotionHandle BindToLocalEulerAnglesXY<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalEulerAnglesXY(value, target));

        public static MotionHandle BindToLocalEulerAnglesXZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalEulerAnglesXZ(value, target));

        public static MotionHandle BindToLocalEulerAnglesYZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalEulerAnglesYZ(value, target));

        public static MotionHandle BindToLocalScale<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScale(value, target));

        public static MotionHandle BindToLocalScaleX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScaleX(value, target));

        public static MotionHandle BindToLocalScaleX(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScaleX(value, target));

        public static MotionHandle BindToLocalScaleY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScaleY(value, target));

        public static MotionHandle BindToLocalScaleY(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScaleY(value, target));

        public static MotionHandle BindToLocalScaleZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScaleZ(value, target));

        public static MotionHandle BindToLocalScaleZ(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScaleZ(value, target));

        public static MotionHandle BindToLocalScaleXY<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScaleXY(value, target));

        public static MotionHandle BindToLocalScaleXZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScaleXZ(value, target));

        public static MotionHandle BindToLocalScaleYZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScaleYZ(value, target));

        public static MotionHandle BindToLocalScaleXYZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScaleXYZ(value, target));

        public static MotionHandle BindToLocalScaleXYZ(this FloatMotionBuilder builder, Transform transform)
            => builder.Bind(Check(transform), static (value, target) => WriteLocalScaleXYZ(value, target));

        public static MotionHandle BindToRotation<TOptions, TAdapter>(this MotionBuilder<Quaternion, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Quaternion, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteRotation(value, target));

        public static MotionHandle BindToLocalRotation<TOptions, TAdapter>(this MotionBuilder<Quaternion, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Quaternion, TOptions>
            => builder.Bind(Check(transform), static (value, target) => WriteLocalRotation(value, target));

        static void WritePosition(Vector3 value, Transform target) => target.position = value;

        static void WritePositionX(float value, Transform target)
        {
            var vector = target.position;
            vector.x = value;
            target.position = vector;
        }

        static void WritePositionY(float value, Transform target)
        {
            var vector = target.position;
            vector.y = value;
            target.position = vector;
        }

        static void WritePositionZ(float value, Transform target)
        {
            var vector = target.position;
            vector.z = value;
            target.position = vector;
        }

        static void WritePositionXY(Vector2 value, Transform target)
        {
            var vector = target.position;
            vector.x = value.x;
            vector.y = value.y;
            target.position = vector;
        }

        static void WritePositionXZ(Vector2 value, Transform target)
        {
            var vector = target.position;
            vector.x = value.x;
            vector.z = value.y;
            target.position = vector;
        }

        static void WritePositionYZ(Vector2 value, Transform target)
        {
            var vector = target.position;
            vector.y = value.x;
            vector.z = value.y;
            target.position = vector;
        }

        static void WriteLocalPosition(Vector3 value, Transform target) => target.localPosition = value;

        static void WriteLocalPositionX(float value, Transform target)
        {
            var vector = target.localPosition;
            vector.x = value;
            target.localPosition = vector;
        }

        static void WriteLocalPositionY(float value, Transform target)
        {
            var vector = target.localPosition;
            vector.y = value;
            target.localPosition = vector;
        }

        static void WriteLocalPositionZ(float value, Transform target)
        {
            var vector = target.localPosition;
            vector.z = value;
            target.localPosition = vector;
        }

        static void WriteLocalPositionXY(Vector2 value, Transform target)
        {
            var vector = target.localPosition;
            vector.x = value.x;
            vector.y = value.y;
            target.localPosition = vector;
        }

        static void WriteLocalPositionXZ(Vector2 value, Transform target)
        {
            var vector = target.localPosition;
            vector.x = value.x;
            vector.z = value.y;
            target.localPosition = vector;
        }

        static void WriteLocalPositionYZ(Vector2 value, Transform target)
        {
            var vector = target.localPosition;
            vector.y = value.x;
            vector.z = value.y;
            target.localPosition = vector;
        }

        static void WriteEulerAngles(Vector3 value, Transform target) => target.eulerAngles = value;

        static void WriteEulerAnglesX(float value, Transform target)
        {
            var vector = target.eulerAngles;
            vector.x = value;
            target.eulerAngles = vector;
        }

        static void WriteEulerAnglesY(float value, Transform target)
        {
            var vector = target.eulerAngles;
            vector.y = value;
            target.eulerAngles = vector;
        }

        static void WriteEulerAnglesZ(float value, Transform target)
        {
            var vector = target.eulerAngles;
            vector.z = value;
            target.eulerAngles = vector;
        }

        static void WriteEulerAnglesXY(Vector2 value, Transform target)
        {
            var vector = target.eulerAngles;
            vector.x = value.x;
            vector.y = value.y;
            target.eulerAngles = vector;
        }

        static void WriteEulerAnglesXZ(Vector2 value, Transform target)
        {
            var vector = target.eulerAngles;
            vector.x = value.x;
            vector.z = value.y;
            target.eulerAngles = vector;
        }

        static void WriteEulerAnglesYZ(Vector2 value, Transform target)
        {
            var vector = target.eulerAngles;
            vector.y = value.x;
            vector.z = value.y;
            target.eulerAngles = vector;
        }

        static void WriteLocalEulerAngles(Vector3 value, Transform target) => target.localEulerAngles = value;

        static void WriteLocalEulerAnglesX(float value, Transform target)
        {
            var vector = target.localEulerAngles;
            vector.x = value;
            target.localEulerAngles = vector;
        }

        static void WriteLocalEulerAnglesY(float value, Transform target)
        {
            var vector = target.localEulerAngles;
            vector.y = value;
            target.localEulerAngles = vector;
        }

        static void WriteLocalEulerAnglesZ(float value, Transform target)
        {
            var vector = target.localEulerAngles;
            vector.z = value;
            target.localEulerAngles = vector;
        }

        static void WriteLocalEulerAnglesXY(Vector2 value, Transform target)
        {
            var vector = target.localEulerAngles;
            vector.x = value.x;
            vector.y = value.y;
            target.localEulerAngles = vector;
        }

        static void WriteLocalEulerAnglesXZ(Vector2 value, Transform target)
        {
            var vector = target.localEulerAngles;
            vector.x = value.x;
            vector.z = value.y;
            target.localEulerAngles = vector;
        }

        static void WriteLocalEulerAnglesYZ(Vector2 value, Transform target)
        {
            var vector = target.localEulerAngles;
            vector.y = value.x;
            vector.z = value.y;
            target.localEulerAngles = vector;
        }

        static void WriteLocalScale(Vector3 value, Transform target) => target.localScale = value;

        static void WriteLocalScaleX(float value, Transform target)
        {
            var vector = target.localScale;
            vector.x = value;
            target.localScale = vector;
        }

        static void WriteLocalScaleY(float value, Transform target)
        {
            var vector = target.localScale;
            vector.y = value;
            target.localScale = vector;
        }

        static void WriteLocalScaleZ(float value, Transform target)
        {
            var vector = target.localScale;
            vector.z = value;
            target.localScale = vector;
        }

        static void WriteLocalScaleXY(Vector2 value, Transform target)
        {
            var vector = target.localScale;
            vector.x = value.x;
            vector.y = value.y;
            target.localScale = vector;
        }

        static void WriteLocalScaleXZ(Vector2 value, Transform target)
        {
            var vector = target.localScale;
            vector.x = value.x;
            vector.z = value.y;
            target.localScale = vector;
        }

        static void WriteLocalScaleYZ(Vector2 value, Transform target)
        {
            var vector = target.localScale;
            vector.y = value.x;
            vector.z = value.y;
            target.localScale = vector;
        }

        static void WriteLocalScaleXYZ(float value, Transform target) => target.localScale = Vector3.one * value;

        static void WriteRotation(Quaternion value, Transform target) => target.rotation = value;

        static void WriteLocalRotation(Quaternion value, Transform target) => target.localRotation = value;
    }
}
