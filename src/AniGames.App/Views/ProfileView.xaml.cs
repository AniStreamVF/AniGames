using System.Windows.Controls;
using AniGames.App.ViewModels;

namespace AniGames.App.Views;

public partial class ProfileView : UserControl
{
    public ProfileView()
    {
        InitializeComponent();
        DataContext = new ProfileViewModel();
    }
}
