using System;
using System.IO;
using System.Linq;

namespace DarkSunRE.Services
{
    /// <summary>
    /// Fixed on-disk location for project files. A project always lives under
    /// Documents\DarkSunRE\Projects\%ProjectName%; the modified game folder is
    /// a separate output location chosen by the user.
    /// </summary>
    public static class ProjectStorage
    {
        public static string ProjectsRoot => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "DarkSunRE",
            "Projects");

        public static string GetProjectFolder(string projectName) =>
            Path.Combine(ProjectsRoot, MakeValidFileName(projectName));

        public static string GetProjectFilePath(string projectName)
        {
            string safeName = MakeValidFileName(projectName);
            return Path.Combine(GetProjectFolder(projectName), safeName + ".dsproj");
        }

        public static string GetJsonFolder(string projectName) =>
            Path.Combine(GetProjectFolder(projectName), "json");

        public static string MakeValidFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "Project";

            char[] invalid = Path.GetInvalidFileNameChars();
            string safe = new string(name.Where(character => !invalid.Contains(character)).ToArray())
                .Trim()
                .TrimEnd('.', ' ');
            return string.IsNullOrEmpty(safe) ? "Project" : safe;
        }
    }
}
