using System;
using System.Collections.Generic;
using System.Linq;
using DSunTools.Common.Gpl;

namespace DarkSunRE.Models
{
    public class GPLDocument
    {
        public string Name { get; }
        public string Path { get; set; }
        public string FileName { get; }
        public string ResourceName { get; }

        /// <summary>
        /// MAS master scripts share the GPL byte stream but OpenDS gates
        /// detour repairs to GPL chunks. Keep experimental resizing off for
        /// MAS until that has its own validation.
        /// </summary>
        public bool IsMasterScript { get; }
        public byte[] originalBytes { get; }
        public byte[] newBytes { get; private set; }
        public List<GPLString> decodedStrings { get; set; } = new List<GPLString>();
        public List<TransliterationRule> TransliterationRules { get; set; } = new();

        /// <summary>
        /// Experimental generation mode: shorter translated strings may use
        /// the bytes freed by trimming trailing spaces. When the string ends
        /// at an instruction boundary and at least three spare bytes remain,
        /// a JUMP over the tail keeps the chunk layout unchanged; otherwise
        /// the string is padded back to its original length.
        /// </summary>
        public bool ExperimentalGplStringResize { get; set; }

        /// <summary>
        /// String numbers left unchanged during the last experimental apply
        /// because their translation is longer than the original span.
        /// </summary>
        public List<int> SkippedOverlongStrings { get; } = new();
        public int SkippedOverlongCount => SkippedOverlongStrings.Count;

        /// <summary>Set when the instruction walker could not consume the whole chunk.</summary>
        public string? ParseError { get; private set; }
        public bool ParseAligned { get; private set; }

