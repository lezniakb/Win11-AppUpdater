using System.IO;
using System.Text.RegularExpressions;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

/// <summary>
/// Curated post-format ("Install Me") catalog featuring self-updating & everyday Windows 11 apps
/// (Browsers, Gaming Launchers, Media, Security, Dev IDEs, Monitoring, Utilities) that you want
/// to install quickly after a Windows format WITHOUT adding them to the Monitored Applications list.
/// </summary>
public sealed class InstallMeCatalogService
{
    public static readonly string[] Categories =
    {
        "All Categories",
        "Browsers",
        "Gaming & Launchers",
        "Media, Music & Streaming",
        "Communication & Productivity",
        "Security & Privacy",
        "Monitoring & Hardware",
        "Dev, IDEs & Utilities"
    };

    public List<InstallMeItem> GetCatalog() => new()
    {
        // ==================== BROWSERS (Self-Updating) ====================
        new() { Id = "im-firefox", Name = "Mozilla Firefox", Category = "Browsers", Tags = "browser,web,mozilla,privacy", Description = "Fast, open-source web browser with built-in automatic updates.", WingetId = "Mozilla.Firefox", RegistryMatchPattern = @"Mozilla Firefox", ExecutableName = "firefox.exe", HomepageUrl = "https://www.mozilla.org/firefox/", IsBrowserPreset = true, IsEssentialsPreset = true },
        new() { Id = "im-brave", Name = "Brave Browser", Category = "Browsers", Tags = "browser,chromium,adblock,privacy", Description = "Chromium browser with built-in ad & tracker blocker and auto-updates.", WingetId = "Brave.Brave", RegistryMatchPattern = @"^Brave$", ExecutableName = "brave.exe", HomepageUrl = "https://brave.com/", IsBrowserPreset = true },
        new() { Id = "im-librewolf", Name = "LibreWolf", Category = "Browsers", Tags = "browser,firefox,privacy,hardened,ublock", Description = "Privacy-hardened Firefox fork with zero telemetry and uBlock Origin.", WingetId = "LibreWolf.LibreWolf", RegistryMatchPattern = @"LibreWolf", ExecutableName = "librewolf.exe", HomepageUrl = "https://librewolf.net/", AutoUpdatesBuiltIn = false, IsBrowserPreset = true },
        new() { Id = "im-chrome", Name = "Google Chrome", Category = "Browsers", Tags = "browser,google,chromium,web", Description = "Google's mainstream Chromium web browser with silent background updates.", WingetId = "Google.Chrome", RegistryMatchPattern = @"Google Chrome", ExecutableName = "chrome.exe", HomepageUrl = "https://www.google.com/chrome/" },
        new() { Id = "im-zen", Name = "Zen Browser", Category = "Browsers", Tags = "browser,firefox,modern,vertical tabs", Description = "Modern, privacy-respecting Firefox-based browser with workspaces and vertical tabs.", WingetId = "Zen-Team.Zen-Browser", RegistryMatchPattern = @"Zen Browser", ExecutableName = "zen.exe", HomepageUrl = "https://zen-browser.app/" },
        new() { Id = "im-vivaldi", Name = "Vivaldi Browser", Category = "Browsers", Tags = "browser,power user,tabs,chromium", Description = "Highly customizable power-user browser with tab tiling and built-in mail.", WingetId = "Vivaldi.Vivaldi", RegistryMatchPattern = @"Vivaldi", ExecutableName = "vivaldi.exe", HomepageUrl = "https://vivaldi.com/" },
        new() { Id = "im-tor", Name = "Tor Browser", Category = "Browsers", Tags = "browser,tor,anonymity,privacy", Description = "Anonymous onion-routed browser for private browsing.", WingetId = "TorProject.TorBrowser", RegistryMatchPattern = @"Tor Browser", HomepageUrl = "https://www.torproject.org/" },

        // ==================== GAMING & LAUNCHERS ====================
        new() { Id = "im-steam", Name = "Steam", Category = "Gaming & Launchers", Tags = "gaming,valve,store,launcher,vr", Description = "Valve's PC gaming platform and library (self-updating).", WingetId = "Valve.Steam", RegistryMatchPattern = @"^Steam$", ExecutableName = "steam.exe", HomepageUrl = "https://store.steampowered.com/", IsGamingPreset = true, IsEssentialsPreset = true },
        new() { Id = "im-discord", Name = "Discord", Category = "Gaming & Launchers", Tags = "chat,voice,gaming,community", Description = "Voice, video, and community chat app for gamers (auto-updates on launch).", WingetId = "Discord.Discord", RegistryMatchPattern = @"Discord", ExecutableName = "Discord.exe", HomepageUrl = "https://discord.com/", IsGamingPreset = true, IsEssentialsPreset = true },
        new() { Id = "im-epic", Name = "Epic Games Launcher", Category = "Gaming & Launchers", Tags = "gaming,epic,unreal,launcher", Description = "Epic Games Store launcher and Unreal Engine hub (self-updating).", WingetId = "EpicGames.EpicGamesLauncher", RegistryMatchPattern = @"Epic Games Launcher", HomepageUrl = "https://store.epicgames.com/" },
        new() { Id = "im-gog", Name = "GOG GALAXY", Category = "Gaming & Launchers", Tags = "gaming,gog,drm-free,launcher", Description = "DRM-free PC games client and cross-platform library launcher.", WingetId = "GOG.Galaxy", RegistryMatchPattern = @"GOG GALAXY", HomepageUrl = "https://www.gog.com/galaxy" },
        new() { Id = "im-battlenet", Name = "Battle.net", Category = "Gaming & Launchers", Tags = "gaming,blizzard,launcher", Description = "Blizzard Entertainment desktop game launcher.", WingetId = "Blizzard.BattleNet", RegistryMatchPattern = @"Battle\.net", HomepageUrl = "https://www.blizzard.com/apps/battle.net/desktop", IsGamingPreset = true },
        new() { Id = "im-ea", Name = "EA app", Category = "Gaming & Launchers", Tags = "gaming,electronic arts,launcher", Description = "Electronic Arts PC gaming client.", WingetId = "ElectronicArts.EADesktop", RegistryMatchPattern = @"EA app", HomepageUrl = "https://www.ea.com/ea-app", IsGamingPreset = true },
        new() { Id = "im-ubisoft", Name = "Ubisoft Connect", Category = "Gaming & Launchers", Tags = "gaming,ubisoft,launcher", Description = "Ubisoft PC gaming launcher and overlay.", WingetId = "Ubisoft.Connect", RegistryMatchPattern = @"Ubisoft Connect", HomepageUrl = "https://ubisoftconnect.com/", IsGamingPreset = true },
        new() { Id = "im-rockstar", Name = "Rockstar Games Launcher", Category = "Gaming & Launchers", Tags = "gaming,rockstar,gta,rdr2,launcher", Description = "Rockstar Games desktop client for GTA & Red Dead Redemption.", WingetId = "RockstarGames.Launcher", RegistryMatchPattern = @"Rockstar Games Launcher", HomepageUrl = "https://socialclub.rockstargames.com/rockstar-games-launcher" },
        new() { Id = "im-playnite", Name = "Playnite", Category = "Gaming & Launchers", Tags = "gaming,library,unified,emulators,open-source", Description = "Open-source unified launcher combining Steam, GOG, Epic, EA & emulators.", WingetId = "Playnite.Playnite", RegistryMatchPattern = @"Playnite", ExecutableName = "Playnite.DesktopApp.exe", HomepageUrl = "https://playnite.link/", IsGamingPreset = true },
        new() { Id = "im-heroic", Name = "Heroic Games Launcher", Category = "Gaming & Launchers", Tags = "gaming,epic,gog,amazon,open-source", Description = "Lightweight open-source launcher for Epic, GOG, and Amazon Games.", WingetId = "HeroicGamesLauncher.HeroicGamesLauncher", RegistryMatchPattern = @"Heroic", HomepageUrl = "https://heroicgameslauncher.com/" },
        new() { Id = "im-moonlight", Name = "Moonlight", Category = "Gaming & Launchers", Tags = "gaming,streaming,remote play,sunshine", Description = "Low-latency open-source PC game streaming client.", WingetId = "MoonlightGameStreamingProject.Moonlight", RegistryMatchPattern = @"Moonlight", HomepageUrl = "https://moonlight-stream.org/" },
        new() { Id = "im-sunshine", Name = "Sunshine", Category = "Gaming & Launchers", Tags = "gaming,streaming,host,nvenc,hdr", Description = "Self-hosted low-latency game streaming host for Moonlight.", WingetId = "LizardByte.Sunshine", RegistryMatchPattern = @"Sunshine", HomepageUrl = "https://app.lizardbyte.dev/Sunshine/" },
        new() { Id = "im-dlss", Name = "DLSS Swapper", Category = "Gaming & Launchers", Tags = "gaming,dlss,fsr,xess,nvidia", Description = "Easily download and update NVIDIA DLSS, FSR & XeSS DLLs per game.", WingetId = "beeradmoore.dlss-swapper", RegistryMatchPattern = @"DLSS Swapper", HomepageUrl = "https://github.com/beeradmoore/dlss-swapper", IsGamingPreset = true },
        new() { Id = "im-directx", Name = "DirectX End-User Runtime (DirectX 9/10/11 Legacy DLLs)", Category = "Gaming & Launchers", Tags = "gaming,directx,dx9,d3dx9,xinput,xaudio,essential", Description = "Legacy DirectX June 2010 runtime DLLs (d3dx9_43.dll, XAudio2, XInput) required by hundreds of PC games.", WingetId = "Microsoft.DirectX", DetectFilePath = @"C:\Windows\System32\d3dx9_43.dll", HomepageUrl = "https://www.microsoft.com/en-us/download/details.aspx?id=35", AutoUpdatesBuiltIn = false, IsGamingPreset = true, IsEssentialsPreset = true },
        new() { Id = "im-physx", Name = "NVIDIA PhysX System Software", Category = "Gaming & Launchers", Tags = "gaming,physx,nvidia,physics", Description = "Hardware-accelerated physics runtime required by many PC games.", WingetId = "Nvidia.PhysX", RegistryMatchPattern = @"NVIDIA PhysX System Software", HomepageUrl = "https://www.nvidia.com/en-us/drivers/physx/physx-9-19-0218-driver/", AutoUpdatesBuiltIn = false, IsGamingPreset = true },
        new() { Id = "im-rtss", Name = "RivaTuner Statistics Server (RTSS)", Category = "Gaming & Launchers", Tags = "gaming,fps,frametime,osd,overlay", Description = "Precision frame rate limiter and hardware telemetry overlay.", WingetId = "Guru3D.RTSS", RegistryMatchPattern = @"RivaTuner Statistics Server", HomepageUrl = "https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/" },

        // ==================== MEDIA, MUSIC & STREAMING ====================
        new() { Id = "im-spotify", Name = "Spotify", Category = "Media, Music & Streaming", Tags = "music,streaming,audio,podcasts", Description = "Music and podcast streaming desktop app (self-updating).", WingetId = "Spotify.Spotify", RegistryMatchPattern = @"Spotify", HomepageUrl = "https://www.spotify.com/" },
        new() { Id = "im-vlc", Name = "VLC Media Player", Category = "Media, Music & Streaming", Tags = "video,player,audio,codecs,open-source", Description = "Universal open-source media player for virtually any video/audio format.", WingetId = "VideoLAN.VLC", RegistryMatchPattern = @"VLC media player", ExecutableName = "vlc.exe", HomepageUrl = "https://www.videolan.org/vlc/", IsEssentialsPreset = true },
        new() { Id = "im-mpv", Name = "mpv Media Player", Category = "Media, Music & Streaming", Tags = "video,player,hdr,shaders,minimal", Description = "Minimalist, GPU-accelerated high-quality video player.", WingetId = "shinchiro.mpv", HomepageUrl = "https://mpv.io/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-obs", Name = "OBS Studio", Category = "Media, Music & Streaming", Tags = "recording,streaming,nvenc,video", Description = "Open-source video recording and live streaming studio.", WingetId = "OBSProject.OBSStudio", RegistryMatchPattern = @"OBS Studio", ExecutableName = "obs64.exe", HomepageUrl = "https://obsproject.com/", IsEssentialsPreset = true },
        new() { Id = "im-audacity", Name = "Audacity", Category = "Media, Music & Streaming", Tags = "audio,editor,recorder,flac,wav", Description = "Open-source multi-track audio recorder and editor.", WingetId = "Audacity.Audacity", RegistryMatchPattern = @"Audacity", ExecutableName = "Audacity.exe", HomepageUrl = "https://www.audacityteam.org/" },
        new() { Id = "im-musicbee", Name = "MusicBee", Category = "Media, Music & Streaming", Tags = "music,library,flac,player", Description = "Rich desktop music library manager and high-fidelity audio player.", WingetId = "MusicBee.MusicBee", RegistryMatchPattern = @"MusicBee", HomepageUrl = "https://getmusicbee.com/" },
        new() { Id = "im-foobar", Name = "foobar2000", Category = "Media, Music & Streaming", Tags = "music,audiophile,flac,wasapi", Description = "Lightweight modular audiophile music player.", WingetId = "PeterPawlowski.foobar2000", RegistryMatchPattern = @"foobar2000", HomepageUrl = "https://www.foobar2000.org/" },
        new() { Id = "im-handbrake", Name = "HandBrake", Category = "Media, Music & Streaming", Tags = "video,transcoder,av1,x265,nvenc", Description = "Open-source batch video transcoder with NVENC/AV1/x265 presets.", WingetId = "HandBrake.HandBrake", RegistryMatchPattern = @"HandBrake", HomepageUrl = "https://handbrake.fr/" },
        new() { Id = "im-shutter", Name = "Shutter Encoder", Category = "Media, Music & Streaming", Tags = "video,ffmpeg,gui,prores,av1", Description = "Pro FFmpeg-powered GUI converter for video/audio editors.", WingetId = "PaulPacifico.ShutterEncoder", RegistryMatchPattern = @"Shutter Encoder", HomepageUrl = "https://www.shutterencoder.com/" },
        new() { Id = "im-mkvtoolnix", Name = "MKVToolNix", Category = "Media, Music & Streaming", Tags = "video,mkv,muxer,subtitles", Description = "Inspect, remux, split, and edit Matroska (MKV) video files.", WingetId = "MoritzBunkus.MKVToolNix", RegistryMatchPattern = @"MKVToolNix", HomepageUrl = "https://mkvtoolnix.download/" },
        new() { Id = "im-mediainfo", Name = "MediaInfo", Category = "Media, Music & Streaming", Tags = "video,codecs,hdr,bitrate,metadata", Description = "Technical codec, HDR, and bitrate inspector for media files.", WingetId = "MediaArea.MediaInfo.GUI", RegistryMatchPattern = @"MediaInfo", HomepageUrl = "https://mediaarea.net/MediaInfo" },
        new() { Id = "im-mp3tag", Name = "Mp3tag", Category = "Media, Music & Streaming", Tags = "music,tags,metadata,flac,mp3", Description = "Batch audio metadata and album-art tag editor.", WingetId = "FlorianHeidenreich.Mp3tag", RegistryMatchPattern = @"Mp3tag", HomepageUrl = "https://www.mp3tag.de/en/" },
        new() { Id = "im-irfanview", Name = "IrfanView", Category = "Media, Music & Streaming", Tags = "images,viewer,fast,converter", Description = "Ultra-fast compact image viewer and batch converter.", WingetId = "IrfanSkiljan.IrfanView", RegistryMatchPattern = @"IrfanView", HomepageUrl = "https://www.irfanview.com/" },
        new() { Id = "im-jdownloader", Name = "JDownloader 2", Category = "Media, Music & Streaming", Tags = "downloader,links,media,self-updating", Description = "Open-source download manager with built-in self-updater.", WingetId = "AppWork.JDownloader", RegistryMatchPattern = @"JDownloader 2", HomepageUrl = "https://jdownloader.org/" },

        // ==================== COMMUNICATION & PRODUCTIVITY ====================
        new() { Id = "im-thunderbird", Name = "Mozilla Thunderbird", Category = "Communication & Productivity", Tags = "email,calendar,rss,mozilla", Description = "Open-source email, calendar, and RSS client with auto-updates.", WingetId = "Mozilla.Thunderbird", RegistryMatchPattern = @"Mozilla Thunderbird", ExecutableName = "thunderbird.exe", HomepageUrl = "https://www.thunderbird.net/" },
        new() { Id = "im-obsidian", Name = "Obsidian", Category = "Communication & Productivity", Tags = "notes,markdown,knowledge,vault", Description = "Local-first Markdown note-taking & knowledge base (self-updating).", WingetId = "Obsidian.Obsidian", RegistryMatchPattern = @"Obsidian", ExecutableName = "Obsidian.exe", HomepageUrl = "https://obsidian.md/" },
        new() { Id = "im-notion", Name = "Notion", Category = "Communication & Productivity", Tags = "notes,workspace,docs,productivity", Description = "Connected workspace for docs, notes, and tasks (self-updating).", WingetId = "Notion.Notion", RegistryMatchPattern = @"Notion", ExecutableName = "Notion.exe", HomepageUrl = "https://www.notion.so/" },
        new() { Id = "im-telegram", Name = "Telegram Desktop", Category = "Communication & Productivity", Tags = "chat,messaging,sync", Description = "Fast cloud-synced messaging app (self-updating).", WingetId = "Telegram.TelegramDesktop", RegistryMatchPattern = @"Telegram Desktop", HomepageUrl = "https://desktop.telegram.org/" },
        new() { Id = "im-signal", Name = "Signal Desktop", Category = "Communication & Productivity", Tags = "chat,encrypted,privacy,messaging", Description = "End-to-end encrypted private messenger (self-updating).", WingetId = "OpenWhisperSystems.Signal", RegistryMatchPattern = @"Signal", HomepageUrl = "https://signal.org/" },
        new() { Id = "im-localsend", Name = "LocalSend", Category = "Communication & Productivity", Tags = "files,share,lan,airdrop,offline", Description = "Open-source offline AirDrop alternative for instant LAN file transfers.", WingetId = "LocalSend.LocalSend", RegistryMatchPattern = @"LocalSend", HomepageUrl = "https://localsend.org/" },
        new() { Id = "im-powertoys", Name = "Microsoft PowerToys", Category = "Communication & Productivity", Tags = "windows 11,fancyzones,utilities,microsoft", Description = "Microsoft power-user suite: FancyZones, Color Picker, Text Extractor, Quick Accent (auto-updates).", WingetId = "Microsoft.PowerToys", RegistryMatchPattern = @"PowerToys", HomepageUrl = "https://learn.microsoft.com/windows/powertoys/", IsEssentialsPreset = true },
        new() { Id = "im-everything", Name = "Everything Search", Category = "Communication & Productivity", Tags = "search,files,instant,ntfs", Description = "Instantaneous filename search across all NTFS drives.", WingetId = "voidtools.Everything", RegistryMatchPattern = @"Everything", HomepageUrl = "https://www.voidtools.com/", IsEssentialsPreset = true },
        new() { Id = "im-sharex", Name = "ShareX", Category = "Communication & Productivity", Tags = "screenshot,screen capture,ocr,gif", Description = "Open-source power-user screenshot, GIF capture, OCR & annotation tool.", WingetId = "ShareX.ShareX", RegistryMatchPattern = @"ShareX", HomepageUrl = "https://getsharex.com/" },
        new() { Id = "im-sumatrapdf", Name = "SumatraPDF", Category = "Communication & Productivity", Tags = "pdf,epub,reader,lightweight", Description = "Blazing-fast, tiny open-source PDF, EPUB, and comic reader.", WingetId = "SumatraPDF.SumatraPDF", RegistryMatchPattern = @"SumatraPDF", HomepageUrl = "https://www.sumatrapdfreader.org/" },
        new() { Id = "im-libreoffice", Name = "LibreOffice", Category = "Communication & Productivity", Tags = "office,word,excel,calc,writer,open-source", Description = "Full open-source office productivity suite.", WingetId = "TheDocumentFoundation.LibreOffice", RegistryMatchPattern = @"LibreOffice", HomepageUrl = "https://www.libreoffice.org/" },

        // ==================== SECURITY & PRIVACY ====================
        new() { Id = "im-bitwarden", Name = "Bitwarden Desktop", Category = "Security & Privacy", Tags = "passwords,vault,security,open-source", Description = "Open-source zero-knowledge password manager (self-updating).", WingetId = "Bitwarden.Bitwarden", RegistryMatchPattern = @"Bitwarden", HomepageUrl = "https://bitwarden.com/" },
        new() { Id = "im-keepassxc", Name = "KeePassXC", Category = "Security & Privacy", Tags = "passwords,offline,vault,encryption", Description = "Offline open-source password manager with TOTP & hardware key support.", WingetId = "KeePassXCTeam.KeePassXC", RegistryMatchPattern = @"KeePassXC", HomepageUrl = "https://keepassxc.org/" },
        new() { Id = "im-protonvpn", Name = "Proton VPN", Category = "Security & Privacy", Tags = "vpn,privacy,encrypted,network", Description = "Privacy-focused open-source VPN client (self-updating).", WingetId = "Proton.ProtonVPN", RegistryMatchPattern = @"Proton VPN", HomepageUrl = "https://protonvpn.com/" },
        new() { Id = "im-mullvad", Name = "Mullvad VPN", Category = "Security & Privacy", Tags = "vpn,privacy,wireguard,anonymous", Description = "Anonymous accountless WireGuard VPN client.", WingetId = "MullvadVPN.MullvadVPN", RegistryMatchPattern = @"Mullvad VPN", HomepageUrl = "https://mullvad.net/" },
        new() { Id = "im-veracrypt", Name = "VeraCrypt", Category = "Security & Privacy", Tags = "encryption,disk,volume,aes", Description = "Open-source disk and encrypted container software.", WingetId = "IDRIX.VeraCrypt", RegistryMatchPattern = @"VeraCrypt", HomepageUrl = "https://veracrypt.fr/" },
        new() { Id = "im-wireshark", Name = "Wireshark", Category = "Security & Privacy", Tags = "packets,network,sniffer,security", Description = "Industry-standard network protocol analyzer.", WingetId = "WiresharkFoundation.Wireshark", RegistryMatchPattern = @"Wireshark", HomepageUrl = "https://www.wireshark.org/" },
        new() { Id = "im-portmaster", Name = "Safing Portmaster", Category = "Security & Privacy", Tags = "firewall,privacy,dns,network", Description = "Open-source application firewall, DNS encryption & connection monitor (self-updating).", WingetId = "Safing.Portmaster", RegistryMatchPattern = @"Portmaster", HomepageUrl = "https://safing.io/" },
        new() { Id = "im-malwarebytes", Name = "Malwarebytes", Category = "Security & Privacy", Tags = "antivirus,malware,scanner,security", Description = "On-demand malware scanner and cleanup utility (self-updating).", WingetId = "Malwarebytes.Malwarebytes", RegistryMatchPattern = @"Malwarebytes", HomepageUrl = "https://www.malwarebytes.com/" },

        // ==================== MONITORING & HARDWARE ====================
        new() { Id = "im-nvidia-app", Name = "NVIDIA App", Category = "Monitoring & Hardware", Tags = "nvidia,gpu,drivers,shadowplay,overlay", Description = "Official NVIDIA driver manager, ShadowPlay recorder & GPU control app (self-updating).", WingetId = "Nvidia.NvidiaApp", RegistryMatchPattern = @"NVIDIA App", HomepageUrl = "https://www.nvidia.com/en-us/software/nvidia-app/" },
        new() { Id = "im-hwinfo64", Name = "HWiNFO64", Category = "Monitoring & Hardware", Tags = "sensors,hardware,temps,cpu,gpu", Description = "Comprehensive real-time hardware analysis and sensor telemetry.", WingetId = "REALiX.HWiNFO", RegistryMatchPattern = @"HWiNFO", HomepageUrl = "https://www.hwinfo.com/", IsEssentialsPreset = true },
        new() { Id = "im-cpuz", Name = "CPU-Z", Category = "Monitoring & Hardware", Tags = "cpu,ram,motherboard,clocks", Description = "Detailed CPU, RAM timings, and motherboard identification utility.", WingetId = "CPUID.CPU-Z", RegistryMatchPattern = @"CPUID CPU-Z", HomepageUrl = "https://www.cpuid.com/softwares/cpu-z.html" },
        new() { Id = "im-gpuz", Name = "TechPowerUp GPU-Z", Category = "Monitoring & Hardware", Tags = "gpu,vram,pcie,sensors", Description = "Lightweight GPU diagnostics, VRAM, PCIe link & thermal monitor.", WingetId = "TechPowerUp.GPU-Z", RegistryMatchPattern = @"GPU-Z", HomepageUrl = "https://www.techpowerup.com/gpuz/" },
        new() { Id = "im-afterburner", Name = "MSI Afterburner", Category = "Monitoring & Hardware", Tags = "gpu,undervolt,overclock,fan,osd", Description = "GPU voltage/frequency curve tuning, fan control & in-game OSD.", WingetId = "Guru3D.Afterburner", RegistryMatchPattern = @"MSI Afterburner", HomepageUrl = "https://www.msi.com/Landing/afterburner/" },
        new() { Id = "im-crystaldiskinfo", Name = "CrystalDiskInfo", Category = "Monitoring & Hardware", Tags = "ssd,nvme,hdd,smart,health", Description = "NVMe/SSD/HDD S.M.A.R.T. health and temperature monitor.", WingetId = "CrystalDewWorld.CrystalDiskInfo", RegistryMatchPattern = @"CrystalDiskInfo", HomepageUrl = "https://crystalmark.info/", IsEssentialsPreset = true },
        new() { Id = "im-fancontrol", Name = "FanControl", Category = "Monitoring & Hardware", Tags = "fans,cooling,pwm,curves", Description = "Customizable open-source CPU/GPU/case fan curve controller (self-updating).", WingetId = "Rem0o.FanControl", RegistryMatchPattern = @"FanControl", HomepageUrl = "https://getfancontrol.com/" },
        new() { Id = "im-wiztree", Name = "WizTree", Category = "Monitoring & Hardware", Tags = "disk,space,storage,ntfs", Description = "Blazing-fast disk space analyzer using the NTFS MFT.", WingetId = "AntibodySoftware.WizTree", RegistryMatchPattern = @"WizTree", HomepageUrl = "https://diskanalyzer.com/" },
        new() { Id = "im-openrgb", Name = "OpenRGB", Category = "Monitoring & Hardware", Tags = "rgb,lighting,hardware,open-source", Description = "Lightweight open-source unified RGB controller.", WingetId = "CalcProgrammer1.OpenRGB", RegistryMatchPattern = @"OpenRGB", HomepageUrl = "https://openrgb.org/" },

        // ==================== DEV, IDES & UTILITIES ====================
        new() { Id = "im-vscode", Name = "Visual Studio Code", Category = "Dev, IDEs & Utilities", Tags = "editor,ide,code,microsoft,self-updating", Description = "Popular extensible code editor with built-in automatic updates.", WingetId = "Microsoft.VisualStudioCode", RegistryMatchPattern = @"Visual Studio Code", ExecutableName = "Code.exe", HomepageUrl = "https://code.visualstudio.com/" },
        new() { Id = "im-pycharm", Name = "JetBrains PyCharm Community", Category = "Dev, IDEs & Utilities", Tags = "ide,python,jetbrains,dev", Description = "Dedicated Python IDE with built-in updates.", WingetId = "JetBrains.PyCharm.Community", RegistryMatchPattern = @"PyCharm", HomepageUrl = "https://www.jetbrains.com/pycharm/" },
        new() { Id = "im-intellij", Name = "JetBrains IntelliJ IDEA Community", Category = "Dev, IDEs & Utilities", Tags = "ide,java,kotlin,jetbrains,dev", Description = "Feature-rich Java & Kotlin IDE with built-in updates.", WingetId = "JetBrains.IntelliJIDEA.Community", RegistryMatchPattern = @"IntelliJ IDEA", HomepageUrl = "https://www.jetbrains.com/idea/" },
        new() { Id = "im-terminal", Name = "Windows Terminal", Category = "Dev, IDEs & Utilities", Tags = "terminal,powershell,wsl,cli,microsoft", Description = "Modern tabbed terminal for PowerShell, CMD, and WSL (auto-updates via Store).", WingetId = "Microsoft.WindowsTerminal", RegistryMatchPattern = @"Windows Terminal", HomepageUrl = "https://github.com/microsoft/terminal" },
        new() { Id = "im-7zip", Name = "7-Zip", Category = "Dev, IDEs & Utilities", Tags = "archive,zip,7z,rar,extract", Description = "Fast, lightweight file archiver with high compression ratios.", WingetId = "7zip.7zip", RegistryMatchPattern = @"7-Zip", ExecutableName = "7zFM.exe", HomepageUrl = "https://www.7-zip.org/", IsEssentialsPreset = true },
        new() { Id = "im-nanazip", Name = "NanaZip", Category = "Dev, IDEs & Utilities", Tags = "archive,7zip,windows 11,context menu", Description = "Modern 7-Zip fork with native Windows 11 right-click menu & dark mode.", WingetId = "M2Team.NanaZip", RegistryMatchPattern = @"NanaZip", HomepageUrl = "https://github.com/M2Team/NanaZip" },
        new() { Id = "im-notepadpp", Name = "Notepad++", Category = "Dev, IDEs & Utilities", Tags = "editor,text,code,fast", Description = "Fast lightweight source code and text editor.", WingetId = "Notepad++.Notepad++", RegistryMatchPattern = @"Notepad\+\+", ExecutableName = "notepad++.exe", HomepageUrl = "https://notepad-plus-plus.org/", IsEssentialsPreset = true },
        new() { Id = "im-git", Name = "Git for Windows", Category = "Dev, IDEs & Utilities", Tags = "git,vcs,dev,cli", Description = "Distributed version control system + Git Bash.", WingetId = "Git.Git", RegistryMatchPattern = @"^Git$", ExecutableName = "git.exe", HomepageUrl = "https://git-scm.com/", IsEssentialsPreset = true },
        new() { Id = "im-bcu", Name = "Bulk Crap Uninstaller (BCUninstaller)", Category = "Dev, IDEs & Utilities", Tags = "uninstaller,cleaner,registry,open-source", Description = "Deep open-source bulk uninstaller and leftover cleaner.", WingetId = "Klocman.BulkCrapUninstaller", RegistryMatchPattern = @"Bulk Crap Uninstaller", HomepageUrl = "https://www.bcuninstaller.com/" },
        new() { Id = "im-rufus", Name = "Rufus", Category = "Dev, IDEs & Utilities", Tags = "usb,iso,bootable,windows 11,format", Description = "Essential bootable Windows 11 / Linux USB drive creator.", WingetId = "Rufus.Rufus", RegistryMatchPattern = @"Rufus", HomepageUrl = "https://rufus.ie/" }
    };

