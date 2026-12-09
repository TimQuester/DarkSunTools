using DarkSunRE.Commands;
using DarkSunRE.Models;
using DarkSunRE.Services;
using DSunTools.Common.Gff;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows.Input;

namespace DarkSunRE.ViewModels
{
    /// <summary>
    /// Names of OBJEX object records, opened from any OJFF node. OJFF itself
    /// has no text; the names are the RDFF combat/mini block name fields.
    /// </summary>
    public class ObjectNameViewModel : DocumentViewModel
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly IResourceService _resourceService;
        private Project? _project;
        private ResourceFile? _container;
        private GffFile? _gff;
        private List<ResourceInfo> _records = new();
        private List<TransliterationRule> _rules = new();

        public ObservableCollection<ObjectNameEntry> Entries { get; } = new();
        public ICommand SaveCommand { get; }
        public ICommand ExportJsonCommand { get; }
        public ICommand ImportJsonCommand { get; }
        public string StatusText { get; private set; } = string.Empty;

        public ObjectNameViewModel(IResourceService resourceService)
        {
            _resourceService = resourceService;
            Title = "OJFF names";
            ToolTip = "Имена объектов OBJEX (RDFF)";
            CanClose = true;
            SaveCommand = new RelayCommand(Save, () => IsModified);
            ExportJsonCommand = new RelayCommand(ExportJson);
            ImportJsonCommand = new RelayCommand(ImportJson);
        }

        public void Initialize(
            Project project,
            ResourceFile container,
            GffFile gff,
            List<ResourceInfo> records)
        {
            _project = project;
            _container = container;
            _gff = gff;
            _records = records ?? new List<ResourceInfo>();
            _rules = project?.TransliterationRules ?? new List<TransliterationRule>();
            File = container.Name;
            Title = "OJFF names";

            Entries.Clear();
            foreach (ResourceInfo record in _records.OrderBy(x => x.Number))
            {
                byte[] data = _resourceService.GetResourceData(_gff, record.Tag, record.Number);
                if (!TryFindName(data, out int nameOffset, out string kind))
                    continue;

                string rawName = ReadAsciiZ(data, nameOffset, ObjectNameEntry.NameCapacity);
                var entry = new ObjectNameEntry
                {
                    Number = record.Number,
                    Kind = kind,
                    RawName = rawName,
                    NameOffset = nameOffset
                };
                entry.Name = DataRecordCodec.Decode(
                    data,
                    nameOffset,
                    ObjectNameEntry.NameCapacity,
                    _rules);
                entry.IsModified = false;
                entry.PropertyChanged += (_, _) => IsModified = true;
                Entries.Add(entry);
            }

            IsModified = false;
            SetStatus($"Имён объектов: {Entries.Count}");
        }

        private static bool TryFindName(byte[] data, out int nameOffset, out string kind)
        {
            nameOffset = 0;
            kind = string.Empty;
            int pos = 0;

            while (pos + 10 <= data.Length)
            {
                sbyte loadAction = unchecked((sbyte)data[pos]);
                short type = BitConverter.ToInt16(data, pos + 2);
                short length = BitConverter.ToInt16(data, pos + 8);
                int payload = pos + 10;
                if (length < 0 || payload + length > data.Length)
                    return false;

                if (loadAction == 1 && type == 2 && length == 49)
                {
                    nameOffset = payload + 33;
                    kind = "Combat";
                    return true;
                }
                if (loadAction == 1 && type == 5 && length == 23)
                {
                    nameOffset = payload + 5;
                    kind = "Mini";
                    return true;
                }

                pos = payload + length;
                if (loadAction == -1)
                    break;
            }

            return false;
        }

        private static string ReadAsciiZ(byte[] data, int offset, int length)
        {
            int end = offset;
            int limit = Math.Min(data.Length, offset + length);
            while (end < limit && data[end] != 0)
                end++;
            return Encoding.ASCII.GetString(data, offset, end - offset);
        }

