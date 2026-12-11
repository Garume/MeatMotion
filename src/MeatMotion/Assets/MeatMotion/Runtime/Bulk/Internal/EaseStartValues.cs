namespace MeatMotion.Bulk
{
    // Each built-in ease at progress 0, for the immediate bind of a new motion. LitMotion calls the Burst-compiled
    // EaseUtility.Evaluate(0f, ease) per creation, which from managed code goes through Burst's direct-call trampoline.
    // The table is filled through the same function, so its values are the ones that call returns.
    internal static class EaseStartValues
    {
        static readonly float[] values = Fill();

        static float[] Fill()
        {
            var table = new float[(int)Ease.CustomAnimationCurve];
            for (int i = 0; i < table.Length; i++) table[i] = EaseUtility.Evaluate(0f, (Ease)i);
            return table;
        }

        internal static float Get(Ease ease)
        {
            var table = values;
            return (uint)ease < (uint)table.Length ? table[(int)ease] : EaseUtility.Evaluate(0f, ease);
        }
    }
}
