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

                bool changed = false;
                if (item.Length >= 1 && entry.Length != item.Length)
                {
                    // The JSON records the slot length as exported from the
                    // reference executable; use it so the save reproduces the
                    // same byte range (the scanner may see a different length
                    // when translated text ends earlier than the original).
                    if (entry.Length > item.Length)
                        entry.ZeroTailLength = entry.Length - item.Length;
                    entry.Length = item.Length;
                    changed = true;
                }

                string text = item.TranslatedText ?? string.Empty;
                if (!string.Equals(entry.Text, text, StringComparison.Ordinal))
                {
                    entry.Text = text;
                    changed = true;
                }

                if (changed)
                    applied++;
            }

            return applied;
        }

        /// <summary>
        /// Two byte fixes that live outside the string table. They are applied
        /// after all strings have been written (see EXE_PATCH_SPEC.md). The
        /// "+" patch is optional: the editor exposes it as a checkbox because
        /// it depends on the redrawn "&amp;" glyph in the font.
        /// </summary>
        private static readonly (int Offset, byte OldValue, byte NewValue, string Comment, bool OptionalPlusPatch)[] FixedPatches =
        {
            (0x497D3, 0x44, 0x65, "0x497D3: одиночная 'D' -> 'e'", false),
            (0x497D5, 0x2B, 0x26, "0x497D5: одиночный '+' -> '&'", true)
        };

        /// <summary>
        /// Loads the strings and decodes them for editing (game charset ->
        /// display characters with the project's transliteration table).
        /// </summary>
        public static IReadOnlyList<ExeStringEntry> LoadForEditing(
            string exePath,
            IEnumerable<GplTransliterationRule>? rules)
        {
            var entries = Load(exePath).ToList();
            foreach (ExeStringEntry entry in entries)
                entry.Initialize(GplTransliteration.DecodeToDisplay(entry.OriginalText, rules));
            return entries;
        }

        /// <summary>
        /// Loads the strings for editing and takes the "original" column from
        /// the untouched executable (<paramref name="originalExePath"/>), so
        /// the editor shows the real source text instead of the translation
        /// stored in the working file.
        /// </summary>
        public static IReadOnlyList<ExeStringEntry> LoadForEditing(
            string exePath,
            string originalExePath,
            IEnumerable<GplTransliterationRule>? rules)
        {
            var entries = LoadForEditing(exePath, rules).ToList();
            if (string.IsNullOrWhiteSpace(originalExePath) || !File.Exists(originalExePath))
                return entries;
            if (string.Equals(
                    Path.GetFullPath(exePath),
                    Path.GetFullPath(originalExePath),
                    StringComparison.OrdinalIgnoreCase))
                return entries;

            var originalTexts = Load(originalExePath)
                .GroupBy(entry => entry.Offset)
                .ToDictionary(group => group.Key, group => group.First().OriginalText);

            foreach (ExeStringEntry entry in entries)
            {
                if (originalTexts.TryGetValue(entry.Offset, out string? text))
                    entry.OriginalText = text;
            }

            return entries;
        }

        /// <summary>
        /// Applies <c>DSUN_texts.json</c> to the executable and then the two
        /// fixed byte patches. The JSON is the source of truth for the text.
        /// </summary>
        public static ExeSaveResult ApplyJson(
            string exePath,
            string jsonPath,
            IEnumerable<GplTransliterationRule>? rules,
            bool applyPlusPatch = true)
        {
            ExeStringsExport? import;
            using (var stream = new FileStream(jsonPath, FileMode.Open, FileAccess.Read))
                import = JsonSerializer.Deserialize<ExeStringsExport>(stream);
            if (import?.Strings == null || import.Strings.Count == 0)
                throw new InvalidOperationException($"Файл {Path.GetFileName(jsonPath)} не содержит строк.");

            var entries = new List<ExeStringEntry>(import.Strings.Count);
            byte[] source = File.ReadAllBytes(exePath);
            foreach (ExeStringEntryExport? item in import.Strings)
            {
                if (item == null || item.Length < 1)
                    continue;

                var entry = new ExeStringEntry
                {
                    Offset = item.Offset,
                    Length = item.Length,
                    OriginalText = item.OriginalText ?? string.Empty
                };

                // The JSON records the slot length as scanned from the
                // reference build. When the translated text ended earlier than
                // in the source executable, the reference also zeroed the rest
                // of the original slot; reproduce that here.
                int sourceSlot = GetSlotLength(source, item.Offset);
                if (sourceSlot > item.Length)
                    entry.ZeroTailLength = sourceSlot - item.Length;

                entry.Initialize(item.TranslatedText ?? string.Empty);
                entries.Add(entry);
            }

            return Save(exePath, entries, rules, applyPlusPatch);
        }

        /// <summary>
        /// Writes every string (not only the edited ones) padded with spaces to
        /// <c>Length - 1</c> bytes and terminated with NUL, then applies the two
        /// fixed byte patches. The file is never resized; edits are idempotent.
        /// </summary>
        public static ExeSaveResult Save(
            string exePath,
            IEnumerable<ExeStringEntry> entries,
            IEnumerable<GplTransliterationRule>? rules,
            bool applyPlusPatch = true)
        {
            var list = (entries ?? Enumerable.Empty<ExeStringEntry>()).ToList();
            byte[] bytes = File.ReadAllBytes(exePath);

            var encoded = new List<(ExeStringEntry Entry, byte[] Data)>(list.Count);
            foreach (ExeStringEntry entry in list)
            {
                if (entry.Length < 1 || entry.Offset < 0 || entry.Offset + entry.Length > bytes.Length)
                {
                    throw new InvalidOperationException(
                        $"Строка 0x{entry.Offset:X} (длина {entry.Length}) выходит за пределы файла.");
                }

                byte[] data = Encode(entry, rules);
                int capacity = entry.Length - 1;
                if (data.Length > capacity)
                {
                    throw new InvalidOperationException(
                        $"Строка «{entry.OriginalText}» (0x{entry.Offset:X}) не влезает: " +
                        $"{data.Length} символов, а в EXE под неё отведено {capacity}.");
                }

                encoded.Add((entry, data));
            }

            int stringsChanged = 0;
            foreach (var (entry, data) in encoded)
            {
                int capacity = entry.Length - 1;
                var region = new byte[entry.Length];
                for (int i = 0; i < capacity; i++)
                    region[i] = (byte)' ';
                Array.Copy(data, 0, region, 0, data.Length);
                region[capacity] = 0;

                int tail = Math.Max(0, entry.ZeroTailLength);
                if (entry.Offset + entry.Length + tail > bytes.Length)
                    tail = Math.Max(0, bytes.Length - entry.Offset - entry.Length);

                bool differs = false;
                for (int i = 0; i < region.Length; i++)
                {
                    if (bytes[entry.Offset + i] != region[i])
                    {
                        differs = true;
                        break;
                    }
                }

                if (!differs)
                {
                    for (int i = 0; i < tail; i++)
                    {
                        if (bytes[entry.Offset + entry.Length + i] != 0)
                        {
                            differs = true;
                            break;
                        }
                    }
                }

                if (!differs)
                    continue;

                Array.Copy(region, 0, bytes, entry.Offset, region.Length);
                if (tail > 0)
                    Array.Clear(bytes, entry.Offset + entry.Length, tail);
                stringsChanged++;
            }

            int patchesChanged = 0;
            foreach (var patch in FixedPatches)
            {
                if (patch.OptionalPlusPatch && !applyPlusPatch)
                    continue;

                if (patch.Offset < 0 || patch.Offset >= bytes.Length)
                {
                    throw new InvalidOperationException(
                        $"Патч {patch.Comment}: адрес 0x{patch.Offset:X} вне файла.");
                }

                byte current = bytes[patch.Offset];
                if (current == patch.NewValue)
                    continue;
                if (current != patch.OldValue)
                {
                    throw new InvalidOperationException(
                        $"Патч {patch.Comment}: ожидалось 0x{patch.OldValue:X2} или 0x{patch.NewValue:X2}, " +
                        $"а по адресу 0x{patch.Offset:X} лежит 0x{current:X2}.");
                }

                bytes[patch.Offset] = patch.NewValue;
                patchesChanged++;
            }

            var result = new ExeSaveResult
            {
                StringsChanged = stringsChanged,
                StringsTotal = list.Count,
                PatchesChanged = patchesChanged
            };

            if (stringsChanged == 0 && patchesChanged == 0)
                return result;

            string backupPath = exePath + ".bak";
            if (!File.Exists(backupPath))
                File.Copy(exePath, backupPath);

            File.WriteAllBytes(exePath, bytes);
            return result;
        }

        private static byte[] Encode(ExeStringEntry entry, IEnumerable<GplTransliterationRule>? rules)
        {
            string gameText = GplTransliteration.EncodeToGameCharset(entry.Text, rules);
            if (gameText.Any(character => character > byte.MaxValue || character == '\0'))
            {
                throw new InvalidOperationException(
                    $"Строка «{entry.OriginalText}» (0x{entry.Offset:X}) содержит символ, " +
                    "который нельзя записать в однобайтовую кодировку игры.");
            }

            return Encoding.Latin1.GetBytes(gameText);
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

        /// <summary>
        /// Length of the printable NUL-terminated string at <paramref name="offset"/>
        /// in the source file, including its terminator (0 when there is none).
        /// </summary>
        private static int GetSlotLength(byte[] bytes, int offset)
        {
            if (offset < 0 || offset >= bytes.Length || !IsPrintable(bytes[offset]))
                return 0;

            int index = offset;
            while (index < bytes.Length && IsPrintable(bytes[index]))
                index++;

            return index < bytes.Length && bytes[index] == 0 ? index - offset + 1 : 0;
        }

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
