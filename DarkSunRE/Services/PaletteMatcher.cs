using System;
using System.Collections.Generic;
using DSunTools.Common.Image;

namespace DarkSunRE.Services
{
    public sealed class PaletteMatch
    {
        public Palette? Palette { get; init; }
        public long MatchedPixels { get; init; }
        public long TotalPixels { get; init; }

        public double Coverage => TotalPixels == 0
            ? 0.0
            : (double)MatchedPixels / TotalPixels;
    }

    /// <summary>
    /// Chooses the game palette whose exact colors cover an imported PNG best.
    /// Imported PNGs keep the colors that were visible during export; matching
    /// those colors avoids remapping a round-tripped image through the wrong
    /// PAL (for example PAL-1000 for BMP-11011, which belongs to PAL-11011).
    /// </summary>
    public static class PaletteMatcher
    {
        /// <summary>
        /// Below this exact-color coverage a PNG was most likely painted in an
        /// external editor with custom colors, so the resource's default
        /// palette is a safer choice than the least-bad PAL.
        /// </summary>
        public const double ReliableCoverage = 0.5;

        public static PaletteMatch FindBestPalette(
            IReadOnlyList<AnimationPngCodec.ImportedFrame> frames,
            IEnumerable<Palette> candidates,
            Palette? preferred = null)
        {
            if (frames == null || frames.Count == 0 || candidates == null)
                return new PaletteMatch();

            var colorWeights = new Dictionary<int, int>();
            long totalPixels = 0;
            foreach (AnimationPngCodec.ImportedFrame frame in frames)
            {
                for (int i = 0; i < frame.Pixels.Length; i++)
                {
                    if (frame.AlphaMask != null &&
                        i < frame.AlphaMask.Length &&
                        !frame.AlphaMask[i])
                    {
                        continue;
                    }

                    int index = frame.Pixels[i];
                    if (index < 0 || index >= frame.Palette.Count)
                        continue;

                    var color = frame.Palette[index];
                    int key = (color.R << 16) | (color.G << 8) | color.B;
                    colorWeights.TryGetValue(key, out int weight);
                    colorWeights[key] = weight + 1;
                    totalPixels++;
                }
            }

            Palette? best = null;
            long bestScore = 0;
            foreach (Palette candidate in candidates)
            {
                if (candidate == null)
                    continue;

                var candidateColors = new HashSet<int>();
                try
                {
                    for (int i = 0; i < 256; i++)
                    {
                        var color = candidate.GetColor(i);
                        candidateColors.Add((color.Red << 16) | (color.Green << 8) | color.Blue);
                    }
                }
                catch (ArgumentOutOfRangeException)
                {
                    continue;
                }

                long score = 0;
                foreach (var pair in colorWeights)
                {
                    if (candidateColors.Contains(pair.Key))
                        score += pair.Value;
                }

                if (score <= 0)
                    continue;

                // A same-numbered palette wins ties. BMP-11011 must use
                // PAL-11011 even if another PAL happens to contain the same
                // RGB colors in a different index order.
                if (score > bestScore ||
                    (score == bestScore && preferred != null && ReferenceEquals(candidate, preferred)))
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            return new PaletteMatch
            {
                Palette = best,
                MatchedPixels = bestScore,
                TotalPixels = totalPixels
            };
        }
    }
}
