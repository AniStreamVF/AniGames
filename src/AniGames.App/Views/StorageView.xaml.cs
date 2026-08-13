using System.Windows.Controls;
using AniGames.App.ViewModels;

namespace AniGames.App.Views;

public partial class StorageView : UserControl
{
    public StorageView()
    {
        InitializeComponent();
        DataContext = new StorageViewModel();
    }
}
