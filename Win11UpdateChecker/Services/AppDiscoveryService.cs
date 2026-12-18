using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed record RegistryAppRecord(string DisplayName, string DisplayVersion, string Publisher, string InstallLocation, string DisplayIcon);

public sealed class AppDiscoveryService
{
    public List<AppEntry> GetCoreRequestedApps() => new()
    {
        new AppEntry
        {
            Id = "wsl",
            Name = "Windows Subsystem for Linux (WSL)",
            Category = "Virtualization & AI",
            Description = "Windows 11 Linux subsystem feature & service (installed via wsl --install, updated via wsl --update).",
            WingetId = "Microsoft.WSL",
            GithubRepo = "microsoft/WSL",
            ExecutableName = "wsl.exe",
            VersionArguments = "--version",
            HomepageUrl = "https://learn.microsoft.com/windows/wsl/",
            DefaultFolderName = "WSL",
            IsSystemCritical = true,
            IsSystemService = true,
            SystemInstallCommand = "wsl.exe",
            SystemInstallArgs = "--install --no-distribution",
            UpdateMethod = AppUpdateMethod.DirectCommand,
            SelfUpdateCommand = "wsl.exe",
            SelfUpdateArgs = "--update"
        },
        new AppEntry
        {
            Id = "ffmpeg",
            Name = "FFmpeg",
            Category = "Video & Encoding",
            Description = "Complete cross-platform solution to record, convert and stream audio and video.",
            WingetId = "Gyan.FFmpeg",
            GithubRepo = "BtbN/FFmpeg-Builds",
            GithubAssetPattern = "ffmpeg-master-latest-win64-gpl.zip",
            OfficialVersionUrl = "https://www.gyan.dev/ffmpeg/builds/release-version",
            ExecutableName = "ffmpeg.exe",
            VersionArguments = "-version",
            HomepageUrl = "https://ffmpeg.org/",
            DefaultFolderName = "ffmpeg",
            IsPortable = true,
            UpdateMethod = AppUpdateMethod.GitHubPortableZip
        },
        new AppEntry
        {
            Id = "yt-dlp",
            Name = "yt-dlp",
            Category = "Video & Encoding",
            Description = "Feature-rich command-line audio/video downloader.",
            WingetId = "yt-dlp.yt-dlp",
            GithubRepo = "yt-dlp/yt-dlp",
            GithubAssetPattern = "yt-dlp.exe",
            ExecutableName = "yt-dlp.exe",
            VersionArguments = "--version",
            HomepageUrl = "https://github.com/yt-dlp/yt-dlp",
            DefaultFolderName = "yt-dlp",
            IsPortable = true,
            UpdateMethod = AppUpdateMethod.GitHubPortableExe,
            SelfUpdateCommand = "yt-dlp.exe",
            SelfUpdateArgs = "-U"
        },
        new AppEntry
        {
            Id = "virtualbox",
            Name = "Oracle VirtualBox",
            Category = "Virtualization & AI",
            Description = "Powerful x86 and AMD64/Intel64 virtualization product.",
            WingetId = "Oracle.VirtualBox",
            OfficialVersionUrl = "https://download.virtualbox.org/virtualbox/LATEST.TXT",
            ExecutableName = "VBoxManage.exe",
            VersionArguments = "--version",
            RegistryMatchName = "Oracle VirtualBox",
            HomepageUrl = "https://www.virtualbox.org/",
            DefaultFolderName = "VirtualBox",
            IsSystemCritical = true,
            UpdateMethod = AppUpdateMethod.Winget
        },
        new AppEntry
        {
            Id = "qbittorrent",
            Name = "qBittorrent",
            Category = "Utilities",
            Description = "Open-source BitTorrent client.",
            WingetId = "qBittorrent.qBittorrent",
            GithubRepo = "qbittorrent/qBittorrent",
            RegistryMatchName = "qBittorrent",
            HomepageUrl = "https://www.qbittorrent.org/",
            DefaultFolderName = "qBittorrent",
            UpdateMethod = AppUpdateMethod.Winget
        },
        new AppEntry
        {
            Id = "docker-desktop",
            Name = "Docker Desktop",
            Category = "Virtualization & AI",
            Description = "Container runtime and development platform for Windows.",
            WingetId = "Docker.DockerDesktop",
            ExecutableName = "docker.exe",
            VersionArguments = "--version",
            RegistryMatchName = "Docker Desktop",
            HomepageUrl = "https://www.docker.com/products/docker-desktop/",
            DefaultFolderName = "DockerDesktop",
            IsSystemCritical = true,
            UpdateMethod = AppUpdateMethod.Winget
        },
        new AppEntry
        {
            Id = "notepadpp",
            Name = "Notepad++",
            Category = "Utilities",
            Description = "Fast source code editor and Notepad replacement.",
            WingetId = "Notepad++.Notepad++",
            GithubRepo = "notepad-plus-plus/notepad-plus-plus",
            RegistryMatchName = "Notepad++",
            HomepageUrl = "https://notepad-plus-plus.org/",
            DefaultFolderName = "Notepad++",
            UpdateMethod = AppUpdateMethod.Winget
        },
        new AppEntry
        {
            Id = "ollama",
            Name = "Ollama",
            Category = "Virtualization & AI",
            Description = "Run large language models locally on Windows.",
            WingetId = "Ollama.Ollama",
            GithubRepo = "ollama/ollama",
            ExecutableName = "ollama.exe",
            VersionArguments = "--version",
            RegistryMatchName = "Ollama",
            HomepageUrl = "https://ollama.com/",
            DefaultFolderName = "Ollama",
            UpdateMethod = AppUpdateMethod.Winget
        }
    };

