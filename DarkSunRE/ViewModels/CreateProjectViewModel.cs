using DarkSunRE.Commands;
using DarkSunRE.Models;
using DarkSunRE.Services;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;

namespace DarkSunRE.ViewModels
{
    public class CreateProjectViewModel : BaseDialogViewModel
    {
        private readonly IGameDefinitionService _gameDefinitionService;
        private readonly IFileService _fileService;
        private readonly IUiService _uiService;
        private readonly IStatusService _statusService;

        private GameDefinition _selectedGame;
        private string _projectName;
        private string _originalGamePath;
        private string _modifiedGamePath;
        private string _jsonFolderPath;
        private string _autoJsonFolderPath;
        private string _projectFolderPath;

        public event EventHandler<ProjectCreatedEventArgs>? ProjectCreated;

        public CreateProjectViewModel(
            IGameDefinitionService gameDefinitionService,
            IFileService fileService,
            IUiService uiService,
            IStatusService statusService)
        {
            _gameDefinitionService = gameDefinitionService ?? throw new ArgumentNullException(nameof(gameDefinitionService));
            _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
            _uiService = uiService ?? throw new ArgumentNullException(nameof(uiService));
            _statusService = statusService ?? throw new ArgumentNullException(nameof(statusService));

            Title = "Create New Project";
            AvailableGames = _gameDefinitionService.GetSupportedGames();
            SelectedGame = AvailableGames.FirstOrDefault();

            CreateCommand = new RelayCommand(CreateProject);
            CancelCommand = new RelayCommand(Cancel);

            BrowseOriginalGameCommand = new RelayCommand(BrowseOriginalGame);
            BrowseModifiedGameCommand = new RelayCommand(BrowseModifiedGame);
            BrowseJsonFolderCommand = new RelayCommand(BrowseJsonFolder);

            ProjectName = "New project";
            UpdateProjectFolder();
        }

        public ObservableCollection<GameDefinition> AvailableGames { get; }

        public GameDefinition SelectedGame
        {
            get => _selectedGame;
            set
            {
                _selectedGame = value;
                OnPropertyChanged();
            }
        }

        public string ProjectName
        {
            get => _projectName;
            set
            {
                _projectName = value;
                OnPropertyChanged();
                UpdateProjectFolder();
            }
        }

        public string OriginalGamePath
        {
            get => _originalGamePath;
            set
            {
                _originalGamePath = value;
                OnPropertyChanged();
                ValidatePaths();
            }
        }

        public string ModifiedGamePath
        {
            get => _modifiedGamePath;
            set
            {
                _modifiedGamePath = value;
                OnPropertyChanged();
                ValidatePaths();
            }
        }

        public string JsonFolderPath
        {
            get => _jsonFolderPath;
            set
            {
                _jsonFolderPath = value;
                OnPropertyChanged();
            }
        }

        /// <summary>
        /// Fixed project location: Documents\DarkSunRE\Projects\%ProjectName%.
        /// It is independent of the user-selected modified game folder.
        /// </summary>
        public string ProjectFolderPath
        {
            get => _projectFolderPath;
            private set
            {
                _projectFolderPath = value;
                OnPropertyChanged();
            }
        }

        public ICommand CreateCommand { get; }
        public ICommand CancelCommand { get; }
        public ICommand BrowseOriginalGameCommand { get; }
        public ICommand BrowseModifiedGameCommand { get; }
        public ICommand BrowseJsonFolderCommand { get; }

        private void BrowseOriginalGame()
        {
            var path = _uiService.ShowFolderDialog("Select original game folder");
            if (!string.IsNullOrEmpty(path))
                OriginalGamePath = path;
        }

        private void BrowseModifiedGame()
        {
            var path = _uiService.ShowFolderDialog("Select modified game folder");
            if (!string.IsNullOrEmpty(path))
                ModifiedGamePath = path;
        }

        private void BrowseJsonFolder()
        {
            var path = _uiService.ShowFolderDialog("Select JSON folder");
            if (!string.IsNullOrEmpty(path))
                JsonFolderPath = path;
        }

