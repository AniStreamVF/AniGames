using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using AniGames.App.Services;
using AniGames.App.ViewModels;

namespace AniGames.App.Controls;

/// <summary>
/// Ligne de réglage navigable à la manette : gauche/droite ajuste la valeur
/// (slider), A ouvre le sélecteur déplié (options navigables), B ferme.
/// </summary>
public partial class AniSettingRow : UserControl
{
    public AniSettingRow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => RefreshFocus();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is SettingItemViewModel old)
            old.PropertyChanged -= OnVmPropertyChanged;
        if (e.NewValue is SettingItemViewModel item)
            item.PropertyChanged += OnVmPropertyChanged;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingItemViewModel.IsDropdownOpen))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                AppServices.Focus.RequestRebuild();
                // Remet le focus de navigation sur la ligne pour une reprise naturelle.
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                {
                    if (IsLoaded && LineButton is { IsVisible: true })
                        LineButton.Focus();
                });
            });
        }
    }

    /// <summary>Refait coïncider le focus du FocusLayer avec ce contrôle après rebuild.</summary>
    private void RefreshFocus()
    {
        if (DataContext is SettingItemViewModel { IsDropdownOpen: true } && LineButton is { IsVisible: true })
            LineButton.Focus();
    }
}