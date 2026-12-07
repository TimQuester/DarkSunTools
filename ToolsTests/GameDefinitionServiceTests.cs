using System;
using System.IO;
using System.Linq;
using DarkSunRE.Models;
using DarkSunRE.Services;
using DarkSunRE.ViewModels;
using Xunit;

namespace Dsun.Common.Tests
{
    public class GameDefinitionServiceTests
    {
        [Fact]
        public void WakeOfTheRavagerAcceptsActualGameFiles()
        {
            string root = CreateGameFolder("dsun.exe", "RESFLOP.GFF", "OBJEX.GFF", "GPLDATA.GFF");
            try
            {
                var service = new GameDefinitionService();

                Assert.True(service.ValidateGamePath(root, ProjectType.DarkSunWakeOfTheRavager));
                Assert.Equal(
                    new[] { "dsun.exe", "RESFLOP.GFF", "OBJEX.GFF", "GPLDATA.GFF" },
                    service.GetExpectedFiles(ProjectType.DarkSunWakeOfTheRavager));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void WakeOfTheRavagerRejectsShatteredLandsFileNames()
        {
            string root = CreateGameFolder("DSUN2.EXE", "DATA.GFF", "TEXT.GFF");
            try
            {
                var service = new GameDefinitionService();

                Assert.False(service.ValidateGamePath(root, ProjectType.DarkSunWakeOfTheRavager));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void CreateProjectDialogDoesNotReportMissingPathBeforeSelection()
        {
            var definitions = new GameDefinitionService();
            var status = new StatusService();
            var viewModel = new CreateProjectViewModel(
                definitions,
                new FileService(definitions),
                new NullUiService(),
                status);

            Assert.Null(status.CurrentMessage);
            Assert.True(string.IsNullOrEmpty(viewModel.ModifiedGamePath));
            Assert.Equal(
                ProjectStorage.GetProjectFolder(viewModel.ProjectName),
                viewModel.ProjectFolderPath);
            Assert.Equal(
                ProjectStorage.GetJsonFolder(viewModel.ProjectName),
                viewModel.JsonFolderPath);

            string modifiedPath = @"C:\games\Dark_Sun2_Rus";
            viewModel.ModifiedGamePath = modifiedPath;
            viewModel.ProjectName = "Renamed project";
            Assert.Equal(modifiedPath, viewModel.ModifiedGamePath);
            Assert.Equal(
                ProjectStorage.GetProjectFolder("Renamed project"),
                viewModel.ProjectFolderPath);
        }

        [Fact]
        public void ProjectStorageUsesDocumentsProjectsFolder()
        {
            string expectedRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "DarkSunRE",
                "Projects");

            Assert.Equal(
                Path.Combine(expectedRoot, "My project"),
                ProjectStorage.GetProjectFolder("My project"));
            Assert.Equal(
                Path.Combine(expectedRoot, "My project", "My project.dsproj"),
                ProjectStorage.GetProjectFilePath("My project"));
            Assert.Equal(
                Path.Combine(expectedRoot, "My project", "json"),
                ProjectStorage.GetJsonFolder("My project"));
        }

        private static string CreateGameFolder(params string[] files)
        {
            string root = Path.Combine(
                AppContext.BaseDirectory,
                "game-definition-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            foreach (string file in files)
                File.WriteAllBytes(Path.Combine(root, file), Array.Empty<byte>());
            return root;
        }

        private sealed class NullUiService : IUiService
        {
            public string ShowOpenFileDialog(string filter = "All files|*.*", string initialDirectory = null, string title = "Open File") => string.Empty;
            public string[] ShowOpenMultipleFilesDialog(string filter = "All files|*.*", string initialDirectory = null, string title = "Open Files") => Array.Empty<string>();
            public string ShowSaveFileDialog(string defaultFileName = null, string filter = "All files|*.*", string initialDirectory = null, string title = "Save File") => string.Empty;
            public string ShowFolderDialog(string description = "Select folder", string initialDirectory = null) => string.Empty;
            public Task<string> ShowOpenFileDialogAsync(string filter = "All files|*.*", string initialDirectory = null, string title = "Open File") => Task.FromResult(string.Empty);
        }
    }
}