    public void DetectInstalledItems(
        IEnumerable<InstallMeItem> items,
        List<RegistryAppRecord> registryApps,
        Dictionary<string, WingetPackageInfo> wingetInstalledMap)
    {
        foreach (var item in items)
        {
            bool found = false;
            string version = "Not installed";

            if (!string.IsNullOrWhiteSpace(item.WingetId) && wingetInstalledMap.TryGetValue(item.WingetId, out var wPkg))
            {
                found = true;
                version = string.IsNullOrWhiteSpace(wPkg.Version) ? "Installed" : AppDiscoveryService.CleanVersionString(wPkg.Version);
            }

            if (!found && !string.IsNullOrWhiteSpace(item.RegistryMatchPattern))
            {
                var reg = registryApps.FirstOrDefault(r => Regex.IsMatch(r.DisplayName, item.RegistryMatchPattern, RegexOptions.IgnoreCase));
                if (reg is not null)
                {
                    found = true;
                    version = string.IsNullOrWhiteSpace(reg.DisplayVersion) ? "Installed" : AppDiscoveryService.CleanVersionString(reg.DisplayVersion);
                }
            }

            if (!found && !string.IsNullOrWhiteSpace(item.DetectFilePath) && File.Exists(item.DetectFilePath))
            {
                found = true;
                version = "Installed (System DLL)";
            }

            if (!found && !string.IsNullOrWhiteSpace(item.ExecutableName))
            {
                var inPath = ProcessRunner.FindExecutableInPath(item.ExecutableName);
                if (!string.IsNullOrWhiteSpace(inPath))
                {
                    found = true;
                    version = "Installed (PATH)";
                }
            }

            item.IsInstalled = found;
            item.DetectedVersion = found ? version : "Not installed";
            item.StatusMessage = found ? "Already installed" : "Ready to install";
            if (found) item.IsSelected = false;
        }
    }
}
