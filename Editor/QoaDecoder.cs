using System;
using System.Buffers.Binary;

namespace TrackLab;

/// <summary>
/// Minimal, zero-allocation mono QOA (Quite OK Audio) decoder with O(1) frame seeking.
/// Allows TrackLab's radio banks to ship compressed (~5:1) via Godot's QOA importer
/// while slicing exact sample ranges per spoken word on demand.
/// </summary>
internal static class QoaDecoder
{
    private const uint Magic = 0x716f6166; // "qoaf"
    private const int SliceSamples = 20;
    private const int MaxSlicesPerFrame = 256;
    private const int FullFrameSamples = MaxSlicesPerFrame * SliceSamples; // 5120
    private const int FullMonoFrameBytes = 8 + 16 + MaxSlicesPerFrame * 8; // 2072

    // Official QOA dequantization table (16 scale factors x 8 3-bit quantized residuals).
    private static readonly short[][] DequantTab =
    [
        [1, -1, 3, -3, 5, -5, 7, -7],
        [5, -5, 18, -18, 32, -32, 49, -49],
        [16, -16, 53, -53, 95, -95, 147, -147],
        [34, -34, 113, -113, 203, -203, 315, -315],
        [63, -63, 210, -210, 378, -378, 588, -588],
        [104, -104, 345, -345, 621, -621, 966, -966],
        [158, -158, 528, -528, 950, -950, 1477, -1477],
        [228, -228, 760, -760, 1368, -1368, 2128, -2128],
        [316, -316, 1053, -1053, 1895, -1895, 2947, -2947],
        [422, -422, 1405, -1405, 2529, -2529, 3934, -3934],
        [548, -548, 1828, -1828, 3290, -3290, 5117, -5117],
        [696, -696, 2320, -2320, 4176, -4176, 6496, -6496],
        [868, -868, 2893, -2893, 5207, -5207, 8099, -8099],
        [1064, -1064, 3548, -3548, 6386, -6386, 9933, -9933],
        [1286, -1286, 4288, -4288, 7718, -7718, 12005, -12005],
        [1536, -1536, 5120, -5120, 9216, -9216, 14336, -14336],
    ];

    internal static bool TryValidateMono(ReadOnlySpan<byte> data, int expectedRate, out int totalSamples)
    {
        totalSamples = 0;
        if (data.Length < 32 || BinaryPrimitives.ReadUInt32BigEndian(data) != Magic) return false;
        uint samples = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(4, 4));
        if (samples == 0 || samples > int.MaxValue / 2) return false;
        // Fixed-offset seeking requires full frames except at the end of the bank.
        var frames = data[8..];
        for (int remaining = (int)samples; remaining > 0; remaining -= FullFrameSamples)
        {
            int count = Math.Min(remaining, FullFrameSamples);
            int size = 8 + 16 + ((count + SliceSamples - 1) / SliceSamples) * 8;
            if (frames.Length < size || frames[0] != 1 ||
                ((frames[1] << 16) | (frames[2] << 8) | frames[3]) != expectedRate ||
                BinaryPrimitives.ReadUInt16BigEndian(frames[4..]) != count ||
                BinaryPrimitives.ReadUInt16BigEndian(frames[6..]) != size) return false;
            frames = frames[size..];
        }
        if (!frames.IsEmpty) return false;
        totalSamples = (int)samples;
        return true;
    }

    internal static void DecodeMonoRange(ReadOnlySpan<byte> data, int startSample, int sampleCount, Span<byte> destPcm16)
    {
        if (sampleCount <= 0) return;
        int endSample = startSample + sampleCount;
        int firstFrame = startSample / FullFrameSamples;
        int lastFrame = (endSample - 1) / FullFrameSamples;
        int outPos = 0;

        Span<int> hist = stackalloc int[4];
        Span<int> wght = stackalloc int[4];

        for (int frameIndex = firstFrame; frameIndex <= lastFrame; frameIndex++)
        {
            int frameOffset = 8 + frameIndex * FullMonoFrameBytes;
            int frameBaseSample = frameIndex * FullFrameSamples;
            // Reconstruct the predictor prefix but stop at the cue's last sample.
            int fsamples = Math.Min(FullFrameSamples, endSample - frameBaseSample);
            int fsize = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(frameOffset + 6, 2));
            var frame = data.Slice(frameOffset, fsize);

            for (int k = 0; k < 4; k++)
                hist[k] = BinaryPrimitives.ReadInt16BigEndian(frame.Slice(8 + k * 2, 2));
            for (int k = 0; k < 4; k++)
                wght[k] = BinaryPrimitives.ReadInt16BigEndian(frame.Slice(16 + k * 2, 2));

            int sliceOff = 24;
            for (int si = 0; si < fsamples; si += SliceSamples)
            {
                ulong slice = BinaryPrimitives.ReadUInt64BigEndian(frame.Slice(sliceOff, 8));
                sliceOff += 8;
                short[] tab = DequantTab[(int)((slice >> 60) & 0xf)];
                int slen = Math.Min(SliceSamples, fsamples - si);

                for (int j = 0; j < slen; j++)
                {
                    int pred = (hist[0] * wght[0] + hist[1] * wght[1] + hist[2] * wght[2] + hist[3] * wght[3]) >> 13;
                    int q = (int)((slice >> (57 - 3 * j)) & 0x7);
                    int r = tab[q];
                    int s = Math.Clamp(pred + r, -32768, 32767);
                    int d = r >> 4;
                    for (int k = 0; k < 4; k++)
                        wght[k] += hist[k] < 0 ? -d : d;
                    hist[0] = hist[1];
                    hist[1] = hist[2];
                    hist[2] = hist[3];
                    hist[3] = s;

                    int globalSample = frameBaseSample + si + j;
                    if (globalSample >= startSample)
                    {
                        destPcm16[outPos] = (byte)s;
                        destPcm16[outPos + 1] = (byte)(s >> 8);
                        outPos += 2;
                    }
                }
            }
        }
    }
}
