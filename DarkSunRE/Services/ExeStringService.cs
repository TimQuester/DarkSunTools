using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using DarkSunRE.Models;
using DSunTools.Common.Gpl;

namespace DarkSunRE.Services
{
    /// <summary>
    /// Reads every NUL-terminated printable string from DSUN.EXE and writes
    /// translated text back in place. The engine keeps direct pointers to
    /// these strings, so a replacement must not be longer than the original
    /// (shorter text is padded with NULs).
    /// </summary>
    public static class ExeStringService
    {
        public static IReadOnlyList<ExeStringEntry> Load(string exePath)
        {
            byte[] bytes = File.ReadAllBytes(exePath);
            GetImageLayout(bytes, out int headerSize, out int imageLength);
            HashSet<int> referenced = CollectReferencedOffsets(bytes, headerSize, imageLength);

            var entries = new List<ExeStringEntry>();
            int index = 0;
            while (index < bytes.Length)
            {
                if (!IsPrintable(bytes[index]) || (index > 0 && IsPrintable(bytes[index - 1])))
                {
                    index++;
                    continue;
                }

                int start = index;
                while (index < bytes.Length && IsPrintable(bytes[index]))
                    index++;

                int length = index - start;
                if (index >= bytes.Length || bytes[index] != 0 || length < 2 || !ContainsLetter(bytes, start, length))
                    continue;

                string text = Encoding.Latin1.GetString(bytes, start, length);
                bool isImage = start >= headerSize && start - headerSize < imageLength;
                var entry = new ExeStringEntry
                {
                    Offset = start,
                    Length = length + 1,
                    OriginalText = text,
                    Referenced = isImage && referenced.Contains(start - headerSize),
                    IsImage = isImage
                };
                entry.Initialize(text);
                entries.Add(entry);

                index++;
            }

            return entries;
        }

        /// <summary>File name used by the text exports of this executable.</summary>
        public static string GetJsonFileName(string exePath)
            => Path.GetFileNameWithoutExtension(exePath) + "_texts.json";

        /// <summary>
        /// Writes the strings to the project JSON folder in the same shape as
        /// the other text exports: original text as stored, translation in
        /// display form.
        /// </summary>
        public static void ExportJson(string jsonPath, string exePath, IEnumerable<ExeStringEntry> entries)
        {
            var export = new ExeStringsExport
            {
                Executable = Path.GetFileName(exePath),
                ExportDate = DateTime.Now
            };

            foreach (ExeStringEntry entry in entries ?? Enumerable.Empty<ExeStringEntry>())
            {
                export.Strings.Add(new ExeStringEntryExport
                {
                    Offset = entry.Offset,
                    Length = entry.Length,
                    OriginalText = entry.OriginalText,
                    TranslatedText = entry.Text,
                    Referenced = entry.Referenced
                });
            }

            string directory = Path.GetDirectoryName(jsonPath);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            using var stream = new FileStream(jsonPath, FileMode.Create, FileAccess.Write);
            JsonSerializer.Serialize(stream, export, new JsonSerializerOptions { WriteIndented = true });
        }

        /// <summary>
        /// Applies translations from a JSON produced by <see cref="ExportJson"/>.
        /// Records are matched by offset and length, so a JSON for another
        /// executable revision cannot overwrite unrelated bytes.
        /// </summary>
        public static int ImportJson(string jsonPath, IEnumerable<ExeStringEntry> entries)
        {
            using var stream = new FileStream(jsonPath, FileMode.Open, FileAccess.Read);
            ExeStringsExport? import = JsonSerializer.Deserialize<ExeStringsExport>(stream);
            if (import?.Strings == null || import.Strings.Count == 0)
                return 0;

            var byOffset = (entries ?? Enumerable.Empty<ExeStringEntry>())
                .GroupBy(entry => entry.Offset)
                .ToDictionary(group => group.Key, group => group.First());

            int applied = 0;
            foreach (ExeStringEntryExport? item in import.Strings)
            {
                if (item == null || !byOffset.TryGetValue(item.Offset, out ExeStringEntry? entry))
                    continue;
                if (item.Length != entry.Length)
                    continue;
                if (string.Equals(entry.Text, item.TranslatedText, StringComparison.Ordinal))
                    continue;

                entry.Text = item.TranslatedText ?? string.Empty;
                applied++;
            }

            return applied;
        }