        public GPLDocument(
            byte[] resourceBytes,
            string name,
            string path = null,
            string fileName = null,
            string resourceName = null,
            List<TransliterationRule> transliterationRules = null)
        {
            Name = name;
            Path = path ?? name;
            FileName = fileName ?? name;
            ResourceName = resourceName ?? name;
            IsMasterScript =
                (name?.IndexOf("MAS", StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
                (resourceName?.IndexOf("MAS", StringComparison.OrdinalIgnoreCase) ?? -1) >= 0;
            TransliterationRules = transliterationRules ?? new List<TransliterationRule>();
            originalBytes = resourceBytes ?? Array.Empty<byte>();
            newBytes = (byte[])originalBytes.Clone();

            decodedStrings = DecodeToGPLStrings(originalBytes);
        }

        public void ApplyStringChanges()
        {
            SkippedOverlongStrings.Clear();
            newBytes = ApplyStringChangesToBytes(
                originalBytes,
                decodedStrings,
                TransliterationRules,
                ExperimentalGplStringResize,
                IsMasterScript,
                SkippedOverlongStrings);
        }

        public void RefreshNewBytesAfterLoadJson()
        {
            ApplyStringChanges();
        }

        // --- Decoding / encoding -------------------------------------------------

        private List<GPLString> DecodeToGPLStrings(byte[] bytes)
        {
            var result = new List<GPLString>();
            if (bytes == null || bytes.Length == 0)
            {
                ParseAligned = true;
                return result;
            }

            GplParseResult parsed = GplChunkParser.Parse(bytes);
            ParseAligned = parsed.Aligned;
            ParseError = parsed.Error;

            int stringIndex = 0;
            foreach (GplStringSpan span in parsed.Strings)
            {
                if (span.SubType == GplStringSubType.Introduce)
                    continue; // INTRODUCE has no editable payload.

                string decoded = span.Text ?? string.Empty;
                var gpl = new GPLString
                {
                    StringNumber = stringIndex++,
                    StartPosition = span.ContentStart,
                    EndPosition = span.ContentLength > 0
                        ? span.ContentStart + span.ContentLength - 1
                        : span.ContentStart - 1,
                    EncodedLength = span.ContentLength,
                    InstructionOffset = span.InstructionOffset,
                    InstructionEnd = span.InstructionEnd,
                    Opcode = span.Opcode,
                    SubType = span.SubType,
                    OriginalString = decoded,
                    NewString = decoded,
                    OriginalBytes = ExtractRange(bytes, span.ContentStart, span.ContentLength),
                    NewBytes = ExtractRange(bytes, span.ContentStart, span.ContentLength),
                };

                result.Add(gpl);
            }

            return result;
        }

        private static byte[] ExtractRange(byte[] bytes, int offset, int count)
        {
            if (bytes == null) return Array.Empty<byte>();
            if (offset < 0) offset = 0;
            if (count <= 0) return Array.Empty<byte>();
            if (offset + count > bytes.Length) count = Math.Max(0, bytes.Length - offset);
            var outb = new byte[count];
            Array.Copy(bytes, offset, outb, 0, count);
            return outb;
        }

        /// <summary>
        /// Check every editable string against the same rules the encoder
        /// uses. The result is empty when the chunk can be written safely.
        /// </summary>
        public IReadOnlyList<GplValidationIssue> Validate()
        {
            var issues = new List<GplValidationIssue>();

            if (!ParseAligned)
            {
                issues.Add(new GplValidationIssue(
                    -1,
                    -1,
                    $"Parser stopped before the end of the chunk: {ParseError ?? "unknown reason"}. " +
                    "Strings after that point may be missing."));
            }

            foreach (GPLString gpl in decodedStrings.Where(s => s != null && s.IsEditable))
            {
                if (!TryPrepareString(
                        gpl,
                        TransliterationRules,
                        originalBytes.Length,
                        ExperimentalGplStringResize,
                        IsMasterScript,
                        out _,
                        out string error))
                {
                    issues.Add(new GplValidationIssue(gpl.StringNumber, gpl.StartPosition, error));
                }
            }

            return issues;
        }

        private static byte[] ApplyStringChangesToBytes(
            byte[] originalBytes,
            List<GPLString> strings,
            List<TransliterationRule> transliterationRules,
            bool allowExperimentalResize,
            bool isMasterScript,
            List<int> skippedOverlong)
        {
            if (originalBytes == null) return Array.Empty<byte>();

            var prepared = new List<PreparedString>();
            foreach (GPLString gpl in strings.Where(s => s != null && s.IsEditable))
            {
                if (!TryPrepareString(
                        gpl,
                        transliterationRules,
                        originalBytes.Length,
                        allowExperimentalResize,
                        isMasterScript,
                        out PreparedString preparedString,
                        out string error))
                {
                    throw new InvalidOperationException(
                        $"GPL string #{gpl.StringNumber} at 0x{gpl.StartPosition:X}: {error}");
                }

                if (preparedString.SkippedOverlong)
                {
                    skippedOverlong.Add(gpl.StringNumber);
                    continue;
                }

                if (preparedString.Changed)
                    prepared.Add(preparedString);
            }

            var result = (byte[])originalBytes.Clone();

            foreach (var group in prepared.GroupBy(item => item.String.InstructionOffset))
            {
                GPLString first = group.First().String;
                int instructionStart = first.InstructionOffset;
                int instructionEnd = first.InstructionEnd;
                int originalLength = instructionEnd - instructionStart;
                if (instructionStart < 0 ||
                    originalLength <= 0 ||
                    instructionEnd > originalBytes.Length)
                {
                    // No usable instruction boundary: keep the original bytes.
                    continue;
                }

                // Rebuild the whole instruction in place. Shortening a string
                // shifts the following operands inside this instruction, but
                // the instruction itself stays at its original address. At the
                // new end a jump skips the unused tail up to the original next
                // instruction. This avoids moving menus or other instructions
                // to a detour area, which the game's handler does not tolerate.
                var rebuilt = new List<byte>(originalLength);
                for (int i = instructionStart; i < instructionEnd; i++)
                    rebuilt.Add(originalBytes[i]);

                foreach (PreparedString item in group
                             .OrderByDescending(entry => entry.String.StartPosition))
                {
                    int relativeStart = item.String.StartPosition - instructionStart;
                    if (relativeStart < 0 ||
                        relativeStart + item.String.EncodedLength > rebuilt.Count)
                    {
                        throw new InvalidOperationException(
                            $"GPL string #{item.String.StringNumber} at 0x{item.String.StartPosition:X}: " +
                            "string span escapes its instruction.");
                    }

                    rebuilt.RemoveRange(relativeStart, item.String.EncodedLength);
                    rebuilt.InsertRange(relativeStart, item.Packed);
                    item.String.NewBytes = item.Packed;
                }

                if (rebuilt.Count == originalLength)
                {
                    for (int i = 0; i < rebuilt.Count; i++)
                        result[instructionStart + i] = rebuilt[i];
                    continue;
                }

                if (rebuilt.Count + 3 <= originalLength && instructionEnd <= 0x7FFF)
                {
                    rebuilt.Add(0x12); // gpl jump over the unused original tail
                    rebuilt.Add((byte)(instructionEnd >> 8));
                    rebuilt.Add((byte)(instructionEnd & 0xFF));
                    while (rebuilt.Count < originalLength)
                        rebuilt.Add(0x31); // EXIT_GPL filler inside the old span

                    for (int i = 0; i < rebuilt.Count; i++)
                        result[instructionStart + i] = rebuilt[i];
                    continue;
                }

                // Too little room for the skip jump (or a >15-bit chunk):
                // leave this instruction exactly as it was.
            }

            return result;
        }

        private sealed class PreparedString
        {
            public GPLString String { get; init; }
            public byte[] Packed { get; init; } = Array.Empty<byte>();
            public byte[] InlineEncoded { get; init; } = Array.Empty<byte>();
            public bool Changed { get; init; }
            public bool SkippedOverlong { get; init; }
            public bool CanInline { get; init; }
        }

        private static bool TryPrepareString(
            GPLString gpl,
            List<TransliterationRule> transliterationRules,
            int chunkLength,
            bool allowExperimentalResize,
            bool isMasterScript,
            out PreparedString preparedString,
            out string error)
        {
            preparedString = new PreparedString { String = gpl };
            error = string.Empty;

            if (isMasterScript)
                allowExperimentalResize = false;

            string originalString = gpl.OriginalString ?? string.Empty;
            string newString = gpl.NewString ?? string.Empty;

            // The rules are stored as "game glyph = displayed character"
            // (the font preview shows them that way), so encoding a
            // Cyrillic translation goes through the reverse map.
            // GPL is 7-bit packed; high-byte aliases are only valid for TEXT/NAME resources.
            newString = GplTransliteration.EncodeToGameCharset(
                newString,
                transliterationRules?
                    .Where(rule => rule != null && (rule.From?.Length != 1 || rule.From[0] <= 0x7F))
                    .Select(rule => new GplTransliterationRule(rule.From ?? string.Empty, rule.To ?? string.Empty))
                    .ToList());
            string candidate = allowExperimentalResize
                ? TrimExperimentalTrailingSpaces(newString)
                : newString;
            gpl.NewSize = candidate.Length;

            if (string.Equals(originalString, candidate, StringComparison.Ordinal))
                return true;

            for (int i = 0; i < candidate.Length; i++)
            {
                char bad = candidate[i];
                if (bad <= 0x7F) continue;

                error = $"character U+{(int)bad:X4} '{bad}' has no 7-bit mapping. " +
                        "Add a transliteration rule (game glyph=displayed character).";
                return false;
            }

            int encodedLength = gpl.EncodedLength;
            if (encodedLength <= 0 && gpl.OriginalBytes != null)
                encodedLength = gpl.OriginalBytes.Length;
            if (encodedLength <= 0 && gpl.EndPosition >= gpl.StartPosition)
                encodedLength = gpl.EndPosition - gpl.StartPosition + 1;
            if (encodedLength <= 0)
                encodedLength = GplStringCodec.PackedLength(originalString.Length);

            if (gpl.StartPosition < 0 || gpl.StartPosition + encodedLength > chunkLength)
            {
                error = $"span 0x{gpl.StartPosition:X}+{encodedLength} is outside the chunk.";
                return false;
            }

            // If the only excess is the one semantic trailing space we kept,
            // drop that space rather than leaving the whole string untranslated.
            if (candidate.Length > originalString.Length &&
                candidate.EndsWith(" ", StringComparison.Ordinal) &&
                candidate.Length - 1 == originalString.Length)
            {
                candidate = candidate.Substring(0, candidate.Length - 1);
                gpl.NewSize = candidate.Length;
            }

            int minimal = GplStringCodec.PackedLength(candidate.Length);
            if (candidate.Length > originalString.Length)
            {
                if (allowExperimentalResize)
                {
                    preparedString = new PreparedString
                    {
                        String = gpl,
                        SkippedOverlong = true
                    };
                    return true;
                }

                error = $"length {candidate.Length} > original {originalString.Length}; " +
                        "resizing a GPL string beyond its original span is not supported.";
                return false;
            }

            try
            {
                if (minimal == encodedLength)
                {
                    byte[] packed = GplStringCodec.PackCompressed(candidate, encodedLength);
                    preparedString = new PreparedString
                    {
                        String = gpl,
                        Packed = packed,
                        InlineEncoded = packed,
                        Changed = true,
                        CanInline = true
                    };
                    return true;
                }

                if (candidate.Length == originalString.Length)
                {
                    error = $"span is {encodedLength} bytes but {candidate.Length} characters need {minimal}. " +
                            "The span metadata does not match the string.";
                    return false;
                }

                if (!allowExperimentalResize)
                {
                    error = $"length {candidate.Length} != original {originalString.Length}; " +
                            "fixed-length mode refuses to resize a span. " +
                            "Use a translation of the same character count (pad with spaces if needed).";
                    return false;
                }

                int spareBytes = encodedLength - minimal;
                bool endsAtInstructionBoundary = gpl.InstructionEnd > 0 &&
                    gpl.InstructionEnd < chunkLength &&
                    gpl.InstructionEnd == gpl.StartPosition + encodedLength;

                if (endsAtInstructionBoundary &&
                    spareBytes >= 3 &&
                    gpl.InstructionEnd <= 0x7FFF)
                {
                    byte[] packed = GplStringCodec.PackCompressed(candidate, minimal);
                    byte[] inline = new byte[encodedLength];
                    Array.Fill(inline, (byte)0x31); // EXIT_GPL filler
                    Buffer.BlockCopy(packed, 0, inline, 0, packed.Length);
                    inline[minimal] = 0x12; // gpl jump
                    inline[minimal + 1] = (byte)(gpl.InstructionEnd >> 8);
                    inline[minimal + 2] = (byte)(gpl.InstructionEnd & 0xFF);
                    preparedString = new PreparedString
                    {
                        String = gpl,
                        Packed = packed,
                        InlineEncoded = inline,
                        Changed = true,
                        CanInline = true
                    };
                    return true;
                }

                int instructionLength = gpl.InstructionEnd - gpl.InstructionOffset;
                if (!endsAtInstructionBoundary &&
                    instructionLength >= 3 &&
                    gpl.InstructionEnd > gpl.InstructionOffset &&
                    gpl.InstructionEnd <= chunkLength &&
                    gpl.InstructionEnd <= 0x7FFF)
                {
                    preparedString = new PreparedString
                    {
                        String = gpl,
                        Packed = GplStringCodec.PackCompressed(candidate, minimal),
                        Changed = true,
                        CanInline = false
                    };
                    return true;
                }

                // Too small to host a jump: keep the safe padded representation.
                string padded = candidate.PadRight(originalString.Length, ' ');
                if (GplStringCodec.PackedLength(padded.Length) != encodedLength)
                {
                    error = $"span is {encodedLength} bytes but the padded string needs " +
                            $"{GplStringCodec.PackedLength(padded.Length)}. " +
                            "The span metadata does not match the string.";
                    return false;
                }

                byte[] paddedPacked = GplStringCodec.PackCompressed(padded, encodedLength);
                preparedString = new PreparedString
                {
                    String = gpl,
                    Packed = paddedPacked,
                    InlineEncoded = paddedPacked,
                    Changed = true,
                    CanInline = true
                };
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Remove padding spaces from the right. A non-breaking space is the
        /// explicit marker for a meaningful space between sentences.
        /// </summary>
        private static string TrimExperimentalTrailingSpaces(string text)
        {
            string value = text ?? string.Empty;

            // Ordinary trailing spaces are padding in the translation JSON and
            // must disappear. A non-breaking space is the explicit marker for
            // a meaningful space between sentences: it is converted to one
            // ordinary trailing space and kept.
            if (value.EndsWith("\u00A0", StringComparison.Ordinal))
                return value.TrimEnd(' ', '\u00A0') + " ";

            return value.TrimEnd(' ');
        }
    }

    public sealed record GplValidationIssue(int StringNumber, int StartPosition, string Message);
}
