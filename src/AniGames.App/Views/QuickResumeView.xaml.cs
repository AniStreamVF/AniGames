using System.Windows.Controls;
using AniGames.App.ViewModels;

namespace AniGames.App.Views;

public partial class QuickResumeView : UserControl
{
    public QuickResumeView()
    {
        InitializeComponent();
        DataContext = new QuickResumeViewModel();
    }
}
