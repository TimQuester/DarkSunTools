using DarkSunRE.Commands;
using DarkSunRE.Models;
using DarkSunRE.Services;
using DSunTools.Common.UI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace DarkSunRE.ViewModels
{
    public sealed class InterfaceFieldViewModel : INotifyPropertyChanged
    {
        private string _value;

        public InterfaceFieldViewModel(string name, string originalValue, string value, bool numeric)
        {
            Name = name;
            OriginalValue = originalValue;
            _value = value;
            IsNumeric = numeric;
        }

        public string Name { get; }
        public string OriginalValue { get; }
        public bool IsNumeric { get; }

        public string Value
        {
            get => _value;
            set
            {
                if (string.Equals(_value, value, StringComparison.Ordinal))
                    return;
                _value = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public sealed class InterfaceItemViewModel : INotifyPropertyChanged
    {
        private short _x;
        private short _y;

        public InterfaceItemViewModel(
            string tag,
            uint id,
            short originalX,
            short originalY,
            short x,
            short y)
        {
            Tag = tag;
            Id = id;
            OriginalX = originalX;
            OriginalY = originalY;
            _x = x;
            _y = y;
        }

        public string Tag { get; }
        public uint Id { get; }
        public short OriginalX { get; }
        public short OriginalY { get; }

        public short X
        {
            get => _x;
            set
            {
                if (_x == value)
                    return;
                _x = value;
                OnPropertyChanged();
            }
        }

        public short Y
        {
            get => _y;
            set
            {
                if (_y == value)
                    return;
                _y = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public sealed class InterfaceResourceJson
    {
        public string Tag { get; set; }
        public int Number { get; set; }
        public List<InterfaceFieldJson> Fields { get; set; } = new();
        public List<InterfaceItemJson> Items { get; set; } = new();
    }

    public sealed class InterfaceFieldJson
    {
        public string Name { get; set; }
        public string OriginalValue { get; set; }
        public string Value { get; set; }
    }

    public sealed class InterfaceItemJson
    {
        public string Tag { get; set; }
        public uint Id { get; set; }
        public short OriginalX { get; set; }
        public short OriginalY { get; set; }
        public short X { get; set; }
        public short Y { get; set; }
    }

    /// <summary>
    /// Editable WIND/BUTN interface resources. Original values come from the
    /// untouched game container; current values may come from a generated
    /// file. Save writes only resource.ModifiedData.
    /// </summary>
    public sealed class InterfaceResourceViewModel : DocumentViewModel
    {
        private readonly IStatusService _statusService;
        private Project _project;
        private ResourceFile _container;
        private ResourceInfo _resourceInfo;
        private byte[] _originalBytes;
        private WindResource _currentWind;
        private ButnResource _currentButn;

        public InterfaceResourceViewModel(IStatusService statusService)
        {
            _statusService = statusService;
            CanClose = true;
            Items = new ObservableCollection<InterfaceItemViewModel>();
            Fields = new ObservableCollection<InterfaceFieldViewModel>();
            SaveCommand = new RelayCommand(Save);
        }

        public bool IsWindow { get; private set; }
        public bool IsButton => !IsWindow;
        public string Kind { get; private set; }
        public ObservableCollection<InterfaceItemViewModel> Items { get; }
        public ObservableCollection<InterfaceFieldViewModel> Fields { get; }
        public ICommand SaveCommand { get; }

        public void Initialize(
            Project project,
            ResourceFile container,
            ResourceInfo resourceInfo,
            byte[] originalBytes,
            byte[] currentBytes)
        {
            _project = project;
            _container = container;
            _resourceInfo = resourceInfo;
            _originalBytes = originalBytes == null ? Array.Empty<byte>() : (byte[])originalBytes.Clone();
            string tag = ResourceCatalog.NormalizeTag(resourceInfo.Tag).TrimEnd();
            IsWindow = tag == "WIND";
            Kind = IsWindow ? "Window layout" : "Button";
            Title = $"{container.Name}:{resourceInfo.Tag.Trim()}-{resourceInfo.Number}";
            File = container.FullPath;

            // Initialize can run again on the same instance when a tab is
            // reloaded, so drop the old subscriptions before rebuilding.
            foreach (InterfaceItemViewModel item in Items)
                item.PropertyChanged -= OnEditableValueChanged;
            foreach (InterfaceFieldViewModel field in Fields)
                field.PropertyChanged -= OnEditableValueChanged;

            Items.Clear();
            Fields.Clear();
            if (IsWindow)
            {
                WindResource original = WindResource.Parse(originalBytes);
                _currentWind = WindResource.Parse(currentBytes);

                // "Original X/Y" always shows the untouched game record;
                // "New X/Y" starts from the current record, which may already
                // contain edits loaded from ModifiedData or a generated file.
                foreach (WindItem current in _currentWind.Items)
                {
                    WindItem originalItem = original.FindItem(current.Tag, current.Id);
                    Items.Add(new InterfaceItemViewModel(
                        current.Tag,
                        current.Id,
                        originalItem?.X ?? current.X,
                        originalItem?.Y ?? current.Y,
                        current.X,
                        current.Y));
                }
            }
            else
            {
                ButnResource original = ButnResource.Parse(originalBytes);
                _currentButn = ButnResource.Parse(currentBytes);
                AddField("Width", original.Width, _currentButn.Width, true);
                AddField("Height", original.Height, _currentButn.Height, true);
                AddField("IconX", original.IconX, _currentButn.IconX, true);
                AddField("IconY", original.IconY, _currentButn.IconY, true);
                AddField("TextX", original.TextX, _currentButn.TextX, true);
                AddField("TextY", original.TextY, _currentButn.TextY, true);
                AddField("IconId", original.IconId, _currentButn.IconId, true);
                AddField("Hotkey", original.Hotkey, _currentButn.Hotkey, true);
                AddField("Text", original.Text, _currentButn.Text, false);
            }

            foreach (InterfaceItemViewModel item in Items)
                item.PropertyChanged += OnEditableValueChanged;
            foreach (InterfaceFieldViewModel field in Fields)
                field.PropertyChanged += OnEditableValueChanged;

            IsModified = false;
        }

        private void OnEditableValueChanged(object sender, PropertyChangedEventArgs e)
        {
            // Editing a cell (but not Save itself) marks the tab dirty so the
            // user can see that the change has not been applied yet.
            IsModified = true;
        }

        public override void Save()
        {
            try
            {
                if (IsWindow)
                {
                    foreach (WindItem item in _currentWind.Items)
                    {
                        InterfaceItemViewModel edited = Items.FirstOrDefault(candidate =>
                            string.Equals(candidate.Tag, item.Tag, StringComparison.Ordinal) && candidate.Id == item.Id);
                        if (edited == null)
                            continue;
                        item.X = edited.X;
                        item.Y = edited.Y;
                    }

                    _resourceInfo.ModifiedData = _currentWind.Build();
                }
                else
                {
                    _currentButn.Width = ReadInt("Width");
                    _currentButn.Height = ReadInt("Height");
                    _currentButn.IconX = ReadInt("IconX");
                    _currentButn.IconY = ReadInt("IconY");
                    _currentButn.TextX = ReadInt("TextX");
                    _currentButn.TextY = ReadInt("TextY");
                    _currentButn.IconId = ReadUInt("IconId");
                    _currentButn.Hotkey = (byte)ReadInt("Hotkey");
                    _currentButn.Text = Field("Text").Value ?? string.Empty;
                    _resourceInfo.ModifiedData = _currentButn.Build();
                }

                _resourceInfo.IsModified = true;
                IsModified = false;
                _statusService?.ShowSuccess($"Updated {_resourceInfo.Tag.Trim()}-{_resourceInfo.Number}. Use Generate new file to write it.");
            }
            catch (Exception ex)
            {
                _statusService?.ShowError($"Failed to save interface resource: {ex.Message}", ex);
            }
        }

        private void AddField(string name, object original, object current, bool numeric)
        {
            Fields.Add(new InterfaceFieldViewModel(
                name,
                Convert.ToString(original, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
                Convert.ToString(current, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
                numeric));
        }

        private InterfaceFieldViewModel Field(string name)
        {
            return Fields.First(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        private int ReadInt(string name)
        {
            InterfaceFieldViewModel field = Field(name);
            if (!int.TryParse(field.Value, out int value))
                throw new InvalidDataException($"{name} must be an integer.");
            return value;
        }

        private uint ReadUInt(string name)
        {
            InterfaceFieldViewModel field = Field(name);
            if (!uint.TryParse(field.Value, out uint value))
                throw new InvalidDataException($"{name} must be an unsigned integer.");
            return value;
        }

        public override void Reload()
        {
            // The parent document re-opens the resource.
        }
    }
}
