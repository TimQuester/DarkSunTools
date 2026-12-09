using DarkSunRE.Models;
using DSunTools.Common.Gff;
using DSunTools.Common.Image;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DarkSunRE.Services
{
    /// <summary>
    /// Headless export of every image resource in one GFF container.
    /// The CLI entry point is <c>DarkSunRE.exe --export-images file.gff temp</c>.
    /// </summary>
    public static class GraphicsExportService
    {
        public sealed class Result
        {
            public int ImageResources { get; set; }
            public int PngFiles { get; set; }
            public List<string> Errors { get; } = new();
        }

        public static Result ExportAll(string gffPath, string outputDirectory)
        {
            if (string.IsNullOrWhiteSpace(gffPath))
                throw new ArgumentException("GFF path is required.", nameof(gffPath));
            if (string.IsNullOrWhiteSpace(outputDirectory))
                throw new ArgumentException("Output directory is required.", nameof(outputDirectory));

            gffPath = Path.GetFullPath(gffPath);
            outputDirectory = Path.GetFullPath(outputDirectory);
            if (!File.Exists(gffPath))
                throw new FileNotFoundException("GFF file not found.", gffPath);

            Directory.CreateDirectory(outputDirectory);
            GffFile gff = GffFile.Create(File.ReadAllBytes(gffPath));
            var palettes = LoadPalettes(gff);
            var result = new Result();

            foreach (ResourceDescriptor descriptor in gff.DescribeResources())
            {
                string tag = descriptor.Tag.Trim();
                ResourceTagInfo classification = ResourceCatalog.Classify(descriptor.Tag);
                if (classification.Type != ResourceType.Image)
                    continue;

                byte[] data;
                try
                {
                    data = gff.GetResourceData(descriptor.Tag, descriptor.Number);
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"{tag}-{descriptor.Number}: {ex.Message}");
                    continue;
                }

                Palette palette = ChoosePalette(palettes, descriptor.Number);
                if (palette == null)
                {
                    result.Errors.Add($"{tag}-{descriptor.Number}: no PAL resource in the container");
                    continue;
                }

                IReadOnlyList<ImageFrame> frames;
                try
                {
                    frames = tag == "CMAT"
                        ? BmaReader.Read(data).Frames
                        : ImageReading.ExtractFrames(data);
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"{tag}-{descriptor.Number}: {ex.Message}");
                    continue;
                }

                result.ImageResources++;
                string baseName = Sanitize($"{tag}-{descriptor.Number}");
                for (int i = 0; i < frames.Count; i++)
                {
                    ImageFrame frame = frames[i];
                    string path = Path.Combine(outputDirectory, $"{baseName}_{i:D3}.png");
                    try
                    {
                        AnimationPngCodec.ExportFrame(
                            path,
                            frame.GetPixels(),
                            frame.Width,
                            frame.Height,
                            palette,
                            frame.GetAlphaMask());
                        result.PngFiles++;
                    }
                    catch (Exception ex)
                    {
                        result.Errors.Add($"{tag}-{descriptor.Number}[{i}]: {ex.Message}");
                    }
                }
            }

            return result;
        }

        private static List<PaletteEntry> LoadPalettes(GffFile gff)
        {
            var palettes = new List<PaletteEntry>();
            foreach (ResourceDescriptor descriptor in gff.DescribeResources())
            {
                if (ResourceCatalog.Classify(descriptor.Tag).Type != ResourceType.Palette)
                    continue;

                try
                {
                    byte[] data = gff.GetResourceData(descriptor.Tag, descriptor.Number);
                    if (data.Length == 768)
                        palettes.Add(new PaletteEntry(descriptor.Number, Palette.FromPalData(data)));
                }
                catch
                {
                    // Skip damaged palette entries; the remaining PAL set is
                    // still enough to export the rest of the container.
                }
            }
            return palettes;
        }

        private static Palette ChoosePalette(List<PaletteEntry> palettes, int resourceNumber)
        {
            // Same-numbered PAL is the game's convention (BMP-11011 ->
            // PAL-11011). For resources without an exact match, PAL-1000 is
            // the common default; otherwise use the first palette.
            PaletteEntry same = palettes.FirstOrDefault(p => p.Number == resourceNumber);
            if (same != null)
                return same.Palette;

            PaletteEntry fallback = palettes.FirstOrDefault(p => p.Number == 1000);
            return fallback?.Palette ?? palettes.FirstOrDefault()?.Palette;
        }

        private static string Sanitize(string name)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars())
                name = name.Replace(invalid, '_');
            return string.IsNullOrWhiteSpace(name) ? "image" : name;
        }

        private sealed record PaletteEntry(int Number, Palette Palette);
    }
}
