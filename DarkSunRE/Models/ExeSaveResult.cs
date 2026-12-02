namespace DarkSunRE.Models
{
    /// <summary>
    /// Result of writing the DSUN.EXE strings.
    /// </summary>
    public sealed class ExeSaveResult
    {
        /// <summary>Strings whose bytes differ from the file before the save.</summary>
        public int StringsChanged { get; init; }

        /// <summary>Total number of strings written (all of them, per the spec).</summary>
        public int StringsTotal { get; init; }
    }
}
