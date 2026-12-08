using System;
using System.Collections.Generic;
using System.Linq;
using DarkSunRE.Models;
using DSunTools.Common.Gpl;
using Xunit;

namespace Dsun.Common.Tests
{
    public class GplExperimentalResizeTests
    {
        [Fact]
        public void ExperimentalModeShortensStringWithJumpOverTail()
        {
            byte[] chunk = BuildLogChunk("ABCDEFGHIJ");
            var document = new GPLDocument(chunk, "test")
            {
                ExperimentalGplStringResize = true
            };

            document.decodedStrings.Single().NewString = "Hi";
            document.ApplyStringChanges();

            Assert.Equal(chunk.Length, document.newBytes.Length);
            GplParseResult parsed = GplChunkParser.Parse(document.newBytes);
            Assert.True(parsed.Aligned, parsed.Error);
            Assert.Equal("Hi", parsed.Strings.Single().Text);

            int newPackedLength = GplStringCodec.PackedLength(2);
            int jumpOffset = 2 + newPackedLength;
            Assert.Equal(0x12, document.newBytes[jumpOffset]);
            int target = (document.newBytes[jumpOffset + 1] << 8) |
                         document.newBytes[jumpOffset + 2];
            Assert.Equal(chunk.Length - 1, target);
        }

        [Fact]
        public void FixedLengthModeStillRejectsShorterString()
        {
            byte[] chunk = BuildLogChunk("ABCDEFGHIJ");
            var document = new GPLDocument(chunk, "test");

            document.decodedStrings.Single().NewString = "Hi";

            Assert.Throws<InvalidOperationException>(() => document.ApplyStringChanges());
        }

        [Fact]
        public void ExperimentalModeKeepsOneSemanticTrailingSpace()
        {
            byte[] chunk = BuildLogChunk("ABCDEFGHIJ");
            var document = new GPLDocument(chunk, "test")
            {
                ExperimentalGplStringResize = true
            };

            document.decodedStrings.Single().NewString = "Hi\u00A0";
            document.ApplyStringChanges();

            GplParseResult parsed = GplChunkParser.Parse(document.newBytes);
            Assert.True(parsed.Aligned, parsed.Error);
            Assert.Equal("Hi ", parsed.Strings.Single().Text);
        }

        [Fact]
        public void ExperimentalModeRebuildsInstructionWhenStringIsNotLastOperand()
        {
            byte[] chunk = BuildPrintStringChunk("ABCDEFGHIJ");
            var document = new GPLDocument(chunk, "test")
            {
                ExperimentalGplStringResize = true
            };

            document.decodedStrings.Single().NewString = "AB";
            document.ApplyStringChanges();

            Assert.Equal(0, document.SkippedOverlongCount);
            Assert.Equal(chunk.Length, document.newBytes.Length);
            GplParseResult parsed = GplChunkParser.Parse(document.newBytes);
            Assert.True(parsed.Aligned, parsed.Error);
            Assert.Contains(parsed.Strings, span => span.Text == "AB");
        }

        [Fact]
        public void ExperimentalModeSkipsStringLongerThanOriginal()
        {
            byte[] chunk = BuildLogChunk("ABCDEFGHIJ");
            var document = new GPLDocument(chunk, "test")
            {
                ExperimentalGplStringResize = true
            };

            document.decodedStrings.Single().NewString = "ABCDEFGHIJK";
            document.ApplyStringChanges();

            Assert.Equal(1, document.SkippedOverlongCount);
            Assert.Equal(chunk, document.newBytes);
            GplParseResult parsed = GplChunkParser.Parse(document.newBytes);
            Assert.Equal("ABCDEFGHIJ", parsed.Strings.Single().Text);
        }

        [Fact]
        public void ExperimentalModeDropsTrailingSpaceToFitOriginalLength()
        {
            byte[] chunk = BuildLogChunk("ABCDEFGHIJ");
            var document = new GPLDocument(chunk, "test")
            {
                ExperimentalGplStringResize = true
            };

            document.decodedStrings.Single().NewString = "ABCDEFGHIJ ";
            document.ApplyStringChanges();

            Assert.Equal(0, document.SkippedOverlongCount);
            Assert.Equal(chunk, document.newBytes);
        }

        [Fact]
        public void ExperimentalModePadsWhenJumpDoesNotFit()
        {
            byte[] chunk = BuildLogChunk("AB");
            var document = new GPLDocument(chunk, "test")
            {
                ExperimentalGplStringResize = true
            };

            document.decodedStrings.Single().NewString = string.Empty;
            document.ApplyStringChanges();

            Assert.Equal(chunk.Length, document.newBytes.Length);
            GplParseResult parsed = GplChunkParser.Parse(document.newBytes);
            Assert.True(parsed.Aligned, parsed.Error);
            Assert.Equal("  ", parsed.Strings.Single().Text);
        }

        private static byte[] BuildPrintStringChunk(string text)
        {
            int payloadLength = GplStringCodec.PackedLength(text.Length);
            byte[] payload = GplStringCodec.PackCompressed(text, payloadLength);
            var chunk = new List<byte> { 0x4F, 0x92, 0x05 };
            chunk.AddRange(payload);
            chunk.Add(0x00); // second parameter: Immediate14 0
            chunk.Add(0x00);
            chunk.Add(0x67); // following instruction
            return chunk.ToArray();
        }

        private static byte[] BuildLogChunk(string text)
        {
            int payloadLength = GplStringCodec.PackedLength(text.Length);
            byte[] payload = GplStringCodec.PackCompressed(text, payloadLength);
            var chunk = new byte[2 + payload.Length + 1];
            chunk[0] = 0x2C; // gpl log
            chunk[1] = 0x05; // compressed string
            Array.Copy(payload, 0, chunk, 2, payload.Length);
            chunk[^1] = 0x67; // gpl endif, a following instruction
            return chunk;
        }
    }
}