    /// <summary>
    /// Additional smart profiles auto-added when detected on the user's PC (including MSI/external-installer apps like OpenVPN, Node.js, HWiNFO64).
    /// </summary>
    public List<AppEntry> GetAutoDetectProfiles() => new()
    {
        new AppEntry { Id = "hwinfo64", Name = "HWiNFO64", Category = "System Monitoring", Description = "Comprehensive hardware analysis, monitoring and reporting.", WingetId = "REALiX.HWiNFO", ExecutableName = "HWiNFO64.exe", RegistryMatchName = "HWiNFO", HomepageUrl = "https://www.hwinfo.com/", DefaultFolderName = "HWiNFO64" },
        new AppEntry { Id = "openvpn", Name = "OpenVPN", Category = "Cybersecurity", Description = "Open-source VPN client and tunnel daemon.", WingetId = "OpenVPNTechnologies.OpenVPN", GithubRepo = "OpenVPN/openvpn", ExecutableName = "openvpn.exe", VersionArguments = "--version", RegistryMatchName = "OpenVPN", HomepageUrl = "https://openvpn.net/community-downloads/", DefaultFolderName = "OpenVPN", IsSystemCritical = true },
        new AppEntry { Id = "openssh", Name = "OpenSSH (Windows SSH Service)", Category = "Cybersecurity", Description = "Native Windows OpenSSH client/server capability & Win32-OpenSSH service.", WingetId = "Microsoft.OpenSSH.Preview", GithubRepo = "PowerShell/Win32-OpenSSH", ExecutableName = "ssh.exe", VersionArguments = "-V", RegistryMatchName = "OpenSSH", HomepageUrl = "https://learn.microsoft.com/windows-server/administration/openssh/openssh_overview", DefaultFolderName = "OpenSSH", IsSystemCritical = true, IsSystemService = true, SystemInstallCommand = "dism.exe", SystemInstallArgs = "/online /Add-Capability /CapabilityName:OpenSSH.Client~~~~0.0.1.0" },
        new AppEntry { Id = "powershell7", Name = "PowerShell 7 (Default Shell)", Category = "Utilities", Description = "Latest cross-platform PowerShell 7 installed natively and configured as the default Windows Terminal shell.", WingetId = "Microsoft.PowerShell", GithubRepo = "PowerShell/PowerShell", ExecutableName = "pwsh.exe", VersionArguments = "--version", RegistryMatchName = "PowerShell 7", HomepageUrl = "https://github.com/PowerShell/PowerShell", DefaultFolderName = "PowerShell", IsSystemService = true, UpdateMethod = AppUpdateMethod.Winget },
        new AppEntry { Id = "nodejs", Name = "Node.js", Category = "Virtualization & AI", Description = "JavaScript runtime built on Chrome's V8 engine (system-wide runtime).", WingetId = "OpenJS.NodeJS.LTS", OfficialVersionUrl = "https://nodejs.org/dist/index.json", ExecutableName = "node.exe", VersionArguments = "--version", RegistryMatchName = "Node.js", HomepageUrl = "https://nodejs.org/", DefaultFolderName = "nodejs", IsSystemService = true },
        new AppEntry { Id = "cpuz", Name = "CPU-Z", Category = "CPU Monitoring", Description = "System profiling and CPU/memory information utility.", WingetId = "CPUID.CPU-Z", ExecutableName = "cpuz.exe", RegistryMatchName = "CPUID CPU-Z", HomepageUrl = "https://www.cpuid.com/softwares/cpu-z.html", DefaultFolderName = "CPU-Z" },
        new AppEntry { Id = "hwmonitor", Name = "CPUID HWMonitor", Category = "System Monitoring", Description = "Hardware health, voltage, temperature and fan monitor.", WingetId = "CPUID.HWMonitor", ExecutableName = "HWMonitor.exe", RegistryMatchName = "CPUID HWMonitor", HomepageUrl = "https://www.cpuid.com/softwares/hwmonitor.html", DefaultFolderName = "HWMonitor" },
        new AppEntry { Id = "crystaldiskinfo", Name = "CrystalDiskInfo", Category = "System Monitoring", Description = "SSD/HDD S.M.A.R.T. health and temperature monitor.", WingetId = "CrystalDewWorld.CrystalDiskInfo", ExecutableName = "DiskInfo64.exe", RegistryMatchName = "CrystalDiskInfo", HomepageUrl = "https://crystalmark.info/", DefaultFolderName = "CrystalDiskInfo" },
        new AppEntry { Id = "system-informer", Name = "System Informer", Category = "System Monitoring", Description = "Advanced process, service, and resource monitor.", WingetId = "WinsiderSS.SystemInformer", GithubRepo = "winsiderss/systeminformer", ExecutableName = "SystemInformer.exe", RegistryMatchName = "System Informer", HomepageUrl = "https://systeminformer.sourceforge.io/", DefaultFolderName = "SystemInformer" },
        new AppEntry { Id = "nvidia-inspector", Name = "NVIDIA Profile Inspector", Category = "GPU Monitoring", Description = "Advanced NVIDIA driver profile editor and GPU inspector.", GithubRepo = "Orbmu2k/nvidiaProfileInspector", GithubAssetPattern = ".zip", ExecutableName = "nvidiaProfileInspector.exe", VersionArguments = null, HomepageUrl = "https://github.com/Orbmu2k/nvidiaProfileInspector", DefaultFolderName = "NvidiaInspector", IsPortable = true, UpdateMethod = AppUpdateMethod.GitHubPortableZip },
        new AppEntry { Id = "obs-studio", Name = "OBS Studio", Category = "Video & Encoding", Description = "Free and open source software for video recording and live streaming.", WingetId = "OBSProject.OBSStudio", GithubRepo = "obsproject/obs-studio", RegistryMatchName = "OBS Studio", HomepageUrl = "https://obsproject.com/", DefaultFolderName = "OBS-Studio" },
        new AppEntry { Id = "audacity", Name = "Audacity", Category = "Music & Audio", Description = "Open-source multi-track audio editor and recorder.", WingetId = "Audacity.Audacity", GithubRepo = "audacity/audacity", RegistryMatchName = "Audacity", HomepageUrl = "https://www.audacityteam.org/", DefaultFolderName = "Audacity" },
        new AppEntry { Id = "mkvtoolnix", Name = "MKVToolNix", Category = "Video & Encoding", Description = "Set of tools to create, alter and inspect Matroska (MKV) files.", WingetId = "MoritzBunkus.MKVToolNix", RegistryMatchName = "MKVToolNix", HomepageUrl = "https://mkvtoolnix.download/", DefaultFolderName = "MKVToolNix" },
        new AppEntry { Id = "mediainfo", Name = "MediaInfo", Category = "Video & Encoding", Description = "Technical and tag data viewer for video and audio files.", WingetId = "MediaArea.MediaInfo.GUI", RegistryMatchName = "MediaInfo", HomepageUrl = "https://mediaarea.net/MediaInfo", DefaultFolderName = "MediaInfo" },
        new AppEntry { Id = "mp3tag", Name = "Mp3tag", Category = "Music & Audio", Description = "Universal audio metadata and tag editor.", WingetId = "FlorianHeidenreich.Mp3tag", RegistryMatchName = "Mp3tag", HomepageUrl = "https://www.mp3tag.de/en/", DefaultFolderName = "Mp3tag" },
        new AppEntry { Id = "nmap", Name = "Nmap", Category = "Cybersecurity", Description = "Network discovery and security auditing scanner.", WingetId = "Insecure.Nmap", RegistryMatchName = "Nmap", HomepageUrl = "https://nmap.org/", DefaultFolderName = "Nmap" },
        new AppEntry { Id = "librewolf", Name = "LibreWolf", Category = "Cybersecurity", Description = "Privacy-focused custom build of Firefox.", WingetId = "LibreWolf.LibreWolf", RegistryMatchName = "LibreWolf", HomepageUrl = "https://librewolf.net/", DefaultFolderName = "LibreWolf" },
        new AppEntry { Id = "7zip", Name = "7-Zip", Category = "Utilities", Description = "High compression ratio file archiver.", WingetId = "7zip.7zip", RegistryMatchName = "7-Zip", HomepageUrl = "https://www.7-zip.org/", DefaultFolderName = "7-Zip" },
        new AppEntry { Id = "git", Name = "Git", Category = "Utilities", Description = "Distributed version control system.", WingetId = "Git.Git", GithubRepo = "git-for-windows/git", RegistryMatchName = "Git", ExecutableName = "git.exe", VersionArguments = "--version", HomepageUrl = "https://git-scm.com/", DefaultFolderName = "Git" },
        new AppEntry { Id = "filezilla", Name = "FileZilla", Category = "Utilities", Description = "Fast cross-platform FTP/SFTP client.", RegistryMatchName = "FileZilla", HomepageUrl = "https://filezilla-project.org/download.php?type=client", DefaultFolderName = "FileZilla" },
        new AppEntry
        {
            Id = "freefilesync",
            Name = "FreeFileSync",
            Category = "Utilities",
            Description = "Folder comparison and synchronization software (install Supporter Edition manually from external disk; self-updating).",
            RegistryMatchName = "FreeFileSync",
            HomepageUrl = "https://freefilesync.org/download.php",
            DefaultFolderName = "FreeFileSync",
            UpdateMethod = AppUpdateMethod.ManualDownload,
            ManualInstallBadge = "💾 External Disk (Supporter Ed.)",
            ManualInstallNote = "Install FreeFileSync Supporter Edition manually from your external disk. Once installed, Supporter Edition updates itself automatically — do not overwrite it with the free installer."
        },
        new AppEntry { Id = "irfanview", Name = "IrfanView", Category = "Video & Encoding", Description = "Fast, compact image viewer and converter.", WingetId = "IrfanSkiljan.IrfanView", RegistryMatchName = "IrfanView", HomepageUrl = "https://www.irfanview.com/", DefaultFolderName = "IrfanView" },
        new AppEntry { Id = "gpuz", Name = "GPU-Z", Category = "GPU Monitoring", Description = "Lightweight utility providing detailed graphics card telemetry.", WingetId = "TechPowerUp.GPU-Z", RegistryMatchName = "GPU-Z", HomepageUrl = "https://www.techpowerup.com/gpuz/", DefaultFolderName = "GPU-Z" },
        new AppEntry { Id = "msi-afterburner", Name = "MSI Afterburner", Category = "GPU Monitoring", Description = "GPU overclocking, fan control, and OSD monitoring tool.", WingetId = "Guru3D.Afterburner", RegistryMatchName = "MSI Afterburner", HomepageUrl = "https://www.msi.com/Landing/afterburner/", DefaultFolderName = "MSIAfterburner" },
        new AppEntry { Id = "wireshark", Name = "Wireshark", Category = "Cybersecurity", Description = "Network protocol analyzer.", WingetId = "WiresharkFoundation.Wireshark", RegistryMatchName = "Wireshark", HomepageUrl = "https://www.wireshark.org/", DefaultFolderName = "Wireshark" },
        new AppEntry { Id = "handbrake", Name = "HandBrake", Category = "Video & Encoding", Description = "Open-source video transcoder.", WingetId = "HandBrake.HandBrake", GithubRepo = "HandBrake/HandBrake", RegistryMatchName = "HandBrake", HomepageUrl = "https://handbrake.fr/", DefaultFolderName = "HandBrake" },
        new AppEntry { Id = "vlc", Name = "VLC Media Player", Category = "Video & Encoding", Description = "Open-source multimedia player.", WingetId = "VideoLAN.VLC", RegistryMatchName = "VLC media player", HomepageUrl = "https://www.videolan.org/vlc/", DefaultFolderName = "VLC" },

        // Storytold Craft Suite (auto-detected into Monitored Apps as soon as installed)
        new AppEntry { Id = "photocraft", Name = "PhotoCraft", Category = "Creative & Design", Description = "Native Rust image editor (Photoshop alternative).", GithubRepo = "storytold/photocraft", ExecutableName = "photocraft.exe", VersionArguments = null, RegistryMatchName = "PhotoCraft", HomepageUrl = "https://github.com/storytold/photocraft", DefaultFolderName = "PhotoCraft", IsPortable = true, UpdateMethod = AppUpdateMethod.GitHubPortableZip },
        new AppEntry { Id = "filmcraft", Name = "FilmCraft", Category = "Creative & Design", Description = "Native Rust non-linear video editor (Premiere Pro alternative).", GithubRepo = "storytold/filmcraft", ExecutableName = "filmcraft.exe", VersionArguments = null, RegistryMatchName = "FilmCraft", HomepageUrl = "https://github.com/storytold/filmcraft", DefaultFolderName = "FilmCraft", IsPortable = true, UpdateMethod = AppUpdateMethod.GitHubPortableZip },
        new AppEntry { Id = "lightcraft", Name = "LightCraft", Category = "Creative & Design", Description = "Native Rust RAW photo library & developer (Lightroom alternative).", GithubRepo = "storytold/lightcraft", ExecutableName = "lightcraft.exe", VersionArguments = null, RegistryMatchName = "LightCraft", HomepageUrl = "https://github.com/storytold/lightcraft", DefaultFolderName = "LightCraft", IsPortable = true, UpdateMethod = AppUpdateMethod.GitHubPortableZip },
        new AppEntry { Id = "printcraft", Name = "PrintCraft", Category = "Creative & Design", Description = "Native Rust desktop publishing & layout tool.", GithubRepo = "storytold/printcraft", ExecutableName = "printcraft.exe", VersionArguments = null, RegistryMatchName = "PrintCraft", HomepageUrl = "https://github.com/storytold/printcraft", DefaultFolderName = "PrintCraft", IsPortable = true, UpdateMethod = AppUpdateMethod.GitHubPortableZip },
        new AppEntry { Id = "wordcraft", Name = "WordCraft", Category = "Office & Productivity", Description = "Native Rust word processor supporting .docx workflows.", GithubRepo = "storytold/wordcraft", ExecutableName = "wordcraft.exe", VersionArguments = null, RegistryMatchName = "WordCraft", HomepageUrl = "https://github.com/storytold/wordcraft", DefaultFolderName = "WordCraft", IsPortable = true, UpdateMethod = AppUpdateMethod.GitHubPortableZip },
        new AppEntry { Id = "gridcraft", Name = "GridCraft", Category = "Office & Productivity", Description = "Native Rust spreadsheet engine supporting .xlsx workflows.", GithubRepo = "storytold/gridcraft", ExecutableName = "gridcraft.exe", VersionArguments = null, RegistryMatchName = "GridCraft", HomepageUrl = "https://github.com/storytold/gridcraft", DefaultFolderName = "GridCraft", IsPortable = true, UpdateMethod = AppUpdateMethod.GitHubPortableZip },
        new AppEntry { Id = "deckcraft", Name = "DeckCraft", Category = "Office & Productivity", Description = "Native Rust presentation & slide-deck app.", GithubRepo = "storytold/deckcraft", ExecutableName = "deckcraft.exe", VersionArguments = null, RegistryMatchName = "DeckCraft", HomepageUrl = "https://github.com/storytold/deckcraft", DefaultFolderName = "DeckCraft", IsPortable = true, UpdateMethod = AppUpdateMethod.GitHubPortableZip },
        new AppEntry { Id = "pdfcraft", Name = "PdfCraft", Category = "Office & Productivity", Description = "Native Rust PDF reader, annotator, and editor.", GithubRepo = "storytold/pdfcraft", ExecutableName = "pdfcraft.exe", VersionArguments = null, RegistryMatchName = "PdfCraft", HomepageUrl = "https://github.com/storytold/pdfcraft", DefaultFolderName = "PdfCraft", IsPortable = true, UpdateMethod = AppUpdateMethod.GitHubPortableZip },

        // Power-user tools
        new AppEntry { Id = "dlss-swapper", Name = "DLSS Swapper", Category = "Gaming", Description = "Swap and manage NVIDIA DLSS, AMD FSR, and Intel XeSS DLLs per game.", WingetId = "beeradmoore.dlss-swapper", GithubRepo = "beeradmoore/dlss-swapper", ExecutableName = "DLSS Swapper.exe", VersionArguments = null, RegistryMatchName = "DLSS Swapper", HomepageUrl = "https://github.com/beeradmoore/dlss-swapper", DefaultFolderName = "DLSSSwapper" },
        new AppEntry { Id = "staxrip", Name = "StaxRip", Category = "Video & Encoding", Description = "Power-user video encoding GUI (NVENC, SVT-AV1, x265, VapourSynth).", GithubRepo = "staxrip/staxrip", ExecutableName = "StaxRip.exe", VersionArguments = null, RegistryMatchName = "StaxRip", HomepageUrl = "https://github.com/staxrip/staxrip", DefaultFolderName = "StaxRip", IsPortable = true, UpdateMethod = AppUpdateMethod.GitHubPortableZip },
        new AppEntry { Id = "openrgb", Name = "OpenRGB", Category = "System Monitoring", Description = "Open-source unified RGB lighting control.", WingetId = "CalcProgrammer1.OpenRGB", ExecutableName = "OpenRGB.exe", VersionArguments = null, RegistryMatchName = "OpenRGB", HomepageUrl = "https://openrgb.org/", DefaultFolderName = "OpenRGB" },
        new AppEntry { Id = "bcuninstaller", Name = "Bulk Crap Uninstaller (BCUninstaller)", Category = "Utilities", Description = "Deep open-source bulk application uninstaller and leftover cleaner.", WingetId = "Klocman.BulkCrapUninstaller", GithubRepo = "Klocman/Bulk-Crap-Uninstaller", ExecutableName = "BCUninstaller.exe", VersionArguments = null, RegistryMatchName = "Bulk Crap Uninstaller", HomepageUrl = "https://www.bcuninstaller.com/", DefaultFolderName = "BCUninstaller" }
    };

