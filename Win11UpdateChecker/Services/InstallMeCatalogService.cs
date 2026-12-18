using System.IO;
using System.Text.RegularExpressions;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

/// <summary>
/// Curated, user-customizable post-format ("Install Me") catalog featuring all detected PC apps,
/// self-updating everyday apps, portable C:\Tools apps, and Windows system services/runtimes.
/// Items can be permanently deleted so the user can tailor this list specifically for themselves.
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
        "System Services & Runtimes",
        "Portable Tools (C:\\Tools)",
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
        new() { Id = "im-rockstar", Name = "Rockstar Games Launcher", Category = "Gaming & Launchers", Tags = "gaming,rockstar,gta,rdr2,launcher", Description = "Rockstar Games desktop client for GTA & Red Dead Redemption.", WingetId = "RockstarGames.Launcher", RegistryMatchPattern = @"Rockstar Games Launcher", HomepageUrl = "https://socialclub.rockstargames.com/rockstar-games-launcher", IsGamingPreset = true },
        new() { Id = "im-psremoteplay", Name = "PS Remote Play", Category = "Gaming & Launchers", Tags = "gaming,playstation,ps5,streaming", Description = "Official PlayStation Remote Play desktop client.", WingetId = "PlayStation.PSRemotePlay", RegistryMatchPattern = @"PS Remote Play", HomepageUrl = "https://remoteplay.dl.playstation.net/remoteplay/" },
        new() { Id = "im-playnite", Name = "Playnite", Category = "Gaming & Launchers", Tags = "gaming,library,unified,emulators,open-source", Description = "Open-source unified launcher combining Steam, GOG, Epic, EA & emulators.", WingetId = "Playnite.Playnite", RegistryMatchPattern = @"Playnite", ExecutableName = "Playnite.DesktopApp.exe", HomepageUrl = "https://playnite.link/", IsGamingPreset = true },
        new() { Id = "im-heroic", Name = "Heroic Games Launcher", Category = "Gaming & Launchers", Tags = "gaming,epic,gog,amazon,open-source", Description = "Lightweight open-source launcher for Epic, GOG, and Amazon Games.", WingetId = "HeroicGamesLauncher.HeroicGamesLauncher", RegistryMatchPattern = @"Heroic", HomepageUrl = "https://heroicgameslauncher.com/" },
        new() { Id = "im-moonlight", Name = "Moonlight", Category = "Gaming & Launchers", Tags = "gaming,streaming,remote play,sunshine", Description = "Low-latency open-source PC game streaming client.", WingetId = "MoonlightGameStreamingProject.Moonlight", RegistryMatchPattern = @"Moonlight", HomepageUrl = "https://moonlight-stream.org/" },
        new() { Id = "im-sunshine", Name = "Sunshine", Category = "Gaming & Launchers", Tags = "gaming,streaming,host,nvenc,hdr", Description = "Self-hosted low-latency game streaming host for Moonlight.", WingetId = "LizardByte.Sunshine", RegistryMatchPattern = @"Sunshine", HomepageUrl = "https://app.lizardbyte.dev/Sunshine/" },
        new() { Id = "im-dlss", Name = "DLSS Swapper", Category = "Gaming & Launchers", Tags = "gaming,dlss,fsr,xess,nvidia", Description = "Easily download and update NVIDIA DLSS, FSR & XeSS DLLs per game.", WingetId = "beeradmoore.dlss-swapper", RegistryMatchPattern = @"DLSS Swapper", HomepageUrl = "https://github.com/beeradmoore/dlss-swapper", IsGamingPreset = true },
        new() { Id = "im-directx", Name = "DirectX End-User Runtime (DirectX 9/10/11 Legacy DLLs)", Category = "Gaming & Launchers", Tags = "gaming,directx,dx9,d3dx9,xinput,xaudio,essential", Description = "Legacy DirectX June 2010 runtime DLLs (d3dx9_43.dll, XAudio2, XInput) required by hundreds of PC games.", WingetId = "Microsoft.DirectX", DetectFilePath = @"C:\Windows\System32\d3dx9_43.dll", HomepageUrl = "https://www.microsoft.com/en-us/download/details.aspx?id=35", IsSystemService = true, AutoUpdatesBuiltIn = false, IsGamingPreset = true, IsEssentialsPreset = true },
        new() { Id = "im-physx", Name = "NVIDIA PhysX System Software", Category = "Gaming & Launchers", Tags = "gaming,physx,nvidia,physics", Description = "Hardware-accelerated physics runtime required by many PC games.", WingetId = "Nvidia.PhysX", RegistryMatchPattern = @"NVIDIA PhysX System Software", HomepageUrl = "https://www.nvidia.com/en-us/drivers/physx/physx-9-19-0218-driver/", IsSystemService = true, AutoUpdatesBuiltIn = false, IsGamingPreset = true },
        new() { Id = "im-rtss", Name = "RivaTuner Statistics Server (RTSS)", Category = "Gaming & Launchers", Tags = "gaming,fps,frametime,osd,overlay", Description = "Precision frame rate limiter and hardware telemetry overlay.", WingetId = "Guru3D.RTSS", RegistryMatchPattern = @"RivaTuner Statistics Server", HomepageUrl = "https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/" },
        new() { Id = "im-bloodborne-pc", Name = "Bloodborne PC (Supermedo)", Category = "Gaming & Launchers", Tags = "gaming,bloodborne,ps4,shadps4,vulkan,dlss,fsr,portable", Description = "Unofficial native Windows port & launcher for Bloodborne with DLSS/FSR, unlocked FPS & mod support (requires your own game dump; deploys to C:\\Tools\\BloodbornePC).", GithubRepo = "Supermedo/bloodborne_pc", GithubAssetPattern = ".zip", ExecutableName = "Bloodborne.exe", RegistryMatchPattern = @"Bloodborne", DefaultFolderName = "BloodbornePC", IsPortable = true, AutoUpdatesBuiltIn = false, HomepageUrl = "https://github.com/Supermedo/bloodborne_pc" },
        new() { Id = "im-vodka", Name = "VODKA (Xbox Series Compatibility Layer)", Category = "Gaming & Launchers", Tags = "gaming,xbox,d3d12,gdk,compatibility,launcher,dlss,fsr,portable", Description = "High-performance Windows x64 D3D12 Xbox Series (GDK) compatibility layer and desktop launcher (requires your own game files; deploys to C:\\Tools\\VODKA).", GithubRepo = "skuza-oss/vodka", GithubAssetPattern = ".zip", ExecutableName = "vodka-launcher.exe", RegistryMatchPattern = @"VODKA", DefaultFolderName = "VODKA", IsPortable = true, AutoUpdatesBuiltIn = false, HomepageUrl = "https://github.com/skuza-oss/vodka" },

        // ==================== MEDIA, MUSIC & STREAMING ====================
        new() { Id = "im-spotify", Name = "Spotify", Category = "Media, Music & Streaming", Tags = "music,streaming,audio,podcasts", Description = "Music and podcast streaming desktop app (self-updating).", WingetId = "Spotify.Spotify", RegistryMatchPattern = @"Spotify", HomepageUrl = "https://www.spotify.com/" },
        new() { Id = "im-vlc", Name = "VLC Media Player", Category = "Media, Music & Streaming", Tags = "video,player,audio,codecs,open-source", Description = "Universal open-source media player for virtually any video/audio format.", WingetId = "VideoLAN.VLC", RegistryMatchPattern = @"VLC media player", ExecutableName = "vlc.exe", HomepageUrl = "https://www.videolan.org/vlc/", IsEssentialsPreset = true },
        new() { Id = "im-mpv", Name = "mpv Media Player", Category = "Media, Music & Streaming", Tags = "video,player,hdr,shaders,minimal", Description = "Minimalist, GPU-accelerated high-quality video player.", WingetId = "shinchiro.mpv", HomepageUrl = "https://mpv.io/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-obs", Name = "OBS Studio", Category = "Media, Music & Streaming", Tags = "recording,streaming,nvenc,video", Description = "Open-source video recording and live streaming studio.", WingetId = "OBSProject.OBSStudio", RegistryMatchPattern = @"OBS Studio", ExecutableName = "obs64.exe", HomepageUrl = "https://obsproject.com/", IsEssentialsPreset = true },
        new() { Id = "im-audacity", Name = "Audacity", Category = "Media, Music & Streaming", Tags = "audio,editor,recorder,flac,wav", Description = "Open-source multi-track audio recorder and editor.", WingetId = "Audacity.Audacity", RegistryMatchPattern = @"Audacity", ExecutableName = "Audacity.exe", HomepageUrl = "https://www.audacityteam.org/" },
        new() { Id = "im-musicbee", Name = "MusicBee", Category = "Media, Music & Streaming", Tags = "music,library,flac,player", Description = "Rich desktop music library manager and high-fidelity audio player (official download).", RegistryMatchPattern = @"MusicBee", HomepageUrl = "https://getmusicbee.com/downloads/" },
        new() { Id = "im-foobar", Name = "foobar2000", Category = "Media, Music & Streaming", Tags = "music,audiophile,flac,wasapi", Description = "Lightweight modular audiophile music player.", WingetId = "PeterPawlowski.foobar2000", RegistryMatchPattern = @"foobar2000", HomepageUrl = "https://www.foobar2000.org/" },
        new() { Id = "im-handbrake", Name = "HandBrake", Category = "Media, Music & Streaming", Tags = "video,transcoder,av1,x265,nvenc", Description = "Open-source batch video transcoder with NVENC/AV1/x265 presets.", WingetId = "HandBrake.HandBrake", RegistryMatchPattern = @"HandBrake", HomepageUrl = "https://handbrake.fr/" },
        new() { Id = "im-shutter", Name = "Shutter Encoder", Category = "Media, Music & Streaming", Tags = "video,ffmpeg,gui,prores,av1", Description = "Pro FFmpeg-powered GUI converter for video/audio editors.", WingetId = "PaulPacifico.ShutterEncoder", RegistryMatchPattern = @"Shutter Encoder", HomepageUrl = "https://www.shutterencoder.com/" },
        new() { Id = "im-klite", Name = "K-Lite Codec Pack Standard", Category = "Media, Music & Streaming", Tags = "video,codecs,directshow,mpc-hc,hevc", Description = "DirectShow video/audio codecs and MPC-HC media player.", WingetId = "CodecGuide.K-LiteCodecPack.Standard", RegistryMatchPattern = @"K-Lite Codec Pack", HomepageUrl = "https://codecguide.com/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-mkvtoolnix", Name = "MKVToolNix", Category = "Media, Music & Streaming", Tags = "video,mkv,muxer,subtitles", Description = "Inspect, remux, split, and edit Matroska (MKV) video files.", WingetId = "MoritzBunkus.MKVToolNix", ExecutableName = "mkvtoolnix-gui.exe", RegistryMatchPattern = @"MKVToolNix", HomepageUrl = "https://mkvtoolnix.download/", IsEssentialsPreset = true },
        new() { Id = "im-mediainfo", Name = "MediaInfo", Category = "Media, Music & Streaming", Tags = "video,codecs,hdr,bitrate,metadata", Description = "Technical codec, HDR, and bitrate inspector for media files.", WingetId = "MediaArea.MediaInfo.GUI", ExecutableName = "MediaInfo.exe", RegistryMatchPattern = @"MediaInfo", HomepageUrl = "https://mediaarea.net/MediaInfo", IsEssentialsPreset = true },
        new() { Id = "im-mp3tag", Name = "Mp3tag", Category = "Media, Music & Streaming", Tags = "music,tags,metadata,flac,mp3", Description = "Batch audio metadata and album-art tag editor.", WingetId = "FlorianHeidenreich.Mp3tag", RegistryMatchPattern = @"Mp3tag", HomepageUrl = "https://www.mp3tag.de/en/" },
        new() { Id = "im-irfanview", Name = "IrfanView 64-bit (with PlugIns)", Category = "Media, Music & Streaming", Tags = "images,viewer,fast,converter,plugins,64-bit", Description = "Ultra-fast 64-bit image viewer and converter — automatically installs IrfanView 64-bit + full 64-bit PlugIns pack.", WingetId = "IrfanSkiljan.IrfanView", ExecutableName = "i_view64.exe", RegistryMatchPattern = @"IrfanView", DefaultFolderName = "IrfanView", HomepageUrl = "https://www.irfanview.com/", IsEssentialsPreset = true },
        new() { Id = "im-gimp", Name = "GIMP", Category = "Media, Music & Streaming", Tags = "images,editor,graphics,open-source", Description = "GNU Image Manipulation Program.", WingetId = "GIMP.GIMP.3", RegistryMatchPattern = @"GIMP", HomepageUrl = "https://www.gimp.org/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-jdownloader", Name = "JDownloader 2", Category = "Media, Music & Streaming", Tags = "downloader,links,media,self-updating", Description = "Open-source download manager with built-in self-updater.", WingetId = "AppWork.JDownloader", RegistryMatchPattern = @"JDownloader 2", HomepageUrl = "https://jdownloader.org/" },

        // ==================== COMMUNICATION & PRODUCTIVITY ====================
        new() { Id = "im-signal", Name = "Signal Desktop", Category = "Communication & Productivity", Tags = "chat,encrypted,privacy,messaging,signal", Description = "End-to-end encrypted private messenger (self-updating).", WingetId = "OpenWhisperSystems.Signal", RegistryMatchPattern = @"Signal", ExecutableName = "Signal.exe", HomepageUrl = "https://signal.org/", IsEssentialsPreset = true },
        new() { Id = "im-thunderbird", Name = "Mozilla Thunderbird", Category = "Communication & Productivity", Tags = "email,calendar,rss,mozilla", Description = "Open-source email, calendar, and RSS client with auto-updates.", WingetId = "Mozilla.Thunderbird", RegistryMatchPattern = @"Mozilla Thunderbird", ExecutableName = "thunderbird.exe", HomepageUrl = "https://www.thunderbird.net/" },
        new() { Id = "im-obsidian", Name = "Obsidian", Category = "Communication & Productivity", Tags = "notes,markdown,knowledge,vault", Description = "Local-first Markdown note-taking & knowledge base (self-updating).", WingetId = "Obsidian.Obsidian", RegistryMatchPattern = @"Obsidian", ExecutableName = "Obsidian.exe", HomepageUrl = "https://obsidian.md/", IsEssentialsPreset = true },
        new() { Id = "im-notion", Name = "Notion", Category = "Communication & Productivity", Tags = "notes,workspace,docs,productivity", Description = "Connected workspace for docs, notes, and tasks (self-updating).", WingetId = "Notion.Notion", RegistryMatchPattern = @"Notion", ExecutableName = "Notion.exe", HomepageUrl = "https://www.notion.so/" },
        new() { Id = "im-telegram", Name = "Telegram Desktop", Category = "Communication & Productivity", Tags = "chat,messaging,sync", Description = "Fast cloud-synced messaging app (self-updating).", WingetId = "Telegram.TelegramDesktop", RegistryMatchPattern = @"Telegram Desktop", HomepageUrl = "https://desktop.telegram.org/" },
        new() { Id = "im-halloy", Name = "Halloy", Category = "Communication & Productivity", Tags = "irc,chat,rust,open-source", Description = "Modern open-source IRC client written in Rust.", GithubRepo = "squidowl/halloy", RegistryMatchPattern = @"Halloy", HomepageUrl = "https://halloy.chat/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-rssguard", Name = "RSS Guard", Category = "Communication & Productivity", Tags = "rss,feeds,news,reader", Description = "Simple yet powerful feed reader supporting RSS/Atom/JSON.", WingetId = "martinrotter.RSSGuard", GithubRepo = "martinrotter/rssguard", RegistryMatchPattern = @"RSS Guard", HomepageUrl = "https://github.com/martinrotter/rssguard", AutoUpdatesBuiltIn = false },
        new() { Id = "im-localsend", Name = "LocalSend", Category = "Communication & Productivity", Tags = "files,share,lan,airdrop,offline", Description = "Open-source offline AirDrop alternative for instant LAN file transfers.", WingetId = "LocalSend.LocalSend", RegistryMatchPattern = @"LocalSend", HomepageUrl = "https://localsend.org/" },
        new() { Id = "im-powertoys", Name = "Microsoft PowerToys", Category = "Communication & Productivity", Tags = "windows 11,fancyzones,utilities,microsoft", Description = "Microsoft power-user suite: FancyZones, Color Picker, Text Extractor (auto-updates).", WingetId = "Microsoft.PowerToys", RegistryMatchPattern = @"PowerToys", HomepageUrl = "https://learn.microsoft.com/windows/powertoys/", IsEssentialsPreset = true },
        new() { Id = "im-everything", Name = "Everything Search", Category = "Communication & Productivity", Tags = "search,files,instant,ntfs", Description = "Instantaneous filename search across all NTFS drives.", WingetId = "voidtools.Everything", RegistryMatchPattern = @"Everything", HomepageUrl = "https://www.voidtools.com/", IsEssentialsPreset = true },
        new() { Id = "im-sharex", Name = "ShareX", Category = "Communication & Productivity", Tags = "screenshot,screen capture,ocr,gif", Description = "Open-source power-user screenshot, GIF capture, OCR & annotation tool.", WingetId = "ShareX.ShareX", RegistryMatchPattern = @"ShareX", HomepageUrl = "https://getsharex.com/" },
        new() { Id = "im-sumatrapdf", Name = "SumatraPDF", Category = "Communication & Productivity", Tags = "pdf,epub,reader,lightweight", Description = "Blazing-fast, tiny open-source PDF, EPUB, and comic reader.", WingetId = "SumatraPDF.SumatraPDF", RegistryMatchPattern = @"SumatraPDF", HomepageUrl = "https://www.sumatrapdfreader.org/" },
        new() { Id = "im-libreoffice", Name = "LibreOffice", Category = "Communication & Productivity", Tags = "office,word,excel,calc,writer,open-source", Description = "Full open-source office productivity suite.", WingetId = "TheDocumentFoundation.LibreOffice", RegistryMatchPattern = @"LibreOffice", HomepageUrl = "https://www.libreoffice.org/" },

        // ==================== SECURITY & PRIVACY ====================
        new() { Id = "im-bitdefender", Name = "Bitdefender Antivirus Free", Category = "Security & Privacy", Tags = "antivirus,security,protection,self-updating", Description = "Lightweight real-time antivirus protection (self-updating via official installer).", RegistryMatchPattern = @"Bitdefender Antivirus Free", HomepageUrl = "https://www.bitdefender.com/solutions/free.html" },
        new() { Id = "im-openvpn", Name = "OpenVPN", Category = "Security & Privacy", Tags = "vpn,tunnel,network,security", Description = "Open-source VPN client and tunnel daemon.", WingetId = "OpenVPNTechnologies.OpenVPN", ExecutableName = "openvpn.exe", RegistryMatchPattern = @"OpenVPN", HomepageUrl = "https://openvpn.net/community-downloads/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-nmap", Name = "Nmap", Category = "Security & Privacy", Tags = "scanner,ports,network,audit", Description = "Network discovery and security auditing scanner.", WingetId = "Insecure.Nmap", RegistryMatchPattern = @"Nmap", HomepageUrl = "https://nmap.org/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-bitwarden", Name = "Bitwarden Desktop", Category = "Security & Privacy", Tags = "passwords,vault,security,open-source", Description = "Open-source zero-knowledge password manager (self-updating).", WingetId = "Bitwarden.Bitwarden", RegistryMatchPattern = @"Bitwarden", HomepageUrl = "https://bitwarden.com/" },
        new() { Id = "im-keepassxc", Name = "KeePassXC", Category = "Security & Privacy", Tags = "passwords,offline,vault,encryption", Description = "Offline open-source password manager with TOTP & hardware key support.", WingetId = "KeePassXCTeam.KeePassXC", RegistryMatchPattern = @"KeePassXC", HomepageUrl = "https://keepassxc.org/" },
        new() { Id = "im-protonvpn", Name = "Proton VPN", Category = "Security & Privacy", Tags = "vpn,privacy,encrypted,network", Description = "Privacy-focused open-source VPN client (self-updating).", WingetId = "Proton.ProtonVPN", RegistryMatchPattern = @"Proton VPN", HomepageUrl = "https://protonvpn.com/" },
        new() { Id = "im-mullvad", Name = "Mullvad VPN", Category = "Security & Privacy", Tags = "vpn,privacy,wireguard,anonymous", Description = "Anonymous accountless WireGuard VPN client.", WingetId = "MullvadVPN.MullvadVPN", RegistryMatchPattern = @"Mullvad VPN", HomepageUrl = "https://mullvad.net/" },
        new() { Id = "im-veracrypt", Name = "VeraCrypt", Category = "Security & Privacy", Tags = "encryption,disk,volume,aes", Description = "Open-source disk and encrypted container software.", WingetId = "IDRIX.VeraCrypt", RegistryMatchPattern = @"VeraCrypt", HomepageUrl = "https://veracrypt.fr/" },
        new() { Id = "im-wireshark", Name = "Wireshark", Category = "Security & Privacy", Tags = "packets,network,sniffer,security", Description = "Industry-standard network protocol analyzer.", WingetId = "WiresharkFoundation.Wireshark", RegistryMatchPattern = @"Wireshark", HomepageUrl = "https://www.wireshark.org/" },
        new() { Id = "im-portmaster", Name = "Safing Portmaster", Category = "Security & Privacy", Tags = "firewall,privacy,dns,network", Description = "Open-source application firewall, DNS encryption & connection monitor (self-updating).", WingetId = "Safing.Portmaster", RegistryMatchPattern = @"Portmaster", HomepageUrl = "https://safing.io/" },
        new() { Id = "im-malwarebytes", Name = "Malwarebytes", Category = "Security & Privacy", Tags = "antivirus,malware,scanner,security", Description = "On-demand malware scanner and cleanup utility (self-updating).", WingetId = "Malwarebytes.Malwarebytes", RegistryMatchPattern = @"Malwarebytes", HomepageUrl = "https://www.malwarebytes.com/" },

        // ==================== MONITORING & HARDWARE ====================
        new() { Id = "im-nvidia-app", Name = "NVIDIA App", Category = "Monitoring & Hardware", Tags = "nvidia,gpu,drivers,shadowplay,overlay", Description = "Official NVIDIA driver manager, ShadowPlay recorder & GPU control app (self-updating).", RegistryMatchPattern = @"NVIDIA App", HomepageUrl = "https://www.nvidia.com/en-us/software/nvidia-app/", IsEssentialsPreset = true },
        new() { Id = "im-hwinfo64", Name = "HWiNFO64", Category = "Monitoring & Hardware", Tags = "sensors,hardware,temps,cpu,gpu", Description = "Comprehensive real-time hardware analysis and sensor telemetry.", WingetId = "REALiX.HWiNFO", RegistryMatchPattern = @"HWiNFO", HomepageUrl = "https://www.hwinfo.com/", IsEssentialsPreset = true },
        new() { Id = "im-cpuz", Name = "CPU-Z", Category = "Monitoring & Hardware", Tags = "cpu,ram,motherboard,clocks", Description = "Detailed CPU, RAM timings, and motherboard identification utility.", WingetId = "CPUID.CPU-Z", RegistryMatchPattern = @"CPUID CPU-Z", HomepageUrl = "https://www.cpuid.com/softwares/cpu-z.html" },
        new() { Id = "im-hwmonitor", Name = "CPUID HWMonitor", Category = "Monitoring & Hardware", Tags = "cpu,temps,voltages,sensors", Description = "Real-time hardware temperature, voltage, and fan speed monitor.", WingetId = "CPUID.HWMonitor", RegistryMatchPattern = @"CPUID HWMonitor", HomepageUrl = "https://www.cpuid.com/softwares/hwmonitor.html" },
        new() { Id = "im-gpuz", Name = "TechPowerUp GPU-Z", Category = "Monitoring & Hardware", Tags = "gpu,vram,pcie,sensors", Description = "Lightweight GPU diagnostics, VRAM, PCIe link & thermal monitor.", WingetId = "TechPowerUp.GPU-Z", RegistryMatchPattern = @"GPU-Z", HomepageUrl = "https://www.techpowerup.com/gpuz/" },
        new() { Id = "im-afterburner", Name = "MSI Afterburner", Category = "Monitoring & Hardware", Tags = "gpu,undervolt,overclock,fan,osd", Description = "GPU voltage/frequency curve tuning, fan control & in-game OSD.", WingetId = "Guru3D.Afterburner", RegistryMatchPattern = @"MSI Afterburner", HomepageUrl = "https://www.msi.com/Landing/afterburner/" },
        new() { Id = "im-crystaldiskinfo", Name = "CrystalDiskInfo", Category = "Monitoring & Hardware", Tags = "ssd,nvme,hdd,smart,health", Description = "NVMe/SSD/HDD S.M.A.R.T. health and temperature monitor.", WingetId = "CrystalDewWorld.CrystalDiskInfo", RegistryMatchPattern = @"CrystalDiskInfo", HomepageUrl = "https://crystalmark.info/", IsEssentialsPreset = true },
        new() { Id = "im-sysinformer", Name = "System Informer", Category = "Monitoring & Hardware", Tags = "processes,services,network,task manager", Description = "Advanced open-source process, service, and resource monitor.", WingetId = "WinsiderSS.SystemInformer", RegistryMatchPattern = @"System Informer", HomepageUrl = "https://systeminformer.sourceforge.io/" },
        new() { Id = "im-windirstat", Name = "WinDirStat", Category = "Monitoring & Hardware", Tags = "disk,space,storage,cleanup", Description = "Disk usage statistics viewer and cleanup tool.", WingetId = "WinDirStat.WinDirStat", RegistryMatchPattern = @"WinDirStat", HomepageUrl = "https://windirstat.net/" },
        new() { Id = "im-fancontrol", Name = "FanControl", Category = "Monitoring & Hardware", Tags = "fans,cooling,pwm,curves", Description = "Customizable open-source CPU/GPU/case fan curve controller (self-updating).", WingetId = "Rem0o.FanControl", RegistryMatchPattern = @"FanControl", HomepageUrl = "https://getfancontrol.com/" },
        new() { Id = "im-wiztree", Name = "WizTree", Category = "Monitoring & Hardware", Tags = "disk,space,storage,ntfs", Description = "Blazing-fast disk space analyzer using the NTFS MFT.", WingetId = "AntibodySoftware.WizTree", RegistryMatchPattern = @"WizTree", HomepageUrl = "https://diskanalyzer.com/" },
        new() { Id = "im-openrgb", Name = "OpenRGB", Category = "Monitoring & Hardware", Tags = "rgb,lighting,hardware,open-source", Description = "Lightweight open-source unified RGB controller.", WingetId = "OpenRGB.OpenRGB", RegistryMatchPattern = @"OpenRGB", HomepageUrl = "https://openrgb.org/" },
        new() { Id = "im-sdio", Name = "Snappy Driver Installer Origin (SDIO)", Category = "Monitoring & Hardware", Tags = "drivers,sdio,snappy,offline,hardware,portable,open-source", Description = "Open-source portable Windows driver installer & offline driver-pack manager (C:\\Tools\\SDIO).", WingetId = "GlennDelahoy.SnappyDriverInstallerOrigin", RegistryMatchPattern = @"Snappy Driver Installer Origin", DefaultFolderName = "SDIO", IsPortable = true, AutoUpdatesBuiltIn = false, HomepageUrl = "https://www.glenn.delahoy.com/snappy-driver-installer-origin/" },
        new() { Id = "im-opendriverupdater", Name = "OpenDriverUpdater", Category = "Monitoring & Hardware", Tags = "drivers,updater,microsoft catalog,vendor,open-source,portable", Description = "Open-source, ad-free Windows driver updater using Microsoft Update Catalog & vendor feeds with SHA-256 verification (C:\\Tools\\OpenDriverUpdater).", GithubRepo = "OpenDriverUpdater/OpenDriverUpdater", ExecutableName = "OpenDriverUpdater.exe", RegistryMatchPattern = @"OpenDriverUpdater", DefaultFolderName = "OpenDriverUpdater", IsPortable = true, AutoUpdatesBuiltIn = false, HomepageUrl = "https://github.com/OpenDriverUpdater/OpenDriverUpdater" },

        // ==================== SYSTEM SERVICES & RUNTIMES (Never installed in C:\Tools) ====================
        new() { Id = "im-wsl", Name = "Windows Subsystem for Linux (WSL)", Category = "System Services & Runtimes", Tags = "wsl,linux,service,windows feature", Description = "Installs native Windows 11 WSL feature & kernel service (not into C:\\Tools).", WingetId = "Microsoft.WSL", ExecutableName = "wsl.exe", IsSystemService = true, SystemInstallCommand = "wsl.exe", SystemInstallArgs = "--install --no-distribution", HomepageUrl = "https://learn.microsoft.com/windows/wsl/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-powershell7", Name = "PowerShell 7 (Default Shell)", Category = "System Services & Runtimes", Tags = "powershell,pwsh,shell,terminal,default,cli,microsoft", Description = "Installs the latest PowerShell 7 natively and automatically configures it as your default Windows Terminal shell.", WingetId = "Microsoft.PowerShell", GithubRepo = "PowerShell/PowerShell", ExecutableName = "pwsh.exe", RegistryMatchPattern = @"PowerShell 7", IsSystemService = true, IsEssentialsPreset = true, HomepageUrl = "https://github.com/PowerShell/PowerShell", AutoUpdatesBuiltIn = false },
        new() { Id = "im-openssh", Name = "OpenSSH (Windows SSH Service)", Category = "System Services & Runtimes", Tags = "ssh,openssh,sftp,service,windows feature", Description = "Enables native Windows OpenSSH client capability (ssh, scp, sftp).", WingetId = "Microsoft.OpenSSH.Preview", ExecutableName = "ssh.exe", IsSystemService = true, SystemInstallCommand = "dism.exe", SystemInstallArgs = "/online /Add-Capability /CapabilityName:OpenSSH.Client~~~~0.0.1.0", HomepageUrl = "https://learn.microsoft.com/windows-server/administration/openssh/openssh_overview", AutoUpdatesBuiltIn = false },
        new() { Id = "im-nodejs", Name = "Node.js (LTS System Runtime)", Category = "System Services & Runtimes", Tags = "node,javascript,npm,runtime,service", Description = "System-wide Node.js LTS runtime & npm (installed to Program Files).", WingetId = "OpenJS.NodeJS.LTS", ExecutableName = "node.exe", RegistryMatchPattern = @"^Node\.js$", IsSystemService = true, HomepageUrl = "https://nodejs.org/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-openssl", Name = "OpenSSL (64-bit System Runtime)", Category = "System Services & Runtimes", Tags = "openssl,ssl,tls,crypto,runtime", Description = "System-wide OpenSSL TLS/SSL cryptographic toolkit.", WingetId = "ShiningLight.OpenSSL.Light", RegistryMatchPattern = @"^OpenSSL\s+\d", IsSystemService = true, HomepageUrl = "https://slproweb.com/products/Win32OpenSSL.html", AutoUpdatesBuiltIn = false },
        new() { Id = "im-python314", Name = "Python 3.14", Category = "System Services & Runtimes", Tags = "python,scripting,ai,runtime", Description = "Python 3.14 interpreter & pip installed system-wide.", WingetId = "Python.Python.3.14", ExecutableName = "python.exe", RegistryMatchPattern = @"Python 3\.14", IsSystemService = true, HomepageUrl = "https://www.python.org/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-jdk27", Name = "Oracle Java SE Development Kit 27", Category = "System Services & Runtimes", Tags = "java,jdk,sdk,runtime", Description = "Oracle JDK 27 software development kit.", WingetId = "Oracle.JDK.27", RegistryMatchPattern = @"Java\(TM\) SE Development Kit 27", IsSystemService = true, HomepageUrl = "https://www.oracle.com/java/technologies/downloads/", AutoUpdatesBuiltIn = false },

        // ==================== PORTABLE TOOLS (Installed directly into C:\Tools\<AppName> + PATH + Shortcuts) ====================
        new() { Id = "im-ffmpeg", Name = "FFmpeg", Category = "Portable Tools (C:\\Tools)", Tags = "ffmpeg,video,audio,encoding,cli,portable", Description = "Universal CLI audio/video encoder deployed to C:\\Tools\\ffmpeg (+ PATH).", WingetId = "Gyan.FFmpeg", GithubRepo = "BtbN/FFmpeg-Builds", GithubAssetPattern = "ffmpeg-master-latest-win64-gpl.zip", ExecutableName = "ffmpeg.exe", DefaultFolderName = "ffmpeg", IsPortable = true, AutoUpdatesBuiltIn = false, HomepageUrl = "https://ffmpeg.org/", IsEssentialsPreset = true },
        new() { Id = "im-ytdlp", Name = "yt-dlp", Category = "Portable Tools (C:\\Tools)", Tags = "yt-dlp,youtube,downloader,cli,portable", Description = "CLI audio/video downloader deployed to C:\\Tools\\yt-dlp (+ PATH).", WingetId = "yt-dlp.yt-dlp", GithubRepo = "yt-dlp/yt-dlp", GithubAssetPattern = "yt-dlp.exe", ExecutableName = "yt-dlp.exe", DefaultFolderName = "yt-dlp", IsPortable = true, AutoUpdatesBuiltIn = false, HomepageUrl = "https://github.com/yt-dlp/yt-dlp", IsEssentialsPreset = true },
        new() { Id = "im-nvinspector", Name = "NVIDIA Profile Inspector", Category = "Portable Tools (C:\\Tools)", Tags = "nvidia,gpu,profiles,portable", Description = "Advanced NVIDIA driver profile editor deployed to C:\\Tools\\NvidiaInspector.", GithubRepo = "Orbmu2k/nvidiaProfileInspector", GithubAssetPattern = ".zip", ExecutableName = "nvidiaProfileInspector.exe", DefaultFolderName = "NvidiaInspector", IsPortable = true, AutoUpdatesBuiltIn = false, HomepageUrl = "https://github.com/Orbmu2k/nvidiaProfileInspector" },
        new() { Id = "im-cuetools", Name = "CUETools", Category = "Portable Tools (C:\\Tools)", Tags = "flac,audio,cd,rip,cue,lossless,portable", Description = "Lossless audio/CUE sheet converter and AccurateRip verifier (C:\\Tools\\CUETools).", GithubRepo = "gchudov/cuetools.net", GithubAssetPattern = ".zip", ExecutableName = "CUETools.exe", DefaultFolderName = "CUETools", IsPortable = true, AutoUpdatesBuiltIn = false, HomepageUrl = "https://github.com/gchudov/cuetools.net", IsEssentialsPreset = true },
        new() { Id = "im-bsmanager", Name = "BSManager (Beat Saber Manager)", Category = "Portable Tools (C:\\Tools)", Tags = "vr,beat saber,mods,gaming,portable", Description = "Beat Saber version, mod, and map manager.", GithubRepo = "Zagrios/bs-manager", ExecutableName = "BSManager.exe", DefaultFolderName = "BSManager", IsPortable = true, AutoUpdatesBuiltIn = true, HomepageUrl = "https://github.com/Zagrios/bs-manager" },
        new() { Id = "im-staxrip", Name = "StaxRip", Category = "Portable Tools (C:\\Tools)", Tags = "video,encoder,nvenc,av1,x265,portable", Description = "Power-user video encoding GUI deployed to C:\\Tools\\StaxRip.", GithubRepo = "staxrip/staxrip", ExecutableName = "StaxRip.exe", DefaultFolderName = "StaxRip", IsPortable = true, AutoUpdatesBuiltIn = false, HomepageUrl = "https://github.com/staxrip/staxrip" },
        new() { Id = "im-sam", Name = "Steam Achievement Manager", Category = "Portable Tools (C:\\Tools)", Tags = "steam,achievements,gaming,portable", Description = "Portable utility for managing Steam game achievements (C:\\Tools\\SteamAchievementManager).", GithubRepo = "gibbed/SteamAchievementManager", GithubAssetPattern = ".zip", ExecutableName = "SAM.Picker.exe", DefaultFolderName = "SteamAchievementManager", IsPortable = true, AutoUpdatesBuiltIn = false, HomepageUrl = "https://github.com/gibbed/SteamAchievementManager" },

        // ==================== DEV, IDES & UTILITIES ====================
        new() { Id = "im-vscode", Name = "Visual Studio Code", Category = "Dev, IDEs & Utilities", Tags = "editor,ide,code,microsoft,self-updating", Description = "Popular extensible code editor with built-in automatic updates.", WingetId = "Microsoft.VisualStudioCode", RegistryMatchPattern = @"Visual Studio Code", ExecutableName = "Code.exe", HomepageUrl = "https://code.visualstudio.com/" },
        new() { Id = "im-vscommunity", Name = "Visual Studio Community", Category = "Dev, IDEs & Utilities", Tags = "ide,csharp,cpp,dotnet,microsoft", Description = "Full Microsoft Visual Studio Community IDE.", WingetId = "Microsoft.VisualStudio.2022.Community", RegistryMatchPattern = @"Visual Studio Community", HomepageUrl = "https://visualstudio.microsoft.com/vs/community/" },
        new() { Id = "im-pycharm", Name = "JetBrains PyCharm", Category = "Dev, IDEs & Utilities", Tags = "ide,python,jetbrains,dev", Description = "Dedicated Python IDE with built-in updates.", WingetId = "JetBrains.PyCharm.Community", RegistryMatchPattern = @"PyCharm", HomepageUrl = "https://www.jetbrains.com/pycharm/" },
        new() { Id = "im-intellij", Name = "JetBrains IntelliJ IDEA", Category = "Dev, IDEs & Utilities", Tags = "ide,java,kotlin,jetbrains,dev", Description = "Feature-rich Java & Kotlin IDE with built-in updates.", WingetId = "JetBrains.IntelliJIDEA.Community", RegistryMatchPattern = @"IntelliJ IDEA", HomepageUrl = "https://www.jetbrains.com/idea/" },
        new() { Id = "im-texstudio", Name = "TeXstudio", Category = "Dev, IDEs & Utilities", Tags = "latex,pdf,academic,editor", Description = "Integrated LaTeX writing environment.", WingetId = "TeXstudio.TeXstudio", RegistryMatchPattern = @"TeXstudio", HomepageUrl = "https://www.texstudio.org/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-docker", Name = "Docker Desktop", Category = "Dev, IDEs & Utilities", Tags = "docker,containers,wsl2,devops", Description = "Container runtime and dashboard integrated with WSL 2.", WingetId = "Docker.DockerDesktop", RegistryMatchPattern = @"Docker Desktop", HomepageUrl = "https://www.docker.com/products/docker-desktop/" },
        new() { Id = "im-virtualbox", Name = "Oracle VirtualBox", Category = "Dev, IDEs & Utilities", Tags = "vm,virtualization,linux,hypervisor", Description = "Cross-platform x86/x64 virtual machine hypervisor.", WingetId = "Oracle.VirtualBox", RegistryMatchPattern = @"Oracle VirtualBox", HomepageUrl = "https://www.virtualbox.org/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-ollama", Name = "Ollama", Category = "Dev, IDEs & Utilities", Tags = "ai,llm,local,gpu,models", Description = "Run local LLMs on Windows with GPU acceleration.", WingetId = "Ollama.Ollama", ExecutableName = "ollama.exe", RegistryMatchPattern = @"Ollama", HomepageUrl = "https://ollama.com/" },
        new() { Id = "im-qbittorrent", Name = "qBittorrent", Category = "Dev, IDEs & Utilities", Tags = "torrent,p2p,open-source", Description = "Open-source BitTorrent client.", WingetId = "qBittorrent.qBittorrent", RegistryMatchPattern = @"qBittorrent", HomepageUrl = "https://www.qbittorrent.org/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-terminal", Name = "Windows Terminal", Category = "Dev, IDEs & Utilities", Tags = "terminal,powershell,wsl,cli,microsoft", Description = "Modern tabbed terminal for PowerShell, CMD, and WSL (auto-updates via Store).", WingetId = "Microsoft.WindowsTerminal", RegistryMatchPattern = @"Windows Terminal", HomepageUrl = "https://github.com/microsoft/terminal" },
        new() { Id = "im-7zip", Name = "7-Zip", Category = "Dev, IDEs & Utilities", Tags = "archive,zip,7z,rar,extract", Description = "Fast, lightweight file archiver with high compression ratios.", WingetId = "7zip.7zip", RegistryMatchPattern = @"7-Zip", ExecutableName = "7zFM.exe", HomepageUrl = "https://www.7-zip.org/", IsEssentialsPreset = true },
        new() { Id = "im-nanazip", Name = "NanaZip", Category = "Dev, IDEs & Utilities", Tags = "archive,7zip,windows 11,context menu", Description = "Modern 7-Zip fork with native Windows 11 right-click menu & dark mode.", WingetId = "M2Team.NanaZip", RegistryMatchPattern = @"NanaZip", HomepageUrl = "https://github.com/M2Team/NanaZip" },
        new() { Id = "im-notepadpp", Name = "Notepad++", Category = "Dev, IDEs & Utilities", Tags = "editor,text,code,fast", Description = "Fast lightweight source code and text editor.", WingetId = "Notepad++.Notepad++", RegistryMatchPattern = @"Notepad\+\+", ExecutableName = "notepad++.exe", HomepageUrl = "https://notepad-plus-plus.org/", IsEssentialsPreset = true },
        new() { Id = "im-git", Name = "Git for Windows", Category = "Dev, IDEs & Utilities", Tags = "git,vcs,dev,cli", Description = "Distributed version control system + Git Bash.", WingetId = "Git.Git", RegistryMatchPattern = @"^Git$", ExecutableName = "git.exe", HomepageUrl = "https://git-scm.com/", IsEssentialsPreset = true },
        new() { Id = "im-hxd", Name = "HxD Hex Editor", Category = "Dev, IDEs & Utilities", Tags = "hex,binary,disk,editor", Description = "Fast raw disk and binary file hex editor.", WingetId = "MHNexus.HxD", RegistryMatchPattern = @"HxD Hex Editor", HomepageUrl = "https://mh-nexus.de/en/hxd/", AutoUpdatesBuiltIn = false },
        new() { Id = "im-wincdemu", Name = "WinCDEmu", Category = "Dev, IDEs & Utilities", Tags = "iso,mount,virtual drive", Description = "Open-source CD/DVD/BD ISO image mounter (GitHub Releases).", GithubRepo = "sysprogs/WinCDEmu", ExecutableName = "vmnt.exe", RegistryMatchPattern = @"WinCDEmu", HomepageUrl = "https://wincdemu.sysprogs.org/", AutoUpdatesBuiltIn = false, IsEssentialsPreset = true },
        new() { Id = "im-filezilla", Name = "FileZilla", Category = "Dev, IDEs & Utilities", Tags = "ftp,sftp,transfer", Description = "Fast cross-platform FTP/SFTP client (official installer download).", ExecutableName = "filezilla.exe", RegistryMatchPattern = @"FileZilla", HomepageUrl = "https://filezilla-project.org/download.php?type=client", AutoUpdatesBuiltIn = false, IsEssentialsPreset = true },
        new() { Id = "im-freefilesync", Name = "FreeFileSync", Category = "Dev, IDEs & Utilities", Tags = "sync,backup,folders,supporter,external disk,manual", Description = "Folder comparison and synchronization software — install Supporter Edition manually from your external disk (auto-updates itself).", RegistryMatchPattern = @"FreeFileSync", HomepageUrl = "https://freefilesync.org/download.php", AutoUpdatesBuiltIn = true, ManualInstallBadge = "💾 External Disk (Supporter Ed.)", ManualInstallNote = "Install FreeFileSync Supporter Edition manually from your external disk. Once installed, Supporter Edition updates itself automatically — do not overwrite it with the free installer." },
        new() { Id = "im-bcu", Name = "Bulk Crap Uninstaller (BCUninstaller)", Category = "Dev, IDEs & Utilities", Tags = "uninstaller,cleaner,registry,open-source", Description = "Deep open-source bulk uninstaller and leftover cleaner.", WingetId = "Klocman.BulkCrapUninstaller", RegistryMatchPattern = @"Bulk Crap Uninstaller", HomepageUrl = "https://www.bcuninstaller.com/" },
        new() { Id = "im-rufus", Name = "Rufus", Category = "Dev, IDEs & Utilities", Tags = "usb,iso,bootable,windows 11,format", Description = "Essential bootable Windows 11 / Linux USB drive creator.", WingetId = "Rufus.Rufus", RegistryMatchPattern = @"Rufus", HomepageUrl = "https://rufus.ie/" }
    };

    public void DetectInstalledItems(
        IEnumerable<InstallMeItem> items,
        List<RegistryAppRecord> registryApps,
        Dictionary<string, WingetPackageInfo> wingetInstalledMap,
        List<string> scanFolders,
        string defaultPortableRoot,
        IReadOnlyCollection<string>? excludedFolders = null)
    {
        var excludedSet = (excludedFolders ?? Array.Empty<string>())
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => e.TrimEnd('\\'))
            .ToList();

        bool IsExcluded(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            var norm = path.TrimEnd('\\');
            return excludedSet.Any(ex =>
                norm.Equals(ex, StringComparison.OrdinalIgnoreCase) ||
                norm.StartsWith(ex + "\\", StringComparison.OrdinalIgnoreCase));
        }

        // Pre-index subdirectories of scan folders once for fast portable detection
        var portableSubDirs = new List<(string DirName, string FullPath, string CompactName)>();
        foreach (var root in scanFolders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root) || IsExcluded(root)) continue;
            try
            {
                foreach (var sub in Directory.GetDirectories(root))
                {
                    if (IsExcluded(sub)) continue;
                    var name = Path.GetFileName(sub);
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    portableSubDirs.Add((name, sub, name.Replace(" ", "").Replace("-", "").Replace("_", "")));
                }
            }
            catch { }
        }

        foreach (var item in items)
        {
            bool found = false;
            string version = "Not installed";
            string? detectedLocation = null;

            if (!string.IsNullOrWhiteSpace(item.WingetId) && wingetInstalledMap.TryGetValue(item.WingetId, out var wPkg))
            {
                found = true;
                version = string.IsNullOrWhiteSpace(wPkg.Version) ? "Installed" : AppDiscoveryService.CleanVersionString(wPkg.Version);
            }

            if (!string.IsNullOrWhiteSpace(item.RegistryMatchPattern))
            {
                var reg = registryApps.FirstOrDefault(r => Regex.IsMatch(r.DisplayName, item.RegistryMatchPattern, RegexOptions.IgnoreCase));
                if (reg is not null)
                {
                    var loc = reg.InstallLocation?.Trim('"');
                    if (!IsExcluded(loc))
                    {
                        found = true;
                        if (version == "Not installed" || !string.IsNullOrWhiteSpace(reg.DisplayVersion))
                            version = string.IsNullOrWhiteSpace(reg.DisplayVersion) ? "Installed" : AppDiscoveryService.CleanVersionString(reg.DisplayVersion);
                        if (!string.IsNullOrWhiteSpace(loc))
                            detectedLocation = loc;
                    }
                }
            }

            if (!found && !string.IsNullOrWhiteSpace(item.DetectFilePath) && File.Exists(item.DetectFilePath))
            {
                found = true;
                version = "Installed (System DLL)";
                detectedLocation = Path.GetDirectoryName(item.DetectFilePath);
            }

            if (!string.IsNullOrWhiteSpace(item.ExecutableName))
            {
                var targetFolder = !string.IsNullOrWhiteSpace(item.DefaultFolderName) ? item.DefaultFolderName : item.Name;
                var compactTarget = targetFolder.Replace(" ", "").Replace("-", "").Replace("_", "");
                var compactName = item.Name.Replace(" ", "").Replace("-", "").Replace("_", "");

                foreach (var dir in portableSubDirs)
                {
                    bool nameMatch = dir.DirName.Equals(targetFolder, StringComparison.OrdinalIgnoreCase) ||
                                     dir.CompactName.Equals(compactTarget, StringComparison.OrdinalIgnoreCase) ||
                                     dir.CompactName.Equals(compactName, StringComparison.OrdinalIgnoreCase);

                    var p1 = Path.Combine(dir.FullPath, item.ExecutableName);
                    var p2 = Path.Combine(dir.FullPath, "bin", item.ExecutableName);
                    if (File.Exists(p1) && (nameMatch || item.IsPortable))
                    {
                        found = true;
                        detectedLocation ??= Path.GetDirectoryName(p1);
                        if (version == "Not installed") version = "Installed (Portable)";
                        break;
                    }
                    if (File.Exists(p2) && (nameMatch || item.IsPortable))
                    {
                        found = true;
                        detectedLocation ??= Path.GetDirectoryName(p2);
                        if (version == "Not installed") version = "Installed (Portable)";
                        break;
                    }
                }

                if (!found)
                {
                    var inPath = ProcessRunner.FindExecutableInPath(item.ExecutableName);
                    if (!string.IsNullOrWhiteSpace(inPath) && !IsExcluded(inPath))
                    {
                        found = true;
                        detectedLocation ??= Path.GetDirectoryName(inPath);
                        if (version == "Not installed") version = "Installed (PATH)";
                    }
                }
            }

            item.IsInstalled = found;
            item.DetectedVersion = found ? version : "Not installed";
            item.CurrentOrTargetLocation = found && !string.IsNullOrWhiteSpace(detectedLocation)
                ? detectedLocation
                : item.GetDefaultTargetLocation(defaultPortableRoot);
            item.StatusMessage = found ? "Already installed" : "Ready to install";
            if (found) item.IsSelected = false;
        }
    }
}
