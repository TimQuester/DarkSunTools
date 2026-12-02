using System.Collections.Generic;
using System.Windows;
using DarkSunRE.Models;
using DarkSunRE.ViewModels;

namespace DarkSunRE.Views
{
    public partial class ExeStringsWindow : Window
    {
        public ExeStringsWindow(
            string exePath,
            string originalExePath,
            string jsonFolderPath,
            IEnumerable<TransliterationRule>? rules)
        {
            InitializeComponent();
            DataContext = new ExeStringsViewModel(exePath, originalExePath, jsonFolderPath, rules);
        }
    }
}
