using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace MeatMotion.Adapters
{
    [BurstCompile]
    internal static unsafe partial class StringInterpolation
    {
        internal static T Evaluate<T>(ref T start, ref T end, ref StringOptions options, in MotionEvaluationContext context)
            where T : unmanaged, INativeList<byte>, IUTF8Bytes
        {
            T result = default;
            fixed (T* a = &start, b = &end)
            fixed (StringOptions* parameters = &options)
                result.Length = Sample(a->GetUnsafePtr(), a->Length, b->GetUnsafePtr(), b->Length,
                    result.GetUnsafePtr(), result.Capacity, parameters, context.Progress, context.Time);
            return result;
        }

        // Ranges use Unicode code points. Storage capacities and tag spans use UTF-8 byte counts.
        struct Buffer
        {
            internal byte* Bytes;
            internal int Length, Capacity;
            internal void Put(Unicode.Rune rune) => Unicode.UcsToUtf8(Bytes, ref Length, Capacity, rune);
            internal void Append(byte* bytes, int count)
            {
                if (count > Capacity - Length) return;
                UnsafeUtility.MemCpy(Bytes + Length, bytes, count);
                Length += count;
            }
        }

        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static int Sample(byte* start, int startBytes, byte* end, int endBytes,
            byte* destination, int capacity, StringOptions* options, float progress, double time)
        {
            var output = new Buffer { Bytes = destination, Capacity = capacity };
            bool rich = options->RichTextEnabled;
            int length = math.max(Count(start, startBytes, rich), Count(end, endBytes, rich));
            int split = (int)math.round(length * progress);
            int unfilled = WriteBase(start, startBytes, end, endBytes, length, split, rich, ref output);
            if (options->ScrambleMode != ScrambleMode.None && unfilled > 0 && output.Length < capacity)
                Scramble(ref output, options, Vibration.SeedHash(options->RandomSeed), time, unfilled);
            return output.Length;
        }

        internal struct Cache
        {
            internal bool Ready, ValidPlain;
            internal int Runes, Split, BaseBytes, Unfilled;
            internal UnityEngine.Hash128 SeedHash;
            internal Cursor Start, End;
            internal RichSpan StartTags, EndTags;
        }

        internal struct Cursor
        {
            int index, offset;
            internal int Seek(byte* text, int bytes, int position)
            {
                if (position < index) { index = 0; offset = 0; }
                while (offset < bytes && index < position)
                {
                    // Validation happens once when the block is prepared.
                    byte lead = text[offset];
                    offset += lead < 128 ? 1 : lead < 224 ? 2 : lead < 240 ? 3 : 4;
                    index++;
                }
                return offset;
            }
        }

        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static void SamplePage(byte* starts, byte* ends, byte* results, int stride, int count,
            StringOptions* settings, Cache* caches, Segment* segments, ushort* offsets,
            FloatCurve* curves, float progress, double time)
        {
            // Unity.Collections guarantees a 2-byte length, inline UTF-8 payload and trailing NUL for every FixedString.
            for (int i = 0; i < count; i++)
            {
                byte* a = starts + i * stride, b = ends + i * stride, result = results + i * stride;
                ref var cache = ref caches[i];
                var options = settings + i;
                bool rich = options->RichTextEnabled;
                int aBytes = *(ushort*)a, bBytes = *(ushort*)b;
                if (!cache.Ready)
                {
                    if (cache.StartTags.Valid && cache.EndTags.Valid)
                        cache.Runes = math.max(cache.StartTags.VisibleRunes, cache.EndTags.VisibleRunes);
                    else
                    {
                        int aCount = Count(a + 2, aBytes, rich, out bool validA);
                        int bCount = Count(b + 2, bBytes, rich, out bool validB);
                        cache.Runes = math.max(aCount, bCount);
                        cache.ValidPlain = !rich && validA && validB;
                    }
                    if (options->ScrambleMode != ScrambleMode.None) cache.SeedHash = Vibration.SeedHash(options->RandomSeed);
                }
                float t = curves == null ? progress : curves[i].Progress(time);
                int split = (int)math.round(cache.Runes * t);
                var output = new Buffer { Bytes = result + 2, Capacity = stride - 3 };
                if (!cache.Ready || split != cache.Split)
                {
                    bool copied = false;
                    if (cache.StartTags.Valid && cache.EndTags.Valid)
                    {
                        int revealed = AppendSlice(b + 2, in cache.EndTags, segments, offsets, 0, split, ref output);
                        int kept = AppendSlice(a + 2, in cache.StartTags, segments, offsets, split + 1, cache.Runes - 1, ref output);
                        cache.Unfilled = cache.Runes - revealed - kept;
                        copied = true;
                    }
                    else if (cache.ValidPlain)
                    {
                        int prefix = cache.End.Seek(b + 2, bBytes, split);
                        int suffix = cache.Start.Seek(a + 2, aBytes, split);
                        if (prefix + aBytes - suffix <= output.Capacity)
                        {
                            output.Append(b + 2, prefix);
                            output.Append(a + 2 + suffix, aBytes - suffix);
                            cache.Unfilled = cache.Runes - split;
                            copied = true;
                        }
                    }
                    if (!copied) cache.Unfilled = WriteBase(a + 2, aBytes, b + 2, bBytes, cache.Runes, split, rich, ref output);
                    cache.BaseBytes = output.Length;
                    cache.Split = split;
                    cache.Ready = true;
                }
                else if (options->ScrambleMode == ScrambleMode.None || cache.Unfilled <= 0) continue;
                output.Length = cache.BaseBytes;
                if (cache.Unfilled > 0 && options->ScrambleMode != ScrambleMode.None)
                    Scramble(ref output, options, cache.SeedHash, time, cache.Unfilled);
                *(ushort*)result = (ushort)output.Length;
                output.Bytes[output.Length] = 0;
            }
        }

        static int WriteBase(byte* start, int startBytes, byte* end, int endBytes, int length, int split,
            bool rich, ref Buffer output)
        {
            if (rich)
            {
                int revealed = RichSlice(end, endBytes, 0, split, ref output);
                // The reference slices skip the split character and the last source character.
                // Append the source slice atomically when the fixed string has enough room.
                byte* scratch = stackalloc byte[output.Capacity];
                var suffix = new Buffer { Bytes = scratch, Capacity = output.Capacity };
                int kept = RichSlice(start, startBytes, split + 1, length - 1, ref suffix);
                output.Append(scratch, suffix.Length);
                return length - revealed - kept;
            }
            CopyRange(end, endBytes, 0, split, ref output);
            CopyRange(start, startBytes, split, length, ref output);
            return length - split;
        }

        static int Count(byte* source, int bytes, bool rich) => Count(source, bytes, rich, out _);

        static int Count(byte* source, int bytes, bool rich, out bool valid)
        {
            int count = 0;
            valid = true;
            for (int offset = 0; offset < bytes;)
            {
                if (rich && source[offset] == '<')
                {
                    int next = TagEnd(source, bytes, offset);
                    if (source[next - 1] == '>') { offset = next; continue; }
                    // An unterminated final symbol counts toward the interpolation length.
                    rich = false;
                }
                if (Unicode.Utf8ToUcs(out _, source, ref offset, bytes) != ConversionError.None) valid = false;
                count++;
            }
            return count;
        }

        static int TagEnd(byte* source, int bytes, int opening)
        {
            int i = opening + 1;
            while (i < bytes && source[i++] != '>') { }
            return i;
        }

        static void CopyRange(byte* source, int bytes, int first, int limit, ref Buffer output)
        {
            int offset = 0, index = 0;
            while (offset < bytes && index < limit)
                CopyRun(source, bytes, ref offset, ref index, first, limit, false, ref output);
        }

        // ASCII runs have identical byte and rune offsets. Mixed UTF-8 falls back to Unity's
        // decoder for each non-ASCII rune, including its replacement-character semantics.
        static int AsciiBytes(byte* source, int bytes, bool stopAtTag)
        {
            const ulong highBits = 0x8080808080808080UL;
            const ulong ones = 0x0101010101010101UL;
            int i = 0;
            while (bytes - i >= sizeof(ulong))
            {
                ulong chunk;
                UnsafeUtility.MemCpy(&chunk, source + i, sizeof(ulong));
                if ((chunk & highBits) != 0) break;
                ulong tags = chunk ^ (ones * '<');
                if (stopAtTag && ((tags - ones) & ~tags & highBits) != 0) break;
                i += sizeof(ulong);
            }
            while (i < bytes && source[i] < 128 && (!stopAtTag || source[i] != '<')) i++;
            return i;
        }

        static int CopyRun(byte* source, int bytes, ref int offset, ref int index, int first, int limit,
            bool stopAtTag, ref Buffer output)
        {
            int run = AsciiBytes(source + offset, bytes - offset, stopAtTag);
            if (run > 0)
            {
                int from = math.clamp(first - index, 0, run);
                int included = math.max(0, math.min(run, limit - index) - from);
                int writable = math.min(included, output.Capacity - output.Length);
                if (writable != 0) output.Append(source + offset + from, writable);
                offset += run;
                index += run;
                return included;
            }
            Unicode.Utf8ToUcs(out var rune, source, ref offset, bytes);
            int position = index++;
            if (position < first || position >= limit) return 0;
            output.Put(rune);
            return 1;
        }

        static int RichSlice(byte* source, int bytes, int first, int limit, ref Buffer output)
        {
            int index = 0, included = 0, depth = 0;
            for (int offset = 0; offset < bytes;)
            {
                if (source[offset] == '<')
                {
                    int end = TagEnd(source, bytes, offset);
                    bool closing = false;
                    for (int i = offset + 1; i < end; i++)
                        if (source[i - 1] == '<' && source[i] == '/') closing = true;
                    output.Append(source + offset, end - offset);
                    offset = end;
                    depth += closing ? -1 : 1;
                    if (closing && depth == 0 && index >= limit) break;
                }
                else
                {
                    included += CopyRun(source, bytes, ref offset, ref index, first, limit, true, ref output);
                    if (index >= limit && depth == 0) break;
                }
            }
            return included;
        }

        static void Scramble(ref Buffer output, StringOptions* options, UnityEngine.Hash128 hash, double time, int count)
        {
            hash.Append(ref time);
            uint seed = (uint)hash.GetHashCode();
            var random = new Random(seed == 0 ? 0x6E624EB7u : seed);
            var mode = options->ScrambleMode;
            // Decode a custom alphabet once, even when the same rune is sampled repeatedly.
            int* alphabet = stackalloc int[FixedString64Bytes.UTF8MaxLengthInBytes];
            int entries = 0;
            if (mode == ScrambleMode.Custom)
            {
                var bytes = options->CustomScrambleChars.GetUnsafePtr();
                int length = options->CustomScrambleChars.Length;
                for (int i = 0; i < length;)
                {
                    Unicode.Utf8ToUcs(out var rune, bytes, ref i, length);
                    alphabet[entries++] = rune.value;
                }
            }
            for (int i = 0; i < count && output.Length < output.Capacity; i++)
            {
                int code;
                switch (mode)
                {
                    case ScrambleMode.Lowercase: code = 'a' + random.NextInt(26); break;
                    case ScrambleMode.Uppercase: code = 'A' + random.NextInt(26); break;
                    case ScrambleMode.Numerals: code = '0' + random.NextInt(10); break;
                    case ScrambleMode.All:
                        int n = random.NextInt(62);
                        code = n < 26 ? 'a' + n : n < 52 ? 'A' + n - 26 : '0' + n - 52;
                        break;
                    case ScrambleMode.Custom: code = entries == 0 ? Unicode.BadRune.value : alphabet[random.NextInt(entries)]; break;
                    default: code = 0; break;
                }
                output.Put(new Unicode.Rune(code));
            }
        }
    }
}
