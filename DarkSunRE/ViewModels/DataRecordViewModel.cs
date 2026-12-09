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
    /// One table for all DATA records in a GFF container. Every node with a
    /// DATA- number opens this same table; edits are saved immediately to the
    /// modified game file.
    /// </summary>
    public class DataRecordViewModel : DocumentViewModel
    {
        private readonly IResourceService _resourceService;
        private Project? _project;
        private ResourceFile? _container;
        private GffFile? _gff;
        private List<ResourceInfo> _records = new();
        private List<TransliterationRule> _rules = new();

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public ObservableCollection<DataRecordEntry> Entries { get; } = new();
        public ICommand SaveCommand { get; }
        public ICommand ExportJsonCommand { get; }
        public ICommand ImportJsonCommand { get; }
        public string StatusText { get; private set; } = string.Empty;

        public DataRecordViewModel(IResourceService resourceService)
        {
            _resourceService = resourceService;
            Title = "DATA";
            ToolTip = "Таблица заклинаний и монстров";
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
            Title = "Заклинания и монстры";

            Entries.Clear();
            foreach (ResourceInfo record in _records.OrderBy(x => x.Number))
            {
                byte[] bytes = _resourceService.GetResourceData(_gff, record.Tag, record.Number);
                if (bytes.Length < DataRecordEntry.RecordSize)
                    continue;

                var entry = new DataRecordEntry
                {
                    Number = record.Number,
                    Params = bytes.Take(DataRecordEntry.ParamsSize).ToArray(),
                    Flag = bytes[DataRecordEntry.RecordSize - 1]
                };

                string name = DataRecordCodec.Decode(
                    bytes,
                    DataRecordEntry.ParamsSize,
                    DataRecordEntry.NameSize,
                    _rules);
                string shortName = DataRecordCodec.Decode(
                    bytes,
                    DataRecordEntry.ParamsSize + DataRecordEntry.NameSize,
                    DataRecordEntry.ShortNameSize,
                    _rules);

                // Monsters are recognised by the raw ASCII "MONS" prefix;
                // after decoding it is already Cyrillic.
                string rawName = ReadAsciiZ(
                    bytes,
                    DataRecordEntry.ParamsSize,
                    DataRecordEntry.NameSize);
                // Only the placeholder names MONS269..MONS319 are monsters;
                // spells such as "MONSTER SUMMONING IV" also start with MONS.
                entry.IsMonster = rawName.StartsWith("MONS", StringComparison.OrdinalIgnoreCase) &&
                                  rawName.Length > 4 &&
                                  rawName.Skip(4).All(char.IsDigit);
                entry.RawName = rawName;
                entry.RawShortName = ReadAsciiZ(
                    bytes,
                    DataRecordEntry.ParamsSize + DataRecordEntry.NameSize,
                    DataRecordEntry.ShortNameSize);
                entry.Name = name;
                entry.ShortName = shortName;
                entry.IsModified = false;
                entry.PropertyChanged += (_, _) => IsModified = true;
                Entries.Add(entry);
            }

            IsModified = false;
            StatusText = $"Записей: {Entries.Count} " +
                         $"(заклинаний: {Entries.Count(e => !e.IsMonster)}, " +
                         $"монстров: {Entries.Count(e => e.IsMonster)})";
            OnPropertyChanged(nameof(StatusText));
        }

        private string GetJsonPath()
        {
            if (_project == null || string.IsNullOrWhiteSpace(_project.JsonFolderPath))
                return string.Empty;

            string stem = _container == null
                ? "DATA"
                : Path.GetFileNameWithoutExtension(_container.Name);
            return Path.Combine(_project.JsonFolderPath, $"{stem}_DATA_names.json");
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
                var payload = new DataRecordJsonFile
                {
                    FileName = _container?.Name ?? string.Empty,
                    Entries = Entries.Select(entry => new DataRecordJsonEntry
                    {
                        Number = entry.Number,
                        Kind = entry.Kind,
                        OriginalName = entry.RawName,
                        OriginalShortName = entry.RawShortName,
                        Name = entry.Name,
                        ShortName = entry.ShortName,
                        ParamsHex = entry.ParamsHex,
                        Flag = entry.Flag
                    }).ToList()
                };

                System.IO.File.WriteAllText(path, JsonSerializer.Serialize(payload, JsonOptions));
                SetStatus($"Экспортировано {Entries.Count} записей → {path}");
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
                SetStatus("JSON-файл DATA не найден");
                return;
            }

            try
            {
                DataRecordJsonFile? payload = JsonSerializer.Deserialize<DataRecordJsonFile>(
                    System.IO.File.ReadAllText(path),
                    JsonOptions);
                if (payload?.Entries == null)
                {
                    SetStatus("JSON-файл DATA пуст или повреждён");
                    return;
                }

                var byNumber = Entries.ToDictionary(entry => entry.Number);
                int applied = 0;
                int missing = 0;
                foreach (DataRecordJsonEntry item in payload.Entries)
                {
                    if (item == null)
                        continue;

                    if (!byNumber.TryGetValue(item.Number, out DataRecordEntry? target))
                    {
                        missing++;
                        continue;
                    }

                    target.Name = item.Name ?? string.Empty;
                    target.ShortName = item.ShortName ?? string.Empty;
                    applied++;
                }

                IsModified = Entries.Any(entry => entry.IsModified);
                SetStatus($"Импортировано {applied} записей" +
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
                StatusText = "Не задан путь модифицированной игры";
                OnPropertyChanged(nameof(StatusText));
                return;
            }

            GffFile gff = _gff;
            byte[] updated = _container.Data;
            int changed = 0;

            foreach (DataRecordEntry entry in Entries.Where(e => e.IsModified))
            {
                var record = new byte[DataRecordEntry.RecordSize];
                Array.Copy(entry.Params, 0, record, 0, DataRecordEntry.ParamsSize);
                Array.Copy(
                    DataRecordCodec.Encode(entry.Name, DataRecordEntry.NameSize, _rules),
                    0,
                    record,
                    DataRecordEntry.ParamsSize,
                    DataRecordEntry.NameSize);
                Array.Copy(
                    DataRecordCodec.Encode(entry.ShortName, DataRecordEntry.ShortNameSize, _rules),
                    0,
                    record,
                    DataRecordEntry.ParamsSize + DataRecordEntry.NameSize,
                    DataRecordEntry.ShortNameSize);
                record[DataRecordEntry.RecordSize - 1] = entry.Flag;

                updated = _resourceService.ReplaceResource(gff, "DATA", entry.Number, record);
                gff = _resourceService.ParseGffFile(updated);
                entry.IsModified = false;
                changed++;
            }

            var path = Path.Combine(_project.ModifiedGamePath, _container.Name);
            System.IO.File.WriteAllBytes(path, updated);
            _container.Data = updated;
            _gff = gff;

            IsModified = false;
            StatusText = $"Сохранено записей: {changed} → {path}";
            OnPropertyChanged(nameof(StatusText));
        }

        private static string ReadAsciiZ(byte[] data, int offset, int length)
        {
            int end = offset;
            int limit = Math.Min(data.Length, offset + length);
            while (end < limit && data[end] != 0)
                end++;
            return Encoding.ASCII.GetString(data, offset, end - offset);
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
