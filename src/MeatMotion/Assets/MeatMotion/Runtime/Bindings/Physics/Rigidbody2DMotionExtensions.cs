#if MEATMOTION_PHYSICS2D
using UnityEngine;

namespace MeatMotion.Extensions
{
    public static class Rigidbody2DMotionExtensions
    {
        public static MotionHandle BindToPosition<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, Rigidbody2D rigidbody2d, bool useMovePosition = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody2d, nameof(rigidbody2d)), useMovePosition
                ? static (v, body) => body.MovePosition(v)
                : static (v, body) => body.position = v);

        public static MotionHandle BindToPositionX(this FloatMotionBuilder builder, Rigidbody2D rigidbody2d, bool useMovePosition = true)
            => builder.Bind(BindingTarget.Require(rigidbody2d, nameof(rigidbody2d)), useMovePosition
                ? static (v, body) => body.MovePosition(WithX(body.position, v))
                : static (v, body) => body.position = WithX(body.position, v));

        public static MotionHandle BindToPositionX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Rigidbody2D rigidbody2d, bool useMovePosition = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody2d, nameof(rigidbody2d)), useMovePosition
                ? static (v, body) => body.MovePosition(WithX(body.position, v))
                : static (v, body) => body.position = WithX(body.position, v));

        static Vector2 WithX(Vector2 position, float value)
        {
            position.x = value;
            return position;
        }

        public static MotionHandle BindToPositionY(this FloatMotionBuilder builder, Rigidbody2D rigidbody2d, bool useMovePosition = true)
            => builder.Bind(BindingTarget.Require(rigidbody2d, nameof(rigidbody2d)), useMovePosition
                ? static (v, body) => body.MovePosition(WithY(body.position, v))
                : static (v, body) => body.position = WithY(body.position, v));

        public static MotionHandle BindToPositionY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Rigidbody2D rigidbody2d, bool useMovePosition = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody2d, nameof(rigidbody2d)), useMovePosition
                ? static (v, body) => body.MovePosition(WithY(body.position, v))
                : static (v, body) => body.position = WithY(body.position, v));

        static Vector2 WithY(Vector2 position, float value)
        {
            position.y = value;
            return position;
        }

        public static MotionHandle BindToRotation(this FloatMotionBuilder builder, Rigidbody2D rigidbody2d, bool useMovePosition = true)
            => builder.Bind(BindingTarget.Require(rigidbody2d, nameof(rigidbody2d)), useMovePosition
                ? static (v, body) => body.MoveRotation(v)
                : static (v, body) => body.rotation = v);

        public static MotionHandle BindToRotation<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Rigidbody2D rigidbody2d, bool useMovePosition = true)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(rigidbody2d, nameof(rigidbody2d)), useMovePosition
                ? static (v, body) => body.MoveRotation(v)
                : static (v, body) => body.rotation = v);
    }
}
#endif
