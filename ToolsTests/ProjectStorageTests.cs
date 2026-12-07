using System;
using System.IO;
using DarkSunRE.Models;
using DarkSunRE.Services;
using Xunit;

namespace Dsun.Common.Tests
{
    public class ProjectStorageTests
    {
        [Fact]
        public void SaveProjectUsesProjectFilePathInsteadOfModifiedGamePath()
        {
            string root = Path.Combine(
                AppContext.BaseDirectory,
                "project-storage-tests",
                Guid.NewGuid().ToString("N"));
            string projectFile = Path.Combine(root, "project", "Test project.dsproj");
            string modifiedGamePath = Path.Combine(root, "modified-game");
            string jsonFolder = Path.Combine(root, "project", "json");

            try
            {
                var definitions = new GameDefinitionService();
                var status = new StatusService();
                var service = new ProjectService(
                    new FileService(definitions),
                    status,
                    new ResourceService(status));

                var project = new Project
                {
                    ProjectName = "Test project",
                    OriginalGamePath = @"C:\games\Dark_Sun2",
                    ModifiedGamePath = modifiedGamePath,
                    JsonFolderPath = jsonFolder,
                    ProjectFilePath = projectFile
                };

                service.SaveProject(project);

                Assert.True(File.Exists(projectFile));
                Assert.False(File.Exists(Path.Combine(modifiedGamePath, "Test project.dsproj")));
                Assert.Equal(projectFile, project.ProjectFilePath);
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }
    }
}
