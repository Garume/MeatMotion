// The lattice permutation and gradient normalization follow Stefan Gustavson's
// classic 2D noise as used by Unity.Mathematics (https://github.com/stegu/webgl-noise).
// Copyright (c) 2011 Stefan Gustavson. All rights reserved.
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of
// this software and associated documentation files (the "Software"), to deal in
// the Software without restriction, including without limitation the rights to
// use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies
// of the Software, and to permit persons to whom the Software is furnished to do
// so, subject to the following conditions:
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.
using Unity.Mathematics;

namespace MeatMotion.Adapters
{
    // Each axis traverses a horizontal line through classic 2D noise. At fixed y,
    // the y-interpolated dot products on the two sides are affine functions of x.
    internal struct PerlinCell
    {
        internal float Column;
        float3 leftSlope, leftBias, rightSlope, rightBias;

        internal float3 Sample(float phase, float3 offsets, int axes)
        {
            float column = math.floor(phase);
            float x = phase - column;
            if (column != Column)
            {
                Column = column;
                for (int axis = 0; axis < axes; axis++) Prepare(column, offsets[axis], axis);
            }
            return 2.3f * math.lerp(leftBias + x * leftSlope, rightBias + (x - 1) * rightSlope, Fade(x));
        }

        void Prepare(float x, float y, int axis)
        {
            float row = math.floor(y);
            float dy = y - row;
            float blend = Fade(dy);
            var columns = Mod289(new float4(x, x + 1, x, x + 1));
            var rows = Mod289(new float4(row, row, row + 1, row + 1));
            var hash = Permute(Permute(columns) + rows);
            var gx = 2 * math.frac(hash * (1f / 41f)) - 1;
            var gy = math.abs(gx) - 0.5f;
            gx -= math.floor(gx + 0.5f);
            var magnitude = 1.79284291400159f - 0.85373472095314f * (gx * gx + gy * gy);
            gx *= magnitude;
            gy *= magnitude * new float4(dy, dy, dy - 1, dy - 1);
            leftSlope[axis] = math.lerp(gx.x, gx.z, blend);
            rightSlope[axis] = math.lerp(gx.y, gx.w, blend);
            leftBias[axis] = math.lerp(gy.x, gy.z, blend);
            rightBias[axis] = math.lerp(gy.y, gy.w, blend);
        }

        static float Fade(float x) => x * x * x * (x * (x * 6 - 15) + 10);
        static float4 Mod289(float4 x) => x - 289 * math.floor(x * (1f / 289));
        static float4 Permute(float4 x) => Mod289(x * (34 * x + 1));
    }
}