    public List<RegistryAppRecord> ReadRegistryApps()
    {
        var list = new List<RegistryAppRecord>();
        var hives = new (RegistryHive Hive, RegistryView View)[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry32),
            (RegistryHive.CurrentUser, RegistryView.Registry64),
            (RegistryHive.CurrentUser, RegistryView.Registry32)
        };

        const string uninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (hive, view) in hives)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var key = baseKey.OpenSubKey(uninstallPath);
                if (key is null) continue;

                foreach (var subName in key.GetSubKeyNames())
                {
                    try
                    {
                        using var appKey = key.OpenSubKey(subName);
                        if (appKey is null) continue;

                        var displayName = appKey.GetValue("DisplayName")?.ToString()?.Trim();
                        if (string.IsNullOrWhiteSpace(displayName)) continue;
                        if (appKey.GetValue("SystemComponent") is int sc && sc == 1) continue;

                        var displayVersion = appKey.GetValue("DisplayVersion")?.ToString()?.Trim() ?? string.Empty;
                        var publisher = appKey.GetValue("Publisher")?.ToString()?.Trim() ?? string.Empty;
                        var installLoc = appKey.GetValue("InstallLocation")?.ToString()?.Trim() ?? string.Empty;
                        var displayIcon = appKey.GetValue("DisplayIcon")?.ToString()?.Trim() ?? string.Empty;

                        var dedupKey = $"{displayName}|{displayVersion}";
                        if (seen.Add(dedupKey))
                        {
                            list.Add(new RegistryAppRecord(displayName, displayVersion, publisher, installLoc, displayIcon));
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        return list.OrderBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task DetectLocalInstallationAsync(
        AppEntry app,
        List<RegistryAppRecord> registryApps,
        List<string> scanFolders,
        Dictionary<string, WingetPackageInfo> wingetInstalledMap,
        IReadOnlyCollection<string>? excludedFolders = null,
        CancellationToken ct = default)
    {
        // Always enrich from KnownAppsResolver first so saved/manual apps get ExecutableName, WingetId, GithubRepo, and KnownFolders
        KnownAppsResolver.EnrichApp(app);

        app.InstalledVersion = null;
        app.InstallPath = null;
        app.DetectionSource = string.Empty;

        // 1. Check winget installed list first if WingetId matches
        if (!string.IsNullOrWhiteSpace(app.WingetId) && wingetInstalledMap.TryGetValue(app.WingetId, out var wPkg))
        {
            if (!string.IsNullOrWhiteSpace(wPkg.Version) && !wPkg.Version.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
            {
                app.InstalledVersion = CleanVersionString(wPkg.Version);
                app.DetectionSource = "winget";
            }
        }

        // 2. Check Registry Uninstall entries (normalized match handles ®/™/version changes like "K-Lite Codec Pack 19.3.5" -> "20.2.0" & side-by-side Audacity!)
        var regMatch = FindRegistryMatch(app, registryApps);
        if (regMatch is not null)
        {
            if (!string.IsNullOrWhiteSpace(regMatch.DisplayVersion))
            {
                var regVer = CleanVersionString(regMatch.DisplayVersion);
                // Prefer the higher version if both winget and Registry detected the app
                if (string.IsNullOrWhiteSpace(app.InstalledVersion) || VersionCheckService.CompareVersions(regVer, app.InstalledVersion) > 0)
                {
                    app.InstalledVersion = regVer;
                    app.DetectionSource = "Registry";
                }
            }

            if (!string.IsNullOrWhiteSpace(regMatch.InstallLocation) && Directory.Exists(regMatch.InstallLocation))
            {
                if (!IsPathInsideExcludedFolders(regMatch.InstallLocation, excludedFolders))
                    app.InstallPath = regMatch.InstallLocation.TrimEnd('\\');
            }
            else if (!string.IsNullOrWhiteSpace(regMatch.DisplayIcon))
            {
                var iconPath = regMatch.DisplayIcon.Split(',')[0].Trim('"');
                if (File.Exists(iconPath))
                {
                    var dir = Path.GetDirectoryName(iconPath);
                    if (!IsPathInsideExcludedFolders(dir, excludedFolders))
                        app.InstallPath = dir;
                }
            }
        }

        // 3. Check Executable in KnownFolders, Program Files, portable scan folders, or PATH (respecting Exclusions!)
        if (!string.IsNullOrWhiteSpace(app.ExecutableName))
        {
            var exePath = LocateExecutable(app, scanFolders, excludedFolders);
            if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                app.InstallPath ??= Path.GetDirectoryName(exePath);

                // For CLI tools & system runtimes, CLI version output is authoritative
                bool preferCliVersion = app.IsPortable ||
                                        string.IsNullOrWhiteSpace(app.InstalledVersion) ||
                                        app.Id is "wsl" or "ollama" or "ffmpeg" or "yt-dlp" or "openvpn" or "openssh" or "nodejs" ||
                                        app.ExecutableName.Equals("node.exe", StringComparison.OrdinalIgnoreCase) ||
                                        app.ExecutableName.Equals("openvpn.exe", StringComparison.OrdinalIgnoreCase) ||
                                        app.ExecutableName.Equals("ssh.exe", StringComparison.OrdinalIgnoreCase) ||
                                        app.ExecutableName.Equals("python.exe", StringComparison.OrdinalIgnoreCase);

                if (preferCliVersion && !string.IsNullOrWhiteSpace(app.VersionArguments))
                {
                    var cliVer = await TryGetCliVersionAsync(app, exePath, ct);
                    if (!string.IsNullOrWhiteSpace(cliVer))
                    {
                        app.InstalledVersion = cliVer;
                        app.DetectionSource = string.IsNullOrWhiteSpace(app.DetectionSource) ? "Executable CLI" : app.DetectionSource;
                    }
                }

                if (string.IsNullOrWhiteSpace(app.InstalledVersion))
                {
                    var fileVer = TryGetFileVersion(exePath);
                    if (!string.IsNullOrWhiteSpace(fileVer))
                    {
                        app.InstalledVersion = fileVer;
                        app.DetectionSource = "File Metadata";
                    }
                }
            }
        }

        // 4. Special case for WSL
        if (app.Id == "wsl" && string.IsNullOrWhiteSpace(app.InstalledVersion))
        {
            var wslPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wsl.exe");
            if (File.Exists(wslPath))
            {
                app.InstallPath = Path.GetDirectoryName(wslPath);
                var ver = await TryGetCliVersionAsync(app, wslPath, ct);
                if (!string.IsNullOrWhiteSpace(ver))
                {
                    app.InstalledVersion = ver;
                    app.DetectionSource = "wsl.exe";
                }
            }
        }

        if (string.IsNullOrWhiteSpace(app.InstalledVersion) && string.IsNullOrWhiteSpace(app.InstallPath))
        {
            app.Status = AppUpdateStatus.NotInstalled;
            app.StatusDetail = app.IsPortable
                ? "Not found. Click 'Install & Setup' to prepare a dedicated folder."
                : "Not installed on this PC.";
        }
        else if (string.IsNullOrWhiteSpace(app.InstalledVersion))
        {
            app.InstalledVersion = "Detected";
        }
    }

    public List<DiscoveredAppCandidate> BuildDiscoveredCandidates(
        List<RegistryAppRecord> registryApps,
        List<string> scanFolders,
        List<WingetPackageInfo> wingetInstalled,
        IEnumerable<AppEntry> alreadyMonitored,
        IReadOnlyCollection<string>? excludedFolders = null)
    {
        var monitoredNames = new HashSet<string>(alreadyMonitored.Select(a => KnownAppsResolver.NormalizeAppName(a.Name)), StringComparer.OrdinalIgnoreCase);
        var monitoredWinget = new HashSet<string>(
            alreadyMonitored.Where(a => !string.IsNullOrWhiteSpace(a.WingetId)).Select(a => a.WingetId!),
            StringComparer.OrdinalIgnoreCase);

        var realWingetPackages = wingetInstalled
            .Where(w => !KnownAppsResolver.IsSyntheticWingetId(w.Id))
            .ToList();

        var candidates = new List<DiscoveredAppCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Registry applications
        foreach (var reg in registryApps)
        {
            if (string.IsNullOrWhiteSpace(reg.DisplayVersion)) continue;
            if (reg.DisplayName.StartsWith("Microsoft Visual C++", StringComparison.OrdinalIgnoreCase)) continue;
            if (reg.DisplayName.StartsWith("NVIDIA ", StringComparison.OrdinalIgnoreCase) &&
                !reg.DisplayName.Contains("NVIDIA App", StringComparison.OrdinalIgnoreCase) &&
                !reg.DisplayName.Contains("Graphics Driver", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!seen.Add(reg.DisplayName)) continue;

            // Resolve real WingetId using KnownAppsResolver first, then fuzzy winget list matching
            var sig = KnownAppsResolver.FindSignature(reg.DisplayName);
            string? resolvedWingetId = sig?.WingetId;
            if (string.IsNullOrWhiteSpace(resolvedWingetId))
            {
                var normReg = KnownAppsResolver.NormalizeAppName(reg.DisplayName);
                var fuzzy = realWingetPackages.FirstOrDefault(w =>
                    w.Name.Equals(reg.DisplayName, StringComparison.OrdinalIgnoreCase) ||
                    KnownAppsResolver.NormalizeAppName(w.Name).Equals(normReg, StringComparison.OrdinalIgnoreCase) ||
                    (normReg.Length >= 4 && w.Name.StartsWith(normReg, StringComparison.OrdinalIgnoreCase)));
                resolvedWingetId = fuzzy?.Id;
            }

            var normName = KnownAppsResolver.NormalizeAppName(reg.DisplayName);
            var isMonitored = monitoredNames.Contains(normName) ||
                              alreadyMonitored.Any(m => !string.IsNullOrWhiteSpace(m.RegistryMatchName) &&
                                                        NormalizeForMatch(reg.DisplayName).Contains(NormalizeForMatch(m.RegistryMatchName), StringComparison.OrdinalIgnoreCase)) ||
                              (!string.IsNullOrWhiteSpace(resolvedWingetId) && monitoredWinget.Contains(resolvedWingetId));

            candidates.Add(new DiscoveredAppCandidate
            {
                Name = reg.DisplayName,
                Version = reg.DisplayVersion,
                Publisher = reg.Publisher,
                InstallLocation = reg.InstallLocation,
                WingetId = resolvedWingetId,
                Source = !string.IsNullOrWhiteSpace(resolvedWingetId) ? "Registry + winget" : "Registry",
                AlreadyMonitored = isMonitored
            });
        }

        // 2. Portable folders in E:\Software, C:\Tools, etc. (strictly skipping Exclusions folders!)
        foreach (var folder in scanFolders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(folder) || IsPathInsideExcludedFolders(folder, excludedFolders)) continue;
            try
            {
                foreach (var subDir in Directory.GetDirectories(folder))
                {
                    if (IsPathInsideExcludedFolders(subDir, excludedFolders)) continue;
                    var dirName = Path.GetFileName(subDir);
                    if (string.IsNullOrWhiteSpace(dirName)) continue;
                    if (dirName.Equals("Win11UpdateChecker", StringComparison.OrdinalIgnoreCase)) continue;
                    if (dirName.Equals("Exclusions", StringComparison.OrdinalIgnoreCase)) continue;
                    if (dirName.Equals("_Backups", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!seen.Add(dirName)) continue;

                    var exes = Directory.GetFiles(subDir, "*.exe", SearchOption.TopDirectoryOnly)
                        .Concat(Directory.Exists(Path.Combine(subDir, "bin"))
                            ? Directory.GetFiles(Path.Combine(subDir, "bin"), "*.exe", SearchOption.TopDirectoryOnly)
                            : Array.Empty<string>())
                        .ToList();

                    if (exes.Count == 0) continue;

                    var mainExe = exes.FirstOrDefault(e => Path.GetFileNameWithoutExtension(e).Equals(dirName, StringComparison.OrdinalIgnoreCase))
                                  ?? exes.First();
                    var ver = TryGetFileVersion(mainExe) ?? "Portable";
                    var sig = KnownAppsResolver.FindSignature(dirName);
                    var isMonitored = monitoredNames.Contains(KnownAppsResolver.NormalizeAppName(dirName)) ||
                                      alreadyMonitored.Any(m => !string.IsNullOrWhiteSpace(m.DefaultFolderName) &&
                                                                m.DefaultFolderName.Equals(dirName, StringComparison.OrdinalIgnoreCase));

                    candidates.Add(new DiscoveredAppCandidate
                    {
                        Name = dirName,
                        Version = ver,
                        Publisher = $"Portable ({folder})",
                        InstallLocation = subDir,
                        WingetId = sig?.WingetId,
                        Source = "Portable Folder",
                        IsPortable = true,
                        AlreadyMonitored = isMonitored
                    });
                }
            }
            catch { }
        }

        return candidates
            .OrderBy(c => c.AlreadyMonitored)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static RegistryAppRecord? FindRegistryMatch(AppEntry app, List<RegistryAppRecord> registryApps)
    {
        var search = !string.IsNullOrWhiteSpace(app.RegistryMatchName) ? app.RegistryMatchName : app.Name;
        if (string.IsNullOrWhiteSpace(search)) return null;

        bool wantsFireDaemon = search.Contains("FireDaemon", StringComparison.OrdinalIgnoreCase);
        var normSearch = NormalizeForMatch(search);
        var cleanSearch = NormalizeForMatch(KnownAppsResolver.NormalizeAppName(search));

        var matches = registryApps.Where(r =>
        {
            // Prevent ShiningLight OpenSSL from matching FireDaemon OpenSSL
            if (!wantsFireDaemon && r.DisplayName.Contains("FireDaemon", StringComparison.OrdinalIgnoreCase))
                return false;

            var normReg = NormalizeForMatch(r.DisplayName);
            var cleanReg = NormalizeForMatch(KnownAppsResolver.NormalizeAppName(r.DisplayName));

            return r.DisplayName.Equals(search, StringComparison.OrdinalIgnoreCase) ||
                   normReg.Equals(normSearch, StringComparison.OrdinalIgnoreCase) ||
                   normReg.Contains(normSearch, StringComparison.OrdinalIgnoreCase) ||
                   (cleanSearch.Length >= 4 && cleanReg.Equals(cleanSearch, StringComparison.OrdinalIgnoreCase)) ||
                   (cleanSearch.Length >= 4 && cleanReg.Contains(cleanSearch, StringComparison.OrdinalIgnoreCase)) ||
                   (cleanSearch.Length >= 4 && normReg.Contains(cleanSearch, StringComparison.OrdinalIgnoreCase));
        }).ToList();

        if (matches.Count <= 1)
            return matches.FirstOrDefault();

        // When multiple versions exist side-by-side in Registry (e.g. Audacity 3.7.7 + Audacity 4.0.2), pick the highest version!
        return matches
            .OrderByDescending(r => r.DisplayVersion, Comparer<string>.Create((a, b) => VersionCheckService.CompareVersions(CleanVersionString(a), CleanVersionString(b))))
            .First();
    }

    private static string NormalizeForMatch(string s)
    {
        return Regex.Replace(s.Replace("®", "").Replace("™", "").Replace("©", ""), @"[\s\-_]+", "").ToLowerInvariant();
    }

    public static bool IsPathInsideExcludedFolders(string? candidatePath, IReadOnlyCollection<string>? excludedFolders)
    {
        if (string.IsNullOrWhiteSpace(candidatePath) || excludedFolders is null || excludedFolders.Count == 0)
            return false;

        try
        {
            var normalizedCandidate = Path.GetFullPath(candidatePath).TrimEnd('\\') + "\\";
            foreach (var excluded in excludedFolders)
            {
                if (string.IsNullOrWhiteSpace(excluded)) continue;
                var normalizedExcluded = Path.GetFullPath(excluded).TrimEnd('\\') + "\\";
                if (normalizedCandidate.StartsWith(normalizedExcluded, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch { }

        return false;
    }

    private static string? LocateExecutable(AppEntry app, List<string> scanFolders, IReadOnlyCollection<string>? excludedFolders)
    {
        var exe = app.ExecutableName!;

        // 1. Existing InstallPath if already detected from Registry
        if (!string.IsNullOrWhiteSpace(app.InstallPath) && !IsPathInsideExcludedFolders(app.InstallPath, excludedFolders))
        {
            var p1 = Path.Combine(app.InstallPath, exe);
            if (File.Exists(p1)) return p1;
            var p2 = Path.Combine(app.InstallPath, "bin", exe);
            if (File.Exists(p2)) return p2;
        }

        // 2. KnownFolders from KnownAppsResolver (e.g. C:\Program Files\HWiNFO64, C:\Program Files\OpenVPN\bin, C:\Program Files\nodejs)
        var sig = KnownAppsResolver.FindSignature(app.Name);
        if (sig?.KnownFolders is not null)
        {
            foreach (var kf in sig.KnownFolders)
            {
                if (IsPathInsideExcludedFolders(kf, excludedFolders)) continue;
                var candidate = Path.Combine(kf, exe);
                if (File.Exists(candidate)) return candidate;
            }
        }

        // 3. User's portable scan folders (C:\Tools, E:\Software, etc.) respecting Exclusions!
        foreach (var root in scanFolders)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            if (IsPathInsideExcludedFolders(root, excludedFolders)) continue;
            try
            {
                if (!string.IsNullOrWhiteSpace(app.DefaultFolderName))
                {
                    var directDir = Path.Combine(root, app.DefaultFolderName);
                    if (!IsPathInsideExcludedFolders(directDir, excludedFolders))
                    {
                        var direct1 = Path.Combine(directDir, exe);
                        if (File.Exists(direct1)) return direct1;
                        var direct2 = Path.Combine(directDir, "bin", exe);
                        if (File.Exists(direct2)) return direct2;
                    }
                }

                foreach (var dir in Directory.GetDirectories(root))
                {
                    if (IsPathInsideExcludedFolders(dir, excludedFolders)) continue;
                    var candidate1 = Path.Combine(dir, exe);
                    if (File.Exists(candidate1)) return candidate1;
                    var candidate2 = Path.Combine(dir, "bin", exe);
                    if (File.Exists(candidate2)) return candidate2;
                }
            }
            catch { }
        }

        // 4. PATH (ignoring anything inside excluded folders)
        var inPath = ProcessRunner.FindExecutableInPath(exe);
        if (!string.IsNullOrWhiteSpace(inPath) && !IsPathInsideExcludedFolders(inPath, excludedFolders))
            return inPath;

        // 5. Common Program Files / LocalAppData locations
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var commonRoots = new[]
        {
            Path.Combine(pf, "Oracle", "VirtualBox"),
            Path.Combine(pf, "OpenVPN", "bin"),
            Path.Combine(pf, "nodejs"),
            Path.Combine(pf, "HWiNFO64"),
            Path.Combine(pf, "Docker", "Docker", "resources", "bin"),
            Path.Combine(localApp, "Programs", "Ollama"),
            Path.Combine(pf, app.DefaultFolderName),
            Path.Combine(pf, app.DefaultFolderName, "bin"),
            Path.Combine(pf86, app.DefaultFolderName),
            Path.Combine(pf86, app.DefaultFolderName, "bin"),
            Path.Combine(localApp, "Programs", app.DefaultFolderName)
        };

        foreach (var dir in commonRoots)
        {
            try
            {
                if (IsPathInsideExcludedFolders(dir, excludedFolders)) continue;
                var p = Path.Combine(dir, exe);
                if (File.Exists(p)) return p;
            }
            catch { }
        }

        return null;
    }

    private static async Task<string?> TryGetCliVersionAsync(AppEntry app, string exePath, CancellationToken ct)
    {
        var args = string.IsNullOrWhiteSpace(app.VersionArguments) ? "--version" : app.VersionArguments;
        var res = await ProcessRunner.RunAsync(exePath, args, timeoutMs: 10_000, cancellationToken: ct);
        var combined = (res.StandardOutput + "\n" + res.StandardError).Replace("\0", string.Empty);
        if (string.IsNullOrWhiteSpace(combined))
            return null;

        if (app.Id == "wsl")
        {
            var m = Regex.Match(combined, @"WSL\s+version:\s*([0-9]+(?:\.[0-9]+)+)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
        }
        else if (app.Id == "ffmpeg")
        {
            var m = Regex.Match(combined, @"ffmpeg\s+version\s+([0-9]+(?:\.[0-9]+)+|[0-9]{4}-[0-9]{2}-[0-9]{2}|N-\d+-g[0-9a-f]+)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
        }
        else if (app.Id == "yt-dlp")
        {
            var m = Regex.Match(combined, @"([0-9]{4}\.[0-9]{2}\.[0-9]{2}(?:\.[0-9]+)?)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
        }
        else if (app.Id == "openvpn" || app.ExecutableName?.Equals("openvpn.exe", StringComparison.OrdinalIgnoreCase) == true)
        {
            var m = Regex.Match(combined, @"OpenVPN\s+([0-9]+(?:\.[0-9]+)+(?:[_-](?:rc|beta|alpha)\d*)?)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
        }
        else if (app.Id == "openssh" || app.ExecutableName?.Equals("ssh.exe", StringComparison.OrdinalIgnoreCase) == true)
        {
            // Example: "OpenSSH_for_Windows_9.5p1, LibreSSL 3.8.2" -> "9.5.1"
            var m = Regex.Match(combined, @"OpenSSH(?:_for_Windows)?[_-]([0-9]+\.[0-9]+)(?:p([0-9]+))?", RegexOptions.IgnoreCase);
            if (m.Success)
                return string.IsNullOrEmpty(m.Groups[2].Value) ? m.Groups[1].Value : $"{m.Groups[1].Value}.{m.Groups[2].Value}";
        }
        else if (app.Id == "nodejs" || app.ExecutableName?.Equals("node.exe", StringComparison.OrdinalIgnoreCase) == true)
        {
            var m = Regex.Match(combined, @"v?([0-9]+\.[0-9]+\.[0-9]+)");
            if (m.Success) return m.Groups[1].Value;
        }
        else if (app.ExecutableName?.Equals("python.exe", StringComparison.OrdinalIgnoreCase) == true)
        {
            var m = Regex.Match(combined, @"Python\s+([0-9]+\.[0-9]+\.[0-9]+)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
        }
        else if (app.Id == "virtualbox")
        {
            var m = Regex.Match(combined, @"([0-9]+\.[0-9]+\.[0-9]+)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
        }
        else if (app.Id == "ollama")
        {
            var m = Regex.Match(combined, @"version\s+is\s+([0-9]+(?:\.[0-9]+)+)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
        }

        var generic = Regex.Match(combined, @"v?([0-9]+(?:\.[0-9]+){1,3})");
        return generic.Success ? generic.Groups[1].Value : null;
    }

    private static string? TryGetFileVersion(string exePath)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exePath);
            if (!string.IsNullOrWhiteSpace(info.ProductVersion))
                return CleanVersionString(info.ProductVersion);
            if (!string.IsNullOrWhiteSpace(info.FileVersion))
                return CleanVersionString(info.FileVersion);
        }
        catch { }
        return null;
    }

    public static string CleanVersionString(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var trimmed = raw.Trim();
        trimmed = Regex.Replace(trimmed, @"^(?:v|ver\.?|release[-_]?|npp[-_]?)", string.Empty, RegexOptions.IgnoreCase);
        var plusIdx = trimmed.IndexOf('+');
        if (plusIdx > 0) trimmed = trimmed[..plusIdx];
        var spaceIdx = trimmed.IndexOf(' ');
        if (spaceIdx > 0) trimmed = trimmed[..spaceIdx];
        return trimmed.Trim();
    }
}
