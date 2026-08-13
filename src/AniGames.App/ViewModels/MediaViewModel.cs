using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using AniGames.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AniGames.App.ViewModels;

public sealed partial class TrackViewModel : ObservableObject
{
    public required string Title { get; init; }
    public required string Artist { get; init; }
    public required string Duration { get; init; }
    public required string Glyph { get; init; }

    [ObservableProperty]
    private bool isSelected;

    [ObservableProperty]
    private bool isPlaying;
}

public sealed partial class MediaTabViewModel : ObservableObject
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required string Glyph { get; init; }

    [ObservableProperty]
    private bool isActive;
}

/// <summary>Élément de la galerie (image ou vidéo).</summary>
public sealed partial class MediaItemViewModel : ObservableObject
{
    public required string Name { get; init; }
    public required string Glyph { get; init; }
    public string Duration { get; init; } = "";
    public bool IsVideo => Duration.Length > 0;
    public required SolidColorBrush Accent { get; init; }
}

/// <summary>
/// Section Média : trois onglets — liste de lecture (audio), galerie d'images
/// et vidéothèque. Le mini-lecteur contrôle la piste courante.
/// </summary>
public sealed partial class MediaViewModel : ObservableObject
{
    public ObservableCollection<MediaTabViewModel> Tabs { get; } = new();
    public ObservableCollection<TrackViewModel> Tracks { get; } = new();
    public ObservableCollection<MediaItemViewModel> Images { get; } = new();
    public ObservableCollection<MediaItemViewModel> Videos { get; } = new();

    [ObservableProperty]
    private MediaTabViewModel activeTab = null!;

    [ObservableProperty]
    private TrackViewModel? currentTrack;

    [ObservableProperty]
    private bool isPlaying;

    [ObservableProperty]
    private double progress;

    public string Title => "MÉDIA";

    public MediaViewModel()
    {
        BuildTabs();
        BuildAudio();
        BuildImages();
        BuildVideos();

        CurrentTrack = Tracks[0];
        Progress = 0.35;
        SelectTab(Tabs[0]);
    }

    private void BuildTabs()
    {
        Tabs.Add(new MediaTabViewModel { Key = "Audio", Label = "Audio", Glyph = "\uE8D6" });
        Tabs.Add(new MediaTabViewModel { Key = "Images", Label = "Images", Glyph = "\uEB9F" });
        Tabs.Add(new MediaTabViewModel { Key = "Videos", Label = "Videos", Glyph = "\uE714" });
    }

    private void BuildAudio()
    {
        var songs = new (string, string, string, string)[]
        {
            ("Neon Skyline", "Aurora Pulse", "4:12", "\uE7C5"),
            ("Midnight Circuit", "Vector Red", "3:48", "\uE7C5"),
            ("Pixels & Dust", "Clone Theory", "5:03", "\uE786"),
            ("Overdrive", "Synthwave Kid", "3:21", "\uE7C5"),
            ("Ghost Frequencies", "Lunar Loop", "4:37", "\uE786"),
            ("Final Boss", "Cluster EKO", "2:58", "\uE8D6"),
            ("Waiting Screen", "Static Bloom", "4:05", "\uE7C5"),
        };

        foreach (var (t, a, d, g) in songs)
            Tracks.Add(new TrackViewModel { Title = t, Artist = a, Duration = d, Glyph = g });
    }

    private static readonly Color[] _palette =
    {
        Color.FromRgb(0x2A, 0x4D, 0xF0),
        Color.FromRgb(0xE0, 0x4A, 0x6B),
        Color.FromRgb(0xF5, 0xA6, 0x23),
        Color.FromRgb(0x2F, 0xC4, 0x8E),
        Color.FromRgb(0x8E, 0x44, 0xE8),
        Color.FromRgb(0x25, 0xA1, 0xD8),
    };

    private static SolidColorBrush PaletteBrush(int i) => new(_palette[i % _palette.Length]);

    private void BuildImages()
    {
        var names = new[] { "Screenshot 01", "Screenshot 02", "Screenshot 03", "Screenshot 04", "Wallpapers", "Artworks", "Highlights", "Badges" };
        for (int i = 0; i < names.Length; i++)
            Images.Add(new MediaItemViewModel { Name = names[i], Glyph = "\uEB9F", Accent = PaletteBrush(i) });
    }

    private void BuildVideos()
    {
        var clips = new (string, string)[]
        {
            ("Best-of Multijoueur", "12:48"),
            ("Bande-annonce E3", "2:31"),
            ("Speedrun Record", "10:05"),
            ("Retrospective 2025", "7:56"),
            ("Interview Dev", "15:20"),
            ("Tutoriel Niveau 1", "4:44"),
        };
        for (int i = 0; i < clips.Length; i++)
            Videos.Add(new MediaItemViewModel { Name = clips[i].Item1, Glyph = "\uE714", Duration = clips[i].Item2, Accent = PaletteBrush(i + 2) });
    }

    [RelayCommand]
    private void SelectTab(MediaTabViewModel tab)
    {
        foreach (var t in Tabs)
            t.IsActive = t == tab;
        ActiveTab = tab;
    }

    [RelayCommand]
    private void SelectItem(MediaItemViewModel item)
    {
        ToastService.Instance.Info(item.IsVideo ? "Video" : "Image",
            $"{item.Name}" + (item.IsVideo ? $" — {item.Duration}" : " — ouverte dans la visionneuse"));
    }

    [RelayCommand]
    private void SelectTrack(TrackViewModel track)
    {
        foreach (var t in Tracks)
        {
            t.IsSelected = t == track;
            t.IsPlaying = t == track;
        }

        CurrentTrack = track;
        IsPlaying = true;
        Progress = 0.1;
        ToastService.Instance.Info("Lecture", $"{track.Title} — {track.Artist}");
    }

    [RelayCommand]
    private void TogglePlay()
    {
        if (CurrentTrack is null) return;
        IsPlaying = !IsPlaying;
        CurrentTrack.IsPlaying = IsPlaying;
    }

    [RelayCommand]
    private void NextTrack()
    {
        if (CurrentTrack is null) return;
        var idx = Tracks.IndexOf(CurrentTrack);
        var next = Tracks[(idx + 1) % Tracks.Count];
        SelectTrack(next);
    }

    [RelayCommand]
    private void Back() => AppServices.Navigation.Back();
}