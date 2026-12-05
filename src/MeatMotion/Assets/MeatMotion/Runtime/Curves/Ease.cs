namespace MeatMotion
{
    public enum Ease
    {
        Linear,
        InSine, OutSine, InOutSine,
        InQuad, OutQuad, InOutQuad,
        InCubic, OutCubic, InOutCubic,
        InQuart, OutQuart, InOutQuart,
        InQuint, OutQuint, InOutQuint,
        InExpo, OutExpo, InOutExpo,
        InCirc, OutCirc, InOutCirc,
        InElastic, OutElastic, InOutElastic,
        InBack, OutBack, InOutBack,
        InBounce, OutBounce, InOutBounce,
        CustomAnimationCurve
    }

    public static partial class EaseUtility
    {
        internal static Easing Builtin(Ease ease)
        {
            // The original MeatMotion Easing enum keeps its serialized numeric values.
            switch (ease)
            {
                case Ease.Linear: return Easing.Linear;
                case Ease.InSine: return Easing.InSine;
                case Ease.OutSine: return Easing.OutSine;
                case Ease.InOutSine: return Easing.InOutSine;
                case Ease.InQuad: return Easing.InQuad;
                case Ease.OutQuad: return Easing.OutQuad;
                case Ease.InOutQuad: return Easing.InOutQuad;
                case Ease.InCubic: return Easing.InCubic;
                case Ease.OutCubic: return Easing.OutCubic;
                case Ease.InOutCubic: return Easing.InOutCubic;
                case Ease.InQuart: return Easing.InQuart;
                case Ease.OutQuart: return Easing.OutQuart;
                case Ease.InOutQuart: return Easing.InOutQuart;
                case Ease.InQuint: return Easing.InQuint;
                case Ease.OutQuint: return Easing.OutQuint;
                case Ease.InOutQuint: return Easing.InOutQuint;
                case Ease.InExpo: return Easing.InExpo;
                case Ease.OutExpo: return Easing.OutExpo;
                case Ease.InOutExpo: return Easing.InOutExpo;
                case Ease.InCirc: return Easing.InCirc;
                case Ease.OutCirc: return Easing.OutCirc;
                case Ease.InOutCirc: return Easing.InOutCirc;
                case Ease.InElastic: return Easing.InElastic;
                case Ease.OutElastic: return Easing.OutElastic;
                case Ease.InOutElastic: return Easing.InOutElastic;
                case Ease.InBack: return Easing.InBack;
                case Ease.OutBack: return Easing.OutBack;
                case Ease.InOutBack: return Easing.InOutBack;
                case Ease.InBounce: return Easing.InBounce;
                case Ease.OutBounce: return Easing.OutBounce;
                case Ease.InOutBounce: return Easing.InOutBounce;
                default: return Easing.Linear;
            }
        }

        public static float Evaluate(float t, Ease ease) => Evaluate(t, Builtin(ease));

        public static float Linear(float x) => Evaluate(x, Easing.Linear);
        public static float InSine(float x) => Evaluate(x, Easing.InSine);
        public static float OutSine(float x) => Evaluate(x, Easing.OutSine);
        public static float InOutSine(float x) => Evaluate(x, Easing.InOutSine);
        public static float InQuad(float x) => Evaluate(x, Easing.InQuad);
        public static float OutQuad(float x) => Evaluate(x, Easing.OutQuad);
        public static float InOutQuad(float x) => Evaluate(x, Easing.InOutQuad);
        public static float InCubic(float x) => Evaluate(x, Easing.InCubic);
        public static float OutCubic(float x) => Evaluate(x, Easing.OutCubic);
        public static float InOutCubic(float x) => Evaluate(x, Easing.InOutCubic);
        public static float InQuart(float x) => Evaluate(x, Easing.InQuart);
        public static float OutQuart(float x) => Evaluate(x, Easing.OutQuart);
        public static float InOutQuart(float x) => Evaluate(x, Easing.InOutQuart);
        public static float InQuint(float x) => Evaluate(x, Easing.InQuint);
        public static float OutQuint(float x) => Evaluate(x, Easing.OutQuint);
        public static float InOutQuint(float x) => Evaluate(x, Easing.InOutQuint);
        public static float InExpo(float x) => Evaluate(x, Easing.InExpo);
        public static float OutExpo(float x) => Evaluate(x, Easing.OutExpo);
        public static float InOutExpo(float x) => Evaluate(x, Easing.InOutExpo);
        public static float InCirc(float x) => Evaluate(x, Easing.InCirc);
        public static float OutCirc(float x) => Evaluate(x, Easing.OutCirc);
        public static float InOutCirc(float x) => Evaluate(x, Easing.InOutCirc);
        public static float InElastic(float x) => Evaluate(x, Easing.InElastic);
        public static float OutElastic(float x) => Evaluate(x, Easing.OutElastic);
        public static float InOutElastic(float x) => Evaluate(x, Easing.InOutElastic);
        public static float InBack(float x) => Evaluate(x, Easing.InBack);
        public static float OutBack(float x) => Evaluate(x, Easing.OutBack);
        public static float InOutBack(float x) => Evaluate(x, Easing.InOutBack);
        public static float InBounce(float x) => Evaluate(x, Easing.InBounce);
        public static float OutBounce(float x) => Evaluate(x, Easing.OutBounce);
        public static float InOutBounce(float x) => Evaluate(x, Easing.InOutBounce);
    }
}
