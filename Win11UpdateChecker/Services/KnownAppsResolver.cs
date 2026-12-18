using System.Text.RegularExpressions;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed record KnownAppSignature(
    string MatchPattern,
    string? WingetId,
    string? GithubRepo = null,
    string? OfficialVersionUrl = null,
    string? ExecutableName = null,
    string? VersionArgs = "--version",
    string? HomepageUrl = null,
    string? Category = null,
    string[]? KnownFolders = null,
    bool IsPortable = false,
    bool IsSystemCritical = false,
    bool IsSystemService = false,
    string? SystemInstallCommand = null,
    string? SystemInstallArgs = null);

/// <summary>
/// Resolves update feeds (Winget IDs, GitHub repos, official version endpoints, and install folders)
/// for apps installed through any external installer (MSI, EXE, InnoSetup, manual zip, etc.).
/// </summary>
public static class KnownAppsResolver
{
    private static readonly List<KnownAppSignature> Signatures = new()
    {
        // User explicitly mentioned + screenshot apps
        new("wsl", "Microsoft.WSL", "microsoft/WSL", null, "wsl.exe", "--version", "https://learn.microsoft.com/windows/wsl/", "Virtualization & AI", new[] { @"C:\Windows\System32" }, IsSystemCritical: true, IsSystemService: true, SystemInstallCommand: "wsl.exe", SystemInstallArgs: "--install --no-distribution"),
        new("openssh", "Microsoft.OpenSSH.Preview", "PowerShell/Win32-OpenSSH", null, "ssh.exe", "-V", "https://learn.microsoft.com/windows-server/administration/openssh/openssh_overview", "Cybersecurity", new[] { @"C:\Program Files\OpenSSH", @"C:\Windows\System32\OpenSSH" }, IsSystemCritical: true, IsSystemService: true, SystemInstallCommand: "dism.exe", SystemInstallArgs: "/online /Add-Capability /CapabilityName:OpenSSH.Client~~~~0.0.1.0"),
        new("powershell 7", "Microsoft.PowerShell", "PowerShell/PowerShell", null, "pwsh.exe", "--version", "https://github.com/PowerShell/PowerShell", "Utilities", new[] { @"C:\Program Files\PowerShell\7" }, IsSystemService: true),
        new("openvpn", "OpenVPNTechnologies.OpenVPN", "OpenVPN/openvpn", null, "openvpn.exe", "--version", "https://openvpn.net/community-downloads/", "Cybersecurity", new[] { @"C:\Program Files\OpenVPN\bin", @"C:\Program Files\OpenVPN" }, IsSystemCritical: true),
        new("node.js", "OpenJS.NodeJS.LTS", null, "https://nodejs.org/dist/index.json", "node.exe", "--version", "https://nodejs.org/", "Virtualization & AI", new[] { @"C:\Program Files\nodejs" }, IsSystemService: true),
        new("nodejs", "OpenJS.NodeJS.LTS", null, "https://nodejs.org/dist/index.json", "node.exe", "--version", "https://nodejs.org/", "Virtualization & AI", new[] { @"C:\Program Files\nodejs" }, IsSystemService: true),
        new("hwinfo", "REALiX.HWiNFO", null, null, "HWiNFO64.exe", null, "https://www.hwinfo.com/", "System Monitoring", new[] { @"C:\Program Files\HWiNFO64", @"C:\Program Files\HWiNFO" }),
        new("gimp", "GIMP.GIMP.3", null, null, "gimp-3.exe", "--version", "https://www.gimp.org/", "Video & Encoding", new[] { @"C:\Program Files\GIMP 3\bin", @"C:\Program Files\GIMP 2\bin" }),
        new("halloy", null, "squidowl/halloy", null, "halloy.exe", null, "https://halloy.chat/", "Utilities"),
        new("hxd", "MHNexus.HxD", null, null, "HxD.exe", null, "https://mh-nexus.de/en/hxd/", "Utilities", new[] { @"C:\Program Files\HxD" }),
        new("jdownloader", "AppWork.JDownloader", null, null, "JDownloader2.exe", null, "https://jdownloader.org/", "Utilities"),
        new("k-lite codec pack", "CodecGuide.K-LiteCodecPack.Standard", null, null, null, null, "https://codecguide.com/", "Video & Encoding"),
        new("thunderbird", "Mozilla.Thunderbird", null, null, "thunderbird.exe", "--version", "https://www.thunderbird.net/", "Utilities", new[] { @"C:\Program Files\Mozilla Thunderbird" }),
        new("notion", "Notion.Notion", null, null, "Notion.exe", null, "https://www.notion.so/", "Utilities"),
        new("npcap", null, null, null, null, null, "https://npcap.com/", "Cybersecurity", new[] { @"C:\Program Files\Npcap" }),
        new("obsidian", "Obsidian.Obsidian", "obsidianmd/obsidian-releases", null, "Obsidian.exe", null, "https://obsidian.md/", "Utilities"),
        new("firedaemon openssl", "FireDaemon.OpenSSL", null, null, "openssl.exe", "version", "https://kb.firedaemon.com/support/solutions/articles/4000121705", "Cybersecurity", new[] { @"C:\Program Files\FireDaemon OpenSSL 4\bin", @"C:\Program Files\FireDaemon OpenSSL 3\bin" }, IsSystemService: true),
        new("openssl", "ShiningLight.OpenSSL.Light", null, null, "openssl.exe", "version", "https://slproweb.com/products/Win32OpenSSL.html", "Cybersecurity", new[] { @"C:\Program Files\OpenSSL-Win64\bin" }, IsSystemService: true),
        new("ps remote play", "PlayStation.PSRemotePlay", null, null, "RemotePlay.exe", null, "https://remoteplay.dl.playstation.net/remoteplay/", "Gaming"),
        new("rss guard", "martinrotter.RSSGuard", "martinrotter/rssguard", null, "rssguard.exe", null, "https://github.com/martinrotter/rssguard", "Utilities"),
        new("wincdemu", null, "sysprogs/WinCDEmu", null, "vmnt.exe", null, "https://wincdemu.sysprogs.org/", "Utilities", new[] { @"C:\Program Files (x86)\WinCDEmu" }),
        new("windirstat", "WinDirStat.WinDirStat", "windirstat/windirstat", null, "WinDirStat.exe", null, "https://windirstat.net/", "System Monitoring", new[] { @"C:\Program Files\WinDirStat" }),
        new("antigravity", "Google.Antigravity", null, null, "Antigravity.exe", null, "https://antigravity.google/", "Virtualization & AI"),

        // Common apps installed via external installers
        new("7-zip", "7zip.7zip", null, null, "7z.exe", null, "https://www.7-zip.org/", "Utilities", new[] { @"C:\Program Files\7-Zip" }),
        new("cpu-z", "CPUID.CPU-Z", null, null, "cpuz.exe", null, "https://www.cpuid.com/softwares/cpu-z.html", "CPU Monitoring", new[] { @"C:\Program Files\CPUID\CPU-Z" }),
        new("hwmonitor", "CPUID.HWMonitor", null, null, "HWMonitor.exe", null, "https://www.cpuid.com/softwares/hwmonitor.html", "System Monitoring", new[] { @"C:\Program Files\CPUID\HWMonitor" }),
        new("crystaldiskinfo", "CrystalDewWorld.CrystalDiskInfo", null, null, "DiskInfo64.exe", null, "https://crystalmark.info/", "System Monitoring", new[] { @"C:\Program Files\CrystalDiskInfo" }),
        new("system informer", "WinsiderSS.SystemInformer", "winsiderss/systeminformer", null, "SystemInformer.exe", null, "https://systeminformer.sourceforge.io/", "System Monitoring", new[] { @"C:\Program Files\SystemInformer" }),
        new("obs studio", "OBSProject.OBSStudio", "obsproject/obs-studio", null, "obs64.exe", null, "https://obsproject.com/", "Video & Encoding", new[] { @"C:\Program Files\obs-studio\bin\64bit" }),
        new("audacity", "Audacity.Audacity", "audacity/audacity", null, "Audacity.exe", null, "https://www.audacityteam.org/", "Music & Audio", new[] { @"C:\Program Files\Audacity" }),
        new("mkvtoolnix", "MoritzBunkus.MKVToolNix", null, null, "mkvmerge.exe", "--version", "https://mkvtoolnix.download/", "Video & Encoding", new[] { @"C:\Program Files\MKVToolNix" }),
        new("mediainfo", "MediaArea.MediaInfo.GUI", null, null, "MediaInfo.exe", null, "https://mediaarea.net/MediaInfo", "Video & Encoding", new[] { @"C:\Program Files\MediaInfo" }),
        new("mp3tag", "FlorianHeidenreich.Mp3tag", null, null, "Mp3tag.exe", null, "https://www.mp3tag.de/en/", "Music & Audio", new[] { @"C:\Program Files\Mp3tag" }),
        new("nmap", "Insecure.Nmap", null, null, "nmap.exe", "--version", "https://nmap.org/", "Cybersecurity", new[] { @"C:\Program Files (x86)\Nmap" }),
        new("librewolf", "LibreWolf.LibreWolf", null, null, "librewolf.exe", null, "https://librewolf.net/", "Cybersecurity", new[] { @"C:\Program Files\LibreWolf" }),
        new("firefox", "Mozilla.Firefox", null, null, "firefox.exe", null, "https://www.mozilla.org/firefox/", "Utilities", new[] { @"C:\Program Files\Mozilla Firefox" }),
        new("brave", "Brave.Brave", null, null, "brave.exe", null, "https://brave.com/", "Utilities"),
        new("google chrome", "Google.Chrome", null, null, "chrome.exe", null, "https://www.google.com/chrome/", "Utilities"),
        new("filezilla", null, null, null, "filezilla.exe", null, "https://filezilla-project.org/download.php?type=client", "Utilities", new[] { @"C:\Program Files\FileZilla FTP Client" }),
        new("freefilesync", null, null, null, "FreeFileSync.exe", null, "https://freefilesync.org/download.php", "Utilities", new[] { @"C:\Program Files\FreeFileSync" }),
        new("irfanview", "IrfanSkiljan.IrfanView", null, null, "i_view64.exe", null, "https://www.irfanview.com/", "Video & Encoding", new[] { @"C:\Program Files\IrfanView" }),
        new("wireshark", "WiresharkFoundation.Wireshark", null, null, "Wireshark.exe", null, "https://www.wireshark.org/", "Cybersecurity", new[] { @"C:\Program Files\Wireshark" }),
        new("vlc", "VideoLAN.VLC", null, null, "vlc.exe", null, "https://www.videolan.org/vlc/", "Video & Encoding", new[] { @"C:\Program Files\VideoLAN\VLC" }),
        new("handbrake", "HandBrake.HandBrake", "HandBrake/HandBrake", null, "HandBrake.exe", null, "https://handbrake.fr/", "Video & Encoding", new[] { @"C:\Program Files\HandBrake" }),
        new("discord", "Discord.Discord", null, null, "Discord.exe", null, "https://discord.com/", "Gaming"),
        new("steam achievement manager", null, "gibbed/SteamAchievementManager", null, "SAM.Picker.exe", null, "https://github.com/gibbed/SteamAchievementManager", "Gaming", IsPortable: true),
        new("losslesscut", null, "mifi/lossless-cut", null, "LosslessCut.exe", null, "https://mifi.no/losslesscut/", "Video & Encoding", IsPortable: true),
        new("steam", "Valve.Steam", null, null, "steam.exe", null, "https://store.steampowered.com/", "Gaming", new[] { @"C:\Program Files (x86)\Steam" }),
        new("visual studio code", "Microsoft.VisualStudioCode", null, null, "Code.exe", null, "https://code.visualstudio.com/", "Virtualization & AI"),
        new("pycharm", "JetBrains.PyCharm.Community", null, null, null, null, "https://www.jetbrains.com/pycharm/", "Virtualization & AI"),
        new("intellij idea", "JetBrains.IntelliJIDEA.Community", null, null, null, null, "https://www.jetbrains.com/idea/", "Virtualization & AI"),
        new("texstudio", "TeXstudio.TeXstudio", "texstudio-org/texstudio", null, "texstudio.exe", null, "https://www.texstudio.org/", "Utilities"),

        // Storytold Craft Suite (Creative & Design / Office & Productivity)
        new("photocraft", null, "storytold/photocraft", null, "photocraft.exe", null, "https://github.com/storytold/photocraft", "Creative & Design", IsPortable: true),
        new("filmcraft", null, "storytold/filmcraft", null, "filmcraft.exe", null, "https://github.com/storytold/filmcraft", "Creative & Design", IsPortable: true),
        new("lightcraft", null, "storytold/lightcraft", null, "lightcraft.exe", null, "https://github.com/storytold/lightcraft", "Creative & Design", IsPortable: true),
        new("printcraft", null, "storytold/printcraft", null, "printcraft.exe", null, "https://github.com/storytold/printcraft", "Creative & Design", IsPortable: true),
        new("wordcraft", null, "storytold/wordcraft", null, "wordcraft.exe", null, "https://github.com/storytold/wordcraft", "Office & Productivity", IsPortable: true),
        new("gridcraft", null, "storytold/gridcraft", null, "gridcraft.exe", null, "https://github.com/storytold/gridcraft", "Office & Productivity", IsPortable: true),
        new("deckcraft", null, "storytold/deckcraft", null, "deckcraft.exe", null, "https://github.com/storytold/deckcraft", "Office & Productivity", IsPortable: true),
        new("pdfcraft", null, "storytold/pdfcraft", null, "pdfcraft.exe", null, "https://github.com/storytold/pdfcraft", "Office & Productivity", IsPortable: true),

        // Additional power-user tools
        new("dlss swapper", "beeradmoore.dlss-swapper", "beeradmoore/dlss-swapper", null, "DLSS Swapper.exe", null, "https://github.com/beeradmoore/dlss-swapper", "Gaming"),
        new("staxrip", null, "staxrip/staxrip", null, "StaxRip.exe", null, "https://github.com/staxrip/staxrip", "Video & Encoding", IsPortable: true),
        new("openrgb", "OpenRGB.OpenRGB", null, null, "OpenRGB.exe", null, "https://openrgb.org/", "System Monitoring", new[] { @"C:\Program Files\OpenRGB" }),
        new("bulk crap uninstaller", "Klocman.BulkCrapUninstaller", "Klocman/Bulk-Crap-Uninstaller", null, "BCUninstaller.exe", null, "https://www.bcuninstaller.com/", "Utilities", new[] { @"C:\Program Files\BCUninstaller" }),
        new("bcuninstaller", "Klocman.BulkCrapUninstaller", "Klocman/Bulk-Crap-Uninstaller", null, "BCUninstaller.exe", null, "https://www.bcuninstaller.com/", "Utilities", new[] { @"C:\Program Files\BCUninstaller" }),
        new("nvidia app", null, null, null, null, null, "https://www.nvidia.com/en-us/software/nvidia-app/", "GPU Monitoring"),
        new("signal", "OpenWhisperSystems.Signal", null, null, "Signal.exe", null, "https://signal.org/", "Utilities"),
        new("cuetools", null, "gchudov/cuetools.net", null, "CUETools.exe", null, "https://github.com/gchudov/cuetools.net", "Music & Audio", IsPortable: true),
        new("snappy driver installer origin", "GlennDelahoy.SnappyDriverInstallerOrigin", null, null, null, null, "https://www.glenn.delahoy.com/snappy-driver-installer-origin/", "System Monitoring", IsPortable: true),
        new("opendriverupdater", null, "OpenDriverUpdater/OpenDriverUpdater", null, "OpenDriverUpdater.exe", null, "https://github.com/OpenDriverUpdater/OpenDriverUpdater", "System Monitoring", IsPortable: true),
        new("bloodborne", null, "Supermedo/bloodborne_pc", null, "Bloodborne.exe", null, "https://github.com/Supermedo/bloodborne_pc", "Gaming", IsPortable: true)
    };

