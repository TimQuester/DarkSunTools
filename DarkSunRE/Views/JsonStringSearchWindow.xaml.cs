using DarkSunRE.ViewModels;
using System.Windows;

namespace DarkSunRE.Views
{
    public partial class JsonStringSearchWindow : Window
    {
        public JsonStringSearchWindow(string jsonFolder)
        {
            InitializeComponent();
            DataContext = new JsonStringSearchViewModel(jsonFolder);
            Loaded += (_, _) => SearchBox.Focus();
        }
    }
}
