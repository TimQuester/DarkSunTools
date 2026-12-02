using System;
using System.IO;
using System.Linq;
using System.Text;
using DarkSunRE.Models;
using DarkSunRE.Services;
using DSunTools.Common.Gpl;
using Xunit;

namespace Dsun.Common.Tests
{
    public class ExeStringServiceTests
    {
        private static string CreateSyntheticExe(bool withExtraSlot = false)
        {
            // 32-byte MZ header, image starts at 0x20. A (offset, segment)
            // far pointer at image offset 0 points at "Wooden" (linear 0x10).
            const int headerSize = 32;
            string text = "Wooden\0Psionic\0";
            byte[] image = new byte[16 + text.Length + (withExtraSlot ? 2 : 0)];
            image[0] = 0x00; // pointer offset  0x0000
            image[1] = 0x00;
            image[2] = 0x01; // pointer segment 0x0001 -> linear 0x10
            image[3] = 0x00;
            Encoding.ASCII.GetBytes(text).CopyTo(image, 16);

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

        private static string CreateSyntheticExeWithSingleCharSlot()
        {
            // Same as CreateSyntheticExe, plus a 2-byte slot after "Psionic"
            // that the string scanner ignores because it holds one character.
            const int headerSize = 32;
            string text = "Wooden\0Psionic\0";
            byte[] image = new byte[16 + text.Length + 2];
            image[0] = 0x00;
            image[1] = 0x00;
            image[2] = 0x01;
            image[3] = 0x00;
            Encoding.ASCII.GetBytes(text).CopyTo(image, 16);
            image[16 + text.Length] = (byte)'D';
            image[16 + text.Length + 1] = 0;

            byte[] file = new byte[headerSize + image.Length];
            file[0] = (byte)'M';
            file[1] = (byte)'Z';
            int size = file.Length;
            BitConverter.GetBytes((ushort)(size % 512)).CopyTo(file, 2);
            BitConverter.GetBytes((ushort)((size + 511) / 512)).CopyTo(file, 4);
            BitConverter.GetBytes((ushort)2).CopyTo(file, 8);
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
        public void SaveWritesAllStringsWithNulTerminators()
        {
            string path = CreateSyntheticExe();
            string backup = path + ".bak";
            try
            {
                long sizeBefore = new FileInfo(path).Length;
                var entries = ExeStringService.Load(path);
                entries.Single(entry => entry.OriginalText == "Wooden").Text = "Derevo";

                ExeSaveResult result = ExeStringService.Save(path, entries, null);

                Assert.True(result.StringsTotal >= 2);
                Assert.Equal(1, result.StringsChanged);

                byte[] bytes = File.ReadAllBytes(path);
                Assert.Equal(sizeBefore, bytes.Length);
                Assert.Equal("Derevo", Encoding.ASCII.GetString(bytes, 48, 6));
                Assert.Equal(0, bytes[54]);
                Assert.Equal("Psionic", Encoding.ASCII.GetString(bytes, 55, 7));
                Assert.Equal(0, bytes[62]);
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
        public void SavePadsShorterTextWithSpacesAndTerminatesWithNul()
        {
            string path = CreateSyntheticExe();
            try
            {
                var entries = ExeStringService.Load(path);
                entries.Single(entry => entry.OriginalText == "Wooden").Text = "Ab";

                ExeStringService.Save(path, entries, null);

                byte[] bytes = File.ReadAllBytes(path);
                Assert.Equal(new byte[] { (byte)'A', (byte)'b', (byte)' ', (byte)' ', (byte)' ', (byte)' ', 0 },
                    bytes.Skip(48).Take(7).ToArray());
            }
            finally
            {
                File.Delete(path);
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

                ExeSaveResult result = ExeStringService.Save(path, entries, null);

                Assert.Equal(0, result.StringsChanged);
                Assert.Equal(before, File.ReadAllBytes(path));
                Assert.False(File.Exists(path + ".bak"));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void SaveIsIdempotent()
        {
            string path = CreateSyntheticExe();
            try
            {
                var entries = ExeStringService.Load(path);
                entries.Single(entry => entry.OriginalText == "Wooden").Text = "Derevo";
                ExeStringService.Save(path, entries, null);
                byte[] afterFirst = File.ReadAllBytes(path);

                var again = ExeStringService.Load(path);
                ExeSaveResult second = ExeStringService.Save(path, again, null);

                Assert.Equal(0, second.StringsChanged);
                Assert.Equal(afterFirst, File.ReadAllBytes(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ApplyJsonWritesTranslations()
        {
            string path = CreateSyntheticExe();
            string json = Path.Combine(Path.GetTempPath(), "dsun-test-" + Guid.NewGuid().ToString("N") + "_texts.json");
            try
            {
                File.WriteAllText(json, @"{
  ""Executable"": ""DSUN.EXE"",
  ""Strings"": [
    { ""Offset"": 48, ""Length"": 7, ""OriginalText"": ""Wooden"", ""TranslatedText"": ""Derevo"", ""Referenced"": true },
    { ""Offset"": 55, ""Length"": 8, ""OriginalText"": ""Psionic"", ""TranslatedText"": ""Psionik"", ""Referenced"": false }
  ]
}");

                ExeSaveResult result = ExeStringService.ApplyJson(path, json, null);

                Assert.Equal(2, result.StringsChanged);
                byte[] bytes = File.ReadAllBytes(path);
                Assert.Equal("Derevo", Encoding.ASCII.GetString(bytes, 48, 6));
                Assert.Equal("Psionik", Encoding.ASCII.GetString(bytes, 55, 7));
            }
            finally
            {
                File.Delete(path);
                if (File.Exists(json))
                    File.Delete(json);
            }
        }

        [Fact]
        public void ApplyJsonZeroesTheRestOfTheOriginalSlot()
        {
            string path = CreateSyntheticExe();
            string json = Path.Combine(Path.GetTempPath(), "dsun-test-" + Guid.NewGuid().ToString("N") + "_texts.json");
            try
            {
                File.WriteAllText(json, @"{
  ""Executable"": ""DSUN.EXE"",
  ""Strings"": [
    { ""Offset"": 48, ""Length"": 4, ""OriginalText"": ""Wooden"", ""TranslatedText"": ""Ab"", ""Referenced"": true }
  ]
}");

                ExeStringService.ApplyJson(path, json, null);

                byte[] bytes = File.ReadAllBytes(path);
                Assert.Equal(new byte[] { (byte)'A', (byte)'b', (byte)' ', 0 }, bytes.Skip(48).Take(4).ToArray());
                Assert.Equal(new byte[] { 0, 0, 0 }, bytes.Skip(52).Take(3).ToArray());
                Assert.Equal("Psionic", Encoding.ASCII.GetString(bytes, 55, 7));
            }
            finally
            {
                File.Delete(path);
                if (File.Exists(json))
                    File.Delete(json);
            }
        }

        [Fact]
        public void ImportJsonAddsRecordsMissingFromTheScan()
        {
            string path = CreateSyntheticExeWithSingleCharSlot();
            string json = Path.Combine(Path.GetTempPath(), "dsun-test-" + Guid.NewGuid().ToString("N") + "_texts.json");
            var rules = new[] { new GplTransliterationRule("e", "д") };
            try
            {
                File.WriteAllText(json, @"{
  ""Executable"": ""DSUN.EXE"",
  ""Strings"": [
    { ""Offset"": 63, ""Length"": 2, ""OriginalText"": ""D"", ""TranslatedText"": ""д"", ""Referenced"": false }
  ]
}");

                var entries = ExeStringService.Load(path).ToList();
                Assert.DoesNotContain(entries, entry => entry.Offset == 63);

                int applied = ExeStringService.ImportJson(json, entries);

                Assert.Equal(1, applied);
                ExeStringEntry added = entries.Single(entry => entry.Offset == 63);
                Assert.Equal("D", added.OriginalText);
                Assert.Equal("д", added.Text);

                ExeStringService.Save(path, entries, rules);

                byte[] bytes = File.ReadAllBytes(path);
                Assert.Equal(0x65, bytes[63]);
                Assert.Equal(0, bytes[64]);
            }
            finally
            {
                File.Delete(path);
                if (File.Exists(json))
                    File.Delete(json);
            }
        }

        [Fact]
        public void LoadForEditingTakesOriginalTextFromTheOriginalExecutable()
        {
            string working = CreateSyntheticExe();
            string original = CreateSyntheticExe();
            try
            {
                byte[] bytes = File.ReadAllBytes(working);
                Encoding.ASCII.GetBytes("Derevo").CopyTo(bytes, 48);
                File.WriteAllBytes(working, bytes);

                var entries = ExeStringService.LoadForEditing(working, original, null);
                ExeStringEntry wooden = entries.Single(entry => entry.Offset == 48);

                Assert.Equal("Wooden", wooden.OriginalText);
                Assert.Equal("Derevo", wooden.Text);
            }
            finally
            {
                File.Delete(working);
                File.Delete(original);
            }
        }

        [Fact]
        public void JsonExportImportRoundTripsTranslations()
        {
            string path = CreateSyntheticExe();
            string json = Path.Combine(Path.GetTempPath(), "dsun-test-" + Guid.NewGuid().ToString("N") + "_texts.json");
            try
            {
                var entries = ExeStringService.Load(path).ToList();
                entries.Single(entry => entry.OriginalText == "Wooden").Text = "Derevo";

                ExeStringService.ExportJson(json, path, entries);

                string jsonText = File.ReadAllText(json);
                Assert.Contains("\"OriginalText\": \"Wooden\"", jsonText);
                Assert.Contains("\"TranslatedText\": \"Derevo\"", jsonText);

                var fresh = ExeStringService.Load(path).ToList();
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

