namespace MeatMotion
{
    public static class MSequence
    {
        public static MotionSequenceBuilder Create(MotionWorld scheduler = null) => new MotionSequenceBuilder(scheduler);
    }
}
