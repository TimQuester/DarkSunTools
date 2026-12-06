using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DarkSunRE.Models;
using DarkSunRE.Services;
using DSunTools.Common.Gff;
using DSunTools.Common.Image;
using Xunit;

namespace Dsun.Common.Tests
{
    public class ResourceFolderImporterTests
    {
        [Fact]
        public void BmpStillIgnoresSameNumberedAcfTimeline()
        {
            string root = CreateTempProject();
            try
            {
                byte[] wrongPaletteData = BuildPalette(0);
                byte[] paletteData = BuildPalette(1);
                Palette palette = Palette.FromPalData(paletteData);
                byte[] still = BuildFrame(320, 200, 1);
                byte[][] animationFrames = Enumerable.Range(0, 13)
                    .Select(index => BuildFrame(320, 200, index + 2))
                    .ToArray();
                byte[] bmpData = BmaWriter.Write(new[] { still }, 320, 200);
                byte[] bmaData = BmaWriter.Write(animationFrames, 320, 200, new[] { 13 });
                BmaAnimation bma = BmaReader.Read(bmaData);
                byte[] acfData = BuildAcf((0, 13, bma.Containers[0].Size));

                byte[] gffBytes = BuildGff(
                    ("PAL ", 1, wrongPaletteData),
                    ("PAL ", 8, paletteData),
                    ("BMP ", 3, bmpData),
                    ("BMA ", 3, bmaData),
                    ("ACF ", 3, acfData));
                ResourceFile file = BuildResourceFile(gffBytes);
                ResourceInfo bmp = file.Resources.Single(resource => resource.Tag == "BMP " && resource.Number == 3);
                ResourceInfo acf = file.Resources.Single(resource => resource.Tag == "ACF " && resource.Number == 3);

                AnimationPngCodec.ExportFrame(
                    Path.Combine(root, "Cine", "BMP-3_000.png"),
                    still,
                    320,
                    200,
                    palette);

                var project = new Project
                {
                    ProjectName = "test",
                    ModifiedGamePath = root,
                    ProjectFilePath = Path.Combine(root, "test.dsproj")
                };

                ResourceFolderImportResult result = ResourceFolderImporter.Import(
                    project, file, GffFile.Create(gffBytes));

                Assert.Empty(result.Errors);
                Assert.Equal(1, result.Imported);
                Assert.NotNull(bmp.ModifiedData);
                BmaAnimation imported = BmaReader.Read(bmp.ModifiedData!);
                Assert.Single(imported.Frames);
                Assert.Equal(320, imported.Width);
                Assert.Equal(200, imported.Height);
                Assert.Equal(still, imported.Frames[0].GetPixels());

                // The BMP still shares its number with BMA-3 and ACF-3, but it
                // is not part of that animation. ACF-3 must stay untouched.
                Assert.False(acf.IsModified);
                Assert.Null(acf.ModifiedData);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void BmpStillWithoutCinematicScriptsUsesStandardContainer()
        {
            string root = CreateTempProject();
            try
            {
                byte[] paletteData = BuildPalette();
                Palette palette = Palette.FromPalData(paletteData);
                byte[] still = BuildFrame(320, 200, 4);
                byte[] bmpData = BmaWriter.Write(new[] { still }, 320, 200);
                byte[] gffBytes = BuildGff(
                    ("PAL ", 1, paletteData),
                    ("BMP ", 3, bmpData));
                ResourceFile file = BuildResourceFile(gffBytes);
                ResourceInfo bmp = file.Resources.Single(resource => resource.Tag == "BMP " && resource.Number == 3);

                AnimationPngCodec.ExportFrame(
                    Path.Combine(root, "Cine", "BMP-3_000.png"),
                    still,
                    320,
                    200,
                    palette);

                var project = new Project
                {
                    ProjectName = "test",
                    ModifiedGamePath = root,
                    ProjectFilePath = Path.Combine(root, "test.dsproj")
                };

                ResourceFolderImportResult result = ResourceFolderImporter.Import(
                    project, file, GffFile.Create(gffBytes));

                Assert.Empty(result.Errors);
                Assert.Equal(1, result.Imported);
                Assert.NotNull(bmp.ModifiedData);
                Assert.Equal(
                    BitmapContainerWriter.Write(new[] { still }, 320, 200),
                    bmp.ModifiedData);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void BmaAnimationKeepsAcfSegmentLayout()
        {
            string root = CreateTempProject();
            try
            {
                byte[] paletteData = BuildPalette();
                Palette palette = Palette.FromPalData(paletteData);
                byte[][] frames = Enumerable.Range(0, 3)
                    .Select(index => BuildFrame(16, 16, index + 3))
                    .ToArray();
                byte[] bmaData = BmaWriter.Write(frames, 16, 16, new[] { 2, 1 });
                BmaAnimation bma = BmaReader.Read(bmaData);
                byte[] acfData = BuildAcf(
                    (0, 2, bma.Containers[0].Size),
                    (1, 1, bma.Containers[1].Size));

                byte[] gffBytes = BuildGff(
                    ("PAL ", 1, paletteData),
                    ("BMA ", 3, bmaData),
                    ("ACF ", 3, acfData));
                ResourceFile file = BuildResourceFile(gffBytes);
                ResourceInfo bmaResource = file.Resources.Single(resource => resource.Tag == "BMA " && resource.Number == 3);
                ResourceInfo acf = file.Resources.Single(resource => resource.Tag == "ACF " && resource.Number == 3);

                for (int i = 0; i < frames.Length; i++)
                {
                    AnimationPngCodec.ExportFrame(
                        Path.Combine(root, "Cine", $"BMA-3_{i:000}.png"),
                        frames[i],
                        16,
                        16,
                        palette);
                }

                var project = new Project
                {
                    ProjectName = "test",
                    ModifiedGamePath = root,
                    ProjectFilePath = Path.Combine(root, "test.dsproj")
                };

                ResourceFolderImportResult result = ResourceFolderImporter.Import(
                    project, file, GffFile.Create(gffBytes));

                Assert.Empty(result.Errors);
                Assert.Equal(1, result.Imported);
                Assert.NotNull(bmaResource.ModifiedData);
                BmaAnimation imported = BmaReader.Read(bmaResource.ModifiedData!);
                Assert.Equal(3, imported.Frames.Count);
                Assert.Equal(new[] { 2, 1 }, imported.Containers.Select(container => container.FrameCount));

                Assert.True(acf.IsModified);
                Assert.NotNull(acf.ModifiedData);
                var segments = AcfSegmentPatcher.ReadSegments(acf.ModifiedData!);
                Assert.Equal(new[] { 2, 1 }, segments.Select(segment => segment.FrameCount));
                Assert.Equal(
                    imported.Containers.Select(container => container.Size),
                    segments.Select(segment => segment.ByteSize));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static string CreateTempProject()
        {
            string root = Path.Combine(
                AppContext.BaseDirectory,
                "importer-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "Cine"));
            return root;
        }

        private static ResourceFile BuildResourceFile(byte[] gffBytes)
        {
            GffFile gff = GffFile.Create(gffBytes);
            var resources = gff.DescribeResources()
                .Select(descriptor =>
                {
                    ResourceTagInfo info = ResourceCatalog.Classify(descriptor.Tag);
                    return new ResourceInfo
                    {
                        Tag = descriptor.Tag,
                        Number = descriptor.Number,
                        Offset = descriptor.Offset,
                        Size = descriptor.Size,
                        Type = info.Type,
                        Group = info.Group,
                        DisplayName = info.DisplayName,
                        Description = info.Description
                    };
                })
                .ToList();

            return new ResourceFile
            {
                Name = "CINE.GFF",
                Data = gffBytes,
                Resources = resources
            };
        }

        private static byte[] BuildPalette(int variant = 0)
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

        private static byte[] BuildFrame(int width, int height, int seed)
        {
            var frame = new byte[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    // Large flat blocks keep the BMA keyframe well below the
                    // 64 KB container limit while still changing per frame.
                    frame[y * width + x] = (byte)((x / 16 + (y / 16) * 5 + seed * 11) & 0xFF);
                }
            }

            return frame;
        }

        private static byte[] BuildAcf(params (int Index, int Frames, int Size)[] segments)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            foreach (var segment in segments)
            {
                writer.Write((ushort)((0x01 << 8) | (4 * 2)));
                writer.Write((ushort)segment.Index);
                writer.Write((ushort)segment.Frames);
                writer.Write((ushort)segment.Size);
            }

            writer.Write((ushort)0x0002);
            return stream.ToArray();
        }

        private static byte[] BuildGff(params (string Tag, int Number, byte[] Data)[] chunks)
        {
            var groups = chunks.GroupBy(chunk => chunk.Tag).ToList();
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(new byte[28]);

            var entries = new List<(string Tag, int Number, int Offset, int Size)>();
            foreach (var chunk in chunks)
            {
                int offset = (int)stream.Position;
                writer.Write(chunk.Data);
                entries.Add((chunk.Tag, chunk.Number, offset, chunk.Data.Length));
            }

            int indexStart = (int)stream.Position;
            writer.Write(new byte[8]);
            writer.Write((short)groups.Count);
            foreach (var group in groups)
            {
                writer.Write(Encoding.ASCII.GetBytes(group.Key.PadRight(4).Substring(0, 4)));
                var groupEntries = entries.Where(entry => entry.Tag == group.Key).ToList();
                writer.Write(groupEntries.Count);
                foreach (var entry in groupEntries)
                {
                    writer.Write(entry.Number);
                    writer.Write(entry.Offset);
                    writer.Write(entry.Size);
                }
            }

            writer.Flush();
            byte[] bytes = stream.ToArray();
            BitConverter.GetBytes(indexStart).CopyTo(bytes, 12);
            return bytes;
        }
    }
}
