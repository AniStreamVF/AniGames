using System.Xml.Linq;

namespace AniGames.Emulators;

/// <summary>
/// Lit et ecrit le settings.xml de CEMU pour que les parametres
/// d'emulation soient gerent directement depuis notre app.
/// Base sur la structure CemuConfig.h du source CEMU (MPL 2.0).
/// </summary>
public sealed class CemuConfigService
{
    private readonly string _cemuDir;
    private readonly string _settingsPath;
    private XDocument? _doc;

    public CemuConfigService(string cemuInstallDir)
    {
        _cemuDir = cemuInstallDir;
        _settingsPath = Path.Combine(cemuInstallDir, "settings.xml");
        Load();
    }

    // ── Graphic API ──
    // 0 = OpenGL, 1 = Vulkan, 2 = Metal
    public int GraphicApi
    {
        get => GetInt("graphic_api", 1); // Vulkan par defaut
        set => SetInt("graphic_api", value);
    }

    public string GraphicApiLabel => GraphicApi switch
    {
        0 => "OpenGL",
        1 => "Vulkan",
        _ => "OpenGL"
    };

    // ── VSync ──
    public int VSync
    {
        get => GetInt("vsync", 0);
        set => SetInt("vsync", value);
    }

    // ── Async shader compilation ──
    public bool AsyncCompile
    {
        get => GetBool("async_compile", true);
        set => SetBool("async_compile", value);
    }

    // ── Upscale filter ──
    // 0 = Bilinear, 1 = Bicubic, 2 = Bicubic Hermite, 3 = Nearest
    public int UpscaleFilter
    {
        get => GetInt("upscale_filter", 1);
        set => SetInt("upscale_filter", value);
    }

    // ── Downscale filter ──
    public int DownscaleFilter
    {
        get => GetInt("downscale_filter", 0);
        set => SetInt("downscale_filter", value);
    }

    // ── Fullscreen scaling ──
    // 0 = Keep aspect ratio, 1 = Stretch
    public int FullscreenScaling
    {
        get => GetInt("fullscreen_scaling", 0);
        set => SetInt("fullscreen_scaling", value);
    }

    // ── CPU Mode ──
    // 0 = Single-core interpreter, 1 = Single-core recompiler, 3 = Multi-core recompiler, 4 = Auto
    public int CpuMode
    {
        get => GetInt("cpu_mode", 4);
        set => SetInt("cpu_mode", value);
    }

    public string CpuModeLabel => CpuMode switch
    {
        0 => "Single-core interpreter",
        1 => "Single-core recompiler",
        3 => "Multi-core recompiler",
        4 => "Auto",
        _ => "Auto"
    };

    // ── Console language ──
    // 0=JA, 1=EN, 2=FR, 3=DE, 4=IT, 5=ES, 6=ZH, 7=KO, 8=NL, 9=PT, 10=RU, 11=TW
    public int ConsoleLanguage
    {
        get => GetInt("console_language", 2); // FR par defaut
        set => SetInt("console_language", value);
    }

    // ── Audio ──
    public int AudioApi
    {
        get => GetAudioInt("api", 0);
        set => SetAudioInt("api", value);
    }

    public int AudioDelay
    {
        get => GetAudioInt("delay", 2);
        set => SetAudioInt("delay", value);
    }

    public int TvVolume
    {
        get => GetAudioInt("TVVolume", 50);
        set => SetAudioInt("TVVolume", value);
    }

    public int PadVolume
    {
        get => GetAudioInt("PadVolume", 0);
        set => SetAudioInt("PadVolume", value);
    }

    // ── Fullscreen ──
    public bool Fullscreen
    {
        get => GetBool("fullscreen", true);
        set => SetBool("fullscreen", value);
    }

    // ── Overlay / OSD ──
    public bool OverlayFps
    {
        get => GetOverlayBool("FPS", false);
        set => SetOverlayBool("FPS", value);
    }

    public bool OverlayDrawCalls
    {
        get => GetOverlayBool("DrawCalls", false);
        set => SetOverlayBool("DrawCalls", value);
    }

