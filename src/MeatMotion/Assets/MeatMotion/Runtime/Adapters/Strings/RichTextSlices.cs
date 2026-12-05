using System;
using Unity.Collections;
using Unity.Mathematics;

namespace MeatMotion.Adapters
{
    internal static unsafe partial class StringInterpolation
    {
        internal struct RichSpan
        {
            internal int Begin, End, VisibleRunes;
            internal bool Valid;
        }

        internal struct Segment
        {
            internal int BeginByte, EndByte, BeginRune, EndRune, OffsetIndex, Depth;
            internal bool Tag, Closing;
        }

        // All rich strings in a clock block share two growable arrays. Offsets are relative
        // to the original, immutable endpoint, so slices never need another UTF-8 scan.
        internal sealed class RichTable
        {
            internal Segment[] Segments = new Segment[64];
            internal ushort[] Offsets = new ushort[256];
            int usedSegments, usedOffsets;

            internal void Reset() { usedSegments = 0; usedOffsets = 0; }

            internal RichSpan Add(byte* text, int bytes)
            {
                var span = new RichSpan { Begin = usedSegments };
                int depth = 0;
                for (int i = 0; i < bytes;)
                {
                    var segment = new Segment { BeginByte = i, BeginRune = span.VisibleRunes, OffsetIndex = usedOffsets };
                    if (text[i] == '<')
                    {
                        segment.Tag = true;
                        int end = TagEnd(text, bytes, i);
                        if (text[end - 1] != '>') return span;
                        while (i < end)
                        {
                            if (text[i] == '/' && i > segment.BeginByte && text[i - 1] == '<') segment.Closing = true;
                            if (Unicode.Utf8ToUcs(out _, text, ref i, end) != ConversionError.None) return span;
                        }
                        depth += segment.Closing ? -1 : 1;
                    }
                    else
                    {
                        do
                        {
                            AddOffset(i);
                            if (Unicode.Utf8ToUcs(out _, text, ref i, bytes) != ConversionError.None) return span;
                            span.VisibleRunes++;
                        } while (i < bytes && text[i] != '<');
                        AddOffset(i);
                    }
                    segment.Depth = depth;
                    segment.EndByte = i;
                    segment.EndRune = span.VisibleRunes;
                    if (usedSegments == Segments.Length) Array.Resize(ref Segments, usedSegments * 2);
                    Segments[usedSegments++] = segment;
                }
                span.End = usedSegments;
                span.Valid = true;
                return span;
            }

            void AddOffset(int offset)
            {
                if (usedOffsets == Offsets.Length) Array.Resize(ref Offsets, usedOffsets * 2);
                Offsets[usedOffsets++] = (ushort)offset;
            }
        }

        static int AppendSlice(byte* text, in RichSpan span, Segment* segments, ushort* offsets, int first, int limit, ref Buffer output)
        {
            int initialBytes = output.Length, included = 0;
            bool fits = true;
            for (int i = span.Begin; i < span.End; i++)
            {
                ref var segment = ref segments[i];
                int begin = segment.BeginByte, end = segment.EndByte;
                if (!segment.Tag)
                {
                    int from = math.max(first, segment.BeginRune), to = math.min(limit, segment.EndRune);
                    if (from < to)
                    {
                        int offset = segment.OffsetIndex - segment.BeginRune;
                        begin = offsets[offset + from];
                        end = offsets[offset + to];
                        included += to - from;
                    }
                    else end = begin;
                }
                int bytes = end - begin;
                if (bytes > output.Capacity - output.Length) fits = false;
                if (fits && bytes != 0) output.Append(text + begin, bytes);
                if ((!segment.Tag || segment.Closing) && segment.Depth == 0 && segment.EndRune >= limit) break;
            }
            if (!fits) output.Length = initialBytes;
            return included;
        }
    }
}