        private void UpdateProjectFolder()
        {
            if (string.IsNullOrEmpty(ProjectName))
                return;

            ProjectFolderPath = ProjectStorage.GetProjectFolder(ProjectName);

            string newAutoJson = ProjectStorage.GetJsonFolder(ProjectName);
            if (string.IsNullOrEmpty(JsonFolderPath) ||
                string.Equals(JsonFolderPath, _autoJsonFolderPath, StringComparison.OrdinalIgnoreCase))
            {
                JsonFolderPath = newAutoJson;
            }
            _autoJsonFolderPath = newAutoJson;
        }

        protected override bool CanOk() =>
            !string.IsNullOrEmpty(ProjectName) &&
            !string.IsNullOrEmpty(OriginalGamePath) &&
            !string.IsNullOrEmpty(ModifiedGamePath) &&
            Directory.Exists(OriginalGamePath) &&
            SelectedGame != null;

        protected override void Ok()
        {
            if (!ValidatePaths())
                return;

            base.Ok();
        }

        private bool ValidatePaths()
        {
            // The dialog opens before the user has picked the original game
            // folder. Do not report a missing original path for that expected,
            // still-empty state.
            if (string.IsNullOrWhiteSpace(OriginalGamePath))
                return false;

            if (!_fileService.DirectoryExists(OriginalGamePath))
            {
                _statusService.ShowError($"Original game path does not exist: {OriginalGamePath}");
                return false;
            }

            return true;
        }

        private void CreateProject()
        {
            try
            {
                _statusService.ShowProgress("Creating project...", 0, true);

                if (!ValidateProjectData())
                    return;

                if (!CreateProjectDirectories())
                    return;

                if (!CopyGameFiles())
                    return;

                var projectData = CreateProjectFile();

                _statusService.ShowSuccess(
                    $"Project '{ProjectName}' created successfully! Saved to {projectData.ProjectFilePath}");

                ProjectCreated?.Invoke(this, new ProjectCreatedEventArgs(projectData));

                OnOk(projectData);
            }
            catch (Exception ex)
            {
                _statusService.ShowError($"Failed to create project: {ex.Message}", ex);
            }
            finally
            {
                _statusService.Clear();
            }
        }

        private bool ValidateProjectData()
        {
            if (string.IsNullOrWhiteSpace(ProjectName))
            {
                _statusService.ShowError("Project name is required");
                return false;
            }

            if (SelectedGame == null)
            {
                _statusService.ShowError("Select a game first.");
                return false;
            }

            if (SelectedGame.Type == ProjectType.AlQuadin)
            {
                _statusService.ShowError("Al-Qadim's resource container format is not supported yet.");
                return false;
            }

            if (!_fileService.DirectoryExists(OriginalGamePath))
            {
                _statusService.ShowError($"Original game path does not exist: {OriginalGamePath}");
                return false;
            }

            if (string.IsNullOrWhiteSpace(ModifiedGamePath))
            {
                _statusService.ShowError("Modified game path is required.");
                return false;
            }

            if (!_fileService.IsValidGamePath(OriginalGamePath, SelectedGame.Type))
            {
                string expected = string.Join(", ", _gameDefinitionService.GetExpectedFiles(SelectedGame.Type));
                _statusService.ShowError(
                    $"The selected folder is not a {SelectedGame.Name} installation. " +
                    $"Expected files: {expected}");
                return false;
            }

            return true;
        }

        private bool CreateProjectDirectories()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(ProjectFolderPath))
                    ProjectFolderPath = ProjectStorage.GetProjectFolder(ProjectName);
                if (!_fileService.DirectoryExists(ProjectFolderPath))
                    _fileService.CreateDirectory(ProjectFolderPath);

                if (_fileService.DirectoryExists(ModifiedGamePath))
                {
                    var files = _fileService.GetFiles(ModifiedGamePath);
                    if (files.Length > 0)
                    {
                        var result = System.Windows.MessageBox.Show(
                            $"The directory '{ModifiedGamePath}' is not empty. Overwrite existing files?",
                            "Confirm Overwrite",
                            System.Windows.MessageBoxButton.YesNo,
                            System.Windows.MessageBoxImage.Warning);

                        if (result != System.Windows.MessageBoxResult.Yes)
                            return false;

                        CreateBackup();
                    }
                }
                else
                {
                    _fileService.CreateDirectory(ModifiedGamePath);
                }

