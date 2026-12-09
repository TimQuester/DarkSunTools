using System.Collections.Generic;

namespace DarkSunRE.Models
{
    /// <summary>
    /// Translation-friendly JSON for the RESFLOP DATA spell/monster table.
    /// Only Number/Name/ShortName are used when importing; the remaining
    /// fields document the source and keep the file readable for translators.
    /// </summary>
    public sealed class DataRecordJsonFile
    {
        public string FileName { get; set; } = string.Empty;
        public List<DataRecordJsonEntry> Entries { get; set; } = new();
    }

    public sealed class DataRecordJsonEntry
    {
        public int Number { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string OriginalName { get; set; } = string.Empty;
        public string OriginalShortName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string ShortName { get; set; } = string.Empty;
        public string ParamsHex { get; set; } = string.Empty;
        public byte Flag { get; set; }
    }
}
