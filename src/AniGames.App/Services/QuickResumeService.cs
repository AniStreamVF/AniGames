using AniGames.Core.Models;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using AniGames.App.Services;

namespace AniGames.App.Services;

/// <summary>Service de gestion du Quick Resume (reprise rapide).</summary>
public sealed class QuickResumeService
{
    private static readonly string SlotsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AniGames", "quick_resume.json");
    
    private const int MaxSlots = 4;
    private readonly ObservableCollection<QuickResumeSlot> _slots = new();
    
    public ObservableCollection<QuickResumeSlot> Slots => _slots;
    
    public QuickResumeService()
    {
        LoadSlots();
    }
    
    public void LoadSlots()
    {
        try
        {
            if (File.Exists(SlotsPath))
            {
                var json = File.ReadAllText(SlotsPath);
                var loaded = JsonSerializer.Deserialize<List<QuickResumeSlot>>(json) ?? new List<QuickResumeSlot>();
                _slots.Clear();
                foreach (var slot in loaded)
                    _slots.Add(slot);
            }
            else
            {
                // Initialize empty slots
                for (int i = 0; i < MaxSlots; i++)
                    _slots.Add(new QuickResumeSlot { Id = i });
            }
        }
        catch
        {
            _slots.Clear();
            for (int i = 0; i < MaxSlots; i++)
                _slots.Add(new QuickResumeSlot { Id = i });
        }
    }
    
    public void SaveSlots()
    {
        try
        {
            var directory = Path.GetDirectoryName(SlotsPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);
            
            var json = JsonSerializer.Serialize(_slots.ToList(), new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SlotsPath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[QUICKRESUME] Erreur sauvegarde: {ex.Message}");
        }
    }
    
    public bool AddToQuickResume(Game game)
    {
        // Check if game already in a slot
        var existingSlot = _slots.FirstOrDefault(s => s.Game?.Id == game.Id);
        if (existingSlot != null)
        {
            existingSlot.LastResume = DateTime.Now;
            existingSlot.ResumeCount++;
            SaveSlots();
            return true;
        }
        
        // Find oldest inactive slot
        var oldestSlot = _slots
            .Where(s => !s.IsActive)
            .OrderBy(s => s.LastResume)
            .FirstOrDefault();
        
        if (oldestSlot == null)
        {
            // All slots full, replace oldest
            oldestSlot = _slots.OrderBy(s => s.LastResume).First();
        }
        
        oldestSlot.Game = game;
        oldestSlot.LastResume = DateTime.Now;
        oldestSlot.ResumeCount = 1;
        oldestSlot.ScreenshotPath = GenerateScreenshotPath(game);
        
        SaveSlots();
        return true;
    }
    
    public Game? ResumeFromSlot(int slotId)
    {
        var slot = _slots.FirstOrDefault(s => s.Id == slotId);
        if (slot?.Game == null)
        {
            return null;
        }
        
        slot.LastResume = DateTime.Now;
        slot.ResumeCount++;
        SaveSlots();
        
        return slot.Game;
    }
    
    public void ClearSlot(int slotId)
    {
        var slot = _slots.FirstOrDefault(s => s.Id == slotId);
        if (slot != null)
        {
            slot.Game = null;
            slot.LastResume = DateTime.MinValue;
            slot.ResumeCount = 0;
            slot.ScreenshotPath = null;
            SaveSlots();
            ToastService.Instance.Info("Quick Resume", "Slot libéré");
        }
    }
    
    private string GenerateScreenshotPath(Game game)
    {
        var screenshotsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AniGames", "Screenshots");
        
        if (!Directory.Exists(screenshotsDir))
            Directory.CreateDirectory(screenshotsDir);
        
        return Path.Combine(screenshotsDir, $"{game.Id}_{DateTime.Now:yyyyMMdd_HHmmss}.png");
    }
}
