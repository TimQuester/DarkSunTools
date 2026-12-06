using DarkSunRE.Models;
using DarkSunRE.ViewModels;
using DSunTools.Common.Gff;
using DSunTools.Common.Image;
using DSunTools.Common.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DarkSunRE.Services
{
    public sealed class ResourceFolderImportResult
    {
        public int Imported { get; set; }
        public int Skipped { get; set; }
        public List<string> Errors { get; } = new();
    }

    /// <summary>
    /// Looks for asset folders named after the GFF file (for example
    /// "Resource" for RESOURCE.GFF or "Cine" for CINE.GFF) under the modified
    /// game path and the JSON folder. Supported names:
    ///   TAG-N.png / TAG-N_000.png, TAG-N.txt, TAG-N.json
    /// The import happens before Generate new file builds the GFF.
    /// </summary>
    public static class ResourceFolderImporter
    {
        public static ResourceFolderImportResult Import(
            Project project,
            ResourceFile file,
            GffFile gff)
        {
            var result = new ResourceFolderImportResult();
            if (project == null || file?.Resources == null)
                return result;

            var folders = GetFolders(project, file.Name).ToList();

            foreach (string folder in folders)
            {
                foreach (ResourceInfo resource in file.Resources)
                {
                    string prefix = $"{resource.Tag.Trim()}-{resource.Number}";
                    var candidates = Directory.GetFiles(folder)
                        .Where(path =>
                        {
                            string name = Path.GetFileNameWithoutExtension(path);
                            return string.Equals(name, prefix, StringComparison.OrdinalIgnoreCase) ||
                                   name.StartsWith(prefix + "_", StringComparison.OrdinalIgnoreCase);
                        })
                        .ToList();
                    if (candidates.Count == 0)
                        continue;

                    try
                    {
                        if ((resource.Type == ResourceType.Image || resource.Type == ResourceType.Animation) &&
                            candidates.Any(path => string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase)))
                        {
                            byte[] original = gff.GetResourceData(resource.Tag, resource.Number);
                            byte[] current = resource.ModifiedData ?? original;
                            byte[] imported = ImportImage(project, file, resource, current, candidates);
                            if (imported != null)
                            {
                                resource.ModifiedData = imported;
                                resource.IsModified = true;
                                result.Imported++;
                            }
                            else
                            {
                                result.Skipped++;
                            }
                        }
                        else if (resource.Type == ResourceType.Text &&
                                 candidates.Any(path => string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase)))
                        {
                            string path = candidates.First(candidate =>
                                string.Equals(Path.GetExtension(candidate), ".txt", StringComparison.OrdinalIgnoreCase));
                            resource.ModifiedData = Encoding.Latin1.GetBytes(File.ReadAllText(path, Encoding.Latin1));
                            resource.IsModified = true;
                            result.Imported++;
                        }
                        else if (candidates.Any(path => string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase)))
                        {
                            string path = candidates.First(candidate =>
                                string.Equals(Path.GetExtension(candidate), ".json", StringComparison.OrdinalIgnoreCase));
                            if (ImportInterfaceJson(gff, resource, path))
                            {
                                resource.IsModified = true;
                                result.Imported++;
                            }
                            else
                            {
                                result.Skipped++;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        result.Errors.Add($"{resource.Tag.Trim()}-{resource.Number}: {ex.Message}");
                    }
                }
            }

            // UI JSON is the saved state of the WIND/BUTN editors. Apply it after
            // the asset folders: importing an ICON in a new size also shifts the
            // owning buttons/window items, and if the JSON (which already holds
            // those shifted values) were applied first, every generation would
            // move the buttons once more and the menus would drift off-screen.
            foreach (string folder in folders)
            {
                // Accept the old folder-based ui.json files as a migration aid.
                string legacyUiJson = Path.Combine(folder, InterfaceJsonStore.LegacyFileName);
                if (!File.Exists(legacyUiJson))
                    continue;

                try
                {
                    result.Imported += InterfaceJsonStore.Apply(project, file, legacyUiJson);
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"{InterfaceJsonStore.LegacyFileName}: {ex.Message}");
                }
            }

            string combinedUiJson = InterfaceJsonStore.GetPath(project, file);
            if (!string.IsNullOrWhiteSpace(combinedUiJson) && File.Exists(combinedUiJson))
            {
                try
                {
                    result.Imported += InterfaceJsonStore.Apply(project, file, combinedUiJson);
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"{Path.GetFileName(combinedUiJson)}: {ex.Message}");
                }
            }

            return result;
        }

        private static IEnumerable<string> GetFolders(Project project, string fileName)
        {
            string stem = Path.GetFileNameWithoutExtension(fileName);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // The tool keeps its asset folders (Resource, Cine, Glyphs) next to
            // the .dsproj file, which is not one of the configured game paths.
            string projectFolder = null;
            if (!string.IsNullOrWhiteSpace(project.ProjectFilePath))
                projectFolder = Path.GetDirectoryName(project.ProjectFilePath);
            if (string.IsNullOrWhiteSpace(projectFolder) && !string.IsNullOrWhiteSpace(project.JsonFolderPath))
                projectFolder = Path.GetDirectoryName(project.JsonFolderPath);

            foreach (string root in new[] { project.ModifiedGamePath, project.JsonFolderPath, project.OriginalGamePath, projectFolder })
            {
                if (string.IsNullOrWhiteSpace(root))
                    continue;
                string folder = Path.Combine(root, stem);
                if (Directory.Exists(folder) && seen.Add(folder))
                    yield return folder;
            }
        }

        private static byte[] ImportImage(
            Project project,
            ResourceFile file,
            ResourceInfo resource,
            byte[] current,
            IReadOnlyList<string> candidates)
        {
            string prefix = $"{resource.Tag.Trim()}-{resource.Number}";
            var pngs = candidates
                .Where(path => string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
                .Select(path => new
                {
                    Path = path,
                    Number = ParseFrameNumber(Path.GetFileNameWithoutExtension(path), prefix)
                })
                .OrderBy(entry => entry.Number)
                .ToList();

            if (pngs.Count == 0)
                return null;

            var imported = pngs.Select(entry => AnimationPngCodec.ImportFrame(entry.Path)).ToList();
            int width = imported[0].Width;
            int height = imported[0].Height;
            if (imported.Any(frame => frame.Width != width || frame.Height != height))
                throw new InvalidDataException("Imported PNG frames have different dimensions.");

            var gff = GffFile.Create(file.Data);
            string resourceTag = resource.Tag.Trim();
            bool cinematic = file.Resources.Any(candidate =>
                string.Equals(candidate.Tag?.Trim(), "BMA", StringComparison.Ordinal) ||
                string.Equals(candidate.Tag?.Trim(), "ACF", StringComparison.Ordinal));
            // BMP stills in CINE.GFF may use the BMA frame codec, but they are
            // single-frame stills, not the BMA animation with the same numeric
            // id. Only real BMA resources own an ACF timeline; consulting
            // ACF-3 for BMP-3 incorrectly expects all of BMA-3's frames.
            bool bma = resourceTag == "CMAT" ||
                       resourceTag == "BMA" ||
                       (resourceTag == "BMP" && cinematic);

            // CINE stills are shown with whatever palette the preceding ACF
            // script left active, so PAL-1000/first PAL can be wrong (for
            // example BMP-10 and BMP-11 use PAL-8). The exported PNG carries
            // the colors that were visible in the editor; pick the PAL chunk
            // that matches those colors best before remapping.
            Palette palette = resourceTag == "BMP" && cinematic
                ? FindBestPalette(file, gff, imported)
                : null;
            palette ??= FindPalette(file);
            // Cinematics switch palettes during playback (the ACF script holds
            // the palette timeline). Use the per-frame palettes when the ACF
            // provides them, otherwise fall back to the single PAL chunk.
            IReadOnlyList<Palette> framePalettes = resourceTag == "BMA"
                ? GetFramePalettes(file, gff, resource.Number)
                : null;
            if (palette == null && (framePalettes == null || framePalettes.Count == 0))
                throw new InvalidDataException("No PAL palette is available for automatic image import.");

            var pixels = new List<byte[]>();
            var masks = new List<System.Collections.BitArray?>();
            for (int i = 0; i < imported.Count; i++)
            {
                var frame = imported[i];
                Palette targetPalette = framePalettes != null && framePalettes.Count > 0
                    ? framePalettes[Math.Min(i, framePalettes.Count - 1)]
                    : palette;
                pixels.Add(AnimationPngCodec.RemapToPalette(frame, targetPalette).Pixels);
                masks.Add(frame.AlphaMask);
            }

            byte[] encoded;
            if (bma)
            {
                BmaAnimation currentAnimation = BmaReader.Read(current);
                if (width != currentAnimation.Width || height != currentAnimation.Height)
                    throw new InvalidDataException("BMA/CMAT frame dimensions cannot be changed by an image import.");

                // The ACF timeline is authoritative for the container/frame
                // layout, and it stores each container's byte size. Both have
                // to be kept in sync with the re-encoded BMA stream, exactly
                // like the animation editor does.
                ResourceInfo acfResource = resourceTag == "BMA"
                    ? file.Resources.FirstOrDefault(candidate =>
                        string.Equals(candidate.Tag?.Trim(), "ACF", StringComparison.Ordinal) &&
                        candidate.Number == resource.Number)
                    : null;
                byte[] acfData = null;
                if (acfResource != null)
                    acfData = acfResource.ModifiedData ?? gff.GetResourceData(acfResource.Tag, acfResource.Number);

                IReadOnlyList<int> containerLayout = null;
                if (acfData != null)
                {
                    var acfSegments = AcfSegmentPatcher.ReadSegments(acfData);
                    if (acfSegments.Count > 0)
                    {
                        containerLayout = acfSegments.Select(segment => segment.FrameCount).ToList();
                        int expectedFrames = containerLayout.Sum();
                        if (pixels.Count > expectedFrames)
                        {
                            // More PNGs than the timeline expects: keep the
                            // timeline length, ignore the extra tail frames.
                            pixels.RemoveRange(expectedFrames, pixels.Count - expectedFrames);
                        }
                        else if (pixels.Count < expectedFrames)
                        {
                            throw new InvalidDataException(
                                $"The ACF timeline expects {expectedFrames} frames, but only {pixels.Count} PNG frame(s) were found.");
                        }
                    }
                }

                IReadOnlyList<int> layout = containerLayout ??
                    currentAnimation.Containers.Select(container => container.FrameCount).ToList();
                encoded = BmaWriter.Write(pixels, width, height, layout);

                if (acfData != null)
                {
                    BmaAnimation encodedAnimation = BmaReader.Read(encoded);
                    var segments = encodedAnimation.Containers
                        .Select((container, index) => new AcfSegmentInfo(index, container.FrameCount, container.Size))
                        .ToList();
                    acfResource.ModifiedData = AcfSegmentPatcher.RebuildSegments(acfData, segments);
                    acfResource.IsModified = true;
                }
            }
            else
            {
                encoded = BitmapContainerWriter.Write(pixels, width, height, masks);
                if (resource.Tag.Trim() == "ICON")
                {
                    // old dimensions come from decoding the current chunk
                    var oldFrames = ImageReading.ExtractFrames(current);
                    ButtonSizeSyncService.ApplyIconSizeChange(
                        project,
                        file,
                        resource,
                        oldFrames[0].Width,
                        oldFrames[0].Height,
                        width,
                        height);
                }
            }

            return encoded;
        }

        /// <summary>
        /// Replays the ACF palette timeline of the cinematics up to (and
        /// including) the given BMA number, mirroring the animation editor:
        /// most cinematics inherit the palette left by the previous one.
        /// </summary>
        private static IReadOnlyList<Palette> GetFramePalettes(ResourceFile file, GffFile gff, int animationNumber)
        {
            var acfResources = (file.Resources ?? new List<ResourceInfo>())
                .Where(resource => string.Equals(resource.Tag?.Trim(), "ACF", StringComparison.Ordinal))
                .OrderBy(resource => resource.Number)
                .ToList();
            if (acfResources.Count == 0)
                return null;

            Func<int, Palette> resolvePalette = paletteId =>
            {
                ResourceInfo paletteResource = file.Resources.FirstOrDefault(resource =>
                    string.Equals(resource.Tag?.Trim(), "PAL", StringComparison.Ordinal) &&
                    resource.Number == paletteId);
                if (paletteResource == null)
                    return null;

                byte[] paletteData = gff.GetResourceData(paletteResource.Tag, paletteResource.Number);
                return paletteData != null && paletteData.Length == 768
                    ? Palette.FromPalData(paletteData)
                    : null;
            };

            byte[] activePalette = null;
            AcfPaletteTimeline targetTimeline = null;
            foreach (ResourceInfo acfResource in acfResources.Where(resource => resource.Number <= animationNumber))
            {
                byte[] acfData = acfResource.ModifiedData ?? gff.GetResourceData(acfResource.Tag, acfResource.Number);
                AcfPaletteTimeline timeline = AcfPaletteTimelineReader.Read(acfData, activePalette, resolvePalette);
                if (timeline.FinalPaletteData != null)
                    activePalette = timeline.FinalPaletteData;
                if (acfResource.Number == animationNumber)
                    targetTimeline = timeline;
            }

            if (targetTimeline == null)
                return null;
            if (targetTimeline.FramePalettes.Count > 0)
                return targetTimeline.FramePalettes;
            if (targetTimeline.FinalPalette != null)
                return new[] { targetTimeline.FinalPalette };
            return null;
        }

        private static Palette FindPalette(ResourceFile file)
        {            ResourceInfo paletteResource = file.Resources.FirstOrDefault(resource =>
                resource.Tag == "PAL " && resource.Number == 1000)
                ?? file.Resources.FirstOrDefault(resource => resource.Tag == "PAL ");
            if (paletteResource == null)
                return null;

            var gff = GffFile.Create(file.Data);
            byte[] data = gff.GetResourceData(paletteResource.Tag, paletteResource.Number);
            return data.Length == 768 ? Palette.FromPalData(data) : null;
        }

        /// <summary>
        /// Pick the PAL chunk whose colors cover the imported still best. The
        /// original palette of a cinematic still is not necessarily PAL-1 or
        /// PAL-1000; the PNG palette records the colors that were actually
        /// visible, so an exact-color vote is stable even when the user edited
        /// the picture and introduced a few new colors.
        /// </summary>
        private static Palette FindBestPalette(
            ResourceFile file,
            GffFile gff,
            IReadOnlyList<AnimationPngCodec.ImportedFrame> frames)
        {
            if (frames == null || frames.Count == 0)
                return null;

            var paletteResources = file.Resources
                .Where(resource => string.Equals(resource.Tag?.Trim(), "PAL", StringComparison.Ordinal))
                .ToList();
            if (paletteResources.Count == 0)
                return null;

            var colorWeights = new Dictionary<int, int>();
            foreach (AnimationPngCodec.ImportedFrame frame in frames)
            {
                for (int i = 0; i < frame.Pixels.Length; i++)
                {
                    int index = frame.Pixels[i];
                    if (index >= frame.Palette.Count)
                        continue;

                    var color = frame.Palette[index];
                    int key = (color.R << 16) | (color.G << 8) | color.B;
                    colorWeights.TryGetValue(key, out int weight);
                    colorWeights[key] = weight + 1;
                }
            }

            Palette best = null;
            long bestScore = -1;
            foreach (ResourceInfo resource in paletteResources)
            {
                byte[] data = resource.ModifiedData ?? gff.GetResourceData(resource.Tag, resource.Number);
                if (data == null || data.Length != 768)
                    continue;

                Palette candidate = Palette.FromPalData(data);
                var candidateColors = new HashSet<int>();
                for (int i = 0; i < 256; i++)
                {
                    var color = candidate.GetColor(i);
                    candidateColors.Add((color.Red << 16) | (color.Green << 8) | color.Blue);
                }

                long score = 0;
                foreach (var pair in colorWeights)
                {
                    if (candidateColors.Contains(pair.Key))
                        score += pair.Value;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            return bestScore > 0 ? best : null;
        }

        private static bool ImportInterfaceJson(GffFile gff, ResourceInfo resource, string path)
        {
            InterfaceResourceJson dto = JsonSerializer.Deserialize<InterfaceResourceJson>(File.ReadAllText(path));
            if (dto == null)
                return false;

            byte[] data = resource.ModifiedData ?? gff.GetResourceData(resource.Tag, resource.Number);
            if (string.Equals(resource.Tag.Trim(), "WIND", StringComparison.Ordinal))
            {
                WindResource window = WindResource.Parse(data);
                foreach (InterfaceItemJson item in dto.Items ?? new())
                {
                    WindItem target = window.FindItem(item.Tag, item.Id);
                    if (target != null)
                    {
                        target.X = item.X;
                        target.Y = item.Y;
                    }
                }
                resource.ModifiedData = window.Build();
                return true;
            }

            if (string.Equals(resource.Tag.Trim(), "BUTN", StringComparison.Ordinal))
            {
                ButnResource button = ButnResource.Parse(data);
                foreach (InterfaceFieldJson field in dto.Fields ?? new())
                {
                    if (!int.TryParse(field.Value, out int value))
                        continue;
                    switch (field.Name)
                    {
                        case "Width": button.Width = value; break;
                        case "Height": button.Height = value; break;
                        case "IconX": button.IconX = value; break;
                        case "IconY": button.IconY = value; break;
                        case "TextX": button.TextX = value; break;
                        case "TextY": button.TextY = value; break;
                        case "IconId": button.IconId = (uint)value; break;
                        case "Hotkey": button.Hotkey = (byte)value; break;
                    }
                }
                InterfaceFieldJson text = dto.Fields?.FirstOrDefault(field =>
                    string.Equals(field.Name, "Text", StringComparison.OrdinalIgnoreCase));
                if (text != null)
                {
                    string newText = text.Value ?? string.Empty;
                    if (!string.Equals(button.Text, newText, StringComparison.Ordinal))
                        button.Text = newText;
                }
                resource.ModifiedData = button.Build();
                return true;
            }

            return false;
        }

        private static int ParseFrameNumber(string name, string prefix)
        {
            string suffix = name.Length > prefix.Length ? name.Substring(prefix.Length) : string.Empty;
            Match match = Regex.Match(suffix, @"^_(\d+)$");
            return match.Success ? int.Parse(match.Groups[1].Value) : 0;
        }
    }
}
