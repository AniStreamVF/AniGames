using System.Windows.Controls;
using AniGames.App.ViewModels;

namespace AniGames.App.Views;

public partial class ThemeSelectorView : UserControl
{
    public ThemeSelectorView()
    {
        InitializeComponent();
        DataContext = new ThemeSelectorViewModel();
    }
}