    public static string NormalizeAppName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        var s = name.Replace("®", "").Replace("™", "").Replace("©", "");
        // Remove architecture & locale tags like (64-bit), (x64 en-US), (x64), x86_64
        s = Regex.Replace(s, @"\((?:64-bit|32-bit|x64|x86|arm64)[^)]*\)", "", RegexOptions.IgnoreCase);
        // Remove trailing version numbers like "3.0.6-1", "2.9.3", "v3.36.1", "2026.10.0"
        s = Regex.Replace(s, @"\bv?\d+(?:\.\d+)+(?:[-_]\w+)?\b", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s;
    }

    public static KnownAppSignature? FindSignature(string? appName)
    {
        if (string.IsNullOrWhiteSpace(appName)) return null;
        var lower = appName.Replace("®", "").Replace("™", "").ToLowerInvariant();
        var norm = NormalizeAppName(appName).ToLowerInvariant();

        // Dynamic Python 3.x matching (e.g., "Python 3.14.2 (64-bit)" -> Python.Python.3.14)
        var pyMatch = Regex.Match(lower, @"python\s+(3\.\d+)");
        if (pyMatch.Success)
        {
            var minor = pyMatch.Groups[1].Value;
            return new KnownAppSignature(
                "python",
                $"Python.Python.{minor}",
                null,
                null,
                "python.exe",
                "--version",
                "https://www.python.org/",
                "Virtualization & AI",
                new[] { $@"C:\Program Files\Python{minor.Replace(".", "")}" });
        }

        // Dynamic Java JDK matching (e.g., "Java(TM) SE Development Kit 27.0.1" -> Oracle.JDK.27)
        var jdkMatch = Regex.Match(lower, @"java.*development kit\s+(\d+)|jdk[-\s]?(\d+)");
        if (jdkMatch.Success)
        {
            var major = !string.IsNullOrEmpty(jdkMatch.Groups[1].Value) ? jdkMatch.Groups[1].Value : jdkMatch.Groups[2].Value;
            return new KnownAppSignature(
                "java jdk",
                $"Oracle.JDK.{major}",
                null,
                null,
                "java.exe",
                "-version",
                "https://www.oracle.com/java/technologies/downloads/",
                "Virtualization & AI",
                new[] { $@"C:\Program Files\Java\jdk-{major}\bin" });
        }

        // Dynamic K-Lite Codec Pack variant matching
        if (lower.Contains("k-lite codec pack"))
        {
            var id = lower.Contains("mega") ? "CodecGuide.K-LiteCodecPack.Mega"
                : lower.Contains("full") ? "CodecGuide.K-LiteCodecPack.Full"
                : lower.Contains("basic") ? "CodecGuide.K-LiteCodecPack.Basic"
                : "CodecGuide.K-LiteCodecPack.Standard";
            return new KnownAppSignature("k-lite codec pack", id, null, null, null, null, "https://codecguide.com/", "Video & Encoding");
        }

        // Specific match before generic (e.g., FireDaemon OpenSSL before generic OpenSSL)
        foreach (var sig in Signatures)
        {
            if (lower.Contains(sig.MatchPattern, StringComparison.OrdinalIgnoreCase) ||
                norm.Contains(sig.MatchPattern, StringComparison.OrdinalIgnoreCase))
            {
                return sig;
            }
        }

        return null;
    }