        public static int Save(
            string exePath,
            IEnumerable<ExeStringEntry> entries,
            IEnumerable<GplTransliterationRule>? rules)
        {
            var changed = (entries ?? Enumerable.Empty<ExeStringEntry>())
                .Where(entry => entry.IsDirty)
                .ToList();
            if (changed.Count == 0)
                return 0;

            byte[] bytes = File.ReadAllBytes(exePath);
            var encoded = new List<(ExeStringEntry Entry, byte[] Data)>();
            foreach (ExeStringEntry entry in changed)
            {
                string gameText = GplTransliteration.EncodeToGameCharset(entry.Text, rules);
                if (gameText.Any(character => character > byte.MaxValue || character == '\0'))
                {
                    throw new InvalidOperationException(
                        $"Строка «{entry.OriginalText}» (0x{entry.Offset:X}) содержит символ, " +
                        "который нельзя записать в однобайтовую кодировку игры.");
                }

                byte[] data = Encoding.Latin1.GetBytes(gameText);
                if (data.Length + 1 > entry.Length)
                {
                    throw new InvalidOperationException(
                        $"Строка «{entry.OriginalText}» (0x{entry.Offset:X}) не влезает: " +
                        $"{data.Length} символов, а в EXE под неё отведено {entry.Length - 1}.");
                }

                encoded.Add((entry, data));
            }

            string backupPath = exePath + ".bak";
            if (!File.Exists(backupPath))
                File.Copy(exePath, backupPath);

            foreach (var (entry, data) in encoded)
            {
                Array.Clear(bytes, entry.Offset, entry.Length);
                Array.Copy(data, 0, bytes, entry.Offset, data.Length);
            }

            File.WriteAllBytes(exePath, bytes);
            return encoded.Count;
        }

        private static void GetImageLayout(byte[] bytes, out int headerSize, out int imageLength)
        {
            headerSize = 0;
            imageLength = 0;
            if (bytes.Length < 0x1C || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
                return;

            int lastPageBytes = BitConverter.ToUInt16(bytes, 2);
            int pages = BitConverter.ToUInt16(bytes, 4);
            int headerParagraphs = BitConverter.ToUInt16(bytes, 8);
            headerSize = headerParagraphs * 16;
            int fileImageSize = (pages - 1) * 512 + lastPageBytes;
            imageLength = Math.Max(0, fileImageSize - headerSize);
        }

        private static HashSet<int> CollectReferencedOffsets(byte[] bytes, int headerSize, int imageLength)
        {
            var referenced = new HashSet<int>();
            if (imageLength <= 0)
                return referenced;

            int end = Math.Min(bytes.Length, headerSize + imageLength) - 3;
            for (int position = headerSize; position < end; position++)
            {
                uint value = BitConverter.ToUInt32(bytes, position);
                int offset = (int)(value & 0xFFFF);
                int segment = (int)(value >> 16);
                if (segment == 0)
                    continue;

                long linear = (long)segment * 16 + offset;
                if (linear >= 0 && linear < imageLength)
                    referenced.Add((int)linear);
            }

            return referenced;
        }

        private static bool IsPrintable(byte value) => value >= 0x20 && value <= 0x7E;

        private static bool ContainsLetter(byte[] bytes, int start, int length)
        {
            for (int i = 0; i < length; i++)
            {
                byte value = bytes[start + i];
                if ((value >= (byte)'A' && value <= (byte)'Z') || (value >= (byte)'a' && value <= (byte)'z'))
                    return true;
            }

            return false;
        }
    }
}
