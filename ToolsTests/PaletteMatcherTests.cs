using System;
using System.Collections.Generic;
using System.Linq;
using DarkSunRE.Services;
using DSunTools.Common.Image;
using MediaColor = System.Windows.Media.Color;
using Xunit;

namespace Dsun.Common.Tests
{
    public class PaletteMatcherTests
    {
        [Fact]
        public void FindsPaletteThatMatchesExportedPngColors()
        {
            Palette correct = Palette.FromPalData(BuildPalette(1));
            Palette wrong = Palette.FromPalData(BuildPalette(0));

            var colors = new List<MediaColor>(256);
            for (int i = 0; i < 256; i++)
            {
                var color = correct.GetColor(i);
                colors.Add(MediaColor.FromRgb((byte)color.Red, (byte)color.Green, (byte)color.Blue));
            }

            var pixels = new byte[320 * 200];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = (byte)(i % 256);

            var frame = new AnimationPngCodec.ImportedFrame
            {
                Width = 320,
                Height = 200,
                Pixels = pixels,
                Palette = colors
            };

            PaletteMatch match = PaletteMatcher.FindBestPalette(new[] { frame }, new[] { wrong, correct });

            Assert.Same(correct, match.Palette);
            Assert.Equal(1.0, match.Coverage);
        }

        [Fact]
        public void RemapPreservesIndicesWhenPngPaletteMatchesGamePalette()
        {
            byte[] paletteData = BuildPalette(1);
            for (int i = 0; i < 128; i++)
            {
                paletteData[(128 + i) * 3] = paletteData[i * 3];
                paletteData[(128 + i) * 3 + 1] = paletteData[i * 3 + 1];
                paletteData[(128 + i) * 3 + 2] = paletteData[i * 3 + 2];
            }

            Palette palette = Palette.FromPalData(paletteData);
            var colors = new List<MediaColor>(256);
            for (int i = 0; i < 256; i++)
            {
                var color = palette.GetColor(i);
                colors.Add(MediaColor.FromRgb((byte)color.Red, (byte)color.Green, (byte)color.Blue));
            }

            var pixels = new byte[256];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = (byte)i;

            var frame = new AnimationPngCodec.ImportedFrame
            {
                Width = 16,
                Height = 16,
                Pixels = pixels,
                Palette = colors
            };

            AnimationPngCodec.PaletteRemapResult result = AnimationPngCodec.RemapToPalette(frame, palette);

            Assert.Equal(pixels, result.Pixels);
            Assert.Equal(0, result.NearestPixels);
        }

        private static byte[] BuildPalette(int variant)
        {
            var palette = new byte[768];
            for (int i = 0; i < 256; i++)
            {
                palette[i * 3] = (byte)(i & 0x3F);
                palette[i * 3 + 1] = (byte)((i >> 2) & 0x3F);
                palette[i * 3 + 2] = variant == 0
                    ? (byte)((i >> 4) & 0x3F)
                    : (byte)0x3F;
            }

            return palette;
        }
    }
}
