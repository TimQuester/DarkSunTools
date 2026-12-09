using DarkSunRE.Models;
using DarkSunRE.Services;
using System.Collections.Generic;
using Xunit;

namespace ToolsTests
{
    public class DataRecordCodecTests
    {
        [Fact]
        public void EncodesAndDecodesWithProjectTransliterationRules()
        {
            var rules = new List<TransliterationRule>
            {
                new() { From = "A", To = "А" },
                new() { From = "R", To = "Р" },
                new() { From = "N", To = "М" },
                new() { From = "P", To = "О" }
            };

            byte[] encoded = DataRecordCodec.Encode("АРМОР", 32, rules);
            Assert.Equal("ARNPR", System.Text.Encoding.ASCII.GetString(encoded, 0, 5));
            Assert.Equal("АРМОР", DataRecordCodec.Decode(encoded, 0, encoded.Length, rules));
        }

        [Fact]
        public void NameCapacityLeavesRoomForNulTerminator()
        {
            byte[] encoded = DataRecordCodec.Encode(new string('X', 31), 32, null);
            Assert.Equal(32, encoded.Length);
            Assert.Equal(0, encoded[31]);
        }
    }
}
