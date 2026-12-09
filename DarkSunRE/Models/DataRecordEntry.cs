using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;

namespace DarkSunRE.Models
{
    /// <summary>
    /// One 73-byte DATA record: [params 32][name 32][short name 8][flag 1].
    /// Used for the spell and monster name tables in RESFLOP.GFF.
    /// </summary>
    public class DataRecordEntry : INotifyPropertyChanged
    {
        public const int RecordSize = 73;
        public const int ParamsSize = 32;
        public const int NameSize = 32;
        public const int ShortNameSize = 8;

        private string _name = string.Empty;
        private string _shortName = string.Empty;

        public int Number { get; set; }
        public bool IsMonster { get; set; }
        public string RawName { get; set; } = string.Empty;
        public string RawShortName { get; set; } = string.Empty;
        public byte[] Params { get; set; } = new byte[ParamsSize];
        public byte Flag { get; set; }
        public bool IsModified { get; set; }

        public string Kind => IsMonster ? "Монстр" : "Заклинание";
        public string ParamsHex => string.Join(" ", Params.Select(b => b.ToString("X2")));

        public string Name
        {
            get => _name;
            set
            {
                string v = value ?? string.Empty;
                if (v.Length > NameSize - 1)
                    v = v.Substring(0, NameSize - 1);
                if (_name == v)
                    return;

                _name = v;
                IsModified = true;
                OnPropertyChanged();
            }
        }

        public string ShortName
        {
            get => _shortName;
            set
            {
                string v = value ?? string.Empty;
                if (v.Length > ShortNameSize)
                    v = v.Substring(0, ShortNameSize);
                if (_shortName == v)
                    return;

                _shortName = v;
                IsModified = true;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
