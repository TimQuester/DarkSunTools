namespace DarkSunRE.Models
{
    /// <summary>
    /// Result of writing the DSUN.EXE strings plus the two fixed byte patches.
    /// </summary>
    public sealed class ExeSaveResult
    {
        /// <summary>Strings whose bytes differ from the file before the save.</summary>
        public int StringsChanged { get; init; }

        /// <summary>Total number of strings written (all of them, per the spec).</summary>
        public int StringsTotal { get; init; }

        /// <summary>Fixed byte patches applied (0 when they were already applied).</summary>
        public int PatchesChanged { get; init; }
    }
}
