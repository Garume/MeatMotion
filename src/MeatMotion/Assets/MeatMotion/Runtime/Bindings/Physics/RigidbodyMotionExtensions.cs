#if MEATMOTION_PHYSICS
using UnityEngine;

namespace MeatMotion.Extensions
{
    public static class RigidbodyMotionExtensions
    {
        public static MotionHandle BindToPosition<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, Rigidbody rigidbody, bool useMovePosition = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody, nameof(rigidbody)), useMovePosition
                ? static (v, body) => body.MovePosition(v)
                : static (v, body) => body.position = v);

        public static MotionHandle BindToPositionX(this FloatMotionBuilder builder, Rigidbody rigidbody, bool useMovePosition = true)
            => builder.Bind(BindingTarget.Require(rigidbody, nameof(rigidbody)), useMovePosition
                ? static (v, body) => body.MovePosition(WithX(body.position, v))
                : static (v, body) => body.position = WithX(body.position, v));

        public static MotionHandle BindToPositionX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Rigidbody rigidbody, bool useMovePosition = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody, nameof(rigidbody)), useMovePosition
                ? static (v, body) => body.MovePosition(WithX(body.position, v))
                : static (v, body) => body.position = WithX(body.position, v));

        static Vector3 WithX(Vector3 position, float value)
        {
            position.x = value;
            return position;
        }

        public static MotionHandle BindToPositionY(this FloatMotionBuilder builder, Rigidbody rigidbody, bool useMovePosition = true)
            => builder.Bind(BindingTarget.Require(rigidbody, nameof(rigidbody)), useMovePosition
                ? static (v, body) => body.MovePosition(WithY(body.position, v))
                : static (v, body) => body.position = WithY(body.position, v));

        public static MotionHandle BindToPositionY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Rigidbody rigidbody, bool useMovePosition = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody, nameof(rigidbody)), useMovePosition
                ? static (v, body) => body.MovePosition(WithY(body.position, v))
                : static (v, body) => body.position = WithY(body.position, v));

        static Vector3 WithY(Vector3 position, float value)
        {
            position.y = value;
            return position;
        }

        public static MotionHandle BindToPositionZ(this FloatMotionBuilder builder, Rigidbody rigidbody, bool useMovePosition = true)
            => builder.Bind(BindingTarget.Require(rigidbody, nameof(rigidbody)), useMovePosition
                ? static (v, body) => body.MovePosition(WithZ(body.position, v))
                : static (v, body) => body.position = WithZ(body.position, v));

        public static MotionHandle BindToPositionZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Rigidbody rigidbody, bool useMovePosition = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody, nameof(rigidbody)), useMovePosition
                ? static (v, body) => body.MovePosition(WithZ(body.position, v))
                : static (v, body) => body.position = WithZ(body.position, v));

        static Vector3 WithZ(Vector3 position, float value)
        {
            position.z = value;
            return position;
        }

        public static MotionHandle BindToPositionXY<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Rigidbody rigidbody, bool useMovePosition = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody, nameof(rigidbody)), useMovePosition
                ? static (v, body) => body.MovePosition(WithXY(body.position, v))
                : static (v, body) => body.position = WithXY(body.position, v));

        static Vector3 WithXY(Vector3 position, Vector2 value)
        {
            position.x = value.x;
            position.y = value.y;
            return position;
        }

        public static MotionHandle BindToPositionXZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Rigidbody rigidbody, bool useMovePosition = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody, nameof(rigidbody)), useMovePosition
                ? static (v, body) => body.MovePosition(WithXZ(body.position, v))
                : static (v, body) => body.position = WithXZ(body.position, v));

        static Vector3 WithXZ(Vector3 position, Vector2 value)
        {
            position.x = value.x;
            position.z = value.y;
            return position;
        }

        public static MotionHandle BindToPositionYZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Rigidbody rigidbody, bool useMovePosition = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody, nameof(rigidbody)), useMovePosition
                ? static (v, body) => body.MovePosition(WithYZ(body.position, v))
                : static (v, body) => body.position = WithYZ(body.position, v));

        static Vector3 WithYZ(Vector3 position, Vector2 value)
        {
            position.y = value.x;
            position.z = value.y;
            return position;
        }

        public static MotionHandle BindToRotation<TOptions, TAdapter>(this MotionBuilder<Quaternion, TOptions, TAdapter> builder, Rigidbody rigidbody, bool useMoveRotation = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Quaternion, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody, nameof(rigidbody)), useMoveRotation
                ? static (v, body) => body.MoveRotation(v)
                : static (v, body) => body.rotation = v);
    }
}
#endif
