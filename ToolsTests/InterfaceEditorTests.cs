using DarkSunRE.Models;
using DarkSunRE.ViewModels;
using DSunTools.Common.UI;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace Dsun.Common.Tests
{
    /// <summary>
    /// The WIND editor keeps game values in "Original" columns and the editable
    /// values in "New" columns. Reopening a resource must show the saved values,
    /// not fall back to the game values.
    /// </summary>
    public class InterfaceEditorTests
    {
        [Fact]
        public void WindEditorReopensWithSavedCoordinates()
        {
            byte[] original = BuildWindow(newX: 94, newY: 70);
            ResourceInfo resource = new ResourceInfo { Tag = "WIND", Number = 3000 };
            var file = new ResourceFile
            {
                Name = "RESOURCE.GFF",
                FullPath = "RESOURCE.GFF",
                Data = Array.Empty<byte>(),
                Resources = new List<ResourceInfo> { resource }
            };
            var project = new Project();

            InterfaceResourceViewModel editor = new InterfaceResourceViewModel(null);
            editor.Initialize(project, file, resource, original, original);

            InterfaceItemViewModel item = Assert.Single(editor.Items);
            Assert.Equal((short)94, item.X);
            Assert.Equal((short)70, item.Y);
            Assert.False(editor.IsModified);

            item.X = 80;
            item.Y = 60;
            Assert.True(editor.IsModified);

            editor.Save();

            Assert.NotNull(resource.ModifiedData);
            Assert.False(editor.IsModified);
            WindItem saved = WindResource.Parse(resource.ModifiedData).FindItem("BUTN", 2048);
            Assert.NotNull(saved);
            Assert.Equal((short)80, saved.X);
            Assert.Equal((short)60, saved.Y);

            // Close the tab and open the resource again: the editor must load
            // the current (saved) coordinates into the editable columns while
            // still showing the untouched game values in the original columns.
            InterfaceResourceViewModel reopened = new InterfaceResourceViewModel(null);
            reopened.Initialize(project, file, resource, original, resource.ModifiedData);

            InterfaceItemViewModel reopenedItem = Assert.Single(reopened.Items);
            Assert.Equal((short)80, reopenedItem.X);
            Assert.Equal((short)60, reopenedItem.Y);
            Assert.Equal((short)94, reopenedItem.OriginalX);
            Assert.Equal((short)70, reopenedItem.OriginalY);
            Assert.False(reopened.IsModified);

            // A second save must keep the previously stored X and only write
            // the newly changed Y.
            reopenedItem.Y = 61;
            reopened.Save();

            WindItem savedAgain = WindResource.Parse(resource.ModifiedData).FindItem("BUTN", 2048);
            Assert.NotNull(savedAgain);
            Assert.Equal((short)80, savedAgain.X);
            Assert.Equal((short)61, savedAgain.Y);
        }

        private static byte[] BuildWindow(short newX, short newY)
        {
            var bytes = new byte[261 + 30];
            Encoding.ASCII.GetBytes("WIND").CopyTo(bytes, 0);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), 3000);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(243), 1);

            int item = 261;
            Encoding.ASCII.GetBytes("BUTN").CopyTo(bytes, item + 4);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(item + 8), 2048);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(item + 12), newX);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(item + 14), newY);
            return bytes;
        }

        [Fact]
        public void ButtonEditorReopensWithSavedFields()
        {
            byte[] original = BuildButton(width: 127, height: 12);
            ResourceInfo resource = new ResourceInfo { Tag = "BUTN", Number = 2048 };
            var file = new ResourceFile
            {
                Name = "RESOURCE.GFF",
                FullPath = "RESOURCE.GFF",
                Data = Array.Empty<byte>(),
                Resources = new List<ResourceInfo> { resource }
            };
            var project = new Project();

            InterfaceResourceViewModel editor = new InterfaceResourceViewModel(null);
            editor.Initialize(project, file, resource, original, original);

            Assert.Equal("127", Field(editor, "Width").Value);
            Field(editor, "Width").Value = "160";
            Assert.True(editor.IsModified);

            editor.Save();

            InterfaceResourceViewModel reopened = new InterfaceResourceViewModel(null);
            reopened.Initialize(project, file, resource, original, resource.ModifiedData);

            Assert.Equal("160", Field(reopened, "Width").Value);
            Assert.Equal("127", Field(reopened, "Width").OriginalValue);
            Assert.Equal("12", Field(reopened, "Height").Value);
            Assert.False(reopened.IsModified);
        }

        private static InterfaceFieldViewModel Field(InterfaceResourceViewModel editor, string name)
        {
            return editor.Fields.Single(field => field.Name == name);
        }

        private static byte[] BuildButton(short width, short height)
        {
            var bytes = new byte[110];
            Encoding.ASCII.GetBytes("BUTN").CopyTo(bytes, 0);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), 2048);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(40), width);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(42), height);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(100), 2048);
            return bytes;
        }
    }
}