    public static bool EnrichApp(AppEntry app)
    {
        var sig = FindSignature(app.Name);
        if (sig is null) return false;

        bool changed = false;

        // Clear stale/invalid winget IDs that were removed from the winget repo or upgrade Node.js to LTS
        if (app.WingetId is "OpenJS.NodeJS" or "Squidowl.Halloy" or "Insecure.Npcap" or "Sysprogs.WinCDEmu" or "TimKosse.FileZilla.Client" or "FreeFileSync.FreeFileSync")
        {
            app.WingetId = sig.WingetId;
            changed = true;
        }
        else if ((string.IsNullOrWhiteSpace(app.WingetId) || IsSyntheticWingetId(app.WingetId)) && !string.IsNullOrWhiteSpace(sig.WingetId))
        {
            app.WingetId = sig.WingetId;
            changed = true;
        }
        if (string.IsNullOrWhiteSpace(app.GithubRepo) && !string.IsNullOrWhiteSpace(sig.GithubRepo))
        {
            app.GithubRepo = sig.GithubRepo;
            changed = true;
        }
        if (string.IsNullOrWhiteSpace(app.OfficialVersionUrl) && !string.IsNullOrWhiteSpace(sig.OfficialVersionUrl))
        {
            app.OfficialVersionUrl = sig.OfficialVersionUrl;
            changed = true;
        }
        if (string.IsNullOrWhiteSpace(app.ExecutableName) && !string.IsNullOrWhiteSpace(sig.ExecutableName))
        {
            app.ExecutableName = sig.ExecutableName;
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(sig.VersionArgs) && string.IsNullOrWhiteSpace(app.VersionArguments))
        {
            app.VersionArguments = sig.VersionArgs;
            changed = true;
        }

        // Preserve user's FreeFileSync Supporter Edition (installed manually from external disk; self-updating)
        if (sig.MatchPattern.Equals("freefilesync", StringComparison.OrdinalIgnoreCase))
        {
            app.ManualInstallBadge ??= "💾 External Disk (Supporter Ed.)";
            app.ManualInstallNote ??= "Install FreeFileSync Supporter Edition manually from your external disk. Once installed, Supporter Edition updates itself automatically — do not overwrite it with the free installer.";
            app.UpdateMethod = AppUpdateMethod.ManualDownload;
        }
        if (string.IsNullOrWhiteSpace(app.HomepageUrl) && !string.IsNullOrWhiteSpace(sig.HomepageUrl))
        {
            app.HomepageUrl = sig.HomepageUrl;
            changed = true;
        }
        if (sig.IsSystemService)
        {
            app.IsSystemService = true;
            app.IsPortable = false;
            if (string.IsNullOrWhiteSpace(app.SystemInstallCommand) && !string.IsNullOrWhiteSpace(sig.SystemInstallCommand))
            {
                app.SystemInstallCommand = sig.SystemInstallCommand;
                app.SystemInstallArgs = sig.SystemInstallArgs;
            }
        }
        if (app.UpdateMethod == AppUpdateMethod.ManualDownload && !string.IsNullOrWhiteSpace(app.WingetId))
        {
            app.UpdateMethod = AppUpdateMethod.Winget;
            changed = true;
        }

        return changed;
    }

    public static bool IsSyntheticWingetId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return true;
        return id.StartsWith("ARP\\", StringComparison.OrdinalIgnoreCase) ||
               id.StartsWith("MSIX\\", StringComparison.OrdinalIgnoreCase) ||
               id.Contains('…');
    }
}
