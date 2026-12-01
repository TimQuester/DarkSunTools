using System;
using System.Collections.Generic;

namespace DarkSunRE.Models
{
    /// <summary>
    /// JSON export of the hardcoded DSUN.EXE strings, mirroring the text
    /// resource exports: the original is stored as raw game text and the
    /// translation in display form (with the transliteration table).
    /// </summary>
    public class ExeStringsExport
    {
        public string Executable { get; set; }

        public DateTime ExportDate { get; set; }

        public List<ExeStringEntryExport> Strings { get; set; } = new();
    }

    public class ExeStringEntryExport
    {
        /// <summary>File offset of the string inside the executable.</summary>
        public int Offset { get; set; }

        /// <summary>Bytes reserved for the string including its NUL terminator.</summary>
        public int Length { get; set; }

        public string OriginalText { get; set; }

        public string TranslatedText { get; set; }

        public bool Referenced { get; set; }
    }
}
