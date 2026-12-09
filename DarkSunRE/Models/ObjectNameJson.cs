using System.Collections.Generic;

namespace DarkSunRE.Models
{
    public sealed class ObjectNameJsonFile
    {
        public string FileName { get; set; } = string.Empty;
        public List<ObjectNameJsonEntry> Entries { get; set; } = new();
    }

    public sealed class ObjectNameJsonEntry
    {
        public int Number { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string OriginalName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }
}
