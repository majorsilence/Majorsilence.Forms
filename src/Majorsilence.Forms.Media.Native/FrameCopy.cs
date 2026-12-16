using System;

namespace Majorsilence.Forms.Media
{
    // Copies a 32-bit frame into a sink's buffer, turning it on the way for decoders that hand over a recording
    // as it was stored rather than as it should be shown.
    internal static unsafe class FrameCopy
    {
        // quarterTurns is clockwise. width and height are the source's; the destination's swap for an odd number.
        public static void Rotate (nint source, nint sourceStride, int width, int height, nint destination, nint destinationStride, int quarterTurns)
        {
            var turns = quarterTurns & 3;

            if (turns == 0) {
                for (var y = 0; y < height; y++)
                    Buffer.MemoryCopy ((void*) (source + y * sourceStride), (void*) (destination + y * destinationStride), width * 4, width * 4);

                return;
            }

            var out_width = (turns & 1) != 0 ? height : width;
            var out_height = (turns & 1) != 0 ? width : height;

            for (var v = 0; v < out_height; v++) {
                var row = (uint*) (destination + v * destinationStride);

                for (var u = 0; u < out_width; u++) {
                    var (x, y) = turns switch {
                        1 => (v, height - 1 - u),
                        2 => (width - 1 - u, height - 1 - v),
                        _ => (width - 1 - v, u),
                    };

                    row[u] = *(uint*) (source + y * sourceStride + x * 4);
                }
            }
        }
    }
}
