using System;
using System.ComponentModel;

namespace DarkSunRE.Models
{
    /// <summary>One original/translation pair found in a project JSON file.</summary>
    public sealed class JsonSearchResult : INotifyPropertyChanged
    {
        private string _matchSide = string.Empty;

        public string FileName { get; set; } = string.Empty;
        public string Context { get; set; } = string.Empty;
        public string JsonPath { get; set; } = string.Empty;
        public string Original { get; set; } = string.Empty;
        public string Translation { get; set; } = string.Empty;

        public string MatchSide
        {
            get => _matchSide;
            set
            {
                if (_matchSide == value)
                    return;
                _matchSide = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MatchSide)));
            }
        }

        public string Location => string.IsNullOrEmpty(Context)
            ? FileName
            : $"{FileName} — {Context}";

        public string OriginalPreview => Preview(Original);
        public string TranslationPreview => Preview(Translation);

        public event PropertyChangedEventHandler? PropertyChanged;

        private static string Preview(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            string normalized = text
                .Replace("\r\n", " ↵ ")
                .Replace('\n', ' ')
                .Replace('\r', ' ')
                .Replace('\t', ' ');
            return normalized.Length <= 400
                ? normalized
                : normalized.Substring(0, 400) + "…";
        }
    }
}
