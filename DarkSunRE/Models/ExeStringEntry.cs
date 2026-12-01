using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DarkSunRE.Models
{
    /// <summary>
    /// One NUL-terminated string inside DSUN.EXE. The engine addresses such
    /// strings directly, so they can only be replaced in place: the encoded
    /// replacement must fit the original bytes (including the terminator).
    /// </summary>
    public class ExeStringEntry : INotifyPropertyChanged
    {
        private string _text;

        public int Offset { get; init; }

        /// <summary>Bytes available for the string including its NUL terminator.</summary>
        public int Length { get; init; }

        /// <summary>Text exactly as stored in the EXE (game charset).</summary>
        public string OriginalText { get; init; } = string.Empty;

        /// <summary>Display text the editor started with; used to detect edits.</summary>
        public string InitialText { get; private set; } = string.Empty;

        /// <summary>
        /// Sets the display text that counts as "unchanged". Used after the
        /// raw game-charset text has been decoded for the editor.
        /// </summary>
        public void Initialize(string displayText)
        {
            InitialText = displayText ?? string.Empty;
            _text = InitialText;
            OnPropertyChanged(nameof(Text));
            OnPropertyChanged(nameof(IsDirty));
        }

        /// <summary>True when a pointer in the EXE image points at this string.</summary>
        public bool Referenced { get; init; }

        public bool IsImage { get; init; }

        public string OffsetText => $"0x{Offset:X5}";

        public string Text
        {
            get => _text;
            set
            {
                if (_text == value)
                    return;
                _text = value ?? string.Empty;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsDirty));
            }
        }

        public bool IsDirty => !string.Equals(Text, InitialText, StringComparison.Ordinal);

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
