using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

/// <summary>
/// Discovers per-application configuration files (%APPDATA%, %LOCALAPPDATA%, %USERPROFILE%, %DOCUMENTS%,
/// portable install folders, and HKCU Registry keys), checks whether an up-to-date backup exists in a unified
/// transferable backup folder, backs up / restores configs cleanly across drive formats, packages the full
/// backup folder into a single transferable .zip archive, and flags apps that require manual export.
/// </summary>
public sealed class ConfigBackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Bloated cache / temp / crash dump directories skipped automatically during config backups so
    /// backups stay compact, fast, and clean to restore after a format.
    /// </summary>
    private static readonly HashSet<string> GlobalExcludedDirNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cache", "Caches", "Code Cache", "GPUCache", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache",
        "ShaderCache", "GrShaderCache", "GraphiteDawnCache", "Crashpad", "Crash Reports", "Minidumps",
        "logs", "log", "Temp", "tmp", "blob_storage", "Service Worker", "IndexedDB", "Media Cache",
        "media_cache", "VideoDecodeStats", "Local Storage", "Session Storage", "WebStorage",
        "Network", "Partition", "Partitions", "Dictionaries", "DictionariesCache", "Updater", "updates",
        "Update", "SquirrelTemp", "node_modules", "__pycache__", ".git", "Backups", "backup"
    };

    private static readonly string[] PortableConfigExtensions =
    {
        ".ini", ".cfg", ".conf", ".json", ".toml", ".yaml", ".yml", ".xml", ".nip", ".properties"
    };

    /// <summary>
    /// Curated knowledge base mapping Windows applications to their exact config paths, HKCU registry keys,
    /// or Manual Export guidance (e.g. DPAPI-encrypted databases, cloud-synced accounts, giant LLM models, vaults).
    /// </summary>
    private static readonly List<ConfigBackupRule> Rules = new()
    {
        // ==================== AUTOMATIC CONFIG BACKUP RULES ====================
        new() { MatchPattern = @"OBS Studio", Paths = new[] { @"%APPDATA%\obs-studio" }, ExcludeSubdirs = new[] { "logs", "crashes", "profiler_data", "plugin_config\\obs-browser" } },
        new() { MatchPattern = @"qBittorrent", Paths = new[] { @"%APPDATA%\qBittorrent", @"%LOCALAPPDATA%\qBittorrent\nova3" }, ExcludeSubdirs = new[] { "logs", "GeoDB", "rss\\articles" } },
        new() { MatchPattern = @"Notepad\+\+", Paths = new[] { @"%APPDATA%\Notepad++" }, ExcludeSubdirs = new[] { "backup" } },
        new() { MatchPattern = @"yt-dlp", Paths = new[] { @"%APPDATA%\yt-dlp", @"%USERPROFILE%\yt-dlp.conf", @"%INSTALLDIR%\yt-dlp.conf" } },
        new() { MatchPattern = @"VirtualBox", Paths = new[] { @"%USERPROFILE%\.VirtualBox" }, ExcludeSubdirs = new[] { "VBoxSVC.log" } },
        new() { MatchPattern = @"\bWSL\b|Windows Subsystem for Linux", Paths = new[] { @"%USERPROFILE%\.wslconfig" } },
        new() { MatchPattern = @"^Git$|Git for Windows", Paths = new[] { @"%USERPROFILE%\.gitconfig", @"%USERPROFILE%\.gitignore_global" } },
        new() { MatchPattern = @"OpenVPN", Paths = new[] { @"%USERPROFILE%\OpenVPN\config", @"%PROGRAMFILES%\OpenVPN\config" } },
        new() { MatchPattern = @"VLC", Paths = new[] { @"%APPDATA%\vlc" } },
        new() { MatchPattern = @"\bmpv\b", Paths = new[] { @"%APPDATA%\mpv", @"%INSTALLDIR%\portable_config" } },
        new() { MatchPattern = @"Audacity", Paths = new[] { @"%APPDATA%\audacity" }, ExcludeSubdirs = new[] { "SessionData", "AutoSave" } },
        new() { MatchPattern = @"MKVToolNix", Paths = new[] { @"%LOCALAPPDATA%\bunkus.org\mkvtoolnix-gui" } },
        new() { MatchPattern = @"MediaInfo", Paths = new[] { @"%APPDATA%\MediaInfo" } },
        new() { MatchPattern = @"Mp3tag", Paths = new[] { @"%APPDATA%\Mp3tag" } },
        new() { MatchPattern = @"IrfanView", Paths = new[] { @"%APPDATA%\IrfanView", @"%INSTALLDIR%\i_view64.ini" } },
        new() { MatchPattern = @"GIMP", Paths = new[] { @"%APPDATA%\GIMP" }, ExcludeSubdirs = new[] { "tmp", "swap" } },
        new() { MatchPattern = @"HandBrake", Paths = new[] { @"%APPDATA%\HandBrake" }, ExcludeSubdirs = new[] { "logs" } },
        new() { MatchPattern = @"Shutter Encoder", Paths = new[] { @"%DOCUMENTS%\Shutter Encoder", @"%APPDATA%\Shutter Encoder" } },
        new() { MatchPattern = @"LosslessCut", Paths = new[] { @"%APPDATA%\LosslessCut" } },
        new() { MatchPattern = @"StaxRip", Paths = new[] { @"%APPDATA%\StaxRip", @"%LOCALAPPDATA%\StaxRip" } },
        new() { MatchPattern = @"foobar2000", Paths = new[] { @"%APPDATA%\foobar2000-v2", @"%APPDATA%\foobar2000" }, ExcludeSubdirs = new[] { "crash reports", "library-v2.0" } },
        new() { MatchPattern = @"MusicBee", Paths = new[] { @"%APPDATA%\MusicBee" }, ExcludeSubdirs = new[] { "InternalCache", "AutoBackup" } },
        new() { MatchPattern = @"CUETools", Paths = new[] { @"%APPDATA%\CUE Tools", @"%INSTALLDIR%\settings.txt" } },
        new() { MatchPattern = @"FileZilla", Paths = new[] { @"%APPDATA%\FileZilla" } },
        new() { MatchPattern = @"FreeFileSync", Paths = new[] { @"%APPDATA%\FreeFileSync" } },
        new() { MatchPattern = @"HWiNFO", Paths = new[] { @"%INSTALLDIR%\HWiNFO64.INI" }, RegistryKeys = new[] { @"HKCU\Software\HWiNFO64" } },
        new() { MatchPattern = @"CrystalDiskInfo", Paths = new[] { @"%INSTALLDIR%\DiskInfo.ini", @"%INSTALLDIR%\Smart" } },
        new() { MatchPattern = @"System Informer", Paths = new[] { @"%APPDATA%\SystemInformer" } },
        new() { MatchPattern = @"FanControl", Paths = new[] { @"%INSTALLDIR%\Configurations", @"%LOCALAPPDATA%\FanControl\Configurations" } },
        new() { MatchPattern = @"OpenRGB", Paths = new[] { @"%APPDATA%\OpenRGB" } },
        new() { MatchPattern = @"NVIDIA Profile Inspector", Paths = new[] { @"%INSTALLDIR%\CustomSettingNames.xml", @"%INSTALLDIR%\Reference.xml" } },
        new() { MatchPattern = @"MSI Afterburner", Paths = new[] { @"C:\Program Files (x86)\MSI Afterburner\Profiles" } },
        new() { MatchPattern = @"RivaTuner|RTSS", Paths = new[] { @"C:\Program Files (x86)\RivaTuner Statistics Server\Profiles" } },
        new() { MatchPattern = @"Everything", Paths = new[] { @"%APPDATA%\Everything" } },
        new() { MatchPattern = @"ShareX", Paths = new[] { @"%DOCUMENTS%\ShareX\ApplicationConfig.json", @"%DOCUMENTS%\ShareX\HotkeysConfig.json", @"%DOCUMENTS%\ShareX\UploadersConfig.json" } },
        new() { MatchPattern = @"PowerToys", Paths = new[] { @"%LOCALAPPDATA%\Microsoft\PowerToys" }, ExcludeSubdirs = new[] { "Logs", "Updates", "Backup" } },
        new() { MatchPattern = @"Windows Terminal", Paths = new[] { @"%LOCALAPPDATA%\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json" } },
        new() { MatchPattern = @"PowerShell 7|PowerShell", Paths = new[] { @"%DOCUMENTS%\PowerShell\Microsoft.PowerShell_profile.ps1", @"%DOCUMENTS%\PowerShell\profile.ps1" } },
        new() { MatchPattern = @"7-Zip", RegistryKeys = new[] { @"HKCU\Software\7-Zip" } },
        new() { MatchPattern = @"NanaZip", RegistryKeys = new[] { @"HKCU\Software\NanaZip" } },
        new() { MatchPattern = @"WinDirStat", RegistryKeys = new[] { @"HKCU\Software\Seifert\WinDirStat" } },
        new() { MatchPattern = @"WizTree", Paths = new[] { @"%APPDATA%\WizTree" } },
        new() { MatchPattern = @"HxD", Paths = new[] { @"%APPDATA%\Mael\HxD" } },
        new() { MatchPattern = @"RSS Guard", Paths = new[] { @"%LOCALAPPDATA%\RSS Guard 4", @"%APPDATA%\RSS Guard", @"%INSTALLDIR%\data4" } },
        new() { MatchPattern = @"Halloy", Paths = new[] { @"%APPDATA%\halloy" } },
        new() { MatchPattern = @"Visual Studio Code", Paths = new[] { @"%APPDATA%\Code\User\settings.json", @"%APPDATA%\Code\User\keybindings.json", @"%APPDATA%\Code\User\snippets" } },
        new() { MatchPattern = @"Playnite", Paths = new[] { @"%APPDATA%\Playnite\config.json", @"%APPDATA%\Playnite\fullscreenConfig.json", @"%APPDATA%\Playnite\ExtensionsData" } },
        new() { MatchPattern = @"Ludusavi", Paths = new[] { @"%APPDATA%\ludusavi" } },
        new() { MatchPattern = @"Heroic", Paths = new[] { @"%APPDATA%\heroic\config.json", @"%APPDATA%\heroic\store" } },
        new() { MatchPattern = @"Moonlight", RegistryKeys = new[] { @"HKCU\Software\Moonlight Game Streaming Project" } },
        new() { MatchPattern = @"Sunshine", Paths = new[] { @"%PROGRAMFILES%\Sunshine\config" } },
        new() { MatchPattern = @"DLSS Swapper", Paths = new[] { @"%LOCALAPPDATA%\DLSS Swapper" } },
        new() { MatchPattern = @"Wireshark", Paths = new[] { @"%APPDATA%\Wireshark" } },
        new() { MatchPattern = @"simplewall", Paths = new[] { @"%APPDATA%\Henry++\simplewall", @"%INSTALLDIR%\profile.xml" } },
        new() { MatchPattern = @"LibreOffice", Paths = new[] { @"%APPDATA%\LibreOffice\4\user" }, ExcludeSubdirs = new[] { "cache", "temp", "backup" } },
        new() { MatchPattern = @"SumatraPDF", Paths = new[] { @"%LOCALAPPDATA%\SumatraPDF\SumatraPDF-settings.txt" } },
        new() { MatchPattern = @"LocalSend", Paths = new[] { @"%APPDATA%\org.localsend" } },
        new() { MatchPattern = @"TeXstudio", Paths = new[] { @"%APPDATA%\texstudio" } },
        new() { MatchPattern = @"JDownloader", Paths = new[] { @"%LOCALAPPDATA%\JDownloader 2.0\cfg" } },
        new() { MatchPattern = @"Thunderbird", Paths = new[] { @"%APPDATA%\Thunderbird\profiles.ini" } },
        new() { MatchPattern = @"Equalizer APO", Paths = new[] { @"%PROGRAMFILES%\EqualizerAPO\config" } },
        new() { MatchPattern = @"CapFrameX", Paths = new[] { @"%DOCUMENTS%\CapFrameX\Configuration" } },
        new() { MatchPattern = @"K-Lite Codec Pack", RegistryKeys = new[] { @"HKCU\Software\MPC-HC", @"HKCU\Software\LAV" } },
        new() { MatchPattern = @"Antigravity", Paths = new[] { @"%APPDATA%\Antigravity\User\settings.json", @"%APPDATA%\Antigravity\User\keybindings.json" } },
        new() { MatchPattern = @"Bloodborne PC", Paths = new[] { @"%INSTALLDIR%\user", @"%APPDATA%\shadPS4" } },
        new() { MatchPattern = @"VODKA", Paths = new[] { @"%APPDATA%\vodka", @"%LOCALAPPDATA%\vodka", @"%INSTALLDIR%\config.toml", @"%INSTALLDIR%\config.json" } },
        new() { MatchPattern = @"BSManager", Paths = new[] { @"%APPDATA%\bs-manager" } },
        new()
        {
            MatchPattern = @"^Discord$|Discord",
            Paths = new[]
            {
                @"%APPDATA%\discord\settings.json",
                @"%APPDATA%\BetterDiscord\data",
                @"%APPDATA%\BetterDiscord\plugins",
                @"%APPDATA%\BetterDiscord\themes",
                @"%APPDATA%\Vencord\settings",
                @"%APPDATA%\Equicord\settings"
            }
        },
        new()
        {
            MatchPattern = @"^Steam$",
            Paths = new[]
            {
                @"%PROGRAMFILES(X86)%\Steam\config\config.vdf",
                @"%PROGRAMFILES(X86)%\Steam\config\DialogConfig.vdf",
                @"%INSTALLDIR%\config\config.vdf",
                @"%INSTALLDIR%\config\DialogConfig.vdf"
            },
            RegistryKeys = new[] { @"HKCU\Software\Valve\Steam" }
        },

        // ==================== MANUAL EXPORT REQUIRED (Shows "Manual Export" Badge) ====================
        new()
        {
            MatchPattern = @"Docker Desktop",
            Kind = ConfigBackupKind.ManualExportRequired,
            Paths = new[] { @"%APPDATA%\Docker\settings-store.json", @"%USERPROFILE%\.docker\config.json" },
            ManualInstructions = "Docker Desktop stores WSL2 container volumes & images separately. Export custom images with 'docker save' or WSL distros with 'wsl --export docker-desktop-data', and save settings via Docker Desktop UI."
        },
        new()
        {
            MatchPattern = @"Ollama",
            Kind = ConfigBackupKind.ManualExportRequired,
            Paths = new[] { @"%USERPROFILE%\.ollama" },
            ManualInstructions = "Ollama stores downloaded LLM weights in %USERPROFILE%\\.ollama\\models (often 10–100+ GB). Copy the models folder manually or record 'ollama list' so you can re-pull models after formatting."
        },
        new()
        {
            MatchPattern = @"Signal",
            Kind = ConfigBackupKind.ManualExportRequired,
            ManualInstructions = "Signal Desktop encrypts its local SQLCipher database using your current Windows DPAPI key — copying %APPDATA%\\Signal directly will NOT decrypt after formatting Windows. Re-link Signal Desktop to your phone after reinstalling."
        },
        new()
        {
            MatchPattern = @"Obsidian",
            Kind = ConfigBackupKind.ManualExportRequired,
            Paths = new[] { @"%APPDATA%\obsidian\obsidian.json" },
            ManualInstructions = "Obsidian stores all notes, plugins, and .obsidian settings inside your Vault folder(s), not AppData. Back up your Vault folder directly (or use Git / Obsidian Sync), then attach a note or vault archive here."
        },
        new()
        {
            MatchPattern = @"KeePassXC",
            Kind = ConfigBackupKind.ManualExportRequired,
            Paths = new[] { @"%APPDATA%\KeePassXC" },
            ManualInstructions = "Back up your encrypted .kdbx password database (and any keyfile) manually to an encrypted drive/USB. Use 'Add Export' if you also want to track your KeePassXC config here."
        },
        new()
        {
            MatchPattern = @"Bitwarden",
            Kind = ConfigBackupKind.ManualExportRequired,
            ManualInstructions = "Bitwarden syncs via cloud, but you should export an encrypted vault backup manually via Bitwarden → File → Export Vault (.json password-protected) before formatting."
        },
        new()
        {
            MatchPattern = @"OpenSSH",
            Kind = ConfigBackupKind.ManualExportRequired,
            Paths = new[] { @"%USERPROFILE%\.ssh" },
            ManualInstructions = "Contains private SSH keys (id_ed25519 / id_rsa) and %USERPROFILE%\\.ssh\\config. Back up your .ssh folder manually to an encrypted USB/password manager rather than an unencrypted folder."
        },
        new()
        {
            MatchPattern = @"Firefox|LibreWolf|Zen Browser",
            Kind = ConfigBackupKind.ManualExportRequired,
            Paths = new[] { @"%APPDATA%\Mozilla\Firefox", @"%APPDATA%\librewolf", @"%APPDATA%\zen" },
            ManualInstructions = "Browser profiles contain cookies, saved logins, and large caches. Export bookmarks (HTML/JSON) & passwords or enable Firefox Sync, or manually copy your active profile folder from %APPDATA%."
        },
        new()
        {
            MatchPattern = @"Brave|Google Chrome|Vivaldi",
            Kind = ConfigBackupKind.ManualExportRequired,
            ManualInstructions = "Chromium browsers encrypt saved passwords & cookies using your Windows DPAPI key — raw folder copies lose passwords after a format. Export Bookmarks + Passwords CSV or enable Browser Sync manually."
        },
        new()
        {
            MatchPattern = @"Safing Portmaster",
            Kind = ConfigBackupKind.ManualExportRequired,
            Paths = new[] { @"%PROGRAMDATA%\Safing\Portmaster" },
            ManualInstructions = "Export custom firewall/DNS rules manually from Portmaster Settings, or back up %PROGRAMDATA%\\Safing\\Portmaster\\databases while the Portmaster service is stopped."
        },
        new()
        {
            MatchPattern = @"Spotify|Notion|Telegram|Epic Games|GOG GALAXY|Battle\.net|EA app|Ubisoft Connect|Rockstar Games|NVIDIA App|Proton VPN|Mullvad VPN|Bitdefender|Malwarebytes|PS Remote Play",
            Kind = ConfigBackupKind.ManualExportRequired,
            ManualInstructions = "Account/cloud-synced app (sign in after reinstall to restore settings). Export any local macros or custom rules manually if needed, then click '✓' to mark as done."
        },
        new()
        {
            MatchPattern = @"VeraCrypt",
            Kind = ConfigBackupKind.ManualExportRequired,
            Paths = new[] { @"%APPDATA%\VeraCrypt" },
            ManualInstructions = "Back up your VeraCrypt volume headers (Tools → Backup Volume Header) and keyfiles manually to an offline/encrypted medium."
        },

        // ==================== NO PERSISTENT CONFIG NEEDED ====================
        new() { MatchPattern = @"^FFmpeg$|Nmap|CPU-Z|HWMonitor|GPU-Z|WinCDEmu|Node\.js|Python|OpenSSL|Java|JDK|DirectX|PhysX|Display Driver Uninstaller|DDU|Rufus|Steam Achievement Manager|SDIO|Snappy Driver|OpenDriverUpdater|Npcap|Bulk Crap Uninstaller|Sysinternals", Kind = ConfigBackupKind.NoConfigNeeded }
    };

    /// <summary>
    /// Scans every monitored application for live local configurations (AppData, LocalAppData, Documents,
    /// portable install folders, HKCU registry) and compares them against the unified ConfigBackupRoot folder.
    /// </summary>
    public List<ConfigBackupEntry> ScanAllConfigs(
        IEnumerable<AppEntry> monitoredApps,
        AppSettings settings)
    {
        var backupRoot = GetNormalizedBackupRoot(settings);
        var manualDoneSet = new HashSet<string>(settings.ManualConfigBackedUpIds ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
        var results = new List<ConfigBackupEntry>();

        foreach (var app in monitoredApps.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
        {
            var entry = ScanSingleApp(app, backupRoot, manualDoneSet);
            results.Add(entry);
        }

        return results;
    }

    public ConfigBackupEntry ScanSingleApp(AppEntry app, string backupRoot, HashSet<string> manualDoneSet)
    {
        var safeId = SanitizeFolderId(!string.IsNullOrWhiteSpace(app.Id) ? app.Id : app.Name);
        var rule = FindRuleForApp(app);

        var entry = new ConfigBackupEntry
        {
            AppId = app.Id,
            SafeFolderId = safeId,
            AppName = app.Name,
            Category = app.Category,
            AppInstallPath = app.InstallPath,
            Kind = rule?.Kind ?? ConfigBackupKind.Automatic,
            ManualInstructions = rule?.ManualInstructions,
            ExcludeSubdirs = rule?.ExcludeSubdirs.ToList() ?? new List<string>()
        };

        // 1. Discover live config files/folders + HKCU registry keys
        if (entry.Kind != ConfigBackupKind.NoConfigNeeded)
        {
            var seenFull = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (rule is not null && (rule.Paths.Length > 0 || rule.RegistryKeys.Length > 0))
            {
                foreach (var tokenPath in rule.Paths)
                {
                    var expanded = ExpandTokens(tokenPath, app.InstallPath);
                    if (string.IsNullOrWhiteSpace(expanded)) continue;
                    if ((Directory.Exists(expanded) || File.Exists(expanded)) && seenFull.Add(expanded))
                    {
                        entry.DetectedLiveTokenPaths.Add(tokenPath);
                        entry.DetectedLiveFullPaths.Add(expanded);
                    }
                }

                // Special dynamic discovery for Steam: resolve SteamPath from HKCU\Software\Valve\Steam
                // and include config.vdf + every userdata\<id>\config folder (non-Steam shortcuts, launch options, controller configs!)
                if (Regex.IsMatch(app.Name, @"^Steam$", RegexOptions.IgnoreCase))
                {
                    DiscoverSteamConfigs(app.InstallPath, entry, seenFull);
                }

                foreach (var regKey in rule.RegistryKeys)
                {
                    if (RegistryKeyExists(regKey))
                        entry.DetectedRegistryKeys.Add(regKey);
                }
            }
            else if (entry.Kind == ConfigBackupKind.Automatic)
            {
                // Generic AppData / LocalAppData / Documents / Portable-folder heuristic discovery
                DiscoverGenericConfigPaths(app, entry);
            }
        }

        // Compute live config size & newest write time
        DateTime newestLiveUtc = DateTime.MinValue;
        long totalLiveBytes = 0;
        foreach (var fullPath in entry.DetectedLiveFullPaths)
        {
            var (bytes, newest) = MeasurePath(fullPath, entry.ExcludeSubdirs);
            totalLiveBytes += bytes;
            if (newest > newestLiveUtc) newestLiveUtc = newest;
        }
        entry.LiveConfigBytes = totalLiveBytes;

        // Build readable detected locations string
        var locParts = new List<string>();
        locParts.AddRange(entry.DetectedLiveTokenPaths);
        locParts.AddRange(entry.DetectedRegistryKeys);
        entry.DetectedLocationsDisplay = locParts.Count > 0
            ? string.Join(" · ", locParts)
            : entry.Kind == ConfigBackupKind.ManualExportRequired
                ? "Manual export / cloud / vault"
                : entry.Kind == ConfigBackupKind.NoConfigNeeded
                    ? "Stateless tool / runtime"
                    : "No config folder found in AppData";

        // 2. Check existing backup in ConfigBackupRoot\<SafeFolderId>
        var appBackupDir = Path.Combine(backupRoot, safeId);
        var manifestPath = Path.Combine(appBackupDir, "manifest.json");
        ConfigBackupManifest? manifest = null;

        if (File.Exists(manifestPath))
        {
            try
            {
                manifest = JsonSerializer.Deserialize<ConfigBackupManifest>(File.ReadAllText(manifestPath), JsonOptions);
            }
            catch
            {
                manifest = null;
            }
        }

        bool hasBackupFiles = Directory.Exists(appBackupDir) &&
                              Directory.EnumerateFileSystemEntries(appBackupDir).Any();

        if (hasBackupFiles)
        {
            entry.BackupFolderPath = appBackupDir;
            var (bkBytes, bkNewest) = MeasurePath(appBackupDir, Array.Empty<string>());
            entry.BackupSizeBytes = bkBytes;
            entry.LastBackupLocal = manifest is not null && manifest.BackedUpUtc != DateTime.MinValue
                ? manifest.BackedUpUtc.ToLocalTime()
                : (bkNewest != DateTime.MinValue ? bkNewest.ToLocalTime() : null);
        }

        // 3. Determine final status + tooltip details
        if (entry.Kind == ConfigBackupKind.ManualExportRequired)
        {
            if (hasBackupFiles || manualDoneSet.Contains(app.Id))
            {
                entry.Status = ConfigBackupStatus.BackedUp;
                entry.StatusDetail = hasBackupFiles
                    ? $"Manual export stored in {appBackupDir} ({ConfigBackupEntry.FormatBytes(entry.BackupSizeBytes)}).\n\n{entry.ManualInstructions}"
                    : $"Marked as manually backed up / cloud-synced.\n\n{entry.ManualInstructions}";
            }
            else
            {
                entry.Status = ConfigBackupStatus.ManualExportRequired;
                entry.StatusDetail = $"Manual export required: {entry.ManualInstructions}";
            }
        }
        else if (entry.Kind == ConfigBackupKind.NoConfigNeeded)
        {
            entry.Status = ConfigBackupStatus.NoConfigFound;
            entry.StatusDetail = "Stateless CLI tool or system runtime — no user configuration backup needed.";
        }
        else if (entry.DetectedLiveFullPaths.Count == 0 && entry.DetectedRegistryKeys.Count == 0)
        {
            if (hasBackupFiles)
            {
                entry.Status = ConfigBackupStatus.BackedUp;
                entry.StatusDetail = $"Backup ready to restore in {appBackupDir} ({ConfigBackupEntry.FormatBytes(entry.BackupSizeBytes)}). App has not created live config on this PC yet.";
            }
            else
            {
                entry.Status = ConfigBackupStatus.NoConfigFound;
                entry.StatusDetail = "No configuration files found in %APPDATA%, %LOCALAPPDATA%, %DOCUMENTS%, or install folder.";
            }
        }
        else if (!hasBackupFiles)
        {
            entry.Status = ConfigBackupStatus.NotBackedUp;
            entry.StatusDetail = $"Live config detected ({ConfigBackupEntry.FormatBytes(entry.LiveConfigBytes)}) at {entry.DetectedLocationsDisplay}, but no backup exists yet in {backupRoot}.";
        }
        else
        {
            var backupUtc = manifest?.BackedUpUtc ?? entry.LastBackupLocal?.ToUniversalTime() ?? DateTime.MinValue;
            // Allow 60-second grace window so just-backed-up files don't show as outdated
            if (newestLiveUtc > backupUtc.AddSeconds(60) && entry.DetectedLiveFullPaths.Count > 0)
            {
                entry.Status = ConfigBackupStatus.Outdated;
                entry.StatusDetail = $"Config modified on {newestLiveUtc.ToLocalTime():yyyy-MM-dd HH:mm}, which is newer than your last backup ({entry.LastBackupDisplay}). Click Update to refresh.";
            }
            else
            {
                entry.Status = ConfigBackupStatus.BackedUp;
                entry.StatusDetail = $"Up-to-date backup in {appBackupDir} ({ConfigBackupEntry.FormatBytes(entry.BackupSizeBytes)}, saved {entry.LastBackupDisplay}).";
            }
        }

        return entry;
    }

    /// <summary>
    /// Backs up a single automatic app's live config folders/files and HKCU registry keys into
    /// ConfigBackupRoot\<SafeFolderId>\ with a portable manifest.json for effortless post-format restore.
    /// </summary>
    public async Task<(bool Success, string Message)> BackupEntryAsync(
        ConfigBackupEntry entry,
        string backupRoot,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (entry.Kind != ConfigBackupKind.Automatic)
            return (false, $"{entry.AppName} requires manual export. Use 'Add Export' to attach your exported file into the backup folder.");

        if (entry.DetectedLiveFullPaths.Count == 0 && entry.DetectedRegistryKeys.Count == 0)
            return (false, $"No local configuration files or registry keys detected for {entry.AppName}.");

        entry.IsBusy = true;
        try
        {
            Directory.CreateDirectory(backupRoot);
            var appBackupDir = Path.Combine(backupRoot, entry.SafeFolderId);
            var tempDir = Path.Combine(backupRoot, $"_tmp_{entry.SafeFolderId}_{Guid.NewGuid():N}");
            var filesDir = Path.Combine(tempDir, "files");
            var regDir = Path.Combine(tempDir, "registry");

            Directory.CreateDirectory(filesDir);

            var manifest = new ConfigBackupManifest
            {
                AppId = entry.AppId,
                AppName = entry.AppName,
                Category = entry.Category,
                BackedUpUtc = DateTime.UtcNow,
                IsManualExportArtifact = false
            };

            int skippedLocked = 0;

            for (int i = 0; i < entry.DetectedLiveFullPaths.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var src = entry.DetectedLiveFullPaths[i];
                var tokenPath = i < entry.DetectedLiveTokenPaths.Count ? entry.DetectedLiveTokenPaths[i] : ToPortableTokenPath(src, entry.AppInstallPath);
                var slotName = $"item_{i}";
                var slotDest = Path.Combine(filesDir, slotName);

                if (File.Exists(src))
                {
                    Directory.CreateDirectory(slotDest);
                    var destFile = Path.Combine(slotDest, Path.GetFileName(src));
                    long sz = await Task.Run(() =>
                    {
                        File.Copy(src, destFile, overwrite: true);
                        return new FileInfo(destFile).Length;
                    }, ct);

                    manifest.Entries.Add(new ConfigBackupManifestEntry
                    {
                        RelativeBackupFolder = Path.Combine("files", slotName, Path.GetFileName(src)),
                        OriginalTokenPath = tokenPath,
                        IsFile = true,
                        SizeBytes = sz
                    });
                    onLog?.Invoke($"Backed up file for {entry.AppName}: {tokenPath}");
                }
                else if (Directory.Exists(src))
                {
                    Directory.CreateDirectory(slotDest);
                    var (copiedBytes, lockedCount) = await Task.Run(() =>
                        CopyDirectoryFiltered(src, slotDest, entry.ExcludeSubdirs, ct), ct);
                    skippedLocked += lockedCount;

                    manifest.Entries.Add(new ConfigBackupManifestEntry
                    {
                        RelativeBackupFolder = Path.Combine("files", slotName),
                        OriginalTokenPath = tokenPath,
                        IsFile = false,
                        SizeBytes = copiedBytes
                    });
                    onLog?.Invoke($"Backed up folder for {entry.AppName}: {tokenPath} ({ConfigBackupEntry.FormatBytes(copiedBytes)})");
                }
            }

            // Export HKCU registry keys cleanly via reg.exe
            if (entry.DetectedRegistryKeys.Count > 0)
            {
                Directory.CreateDirectory(regDir);
                for (int r = 0; r < entry.DetectedRegistryKeys.Count; r++)
                {
                    ct.ThrowIfCancellationRequested();
                    var regKey = entry.DetectedRegistryKeys[r];
                    var regFile = Path.Combine(regDir, $"reg_{r}.reg");
                    var res = await ProcessRunner.RunAsync("reg.exe", $"export \"{regKey}\" \"{regFile}\" /y", timeoutMs: 30_000, cancellationToken: ct);
                    if (res.ExitCode == 0 && File.Exists(regFile))
                    {
                        manifest.RegistryKeys.Add(regKey);
                        onLog?.Invoke($"Exported registry key for {entry.AppName}: {regKey}");
                    }
                }
            }

            // Write manifest.json
            File.WriteAllText(Path.Combine(tempDir, "manifest.json"), JsonSerializer.Serialize(manifest, JsonOptions));

            // Atomic swap into final folder
            if (Directory.Exists(appBackupDir))
                Directory.Delete(appBackupDir, recursive: true);
            Directory.Move(tempDir, appBackupDir);

            WriteRestoreInstructions(backupRoot);

            var lockedNote = skippedLocked > 0 ? $" ({skippedLocked} locked/in-use temp file(s) skipped)" : string.Empty;
            return (true, $"Backed up {entry.AppName} into {appBackupDir}.{lockedNote}");
        }
        catch (Exception ex)
        {
            return (false, $"Backup failed for {entry.AppName}: {ex.Message}");
        }
        finally
        {
            entry.IsBusy = false;
        }
    }

    /// <summary>
    /// Attaches a user-supplied manually exported config file (e.g., Bitwarden encrypted JSON, KeePassXC .kdbx,
    /// bookmarks HTML, Portmaster export) into ConfigBackupRoot\<SafeFolderId>\ so it transfers inside the unified backup!
    /// </summary>
    public (bool Success, string Message) AttachManualExportFile(ConfigBackupEntry entry, string sourceFilePath, string backupRoot)
    {
        try
        {
            if (!File.Exists(sourceFilePath))
                return (false, "Selected file does not exist.");

            Directory.CreateDirectory(backupRoot);
            var appBackupDir = Path.Combine(backupRoot, entry.SafeFolderId);
            var manualDir = Path.Combine(appBackupDir, "manual_exports");
            Directory.CreateDirectory(manualDir);

            var fileName = Path.GetFileName(sourceFilePath);
            var destPath = Path.Combine(manualDir, fileName);
            File.Copy(sourceFilePath, destPath, overwrite: true);

            var manifest = new ConfigBackupManifest
            {
                AppId = entry.AppId,
                AppName = entry.AppName,
                Category = entry.Category,
                BackedUpUtc = DateTime.UtcNow,
                IsManualExportArtifact = true,
                Notes = entry.ManualInstructions
            };
            manifest.Entries.Add(new ConfigBackupManifestEntry
            {
                RelativeBackupFolder = Path.Combine("manual_exports", fileName),
                OriginalTokenPath = $"Manual export ({fileName})",
                IsFile = true,
                SizeBytes = new FileInfo(destPath).Length
            });

            File.WriteAllText(Path.Combine(appBackupDir, "manifest.json"), JsonSerializer.Serialize(manifest, JsonOptions));
            WriteRestoreInstructions(backupRoot);
            return (true, $"Saved manual export '{fileName}' for {entry.AppName} into {appBackupDir}.");
        }
        catch (Exception ex)
        {
            return (false, $"Failed to store manual export for {entry.AppName}: {ex.Message}");
        }
    }

    /// <summary>
    /// Restores a backed-up application's configuration files &amp; HKCU registry keys back into their live
    /// Windows locations (expanding %APPDATA%, %LOCALAPPDATA%, %USERPROFILE%, %DOCUMENTS%, %INSTALLDIR% on the current PC).
    /// </summary>
    public async Task<(bool Success, string Message)> RestoreEntryAsync(
        ConfigBackupEntry entry,
        string backupRoot,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        var appBackupDir = !string.IsNullOrWhiteSpace(entry.BackupFolderPath)
            ? entry.BackupFolderPath
            : Path.Combine(backupRoot, entry.SafeFolderId);
        var manifestPath = Path.Combine(appBackupDir, "manifest.json");

        if (!File.Exists(manifestPath))
            return (false, $"No backup manifest found for {entry.AppName} at {appBackupDir}.");

        entry.IsBusy = true;
        try
        {
            var manifest = JsonSerializer.Deserialize<ConfigBackupManifest>(File.ReadAllText(manifestPath), JsonOptions);
            if (manifest is null)
                return (false, "Backup manifest is empty or corrupted.");

            if (manifest.IsManualExportArtifact)
            {
                ProcessRunner.OpenFolder(appBackupDir);
                return (true, $"{entry.AppName} uses a manual export file. Opened {appBackupDir} so you can import it into the app.");
            }

            int restoredItems = 0;
            foreach (var item in manifest.Entries)
            {
                ct.ThrowIfCancellationRequested();
                var src = Path.Combine(appBackupDir, item.RelativeBackupFolder);
                var dest = ExpandTokens(item.OriginalTokenPath, entry.AppInstallPath);
                if (string.IsNullOrWhiteSpace(dest)) continue;

                if (item.IsFile && File.Exists(src))
                {
                    var parent = Path.GetDirectoryName(dest);
                    if (!string.IsNullOrWhiteSpace(parent)) Directory.CreateDirectory(parent);
                    await Task.Run(() => File.Copy(src, dest, overwrite: true), ct);
                    restoredItems++;
                    onLog?.Invoke($"Restored file for {entry.AppName} → {dest}");
                }
                else if (!item.IsFile && Directory.Exists(src))
                {
                    Directory.CreateDirectory(dest);
                    await Task.Run(() => CopyDirectoryFiltered(src, dest, Array.Empty<string>(), ct, skipGlobalExclusions: true), ct);
                    restoredItems++;
                    onLog?.Invoke($"Restored folder for {entry.AppName} → {dest}");
                }
            }

            // Re-import exported HKCU registry keys
            var regDir = Path.Combine(appBackupDir, "registry");
            if (Directory.Exists(regDir))
            {
                foreach (var regFile in Directory.EnumerateFiles(regDir, "*.reg"))
                {
                    ct.ThrowIfCancellationRequested();
                    var res = await ProcessRunner.RunAsync("reg.exe", $"import \"{regFile}\"", timeoutMs: 30_000, cancellationToken: ct);
                    if (res.ExitCode == 0)
                    {
                        restoredItems++;
                        onLog?.Invoke($"Imported registry config for {entry.AppName} ({Path.GetFileName(regFile)})");
                    }
                }
            }

            return (true, $"Restored {restoredItems} config item(s) for {entry.AppName} into live Windows locations.");
        }
        catch (Exception ex)
        {
            return (false, $"Restore failed for {entry.AppName}: {ex.Message}");
        }
        finally
        {
            entry.IsBusy = false;
        }
    }

    /// <summary>
    /// Packages the entire unified ConfigBackupRoot folder into a single portable .zip archive
    /// ready to copy onto a USB drive / external disk before formatting Windows.
    /// </summary>
    public async Task<(bool Success, string Message)> ExportBackupFolderToZipAsync(
        string backupRoot,
        string destinationZipPath,
        CancellationToken ct = default)
    {
        if (!Directory.Exists(backupRoot) || !Directory.EnumerateFileSystemEntries(backupRoot).Any())
            return (false, $"Backup folder '{backupRoot}' is empty. Back up at least one app first.");

        try
        {
            WriteRestoreInstructions(backupRoot);
            if (File.Exists(destinationZipPath))
                File.Delete(destinationZipPath);

            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                ZipFile.CreateFromDirectory(backupRoot, destinationZipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
            }, ct);

            var size = new FileInfo(destinationZipPath).Length;
            return (true, $"Exported full config backup archive ({ConfigBackupEntry.FormatBytes(size)}) to:\n{destinationZipPath}");
        }
        catch (Exception ex)
        {
            return (false, $"Failed to create backup ZIP: {ex.Message}");
        }
    }

    /// <summary>
    /// Extracts a previously exported transferable backup .zip archive into ConfigBackupRoot
    /// (typically after a fresh Windows format) so all apps appear ready for 1-click Restore.
    /// </summary>
    public async Task<(bool Success, string Message)> ImportBackupZipIntoFolderAsync(
        string sourceZipPath,
        string backupRoot,
        CancellationToken ct = default)
    {
        if (!File.Exists(sourceZipPath))
            return (false, "Selected ZIP archive does not exist.");

        try
        {
            Directory.CreateDirectory(backupRoot);
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                ZipFile.ExtractToDirectory(sourceZipPath, backupRoot, overwriteFiles: true);
            }, ct);

            int count = Directory.EnumerateFiles(backupRoot, "manifest.json", SearchOption.AllDirectories).Count();
            return (true, $"Extracted backup archive into {backupRoot} ({count} app backup(s) ready to restore).");
        }
        catch (Exception ex)
        {
            return (false, $"Failed to extract backup ZIP: {ex.Message}");
        }
    }

    public static string GetNormalizedBackupRoot(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.ConfigBackupRoot))
            return settings.ConfigBackupRoot.Trim();
        var root = string.IsNullOrWhiteSpace(settings.DefaultPortableRoot) ? @"C:\Tools" : settings.DefaultPortableRoot.Trim();
        return Path.Combine(root, "ConfigBackups");
    }

    public static void WriteRestoreInstructions(string backupRoot)
    {
        try
        {
            Directory.CreateDirectory(backupRoot);
            var sb = new StringBuilder();
            sb.AppendLine("============================================================");
            sb.AppendLine(" Windows 11 Update Checker — Unified Config Backup Folder");
            sb.AppendLine($" Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("============================================================");
            sb.AppendLine();
            sb.AppendLine("HOW TO RESTORE AFTER A WINDOWS 11 FORMAT:");
            sb.AppendLine("1. Copy this entire folder (or the exported .zip) to your new PC.");
            sb.AppendLine("2. Open Windows 11 Update Checker -> 'Config Backups' tab.");
            sb.AppendLine("3. Click 'Import Backup ZIP' (or point Backup Folder to this folder).");
            sb.AppendLine("4. Click 'Restore' on any app or 'Restore Selected' to automatically");
            sb.AppendLine("   copy configs back into %APPDATA%, %LOCALAPPDATA%, %USERPROFILE%,");
            sb.AppendLine("   %DOCUMENTS%, install folders, and HKCU Registry.");
            sb.AppendLine();
            sb.AppendLine("INCLUDED BACKUPS:");

            foreach (var manifestFile in Directory.EnumerateFiles(backupRoot, "manifest.json", SearchOption.AllDirectories).OrderBy(f => f))
            {
                try
                {
                    var m = JsonSerializer.Deserialize<ConfigBackupManifest>(File.ReadAllText(manifestFile), JsonOptions);
                    if (m is null) continue;
                    var tag = m.IsManualExportArtifact ? "[MANUAL EXPORT]" : "[AUTO]";
                    sb.AppendLine($"- {m.AppName} {tag} — saved {m.BackedUpUtc.ToLocalTime():yyyy-MM-dd HH:mm}");
                    foreach (var e in m.Entries)
                        sb.AppendLine($"    • {e.OriginalTokenPath} ({ConfigBackupEntry.FormatBytes(e.SizeBytes)})");
                    foreach (var rk in m.RegistryKeys)
                        sb.AppendLine($"    • Registry: {rk}");
                }
                catch { }
            }

            File.WriteAllText(Path.Combine(backupRoot, "RESTORE-INSTRUCTIONS.txt"), sb.ToString());
        }
        catch { }
    }

    private static ConfigBackupRule? FindRuleForApp(AppEntry app)
    {
        foreach (var rule in Rules)
        {
            if (Regex.IsMatch(app.Name, rule.MatchPattern, RegexOptions.IgnoreCase))
                return rule;
        }
        return null;
    }

    private static void DiscoverGenericConfigPaths(AppEntry app, ConfigBackupEntry entry)
    {
        // Build clean candidate folder names from app name (strip version numbers & parentheticals)
        var baseName = Regex.Replace(app.Name, @"\s*\(.*?\)", string.Empty).Trim();
        baseName = Regex.Replace(baseName, @"\s+\d+(\.\d+)*.*$", string.Empty).Trim();
        if (baseName.Length < 3) return;

        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            baseName,
            baseName.Replace(" ", string.Empty)
        };
        if (!string.IsNullOrWhiteSpace(app.DefaultFolderName) && app.DefaultFolderName.Length >= 3)
            candidates.Add(app.DefaultFolderName);

        var roots = new (string Token, string Dir)[]
        {
            ("%APPDATA%", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)),
            ("%LOCALAPPDATA%", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
            ("%DOCUMENTS%", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))
        };

        var seenFull = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (token, rootDir) in roots)
        {
            if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir)) continue;
            foreach (var cand in candidates)
            {
                var probe = Path.Combine(rootDir, cand);
                if (Directory.Exists(probe) && seenFull.Add(probe))
                {
                    entry.DetectedLiveTokenPaths.Add($"{token}\\{cand}");
                    entry.DetectedLiveFullPaths.Add(probe);
                }
            }
        }

        // For portable apps inside C:\Tools or E:\Software, also detect top-level config files (.ini, .json, .cfg, .toml)
        if (app.IsPortable && !string.IsNullOrWhiteSpace(app.InstallPath) && Directory.Exists(app.InstallPath))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(app.InstallPath, "*.*", SearchOption.TopDirectoryOnly))
                {
                    var ext = Path.GetExtension(file);
                    var name = Path.GetFileName(file);
                    if (!PortableConfigExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase)) continue;
                    // Skip boilerplate app manifests/package files
                    if (name.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase) ||
                        name.EndsWith(".runtimeconfig.json", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("package.json", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (seenFull.Add(file))
                    {
                        entry.DetectedLiveTokenPaths.Add($"%INSTALLDIR%\\{name}");
                        entry.DetectedLiveFullPaths.Add(file);
                    }
                }
            }
            catch { }
        }
    }

    private static void DiscoverSteamConfigs(string? installPath, ConfigBackupEntry entry, HashSet<string> seenFull)
    {
        string? steamRoot = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            var regPath = key?.GetValue("SteamPath")?.ToString()?.Replace('/', '\\');
            if (!string.IsNullOrWhiteSpace(regPath) && Directory.Exists(regPath))
                steamRoot = regPath.TrimEnd('\\');
        }
        catch { }

        if (string.IsNullOrWhiteSpace(steamRoot) && !string.IsNullOrWhiteSpace(installPath) && Directory.Exists(installPath))
            steamRoot = installPath.TrimEnd('\\');

        if (string.IsNullOrWhiteSpace(steamRoot))
        {
            var def = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            if (Directory.Exists(def)) steamRoot = def;
        }

        if (string.IsNullOrWhiteSpace(steamRoot)) return;

        foreach (var cfgFile in new[] { "config.vdf", "DialogConfig.vdf" })
        {
            var full = Path.Combine(steamRoot, "config", cfgFile);
            if (File.Exists(full) && seenFull.Add(full))
            {
                entry.DetectedLiveTokenPaths.Add(ToPortableTokenPath(full, null));
                entry.DetectedLiveFullPaths.Add(full);
            }
        }

        var userdataDir = Path.Combine(steamRoot, "userdata");
        if (Directory.Exists(userdataDir))
        {
            try
            {
                foreach (var userDir in Directory.EnumerateDirectories(userdataDir))
                {
                    var userConfigDir = Path.Combine(userDir, "config");
                    if (Directory.Exists(userConfigDir) && seenFull.Add(userConfigDir))
                    {
                        entry.DetectedLiveTokenPaths.Add(ToPortableTokenPath(userConfigDir, null));
                        entry.DetectedLiveFullPaths.Add(userConfigDir);
                    }
                }
            }
            catch { }
        }
    }

    public static string? ExpandTokens(string tokenPath, string? installPath)
    {
        if (string.IsNullOrWhiteSpace(tokenPath)) return null;

        if (tokenPath.Contains("%INSTALLDIR%", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(installPath)) return null;
            tokenPath = Regex.Replace(tokenPath, "%INSTALLDIR%", installPath.TrimEnd('\\'), RegexOptions.IgnoreCase);
        }

        tokenPath = Regex.Replace(tokenPath, "%APPDATA%", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), RegexOptions.IgnoreCase);
        tokenPath = Regex.Replace(tokenPath, "%LOCALAPPDATA%", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), RegexOptions.IgnoreCase);
        tokenPath = Regex.Replace(tokenPath, "%USERPROFILE%", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), RegexOptions.IgnoreCase);
        tokenPath = Regex.Replace(tokenPath, "%DOCUMENTS%", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), RegexOptions.IgnoreCase);
        tokenPath = Regex.Replace(tokenPath, "%PROGRAMDATA%", Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), RegexOptions.IgnoreCase);
        tokenPath = Regex.Replace(tokenPath, @"%PROGRAMFILES\(X86\)%", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), RegexOptions.IgnoreCase);
        tokenPath = Regex.Replace(tokenPath, "%PROGRAMFILES%", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), RegexOptions.IgnoreCase);

        return Environment.ExpandEnvironmentVariables(tokenPath);
    }

    private static string ToPortableTokenPath(string fullPath, string? installPath)
    {
        var mappings = new (string Dir, string Token)[]
        {
            (Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "%APPDATA%"),
            (Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "%LOCALAPPDATA%"),
            (Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "%DOCUMENTS%"),
            (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%"),
            (Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "%PROGRAMDATA%"),
            (Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "%PROGRAMFILES(X86)%"),
            (Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "%PROGRAMFILES%")
        };

        if (!string.IsNullOrWhiteSpace(installPath) &&
            fullPath.StartsWith(installPath.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
        {
            return "%INSTALLDIR%" + fullPath[installPath.TrimEnd('\\').Length..];
        }

        foreach (var (dir, token) in mappings)
        {
            if (!string.IsNullOrWhiteSpace(dir) &&
                fullPath.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return token + fullPath[dir.TrimEnd('\\').Length..];
            }
        }

        return fullPath;
    }

    private static bool RegistryKeyExists(string fullRegPath)
    {
        try
        {
            if (fullRegPath.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase))
            {
                using var key = Registry.CurrentUser.OpenSubKey(fullRegPath[5..]);
                return key is not null;
            }
            if (fullRegPath.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase))
            {
                using var key = Registry.LocalMachine.OpenSubKey(fullRegPath[5..]);
                return key is not null;
            }
        }
        catch { }
        return false;
    }

    private static (long TotalBytes, DateTime NewestWriteUtc) MeasurePath(string path, IReadOnlyCollection<string> extraExcludes)
    {
        long bytes = 0;
        DateTime newest = DateTime.MinValue;

        try
        {
            if (File.Exists(path))
            {
                var fi = new FileInfo(path);
                return (fi.Length, fi.LastWriteTimeUtc);
            }

            if (!Directory.Exists(path))
                return (0, DateTime.MinValue);

            var stack = new Stack<(string Dir, string Rel)>();
            stack.Push((path, string.Empty));
            int visitedFiles = 0;

            while (stack.Count > 0 && visitedFiles < 15_000)
            {
                var (curr, rel) = stack.Pop();
                DirectoryInfo di;
                try { di = new DirectoryInfo(curr); } catch { continue; }
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                try
                {
                    foreach (var fi in di.EnumerateFiles())
                    {
                        visitedFiles++;
                        bytes += fi.Length;
                        if (fi.LastWriteTimeUtc > newest) newest = fi.LastWriteTimeUtc;
                        if (visitedFiles >= 15_000) break;
                    }
                }
                catch { }

                try
                {
                    foreach (var sub in di.EnumerateDirectories())
                    {
                        if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        var subRel = string.IsNullOrEmpty(rel) ? sub.Name : Path.Combine(rel, sub.Name);
                        if (GlobalExcludedDirNames.Contains(sub.Name)) continue;
                        if (extraExcludes.Any(ex => sub.Name.Equals(ex, StringComparison.OrdinalIgnoreCase) || subRel.Equals(ex, StringComparison.OrdinalIgnoreCase)))
                            continue;
                        stack.Push((sub.FullName, subRel));
                    }
                }
                catch { }
            }
        }
        catch { }

        return (bytes, newest);
    }

    private static (long CopiedBytes, int SkippedLocked) CopyDirectoryFiltered(
        string sourceDir,
        string destDir,
        IReadOnlyCollection<string> extraExcludes,
        CancellationToken ct,
        bool skipGlobalExclusions = false)
    {
        long copiedBytes = 0;
        int skippedLocked = 0;

        var stack = new Stack<(string Src, string Dst, string Rel)>();
        stack.Push((sourceDir, destDir, string.Empty));

        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (src, dst, rel) = stack.Pop();

            DirectoryInfo di;
            try { di = new DirectoryInfo(src); } catch { continue; }
            if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

            Directory.CreateDirectory(dst);

            try
            {
                foreach (var fi in di.EnumerateFiles())
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var targetFile = Path.Combine(dst, fi.Name);
                        File.Copy(fi.FullName, targetFile, overwrite: true);
                        copiedBytes += fi.Length;
                    }
                    catch
                    {
                        skippedLocked++;
                    }
                }
            }
            catch { }

            try
            {
                foreach (var sub in di.EnumerateDirectories())
                {
                    if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    var subRel = string.IsNullOrEmpty(rel) ? sub.Name : Path.Combine(rel, sub.Name);
                    if (!skipGlobalExclusions && GlobalExcludedDirNames.Contains(sub.Name)) continue;
                    if (!skipGlobalExclusions && extraExcludes.Any(ex => sub.Name.Equals(ex, StringComparison.OrdinalIgnoreCase) || subRel.Equals(ex, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    stack.Push((sub.FullName, Path.Combine(dst, sub.Name), subRel));
                }
            }
            catch { }
        }

        return (copiedBytes, skippedLocked);
    }

    public static string SanitizeFolderId(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Select(c => invalid.Contains(c) || c == ' ' ? '_' : c).ToArray()).Trim('_');
        return string.IsNullOrWhiteSpace(cleaned) ? "app_config" : cleaned;
    }
}
