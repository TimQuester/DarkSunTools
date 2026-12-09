using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DarkSunRE.Models
{
    /// <summary>
    /// Display name of an OBJEX RDFF record. OJFF itself is a 16-byte
    /// placement/graphics record and carries no text; the name lives in the
    /// matching RDFF dialogue/creature block.
    /// </summary>
    public class ObjectNameEntry : INotifyPropertyChanged
    {
        public const int NameCapacity = 16;

        private string _name = string.Empty;

        public int Number { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string RawName { get; set; } = string.Empty;
        public int NameOffset { get; set; }
        public bool IsModified { get; set; }

        public string Name
        {
            get => _name;
            set
            {
                string v = value ?? string.Empty;
                if (v.Length > NameCapacity - 1)
                    v = v.Substring(0, NameCapacity - 1);
                if (_name == v)
                    return;

                _name = v;
                IsModified = true;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
