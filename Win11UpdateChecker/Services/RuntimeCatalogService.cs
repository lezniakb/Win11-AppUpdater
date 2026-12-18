using System.IO;
using System.Text.RegularExpressions;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed class RuntimeCatalogService
{
    public static readonly string[] Categories =
    {
        "All Categories",
        ".NET & Visual C++",
        "DirectX, Gaming & Graphics",
        "Java (JRE & JDK)",
        "Python, Node.js & Languages",
        "System, Codecs & Build Tools"
    };

    public List<RuntimeLibraryItem> GetCatalog() => new()
    {
        // ==================== .NET & VISUAL C++ ====================
        new() { Id = "vc-2015-x64", Name = "Visual C++ 2015–2022 Redistributable (x64)", Category = ".NET & Visual C++", Tags = "vcredist,c++,msvc,gaming,essential", Description = "Essential 64-bit C++ runtime required by most modern Windows 11 apps and games.", WingetId = "Microsoft.VCRedist.2015+.x64", RegistryMatchPattern = @"Visual C\+\+ (?:2015-2022|v14) Redistributable \(x64\)", HomepageUrl = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist", IsRecommended = true, IsGamingEssential = true, IsJavaDotNetEssential = true },
        new() { Id = "vc-2015-x86", Name = "Visual C++ 2015–2022 Redistributable (x86)", Category = ".NET & Visual C++", Tags = "vcredist,c++,msvc,32-bit,gaming", Description = "Essential 32-bit C++ runtime needed by Steam launchers and 32-bit games/apps.", WingetId = "Microsoft.VCRedist.2015+.x86", RegistryMatchPattern = @"Visual C\+\+ (?:2015-2022|v14) Redistributable \(x86\)", HomepageUrl = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist", IsRecommended = true, IsGamingEssential = true },
        new() { Id = "vc-2013-x64", Name = "Visual C++ 2013 Redistributable (x64)", Category = ".NET & Visual C++", Tags = "vcredist,c++,legacy,gaming", Description = "64-bit Visual C++ 2013 runtime required by older games and utilities.", WingetId = "Microsoft.VCRedist.2013.x64", RegistryMatchPattern = @"Visual C\+\+ 2013 Redistributable \(x64\)", HomepageUrl = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist", IsRecommended = true, IsGamingEssential = true },
        new() { Id = "vc-2013-x86", Name = "Visual C++ 2013 Redistributable (x86)", Category = ".NET & Visual C++", Tags = "vcredist,c++,legacy,gaming", Description = "32-bit Visual C++ 2013 runtime for classic PC games.", WingetId = "Microsoft.VCRedist.2013.x86", RegistryMatchPattern = @"Visual C\+\+ 2013 Redistributable \(x86\)", HomepageUrl = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist", IsRecommended = true, IsGamingEssential = true },
        new() { Id = "vc-2012-x64", Name = "Visual C++ 2012 Redistributable (x64)", Category = ".NET & Visual C++", Tags = "vcredist,c++,legacy,gaming", Description = "64-bit Visual C++ 2012 runtime.", WingetId = "Microsoft.VCRedist.2012.x64", RegistryMatchPattern = @"Visual C\+\+ 2012 Redistributable \(x64\)", HomepageUrl = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist" },
        new() { Id = "vc-2012-x86", Name = "Visual C++ 2012 Redistributable (x86)", Category = ".NET & Visual C++", Tags = "vcredist,c++,legacy,gaming", Description = "32-bit Visual C++ 2012 runtime.", WingetId = "Microsoft.VCRedist.2012.x86", RegistryMatchPattern = @"Visual C\+\+ 2012 Redistributable \(x86\)", HomepageUrl = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist" },
        new() { Id = "vc-2010-x64", Name = "Visual C++ 2010 Redistributable (x64)", Category = ".NET & Visual C++", Tags = "vcredist,c++,legacy,gaming", Description = "64-bit Visual C++ 2010 SP1 runtime for older software.", WingetId = "Microsoft.VCRedist.2010.x64", RegistryMatchPattern = @"Visual C\+\+ 2010.*Redistributable.*x64", HomepageUrl = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist" },
        new() { Id = "vc-2010-x86", Name = "Visual C++ 2010 Redistributable (x86)", Category = ".NET & Visual C++", Tags = "vcredist,c++,legacy,gaming", Description = "32-bit Visual C++ 2010 SP1 runtime for older games.", WingetId = "Microsoft.VCRedist.2010.x86", RegistryMatchPattern = @"Visual C\+\+ 2010.*Redistributable.*x86", HomepageUrl = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist" },
        new() { Id = "dotnet-desktop-10", Name = ".NET 10 Desktop Runtime (x64)", Category = ".NET & Visual C++", Tags = "dotnet,wpf,winforms,runtime,csharp", Description = "Runs .NET 10 Windows desktop apps (WPF & WinForms).", WingetId = "Microsoft.DotNet.DesktopRuntime.10", DotNetMatchPrefix = "Microsoft.WindowsDesktop.App 10.", RegistryMatchPattern = @"\.NET.*Desktop Runtime.*10\.", HomepageUrl = "https://dotnet.microsoft.com/download/dotnet/10.0", IsRecommended = true, IsGamingEssential = true, IsJavaDotNetEssential = true },
        new() { Id = "dotnet-sdk-10", Name = ".NET 10 SDK (x64)", Category = ".NET & Visual C++", Tags = "dotnet,sdk,csharp,build,dev", Description = "Full .NET 10 SDK to build and publish C#/WPF/ASP.NET applications.", WingetId = "Microsoft.DotNet.SDK.10", DotNetMatchPrefix = "SDK:10.", RegistryMatchPattern = @"\.NET SDK 10\.", HomepageUrl = "https://dotnet.microsoft.com/download/dotnet/10.0", IsJavaDotNetEssential = true, IsDevEssential = true },
        new() { Id = "dotnet-desktop-9", Name = ".NET 9 Desktop Runtime (x64)", Category = ".NET & Visual C++", Tags = "dotnet,wpf,winforms,runtime", Description = "Runs .NET 9 Windows desktop apps.", WingetId = "Microsoft.DotNet.DesktopRuntime.9", DotNetMatchPrefix = "Microsoft.WindowsDesktop.App 9.", RegistryMatchPattern = @"Windows Desktop Runtime.*9\.", HomepageUrl = "https://dotnet.microsoft.com/download/dotnet/9.0" },
        new() { Id = "dotnet-sdk-9", Name = ".NET 9 SDK (x64)", Category = ".NET & Visual C++", Tags = "dotnet,sdk,csharp,dev", Description = "Full .NET 9 software development kit.", WingetId = "Microsoft.DotNet.SDK.9", DotNetMatchPrefix = "SDK:9.", RegistryMatchPattern = @"\.NET SDK 9\.", HomepageUrl = "https://dotnet.microsoft.com/download/dotnet/9.0" },
        new() { Id = "dotnet-desktop-8", Name = ".NET 8 LTS Desktop Runtime (x64)", Category = ".NET & Visual C++", Tags = "dotnet,lts,wpf,runtime,gaming", Description = "Long-Term Support .NET 8 desktop runtime widely required by modern Windows utilities.", WingetId = "Microsoft.DotNet.DesktopRuntime.8", DotNetMatchPrefix = "Microsoft.WindowsDesktop.App 8.", RegistryMatchPattern = @"Windows Desktop Runtime.*8\.", HomepageUrl = "https://dotnet.microsoft.com/download/dotnet/8.0", IsRecommended = true, IsGamingEssential = true, IsJavaDotNetEssential = true },
        new() { Id = "dotnet-sdk-8", Name = ".NET 8 LTS SDK (x64)", Category = ".NET & Visual C++", Tags = "dotnet,lts,sdk,csharp,dev", Description = "Long-Term Support .NET 8 SDK.", WingetId = "Microsoft.DotNet.SDK.8", DotNetMatchPrefix = "SDK:8.", RegistryMatchPattern = @"\.NET SDK 8\.", HomepageUrl = "https://dotnet.microsoft.com/download/dotnet/8.0", IsJavaDotNetEssential = true },
        new() { Id = "dotnet-desktop-6", Name = ".NET 6 Desktop Runtime (x64)", Category = ".NET & Visual C++", Tags = "dotnet,legacy,wpf,runtime", Description = ".NET 6 desktop runtime for apps targeting .NET 6.", WingetId = "Microsoft.DotNet.DesktopRuntime.6", DotNetMatchPrefix = "Microsoft.WindowsDesktop.App 6.", RegistryMatchPattern = @"Windows Desktop Runtime.*6\.", HomepageUrl = "https://dotnet.microsoft.com/download/dotnet/6.0" },
        new() { Id = "dotnet-fw-481-dev", Name = ".NET Framework 4.8.1 Developer Pack", Category = ".NET & Visual C++", Tags = "dotnet framework,4.8,sdk,dev", Description = "Targeting pack and reference assemblies for building .NET Framework 4.8.1 apps.", WingetId = "Microsoft.DotNet.Framework.DeveloperPack_4", RegistryMatchPattern = @"\.NET Framework 4\.8.*Targeting Pack", HomepageUrl = "https://dotnet.microsoft.com/download/dotnet-framework/net481" },
        new() { Id = "webview2", Name = "Microsoft Edge WebView2 Runtime", Category = ".NET & Visual C++", Tags = "webview2,edge,embedded,ui,essential", Description = "Modern Chromium web runtime embedded by Windows 11 apps and launchers.", WingetId = "Microsoft.EdgeWebView2Runtime", RegistryMatchPattern = @"Edge WebView2 Runtime", HomepageUrl = "https://developer.microsoft.com/microsoft-edge/webview2/", IsRecommended = true, IsGamingEssential = true },
        new() { Id = "winappruntime", Name = "Windows App Runtime 1.6", Category = ".NET & Visual C++", Tags = "winui3,windows 11,sdk,runtime", Description = "Microsoft WinUI 3 / Windows App SDK runtime for modern Windows 11 apps.", WingetId = "Microsoft.WindowsAppRuntime.1.6", RegistryMatchPattern = @"Windows App Runtime", HomepageUrl = "https://learn.microsoft.com/windows/apps/windows-app-sdk/" },

        // ==================== DIRECTX, GAMING & GRAPHICS ====================
        new() { Id = "directx-legacy", Name = "DirectX End-User Runtime (DirectX 9/10/11 Legacy DLLs)", Category = "DirectX, Gaming & Graphics", Tags = "directx,dx9,d3dx9,xinput,xaudio,gaming,essential", Description = "Installs missing DirectX 9.0c / June 2010 DLLs (d3dx9_43.dll, XAudio2, XInput) required by hundreds of PC games.", WingetId = "Microsoft.DirectX", DetectFilePath = @"C:\Windows\System32\d3dx9_43.dll", HomepageUrl = "https://www.microsoft.com/en-us/download/details.aspx?id=35", IsRecommended = true, IsGamingEssential = true },
        new() { Id = "vulkan-sdk", Name = "LunarG Vulkan SDK", Category = ".NET & Visual C++" == "" ? "" : "DirectX, Gaming & Graphics", Tags = "vulkan,graphics,gpu,shaders,sdk,gaming", Description = "Official Khronos Vulkan runtime, validation layers, glslang/SPIR-V tools, and SDK headers.", WingetId = "KhronosGroup.VulkanSDK", RegistryMatchPattern = @"Vulkan SDK", HomepageUrl = "https://vulkan.lunarg.com/sdk/home" },
        new() { Id = "nvidia-physx", Name = "NVIDIA PhysX System Software", Category = "DirectX, Gaming & Graphics", Tags = "physx,nvidia,physics,gaming", Description = "Hardware-accelerated physics runtime required by many Unreal Engine and older PC titles.", WingetId = "Nvidia.PhysX", RegistryMatchPattern = @"NVIDIA PhysX System Software", HomepageUrl = "https://www.nvidia.com/en-us/drivers/physx/physx-9-19-0218-driver/", IsGamingEssential = true },
        new() { Id = "nvidia-cuda", Name = "NVIDIA CUDA Toolkit", Category = "DirectX, Gaming & Graphics", Tags = "cuda,nvidia,gpu,ai,ml,ffmpeg,nvenc", Description = "GPU parallel computing toolkit for AI/ML, local LLMs, PyTorch, and CUDA-accelerated video encoding.", WingetId = "Nvidia.CUDA", DetectCommand = "nvcc", RegistryMatchPattern = @"NVIDIA CUDA", HomepageUrl = "https://developer.nvidia.com/cuda-downloads" },
        new() { Id = "xna-40", Name = "Microsoft XNA Framework 4.0 Refresh", Category = "DirectX, Gaming & Graphics", Tags = "xna,indie,games,legacy,terraria,stardew", Description = "Legacy game runtime required by classic indie PC games.", WingetId = "Microsoft.XNARedist", RegistryMatchPattern = @"XNA Framework Redistributable 4\.0", HomepageUrl = "https://www.microsoft.com/en-us/download/details.aspx?id=20914" },
        new() { Id = "openal", Name = "OpenAL Audio Runtime (3D Sound)", Category = "DirectX, Gaming & Graphics", Tags = "openal,audio,3d sound,gaming,emulators", Description = "Cross-platform 3D audio library used by games and emulators.", DetectFilePath = @"C:\Windows\System32\OpenAL32.dll", HomepageUrl = "https://www.openal.org/downloads/" },

        // ==================== JAVA (JRE & JDK) ====================
        new() { Id = "temurin-25-jdk", Name = "Eclipse Temurin OpenJDK 25 (JDK)", Category = "Java (JRE & JDK)", Tags = "java,jdk,openjdk,temurin,adoptium,latest", Description = "Latest open-source Adoptium OpenJDK 25 development kit.", WingetId = "EclipseAdoptium.Temurin.25.JDK", RegistryMatchPattern = @"Eclipse Temurin JDK.*25\.", HomepageUrl = "https://adoptium.net/" },
        new() { Id = "temurin-21-jdk", Name = "Eclipse Temurin OpenJDK 21 LTS (JDK)", Category = "Java (JRE & JDK)", Tags = "java,jdk,lts,openjdk,temurin,minecraft,dev", Description = "Industry-standard Long-Term Support OpenJDK 21 development kit (recommended for Java development & Minecraft).", WingetId = "EclipseAdoptium.Temurin.21.JDK", RegistryMatchPattern = @"Eclipse Temurin JDK.*21\.", HomepageUrl = "https://adoptium.net/", IsRecommended = true, IsJavaDotNetEssential = true },
        new() { Id = "temurin-21-jre", Name = "Eclipse Temurin OpenJDK 21 LTS (JRE)", Category = "Java (JRE & JDK)", Tags = "java,jre,lts,runtime,temurin", Description = "Lightweight LTS Java 21 runtime for running Java applications without the compiler.", WingetId = "EclipseAdoptium.Temurin.21.JRE", RegistryMatchPattern = @"Eclipse Temurin JRE.*21\.", HomepageUrl = "https://adoptium.net/" },
        new() { Id = "temurin-17-jdk", Name = "Eclipse Temurin OpenJDK 17 LTS (JDK)", Category = "Java (JRE & JDK)", Tags = "java,jdk,lts,openjdk,temurin", Description = "Widely used Java 17 LTS JDK for enterprise tools and Minecraft servers.", WingetId = "EclipseAdoptium.Temurin.17.JDK", RegistryMatchPattern = @"Eclipse Temurin JDK.*17\.", HomepageUrl = "https://adoptium.net/" },
        new() { Id = "temurin-17-jre", Name = "Eclipse Temurin OpenJDK 17 LTS (JRE)", Category = "Java (JRE & JDK)", Tags = "java,jre,lts,runtime", Description = "Java 17 LTS runtime environment.", WingetId = "EclipseAdoptium.Temurin.17.JRE", RegistryMatchPattern = @"Eclipse Temurin JRE.*17\.", HomepageUrl = "https://adoptium.net/" },
        new() { Id = "temurin-8-jre", Name = "Eclipse Temurin OpenJDK 8 LTS (JRE)", Category = "Java (JRE & JDK)", Tags = "java,jre,java8,legacy,minecraft", Description = "Legacy Java 8 runtime required by older Java utilities and classic modded Minecraft.", WingetId = "EclipseAdoptium.Temurin.8.JRE", RegistryMatchPattern = @"Eclipse Temurin JRE.*8\.", HomepageUrl = "https://adoptium.net/" },
        new() { Id = "oracle-jdk-27", Name = "Oracle Java SE Development Kit 27", Category = "Java (JRE & JDK)", Tags = "java,oracle,jdk,27,sdk", Description = "Official Oracle JDK 27 software development kit.", WingetId = "Oracle.JDK.27", RegistryMatchPattern = @"Java\(TM\) SE Development Kit 27", HomepageUrl = "https://www.oracle.com/java/technologies/downloads/" },
        new() { Id = "oracle-jdk-21", Name = "Oracle Java SE Development Kit 21 LTS", Category = "Java (JRE & JDK)", Tags = "java,oracle,jdk,21,lts", Description = "Official Oracle JDK 21 Long-Term Support development kit.", WingetId = "Oracle.JDK.21", RegistryMatchPattern = @"Java\(TM\) SE Development Kit 21", HomepageUrl = "https://www.oracle.com/java/technologies/downloads/" },
        new() { Id = "oracle-jre-8", Name = "Oracle Java Runtime Environment (JRE 8)", Category = "Java (JRE & JDK)", Tags = "java,oracle,jre,runtime,legacy", Description = "Official Oracle Java 8 runtime environment.", WingetId = "Oracle.JavaRuntimeEnvironment", RegistryMatchPattern = @"Java 8 Update", HomepageUrl = "https://www.java.com/" },
        new() { Id = "zulu-21-jdk", Name = "Azul Zulu OpenJDK 21 LTS (JDK)", Category = "Java (JRE & JDK)", Tags = "java,azul,zulu,jdk,lts,javafx", Description = "High-performance TCK-verified OpenJDK 21 LTS distribution by Azul.", WingetId = "Azul.Zulu.21.JDK", RegistryMatchPattern = @"Zulu JDK 21", HomepageUrl = "https://www.azul.com/downloads/" },
        new() { Id = "corretto-21-jdk", Name = "Amazon Corretto 21 LTS (JDK)", Category = "Java (JRE & JDK)", Tags = "java,amazon,corretto,jdk,lts", Description = "Production-ready OpenJDK 21 LTS distribution maintained by Amazon.", WingetId = "Amazon.Corretto.21.JDK", RegistryMatchPattern = @"Amazon Corretto JDK 21", HomepageUrl = "https://aws.amazon.com/corretto/" },
        new() { Id = "apache-maven", Name = "Apache Maven", Category = "Java (JRE & JDK)", Tags = "java,maven,build,pom,dev", Description = "Standard Java project management and build automation tool.", WingetId = "Apache.Maven", DetectCommand = "mvn", HomepageUrl = "https://maven.apache.org/" },
        new() { Id = "gradle", Name = "Gradle Build Tool", Category = "Java (JRE & JDK)", Tags = "java,kotlin,android,gradle,build", Description = "Modern build automation system for Java, Kotlin, and Android projects.", WingetId = "Gradle.Gradle", DetectCommand = "gradle", HomepageUrl = "https://gradle.org/" },

        // ==================== PYTHON, NODE.JS & LANGUAGES ====================
        new() { Id = "python-314", Name = "Python 3.14", Category = "Python, Node.js & Languages", Tags = "python,scripting,ai,ml,dev", Description = "Latest Python 3.14 interpreter, pip, and standard library.", WingetId = "Python.Python.3.14", RegistryMatchPattern = @"Python 3\.14", HomepageUrl = "https://www.python.org/", IsDevEssential = true },
        new() { Id = "python-313", Name = "Python 3.13", Category = "Python, Node.js & Languages", Tags = "python,scripting,ai,ml", Description = "Python 3.13 interpreter and pip package manager.", WingetId = "Python.Python.3.13", RegistryMatchPattern = @"Python 3\.13", HomepageUrl = "https://www.python.org/" },
        new() { Id = "python-312", Name = "Python 3.12 (AI/PyTorch Compatible)", Category = "Python, Node.js & Languages", Tags = "python,pytorch,cuda,ai,ml,stable", Description = "Broadly compatible Python 3.12 release with prebuilt wheels for PyTorch and AI frameworks.", WingetId = "Python.Python.3.12", RegistryMatchPattern = @"Python 3\.12", HomepageUrl = "https://www.python.org/" },
        new() { Id = "uv-python", Name = "uv (Ultra-Fast Python Manager)", Category = "Python, Node.js & Languages", Tags = "python,uv,pip,venv,rust,astral", Description = "Blazing-fast Rust-based Python package, virtual environment, and version manager.", WingetId = "astral-sh.uv", DetectCommand = "uv", HomepageUrl = "https://docs.astral.sh/uv/" },
        new() { Id = "nodejs-lts", Name = "Node.js LTS (System Runtime)", Category = "Python, Node.js & Languages", Tags = "node,javascript,npm,typescript,lts,runtime", Description = "Long-Term Support Node.js runtime + npm installed machine-wide.", WingetId = "OpenJS.NodeJS.LTS", DetectCommand = "node", RegistryMatchPattern = @"^Node\.js$", HomepageUrl = "https://nodejs.org/", IsDevEssential = true },
        new() { Id = "nodejs-current", Name = "Node.js Current (Latest Features)", Category = "Python, Node.js & Languages", Tags = "node,javascript,npm,current", Description = "Cutting-edge Node.js release branch with latest V8 features.", WingetId = "OpenJS.NodeJS", RegistryMatchPattern = @"^Node\.js$", HomepageUrl = "https://nodejs.org/" },
        new() { Id = "bun-runtime", Name = "Bun JavaScript / TypeScript Runtime", Category = "Python, Node.js & Languages", Tags = "bun,javascript,typescript,bundler,fast", Description = "All-in-one fast JavaScript/TypeScript runtime, package manager, and bundler.", WingetId = "Oven-sh.Bun", DetectCommand = "bun", HomepageUrl = "https://bun.sh/" },
        new() { Id = "golang", Name = "Go (Golang SDK)", Category = "Python, Node.js & Languages", Tags = "go,golang,compiler,sdk,dev", Description = "Official Go programming language compiler and toolchain.", WingetId = "GoLang.Go", DetectCommand = "go", RegistryMatchPattern = @"Go Programming Language", HomepageUrl = "https://go.dev/", IsDevEssential = true },
        new() { Id = "rustup", Name = "Rustup (Rust & Cargo Toolchain)", Category = "Python, Node.js & Languages", Tags = "rust,cargo,rustc,compiler,systems", Description = "Official Rust toolchain installer (rustc, cargo, rustfmt, clippy).", WingetId = "Rustlang.Rustup", DetectCommand = "cargo", HomepageUrl = "https://rustup.rs/", IsDevEssential = true },
        new() { Id = "msys2", Name = "MSYS2 (GCC / MinGW-w64 Toolchain)", Category = "Python, Node.js & Languages", Tags = "gcc,mingw,clang,c,c++,unix,pacman", Description = "Modern Windows POSIX environment & MinGW-w64 GCC/Clang C/C++ package ecosystem.", WingetId = "MSYS2.MSYS2", DetectFilePath = @"C:\msys64\msys2.exe", RegistryMatchPattern = @"MSYS2", HomepageUrl = "https://www.msys2.org/" },
        new() { Id = "llvm-clang", Name = "LLVM / Clang Compiler Suite", Category = "Python, Node.js & Languages", Tags = "llvm,clang,c++,lld,compiler", Description = "Official LLVM/Clang C, C++, and Objective-C compiler infrastructure.", WingetId = "LLVM.LLVM", DetectCommand = "clang", RegistryMatchPattern = @"LLVM", HomepageUrl = "https://llvm.org/" },
        new() { Id = "cmake", Name = "CMake Build System", Category = "Python, Node.js & Languages", Tags = "cmake,c++,build,native,dev", Description = "Cross-platform build system generator essential for compiling C/C++/Rust native libs.", WingetId = "Kitware.CMake", DetectCommand = "cmake", RegistryMatchPattern = @"CMake", HomepageUrl = "https://cmake.org/", IsDevEssential = true },
        new() { Id = "ninja-build", Name = "Ninja Build System", Category = "Python, Node.js & Languages", Tags = "ninja,build,fast,c++,cmake", Description = "Ultra-fast low-level build runner paired with CMake and Meson.", WingetId = "Ninja-build.Ninja", DetectCommand = "ninja", HomepageUrl = "https://ninja-build.org/" },

        // ==================== SYSTEM, CODECS & BUILD TOOLS ====================
        new() { Id = "win11-sdk", Name = "Windows 11 SDK (10.0.26100)", Category = "System, Codecs & Build Tools", Tags = "windows sdk,win32,headers,libs,dev", Description = "Official Windows 11 headers, libraries, metadata, and debugging tools.", WingetId = "Microsoft.WindowsSDK.10.0.26100", RegistryMatchPattern = @"Windows Software Development Kit.*26100", HomepageUrl = "https://developer.microsoft.com/windows/downloads/windows-sdk/" },
        new() { Id = "vs-build-tools", Name = "Visual Studio 2022 Build Tools (MSVC / MSBuild)", Category = "System, Codecs & Build Tools", Tags = "msvc,msbuild,c++,compiler,visual studio", Description = "Standalone C++ compiler and MSBuild CLI tools without installing the full IDE.", WingetId = "Microsoft.VisualStudio.2022.BuildTools", RegistryMatchPattern = @"Visual Studio.*Build Tools", HomepageUrl = "https://visualstudio.microsoft.com/downloads/#build-tools-for-visual-studio-2022" },
        new() { Id = "pwsh-7", Name = "PowerShell 7 (Default Shell)", Category = "System, Codecs & Build Tools", Tags = "powershell,pwsh,shell,terminal,default,scripting", Description = "Latest cross-platform PowerShell 7 — automatically configured as the default Windows Terminal shell.", WingetId = "Microsoft.PowerShell", DetectCommand = "pwsh", RegistryMatchPattern = @"PowerShell 7", HomepageUrl = "https://github.com/PowerShell/PowerShell", IsDevEssential = true, IsRecommended = true },
        new() { Id = "wsl-service", Name = "Windows Subsystem for Linux (WSL Service)", Category = "System, Codecs & Build Tools", Tags = "wsl,linux,ubuntu,docker,windows feature", Description = "Installs the native Windows 11 WSL feature and Linux kernel service.", WingetId = "Microsoft.WSL", DetectCommand = "wsl", SystemInstallCommand = "wsl.exe", SystemInstallArgs = "--install --no-distribution", HomepageUrl = "https://learn.microsoft.com/windows/wsl/" },
        new() { Id = "openssh-service", Name = "OpenSSH Client / Service (Windows Capability)", Category = "System, Codecs & Build Tools", Tags = "ssh,openssh,sftp,windows feature,security", Description = "Enables native Windows OpenSSH client capability (ssh, scp, sftp, ssh-keygen).", WingetId = "Microsoft.OpenSSH.Preview", DetectCommand = "ssh", SystemInstallCommand = "dism.exe", SystemInstallArgs = "/online /Add-Capability /CapabilityName:OpenSSH.Client~~~~0.0.1.0", HomepageUrl = "https://learn.microsoft.com/windows-server/administration/openssh/openssh_overview" },
        new() { Id = "openssl-64", Name = "OpenSSL 64-bit Cryptographic Runtime", Category = "System, Codecs & Build Tools", Tags = "openssl,ssl,tls,crypto,certificates", Description = "System-wide OpenSSL TLS/SSL libraries and CLI tools.", WingetId = "ShiningLight.OpenSSL.Light", RegistryMatchPattern = @"^OpenSSL\s+\d", HomepageUrl = "https://slproweb.com/products/Win32OpenSSL.html" },
        new() { Id = "klite-codecs", Name = "K-Lite Codec Pack Standard (Video/Audio Codecs)", Category = "System, Codecs & Build Tools", Tags = "codecs,hevc,av1,mkv,flac,directshow,media", Description = "Comprehensive DirectShow/LAV video & audio codec suite for Windows 11.", WingetId = "CodecGuide.K-LiteCodecPack.Standard", RegistryMatchPattern = @"K-Lite Codec Pack", HomepageUrl = "https://codecguide.com/" },
        new() { Id = "sqlite-cli", Name = "SQLite Command-Line Tools", Category = "System, Codecs & Build Tools", Tags = "sqlite,database,sql,cli,dev", Description = "Lightweight embedded SQL database shell and inspection utilities.", WingetId = "SQLite.SQLite", DetectCommand = "sqlite3", HomepageUrl = "https://www.sqlite.org/" }
    };

    public async Task DetectInstalledRuntimesAsync(
        IEnumerable<RuntimeLibraryItem> items,
        List<RegistryAppRecord> registryApps,
        Dictionary<string, WingetPackageInfo> wingetInstalledMap,
        CancellationToken ct = default)
    {
        // Batch-query `dotnet --list-runtimes` and `dotnet --list-sdks` once for instant .NET detection!
        string dotnetRuntimesOut = string.Empty;
        string dotnetSdksOut = string.Empty;
        if (ProcessRunner.FindExecutableInPath("dotnet") is not null)
        {
            var rtTask = ProcessRunner.RunAsync("dotnet", "--list-runtimes", timeoutMs: 10_000, cancellationToken: ct);
            var sdkTask = ProcessRunner.RunAsync("dotnet", "--list-sdks", timeoutMs: 10_000, cancellationToken: ct);
            await Task.WhenAll(rtTask, sdkTask);
            dotnetRuntimesOut = rtTask.Result.StandardOutput;
            dotnetSdksOut = sdkTask.Result.StandardOutput;
        }

        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            bool found = false;
            string version = "Not installed";

            // 1. Check `dotnet --list-runtimes` / `dotnet --list-sdks`
            if (!string.IsNullOrWhiteSpace(item.DotNetMatchPrefix))
            {
                if (item.DotNetMatchPrefix.StartsWith("SDK:", StringComparison.OrdinalIgnoreCase))
                {
                    var verPrefix = item.DotNetMatchPrefix["SDK:".Length..];
                    var line = dotnetSdksOut.Split('\n')
                        .Select(l => l.Trim())
                        .LastOrDefault(l => l.StartsWith(verPrefix, StringComparison.OrdinalIgnoreCase));
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        found = true;
                        version = line.Split(' ')[0];
                    }
                }
                else
                {
                    var line = dotnetRuntimesOut.Split('\n')
                        .Select(l => l.Trim())
                        .LastOrDefault(l => l.StartsWith(item.DotNetMatchPrefix, StringComparison.OrdinalIgnoreCase));
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        found = true;
                        var m = Regex.Match(line, @"(\d+\.\d+\.\d+)");
                        version = m.Success ? m.Groups[1].Value : "Installed";
                    }
                }
            }

            // 2. Check winget installed list
            if (!found && !string.IsNullOrWhiteSpace(item.WingetId) && wingetInstalledMap.TryGetValue(item.WingetId, out var wPkg))
            {
                found = true;
                version = string.IsNullOrWhiteSpace(wPkg.Version) ? "Installed" : AppDiscoveryService.CleanVersionString(wPkg.Version);
            }

            // 3. Check Registry Uninstall entries via regex
            if (!found && !string.IsNullOrWhiteSpace(item.RegistryMatchPattern))
            {
                var reg = registryApps.FirstOrDefault(r => Regex.IsMatch(r.DisplayName, item.RegistryMatchPattern, RegexOptions.IgnoreCase));
                if (reg is not null)
                {
                    found = true;
                    version = string.IsNullOrWhiteSpace(reg.DisplayVersion) ? "Installed" : AppDiscoveryService.CleanVersionString(reg.DisplayVersion);
                }
            }

            // 4. Check specific system file / DLL (e.g., DirectX d3dx9_43.dll, OpenAL32.dll, MSYS2)
            if (!found && !string.IsNullOrWhiteSpace(item.DetectFilePath) && File.Exists(item.DetectFilePath))
            {
                found = true;
                version = "Installed (System DLL)";
            }

            // 5. Check CLI executable in PATH
            if (!found && !string.IsNullOrWhiteSpace(item.DetectCommand))
            {
                var exe = ProcessRunner.FindExecutableInPath(item.DetectCommand);
                if (!string.IsNullOrWhiteSpace(exe))
                {
                    found = true;
                    version = "Installed (in PATH)";
                }
            }

            item.IsInstalled = found;
            item.DetectedVersion = found ? version : "Not installed";
            item.StatusMessage = found ? "Detected on this PC" : "Available to install";
            if (found) item.IsSelected = false;
        }
    }
}