    public bool OverlayCpuUsage
    {
        get => GetOverlayBool("CPUUsage", false);
        set => SetOverlayBool("CPUUsage", value);
    }

    public bool OverlayRamUsage
    {
        get => GetOverlayBool("RAMUsage", false);
        set => SetOverlayBool("RAMUsage", value);
    }

    // ── Window size ──
    public int WindowWidth
    {
        get => GetWindowInt("width", 1280);
        set => SetWindowInt("width", value);
    }

    public int WindowHeight
    {
        get => GetWindowInt("height", 720);
        set => SetWindowInt("height", value);
    }

    // ── Game paths ──
    public List<string> GamePaths
    {
        get
        {
            EnsureDoc();
            var paths = new List<string>();
            foreach (var el in _doc!.Root!.Elements("game_paths").Elements("path"))
            {
                var v = el.Value?.Trim();
                if (!string.IsNullOrEmpty(v)) paths.Add(v);
            }
            return paths;
        }
        set
        {
            EnsureDoc();
            _doc!.Root!.Elements("game_paths").Remove();
            var container = new XElement("game_paths");
            foreach (var p in value) container.Add(new XElement("path", p));
            _doc.Root!.Add(container);
            Save();
        }
    }

    // ── MLC path (Wii U NAND) ──
    public string MlcPath
    {
        get => GetString("mlc_path", "");
        set => SetString("mlc_path", value);
    }

    // ── Discord presence ──
    public bool UseDiscordPresence
    {
        get => GetBool("use_discord_presence", false);
        set => SetBool("use_discord_presence", value);
    }

    // ── Check updates ──
    public bool CheckUpdate
    {
        get => GetBool("check_update", false);
        set => SetBool("check_update", value);
    }

    // ── Permanent storage ──
    public bool PermanentStorage
    {
        get => GetBool("permanent_storage", true);
        set => SetBool("permanent_storage", value);
    }

    // ── Load / Save ──
    public void Load()
    {
        try
        {
            if (File.Exists(_settingsPath))
                _doc = XDocument.Load(_settingsPath);
            else
                _doc = CreateDefault();
        }
        catch
        {
            _doc = CreateDefault();
        }
    }

    public void Save()
    {
        if (_doc == null) return;
        try
        {
            _doc.Save(_settingsPath);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[CemuConfig] Save error: {ex.Message}");
        }
    }

    /// <summary>Genere le settings.xml par defaut (meme structure que CEMU source).</summary>
    public void CreateDefaultConfig()
    {
        _doc = CreateDefault();
        Save();
    }