        private string GetJsonPath()
        {
            if (_project == null || string.IsNullOrWhiteSpace(_project.JsonFolderPath))
                return string.Empty;

            string stem = _container == null
                ? "OBJEX"
                : Path.GetFileNameWithoutExtension(_container.Name);
            return Path.Combine(_project.JsonFolderPath, $"{stem}_OJFF_names.json");
        }

        private void ExportJson()
        {
            string path = GetJsonPath();
            if (string.IsNullOrEmpty(path))
            {
                SetStatus("Не задан JSON-путь проекта");
                return;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var payload = new ObjectNameJsonFile
                {
                    FileName = _container?.Name ?? string.Empty,
                    Entries = Entries.Select(entry => new ObjectNameJsonEntry
                    {
                        Number = entry.Number,
                        Kind = entry.Kind,
                        OriginalName = entry.RawName,
                        Name = entry.Name
                    }).ToList()
                };

                System.IO.File.WriteAllText(path, JsonSerializer.Serialize(payload, JsonOptions));
                SetStatus($"Экспортировано {Entries.Count} имён → {path}");
            }
            catch (Exception ex)
            {
                SetStatus($"Ошибка экспорта: {ex.Message}");
            }
        }

        private void ImportJson()
        {
            string path = GetJsonPath();
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
            {
                SetStatus("JSON-файл OJFF не найден");
                return;
            }

            try
            {
                ObjectNameJsonFile? payload = JsonSerializer.Deserialize<ObjectNameJsonFile>(
                    System.IO.File.ReadAllText(path),
                    JsonOptions);
                if (payload?.Entries == null)
                {
                    SetStatus("JSON-файл OJFF пуст или повреждён");
                    return;
                }

                var byNumber = Entries.ToDictionary(entry => entry.Number);
                int applied = 0;
                int missing = 0;
                foreach (ObjectNameJsonEntry item in payload.Entries)
                {
                    if (item == null)
                        continue;

                    if (!byNumber.TryGetValue(item.Number, out ObjectNameEntry? target))
                    {
                        missing++;
                        continue;
                    }

                    target.Name = item.Name ?? string.Empty;
                    applied++;
                }

                IsModified = Entries.Any(entry => entry.IsModified);
                SetStatus($"Импортировано {applied} имён" +
                          (missing > 0 ? $", не найдено: {missing}" : string.Empty) +
                          ". Нажмите «Сохранить в GFF».");
            }
            catch (Exception ex)
            {
                SetStatus($"Ошибка импорта: {ex.Message}");
            }
        }

        private void SetStatus(string text)
        {
            StatusText = text;
            OnPropertyChanged(nameof(StatusText));
        }

        public override void Save()
        {
            if (_project == null || _container == null || _gff == null)
                return;

            if (string.IsNullOrWhiteSpace(_project.ModifiedGamePath))
            {
                SetStatus("Не задан путь модифицированной игры");
                return;
            }

            GffFile gff = _gff;
            byte[] updated = _container.Data;
            int changed = 0;

            foreach (ObjectNameEntry entry in Entries.Where(e => e.IsModified))
            {
                byte[] data = _resourceService.GetResourceData(gff, "RDFF", entry.Number);
                byte[] encoded = DataRecordCodec.Encode(
                    entry.Name,
                    ObjectNameEntry.NameCapacity,
                    _rules);
                Array.Copy(encoded, 0, data, entry.NameOffset, ObjectNameEntry.NameCapacity);

                updated = _resourceService.ReplaceResource(gff, "RDFF", entry.Number, data);
                gff = _resourceService.ParseGffFile(updated);
                entry.IsModified = false;
                changed++;
            }

            string path = Path.Combine(_project.ModifiedGamePath, _container.Name);
            System.IO.File.WriteAllBytes(path, updated);
            _container.Data = updated;
            _gff = gff;

            IsModified = false;
            SetStatus($"Сохранено имён: {changed} → {path}");
        }

        public override void Reload()
        {
            if (_project != null && _container != null)
            {
                Initialize(
                    _project,
                    _container,
                    _resourceService.ParseGffFile(_container.Data),
                    _records);
            }
        }
    }
}
