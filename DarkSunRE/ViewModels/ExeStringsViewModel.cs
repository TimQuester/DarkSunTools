using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using System.Windows.Input;
using DarkSunRE.Commands;
using DarkSunRE.Models;
using DarkSunRE.Services;
using DSunTools.Common.Gpl;

namespace DarkSunRE.ViewModels
{
    public class ExeStringsViewModel : INotifyPropertyChanged
    {
        private readonly List<ExeStringEntry> _all;
        private readonly string _exePath;
        private readonly string _jsonFolderPath;
        private readonly List<GplTransliterationRule> _rules;
        private string _searchText = string.Empty;
        private bool _referencedOnly;
        private bool _applyPlusPatch = true;
        private string _status = string.Empty;

        public ExeStringsViewModel(
            string exePath,
            string originalExePath,
            string jsonFolderPath,
            IEnumerable<TransliterationRule>? rules)
        {
            _exePath = exePath ?? throw new ArgumentNullException(nameof(exePath));
            _jsonFolderPath = jsonFolderPath;
            _rules = rules?
                .Where(rule => rule != null)
                .Select(rule => new GplTransliterationRule(rule.From ?? string.Empty, rule.To ?? string.Empty))
                .ToList() ?? new List<GplTransliterationRule>();

            _all = ExeStringService.LoadForEditing(exePath, originalExePath, _rules).ToList();

            EntriesView = CollectionViewSource.GetDefaultView(_all);
            EntriesView.Filter = FilterEntry;

            SaveCommand = new RelayCommand(Save);
            ExportJsonCommand = new RelayCommand(ExportJson);
            ImportJsonCommand = new RelayCommand(ImportJson);
            Status = $"Строк: {_all.Count}, со ссылками: {_all.Count(entry => entry.Referenced)}";
        }

        public ICollectionView EntriesView { get; }

        public string ExePath => _exePath;

        public string JsonPath => string.IsNullOrWhiteSpace(_jsonFolderPath)
            ? string.Empty
            : Path.Combine(_jsonFolderPath, ExeStringService.GetJsonFileName(_exePath));

        public ICommand SaveCommand { get; }

        public ICommand ExportJsonCommand { get; }

        public ICommand ImportJsonCommand { get; }

        public string Status
        {
            get => _status;
            private set
            {
                _status = value;
                OnPropertyChanged();
            }
        }

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (_searchText == value)
                    return;
                _searchText = value ?? string.Empty;
                OnPropertyChanged();
                EntriesView.Refresh();
            }
        }

        public bool ReferencedOnly
        {
            get => _referencedOnly;
            set
            {
                if (_referencedOnly == value)
                    return;
                _referencedOnly = value;
                OnPropertyChanged();
                EntriesView.Refresh();
            }
        }

        /// <summary>
        /// Apply the optional "+" patch (0x497D5: '+' -> '&amp;'). It pairs with
        /// the redrawn '&amp;' glyph in the font, so the translator may want to
        /// turn it off while the font is not updated.
        /// </summary>
        public bool ApplyPlusPatch
        {
            get => _applyPlusPatch;
            set
            {
                if (_applyPlusPatch == value)
                    return;
                _applyPlusPatch = value;
                OnPropertyChanged();
            }
        }

        private bool FilterEntry(object item)
        {
            if (item is not ExeStringEntry entry)
                return false;
            if (_referencedOnly && !entry.Referenced)
                return false;
            if (string.IsNullOrWhiteSpace(_searchText))
                return true;

            return (entry.OriginalText?.Contains(_searchText, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   (entry.Text?.Contains(_searchText, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   entry.OffsetText.Contains(_searchText, StringComparison.OrdinalIgnoreCase);
        }

        private void ExportJson()
        {
            if (string.IsNullOrWhiteSpace(_jsonFolderPath))
            {
                Status = "Папка JSON проекта не задана.";
                return;
            }

            try
            {
                ExeStringService.ExportJson(JsonPath, _exePath, _all);
                Status = $"Экспортировано {_all.Count} строк: {JsonPath}";
            }
            catch (Exception ex)
            {
                Status = ex.Message;
            }
        }

        private void ImportJson()
        {
            if (string.IsNullOrWhiteSpace(JsonPath) || !File.Exists(JsonPath))
            {
                Status = $"Файл не найден: {JsonPath}";
                return;
            }

            try
            {
                int applied = ExeStringService.ImportJson(JsonPath, _all);
                EntriesView.Refresh();
                Status = $"Импортировано строк: {applied}. Нажмите «Сохранить», чтобы записать их в EXE.";
            }
            catch (Exception ex)
            {
                Status = ex.Message;
            }
        }

        private void Save()
        {
            try
            {
                ExeSaveResult result = ExeStringService.Save(_exePath, _all, _rules, _applyPlusPatch);
                foreach (ExeStringEntry entry in _all)
                    entry.Initialize(entry.Text);
                Status = result.StringsChanged == 0 && result.PatchesChanged == 0
                    ? (_applyPlusPatch ? "Изменений нет." : "Изменений нет (патч «+» отключён).")
                    : $"Записано строк: {result.StringsTotal} (изменено {result.StringsChanged}), " +
                      $"байтовых патчей: {result.PatchesChanged}. Резервная копия: {_exePath}.bak";
            }
            catch (Exception ex)
            {
                Status = ex.Message;
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