    private XDocument CreateDefault()
    {
        return new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement("content",
                new XElement("logflag", "0"),
                new XElement("advanced_ppc_logging", "false"),
                new XElement("mlc_path", ""),
                new XElement("permanent_storage", "true"),
                new XElement("language", "1"),
                new XElement("use_discord_presence", "false"),
                new XElement("fullscreen_menubar", "false"),
                new XElement("fullscreen", "true"),
                new XElement("console_language", "2"),
                new XElement("check_update", "false"),
                new XElement("save_screenshot", "false"),
                new XElement("vk_warning", "false"),
                new XElement("gp_download", "true"),
                new XElement("fullscreen_scaling", "0"),
                new XElement("graphic_api", "1"),
                new XElement("graphic_device", new XElement("name", "")),
                new XElement("vsync", "0"),
                new XElement("upscale_filter", "1"),
                new XElement("downscale_filter", "0"),
                new XElement("async_compile", "true"),
                new XElement("cpu_mode", "4"),
                new XElement("Audio",
                    new XElement("api", "0"),
                    new XElement("delay", "2"),
                    new XElement("TVVolume", "50"),
                    new XElement("PadVolume", "0"),
                    new XElement("InputVolume", "50")
                ),
                new XElement("Account",
                    new XElement("PersistentId", "0x80000001")
                ),
                new XElement("Overlay",
                    new XElement("Position", "0"),
                    new XElement("TextColor", "4294967295"),
                    new XElement("TextScale", "100"),
                    new XElement("FPS", "false"),
                    new XElement("DrawCalls", "false"),
                    new XElement("CPUUsage", "false"),
                    new XElement("CPUPerCoreUsage", "false"),
                    new XElement("RAMUsage", "false"),
                    new XElement("VRAMUsage", "false"),
                    new XElement("Debug", "false")
                ),
                new XElement("window_position",
                    new XElement("x", "-1"),
                    new XElement("y", "-1")
                ),
                new XElement("window_size",
                    new XElement("width", "1280"),
                    new XElement("height", "720")
                ),
                new XElement("game_paths")
            )
        );
    }

    // ── Helpers XML ──
    private void EnsureDoc()
    {
        if (_doc == null) Load();
    }

    private string GetString(string key, string def)
    {
        EnsureDoc();
        var el = _doc!.Root!.Element(key);
        return el?.Value?.Trim() ?? def;
    }

    private void SetString(string key, string value)
    {
        EnsureDoc();
        var el = _doc!.Root!.Element(key);
        if (el != null) el.Value = value;
        else _doc.Root!.Add(new XElement(key, value));
        Save();
    }

    private int GetInt(string key, int def)
    {
        EnsureDoc();
        var el = _doc!.Root!.Element(key);
        if (el != null && int.TryParse(el.Value?.Trim(), out var v)) return v;
        return def;
    }

    private void SetInt(string key, int value)
    {
        EnsureDoc();
        var el = _doc!.Root!.Element(key);
        if (el != null) el.Value = value.ToString();
        else _doc.Root!.Add(new XElement(key, value.ToString()));
        Save();
    }

    private bool GetBool(string key, bool def)
    {
        EnsureDoc();
        var el = _doc!.Root!.Element(key);
        if (el != null) return el.Value?.Trim().ToLowerInvariant() == "true";
        return def;
    }

    private void SetBool(string key, bool value)
    {
        EnsureDoc();
        var el = _doc!.Root!.Element(key);
        if (el != null) el.Value = value ? "true" : "false";
        else _doc.Root!.Add(new XElement(key, value ? "true" : "false"));
        Save();
    }

    private int GetAudioInt(string key, int def)
    {
        EnsureDoc();
        var audio = _doc!.Root!.Element("Audio");
        if (audio == null) return def;
        var el = audio.Element(key);
        if (el != null && int.TryParse(el.Value?.Trim(), out var v)) return v;
        return def;
    }

    private void SetAudioInt(string key, int value)
    {
        EnsureDoc();
        var audio = _doc!.Root!.Element("Audio");
        if (audio == null) { audio = new XElement("Audio"); _doc.Root!.Add(audio); }
        var el = audio.Element(key);
        if (el != null) el.Value = value.ToString();
        else audio.Add(new XElement(key, value.ToString()));
        Save();
    }

    private bool GetOverlayBool(string key, bool def)
    {
        EnsureDoc();
        var overlay = _doc!.Root!.Element("Overlay");
        if (overlay == null) return def;
        var el = overlay.Element(key);
        if (el != null) return el.Value?.Trim().ToLowerInvariant() == "true";
        return def;
    }

    private void SetOverlayBool(string key, bool value)
    {
        EnsureDoc();
        var overlay = _doc!.Root!.Element("Overlay");
        if (overlay == null) { overlay = new XElement("Overlay"); _doc.Root!.Add(overlay); }
        var el = overlay.Element(key);
        if (el != null) el.Value = value ? "true" : "false";
        else overlay.Add(new XElement(key, value ? "true" : "false"));
        Save();
    }

    private int GetWindowInt(string key, int def)
    {
        EnsureDoc();
        var ws = _doc!.Root!.Element("window_size");
        if (ws == null) return def;
        var el = ws.Element(key);
        if (el != null && int.TryParse(el.Value?.Trim(), out var v)) return v;
        return def;
    }

    private void SetWindowInt(string key, int value)
    {
        EnsureDoc();
        var ws = _doc!.Root!.Element("window_size");
        if (ws == null) { ws = new XElement("window_size"); _doc.Root!.Add(ws); }
        var el = ws.Element(key);
        if (el != null) el.Value = value.ToString();
        else ws.Add(new XElement(key, value.ToString()));
        Save();
    }
}
