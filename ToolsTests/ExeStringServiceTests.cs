using System;
using System.IO;
using System.Linq;
using System.Text;
using DarkSunRE.Models;
using DarkSunRE.Services;
using Xunit;

namespace Dsun.Common.Tests
{
    public class ExeStringServiceTests
    {
        private static string CreateSyntheticExe()
        {
            // 32-byte MZ header, image starts at 0x20. A (offset, segment)
            // far pointer at image offset 0 points at "Wooden" (linear 0x10).
            const int headerSize = 32;
            byte[] image = new byte[16 + "Wooden\0Psionic\0".Length];
            image[0] = 0x00; // pointer offset  0x0000
            image[1] = 0x00;
            image[2] = 0x01; // pointer segment 0x0001 -> linear 0x10
            image[3] = 0x00;
            Encoding.ASCII.GetBytes("Wooden\0Psionic\0").CopyTo(image, 16);

            byte[] file = new byte[headerSize + image.Length];
            file[0] = (byte)'M';
            file[1] = (byte)'Z';
            int size = file.Length;
            BitConverter.GetBytes((ushort)(size % 512)).CopyTo(file, 2);
            BitConverter.GetBytes((ushort)((size + 511) / 512)).CopyTo(file, 4);
            BitConverter.GetBytes((ushort)2).CopyTo(file, 8); // 2 paragraphs = 32 bytes
            image.CopyTo(file, headerSize);

            string path = Path.Combine(Path.GetTempPath(), "dsun-test-" + Guid.NewGuid().ToString("N") + ".exe");
            File.WriteAllBytes(path, file);
            return path;
        }

        [Fact]
        public void LoadFindsStringsAndTheirPointers()
        {
            string path = CreateSyntheticExe();
            try
            {
                var entries = ExeStringService.Load(path);

                ExeStringEntry wooden = entries.Single(entry => entry.OriginalText == "Wooden");
                ExeStringEntry psionic = entries.Single(entry => entry.OriginalText == "Psionic");

                Assert.Equal(48, wooden.Offset);
                Assert.Equal(7, wooden.Length);
                Assert.True(wooden.Referenced);
                Assert.False(psionic.Referenced);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void SaveReplacesStringInPlaceAndKeepsTheRest()
        {
            string path = CreateSyntheticExe();
            string backup = path + ".bak";
            try
            {
                var entries = ExeStringService.Load(path);
                ExeStringEntry wooden = entries.Single(entry => entry.OriginalText == "Wooden");
                wooden.Text = "Derevo";

                int written = ExeStringService.Save(path, entries, null);

                Assert.Equal(1, written);
                byte[] bytes = File.ReadAllBytes(path);
                Assert.Equal("Derevo", Encoding.ASCII.GetString(bytes, 48, 6));
                Assert.Equal(0, bytes[54]);
                Assert.Equal("Psionic", Encoding.ASCII.GetString(bytes, 55, 7));
                Assert.True(File.Exists(backup));
            }
            finally
            {
                File.Delete(path);
                if (File.Exists(backup))
                    File.Delete(backup);
            }
        }

        [Fact]
        public void SaveRejectsTextLongerThanTheOriginal()
        {
            string path = CreateSyntheticExe();
            try
            {
                var entries = ExeStringService.Load(path);
                entries.Single(entry => entry.OriginalText == "Wooden").Text = "DerevoX";

                InvalidOperationException error = Assert.Throws<InvalidOperationException>(
                    () => ExeStringService.Save(path, entries, null));

                Assert.Contains("не влезает", error.Message);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void SaveWithoutEditsTouchesNothing()
        {
            string path = CreateSyntheticExe();
            try
            {
                byte[] before = File.ReadAllBytes(path);
                var entries = ExeStringService.Load(path);

                int written = ExeStringService.Save(path, entries, null);

                Assert.Equal(0, written);
                Assert.Equal(before, File.ReadAllBytes(path));
                Assert.False(File.Exists(path + ".bak"));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void JsonExportImportRoundTripsTranslations()
        {
            string path = CreateSyntheticExe();
            string json = Path.Combine(Path.GetTempPath(), "dsun-test-" + Guid.NewGuid().ToString("N") + "_texts.json");
            try
            {
                var entries = ExeStringService.Load(path);
                entries.Single(entry => entry.OriginalText == "Wooden").Text = "Derevo";

                ExeStringService.ExportJson(json, path, entries);

                string jsonText = File.ReadAllText(json);
                Assert.Contains("\"OriginalText\": \"Wooden\"", jsonText);
                Assert.Contains("\"TranslatedText\": \"Derevo\"", jsonText);

                var fresh = ExeStringService.Load(path);
                int applied = ExeStringService.ImportJson(json, fresh);

                Assert.Equal(1, applied);
                Assert.Equal("Derevo", fresh.Single(entry => entry.OriginalText == "Wooden").Text);
                Assert.Equal("Psionic", fresh.Single(entry => entry.OriginalText == "Psionic").Text);
            }
            finally
            {
                File.Delete(path);
                if (File.Exists(json))
                    File.Delete(json);
            }
        }

        [Fact]
        public void JsonFileNameMatchesTheOtherTextExports()
        {
            Assert.Equal("DSUN_texts.json", ExeStringService.GetJsonFileName(@"C:\games\Dark_Sun_Rus\DSUN.EXE"));
        }
    }
}
