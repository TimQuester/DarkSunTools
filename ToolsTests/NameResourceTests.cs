using System;
using System.Collections.Generic;
using System.Linq;
using DarkSunRE.Models;
using Xunit;

namespace Dsun.Common.Tests
{
    public class NameResourceTests
    {
        private static NameResource Single(
            string name,
            string path = "",
            ushort index = 0,
            byte flag = 0)
        {
            var resource = new NameResource();
            resource.Entries.Add(new NameEntry
            {
                MainName = name,
                Path = path,
                Index = index,
                Flag = flag
            });
            return resource;
        }

        [Fact]
        public void NameRecordKeepsFixed25ByteSizeForLongName()
        {
            // The engine addresses NAME records as NAME + index*25.
            NameResource resource = Single(
                new string('A', NameResource.MaxNameLength),
                "te\\NAMEIX\\*.oda",
                216,
                255);

            byte[] data = resource.SaveToBytes();

            Assert.Equal(25, data.Length);
        }

        [Fact]
        public void LongNameIsStoredWholeAndPathIsDropped()
        {
            string name = new string('A', NameResource.MaxNameLength);
            NameResource resource = Single(name, "te\\NAMEIX\\*.oda", 216, 255);

            byte[] data = resource.SaveToBytes();
            var reloaded = new NameResource();
            reloaded.LoadFromBytes(data);

            Assert.Single(reloaded.Entries);
            Assert.Equal(name, reloaded.Entries[0].MainName);
            Assert.Equal(string.Empty, reloaded.Entries[0].Path);
            Assert.Equal((ushort)216, reloaded.Entries[0].Index);
            Assert.Equal((byte)255, reloaded.Entries[0].Flag);
            Assert.Equal(25, data.Length);
            Assert.Equal((ushort)216, BitConverter.ToUInt16(data, 22));
            Assert.Equal(255, data[24]);
        }

        [Fact]
        public void ShortNameKeepsItsOriginalPath()
        {
            NameResource resource = Single("Sling", "te\\NAMEIX\\*.oda", 216, 255);

            byte[] data = resource.SaveToBytes();
            var reloaded = new NameResource();
            reloaded.LoadFromBytes(data);

            Assert.Equal("Sling", reloaded.Entries[0].MainName);
            Assert.Equal("te\\NAMEIX\\*.oda", reloaded.Entries[0].Path);
        }

        [Fact]
        public void PathTailIsKeptWhenNameNeedsMoreRoom()
        {
            string name = new string('B', 15);
            NameResource resource = Single(name, "abcdefghij", 243, 128);

            byte[] data = resource.SaveToBytes();
            var reloaded = new NameResource();
            reloaded.LoadFromBytes(data);

            Assert.Equal(name, reloaded.Entries[0].MainName);
            Assert.Equal("efghij", reloaded.Entries[0].Path);
            Assert.Equal(25, data.Length);
        }

        [Fact]
        public void NameLongerThanTheEngineLimitIsRejected()
        {
            NameResource resource = Single(new string('C', NameResource.MaxNameLength + 1));

            InvalidOperationException error = Assert.Throws<InvalidOperationException>(
                () => resource.SaveToBytes());

            Assert.Contains("25-byte NAME record", error.Message);
        }

        [Fact]
        public void MultipleRecordsStayAlignedTo25Bytes()
        {
            var resource = new NameResource();
            resource.Entries.Add(new NameEntry { MainName = "Sling", Path = "x", Index = 1, Flag = 2 });
            resource.Entries.Add(new NameEntry { MainName = new string('D', NameResource.MaxNameLength), Index = 3, Flag = 4 });
            resource.Entries.Add(new NameEntry { MainName = "Bow", Path = "late\\NAMEIX\\*.oda", Index = 5, Flag = 6 });

            byte[] data = resource.SaveToBytes();
            var reloaded = new NameResource();
            reloaded.LoadFromBytes(data);

            Assert.Equal(75, data.Length);
            Assert.Equal(3, reloaded.Entries.Count);
            Assert.Equal(new[] { "Sling", new string('D', NameResource.MaxNameLength), "Bow" },
                reloaded.Entries.Select(entry => entry.MainName).ToArray());
            Assert.Equal(new ushort[] { 1, 3, 5 }, reloaded.Entries.Select(entry => entry.Index).ToArray());
            Assert.Equal(new byte[] { 2, 4, 6 }, reloaded.Entries.Select(entry => entry.Flag).ToArray());
        }
    }
}
