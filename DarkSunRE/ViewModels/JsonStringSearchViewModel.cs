using DarkSunRE.Commands;
using DarkSunRE.Models;
using DarkSunRE.Services;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using System.Windows.Input;

namespace DarkSunRE.ViewModels
{
    public class JsonStringSearchViewModel : INotifyPropertyChanged
    {
        private readonly List<JsonSearchResult> _all;
        private string _searchText = string.Empty;
        private bool _searchOriginal = true;
        private bool _searchTranslation = true;
        private bool _caseSensitive;
        private string _status = string.Empty;
        private int _indexErrors;

        public JsonStringSearchViewModel(string jsonFolder)
        {
            Folder = jsonFolder;
            _all = JsonStringSearchService.IndexFolder(jsonFolder, _ => _indexErrors++);
            ResultsView = CollectionViewSource.GetDefaultView(_all);
            ResultsView.Filter = FilterResult;
            SearchCommand = new RelayCommand(Refresh);
            ClearCommand = new RelayCommand(Clear);
            Refresh();
        }

        public string Folder { get; }
        public ICollectionView ResultsView { get; }
        public ICommand SearchCommand { get; }
        public ICommand ClearCommand { get; }

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (_searchText == value)
                    return;
                _searchText = value ?? string.Empty;
                OnPropertyChanged();
                Refresh();
            }
        }

        public bool SearchOriginal
        {
            get => _searchOriginal;
            set
            {
                if (_searchOriginal == value)
                    return;
                _searchOriginal = value;
                OnPropertyChanged();
                Refresh();
            }
        }

        public bool SearchTranslation
        {
            get => _searchTranslation;
            set
            {
                if (_searchTranslation == value)
                    return;
                _searchTranslation = value;
                OnPropertyChanged();
                Refresh();
            }
        }

        public bool CaseSensitive
        {
            get => _caseSensitive;
            set
            {
                if (_caseSensitive == value)
                    return;
                _caseSensitive = value;
                OnPropertyChanged();
                Refresh();
            }
        }

        public string Status
        {
            get => _status;
            private set
            {
                _status = value;
                OnPropertyChanged();
            }
        }

        private bool FilterResult(object item)
        {
            if (item is not JsonSearchResult result)
                return false;
            if (!_searchOriginal && !_searchTranslation)
                return false;

            string query = _searchText.Trim();
            if (query.Length == 0)
            {
                result.MatchSide = string.Empty;
                return true;
            }

            StringComparison comparison = _caseSensitive
                ? StringComparison.Ordinal
                : StringComparison.OrdinalIgnoreCase;
            bool originalMatch = _searchOriginal &&
                result.Original?.IndexOf(query, comparison) >= 0;
            bool translationMatch = _searchTranslation &&
                result.Translation?.IndexOf(query, comparison) >= 0;

            result.MatchSide = originalMatch && translationMatch
                ? "Оба"
                : originalMatch
                    ? "Оригинал"
                    : translationMatch
                        ? "Перевод"
                        : string.Empty;

            return originalMatch || translationMatch;
        }

        private void Refresh()
        {
            ResultsView.Refresh();
            int count = ResultsView.Cast<object>().Count();
            string query = _searchText.Trim();
            Status = query.Length == 0
                ? $"Строк в JSON: {_all.Count}" +
                  (_indexErrors > 0 ? $"; файлов с ошибками: {_indexErrors}" : string.Empty)
                : $"Найдено: {count} из {_all.Count}" +
                  (_indexErrors > 0 ? $"; файлов с ошибками: {_indexErrors}" : string.Empty);
        }

        private void Clear()
        {
            SearchText = string.Empty;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
