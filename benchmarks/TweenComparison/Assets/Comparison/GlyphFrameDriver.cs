using System;
using TMPro;
using UnityEngine;

namespace TweenPerformance
{
    public sealed class GlyphFrameDriver : MonoBehaviour
    {
        internal const double Step = 1d / 128;
        internal TMP_Text[] Labels;
        internal Action<double> Advance;
        internal string First, Second;
        internal int Frames;

        void Update()
        {
            if (Advance == null) return;
            Frames++;
            if (First != null)
            {
                string content = (Frames & 1) == 1 ? First : Second;
                foreach (var label in Labels) label.text = content;
            }
            Advance(Step);
        }
    }
}