                if (!string.IsNullOrEmpty(JsonFolderPath) && !_fileService.DirectoryExists(JsonFolderPath))
                    _fileService.CreateDirectory(JsonFolderPath);

                return true;
            }
            catch (Exception ex)
            {
                _statusService.ShowError($"Failed to create project directories: {ex.Message}", ex);
                return false;
            }
        }

        private bool CopyGameFiles()
        {
            try
            {
                _statusService.ShowProgress("Copying game files...", 50);

                var expectedFiles = _gameDefinitionService.GetExpectedFiles(SelectedGame.Type);
                var copiedFiles = 0;

                foreach (var file in expectedFiles)
                {
                    var sourcePath = _fileService.CombinePaths(OriginalGamePath, file);
                    var destPath = _fileService.CombinePaths(ModifiedGamePath, file);

                    if (_fileService.FileExists(sourcePath))
                    {
                        // Создаем директорию назначения если нужно
                        var destDir = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrEmpty(destDir) && !_fileService.DirectoryExists(destDir))
                        {
                            _fileService.CreateDirectory(destDir);
                        }

                        // Копируем файл
                        var fileData = _fileService.ReadAllBytes(sourcePath);
                        _fileService.WriteAllBytes(destPath, fileData);
                        copiedFiles++;
                    }
                }

                if (copiedFiles == 0)
                {
                    _statusService.ShowError(
                        $"No expected game files were found in '{OriginalGamePath}'. " +
                        $"Expected: {string.Join(", ", expectedFiles)}");
                    return false;
                }

                _statusService.ShowMessage($"Copied {copiedFiles} game files");
                return true;
            }
            catch (Exception ex)
            {
                _statusService.ShowError($"Failed to copy game files: {ex.Message}", ex);
                return false;
            }
        }

        private ProjectCreationData CreateProjectFile()
        {
            _statusService.ShowProgress("Creating project file...", 90);

            if (string.IsNullOrWhiteSpace(ProjectFolderPath))
                ProjectFolderPath = ProjectStorage.GetProjectFolder(ProjectName);
            if (!_fileService.DirectoryExists(ProjectFolderPath))
                _fileService.CreateDirectory(ProjectFolderPath);

            var projectFilePath = ProjectStorage.GetProjectFilePath(ProjectName);
            var projectData = new ProjectCreationData
            {
                ProjectName = ProjectName,
                OriginalGamePath = OriginalGamePath,
                ModifiedGamePath = ModifiedGamePath,
                ProjectFilePath = projectFilePath,
                JsonFolderPath = JsonFolderPath,
                GameType = SelectedGame.Type,
                CreatedDate = DateTime.Now,
            };

            var projectJson = JsonSerializer.Serialize(projectData, new JsonSerializerOptions { WriteIndented = true });
            _fileService.WriteAllText(projectFilePath, projectJson);

            _statusService.ShowMessage($"Project file: {projectFilePath}");
            return projectData;
        }

        private void CreateBackup()
        {
            try
            {
                var backupPath = ModifiedGamePath + "_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                _fileService.CreateDirectory(backupPath);

                var files = _fileService.GetFiles(ModifiedGamePath, "*", SearchOption.AllDirectories);
                foreach (var file in files)
                {
                    var relativePath = file.Substring(ModifiedGamePath.Length + 1);
                    var destPath = Path.Combine(backupPath, relativePath);

                    var destDir = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(destDir) && !_fileService.DirectoryExists(destDir))
                    {
                        _fileService.CreateDirectory(destDir);
                    }

                    var fileData = _fileService.ReadAllBytes(file);
                    _fileService.WriteAllBytes(destPath, fileData);
                }

                _statusService.ShowMessage($"Backup created at: {backupPath}");
            }
            catch (Exception ex)
            {
                _statusService.ShowWarning($"Failed to create backup: {ex.Message}");
            }
        }

    }

    // Event args and DTO used by this VM (kept local)
    public class ProjectCreatedEventArgs : EventArgs
    {
        public ProjectCreationData ProjectData { get; }
        public ProjectCreatedEventArgs(ProjectCreationData data) => ProjectData = data;
    }
}
