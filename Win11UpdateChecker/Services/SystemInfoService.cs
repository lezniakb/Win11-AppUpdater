using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed class SystemInfoService
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    public async Task<SystemInfoReport> CollectSystemInfoAsync(Action<string>? onLog = null, CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var sections = new List<SystemInfoSection>();
            object? locatorObj = null;
            object? wmiServices = null;

            try
            {
                var locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
                if (locatorType is not null)
                {
                    locatorObj = Activator.CreateInstance(locatorType);
                    if (locatorObj is not null)
                        wmiServices = ComHelper.Invoke(locatorObj, "ConnectServer", ".", @"root\cimv2");
                }
            }
            catch (Exception ex)
            {
                onLog?.Invoke($"WMI SystemInfo fallback to Registry/Win32: {ex.Message}");
            }

            try
            {
                var osSection = BuildOsSection(wmiServices);
                var cpuSection = BuildCpuSection(wmiServices);
                var gpuSection = BuildGpuSection(wmiServices);
                var ramSection = BuildRamSection(wmiServices);
                var boardSection = BuildMotherboardSection(wmiServices);
                var storageSection = BuildStorageSection(wmiServices);
                var networkSection = BuildNetworkSection();
                var audioSection = BuildAudioSection(wmiServices);

                sections.Add(osSection);
                sections.Add(cpuSection);
                sections.Add(gpuSection);
                sections.Add(ramSection);
                sections.Add(boardSection);
                sections.Add(storageSection);
                sections.Add(networkSection);
                if (audioSection.Items.Count > 0)
                    sections.Add(audioSection);

                var fullText = FormatFullReport(sections);
                var shortText = BuildShortSummary(osSection, cpuSection, gpuSection, ramSection, boardSection);

                return new SystemInfoReport
                {
                    CapturedAt = DateTime.Now,
                    Sections = sections,
                    PlainTextReport = fullText,
                    ShortSummary = shortText
                };
            }
            finally
            {
                if (locatorObj is not null && Marshal.IsComObject(locatorObj))
                    Marshal.ReleaseComObject(locatorObj);
            }
        }, ct);
    }

    private static List<object> QueryWmi(object? services, string wql)
    {
        if (services is null) return new List<object>();
        try
        {
            var res = ComHelper.Invoke(services, "ExecQuery", wql);
            return ComHelper.EnumerateCollection(res);
        }
        catch
        {
            return new List<object>();
        }
    }

    private static SystemInfoSection BuildOsSection(object? wmi)
    {
        var s = new SystemInfoSection { Title = "Operating System", Icon = "🪟" };
        string edition = "Windows 11";
        string displayVersion = string.Empty;
        string build = Environment.OSVersion.Version.Build.ToString();
        string ubr = string.Empty;

        try
        {
            using var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (cv is not null)
            {
                edition = cv.GetValue("ProductName")?.ToString() ?? edition;
                if (Environment.OSVersion.Version.Build >= 22000 && edition.Contains("Windows 10"))
                    edition = edition.Replace("Windows 10", "Windows 11");
                displayVersion = cv.GetValue("DisplayVersion")?.ToString() ?? string.Empty;
                build = cv.GetValue("CurrentBuildNumber")?.ToString() ?? build;
                ubr = cv.GetValue("UBR")?.ToString() ?? string.Empty;
            }
        }
        catch { }

        var osItems = QueryWmi(wmi, "SELECT Caption, OSArchitecture, InstallDate, LastBootUpTime FROM Win32_OperatingSystem");
        if (osItems.Count > 0)
        {
            var caption = ComHelper.GetWmiString(osItems[0], "Caption");
            if (!string.IsNullOrWhiteSpace(caption)) edition = caption;
        }

        var fullBuild = string.IsNullOrWhiteSpace(ubr) ? build : $"{build}.{ubr}";
        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var uptimeStr = $"{(int)uptime.TotalDays}d {uptime.Hours}h {uptime.Minutes}m";

        bool? secureBoot = null;
        try
        {
            using var sb = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
            if (sb?.GetValue("UEFISecureBootEnabled") is int sbVal)
                secureBoot = sbVal == 1;
        }
        catch { }

        s.Items.Add(new SystemSpecItem { Label = "OS Edition", Value = edition });
        if (!string.IsNullOrWhiteSpace(displayVersion))
            s.Items.Add(new SystemSpecItem { Label = "Release Version", Value = displayVersion });
        s.Items.Add(new SystemSpecItem { Label = "OS Build", Value = fullBuild });
        s.Items.Add(new SystemSpecItem { Label = "Architecture", Value = RuntimeInformation.OSArchitecture.ToString() });
        s.Items.Add(new SystemSpecItem { Label = "Computer Name", Value = Environment.MachineName });
        s.Items.Add(new SystemSpecItem { Label = "System Uptime", Value = uptimeStr });
        s.Items.Add(new SystemSpecItem { Label = "UEFI Secure Boot", Value = secureBoot.HasValue ? (secureBoot.Value ? "Enabled" : "Disabled") : "Unknown" });
        s.Items.Add(new SystemSpecItem { Label = ".NET Runtime", Value = RuntimeInformation.FrameworkDescription });
        return s;
    }

    private static SystemInfoSection BuildCpuSection(object? wmi)
    {
        var s = new SystemInfoSection { Title = "Processor (CPU)", Icon = "🧠" };
        var cpus = QueryWmi(wmi, "SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, SocketDesignation, L2CacheSize, L3CacheSize, VirtualizationFirmwareEnabled FROM Win32_Processor");

        if (cpus.Count > 0)
        {
            foreach (var cpu in cpus)
            {
                var name = ComHelper.GetWmiString(cpu, "Name");
                var cores = ComHelper.GetWmiString(cpu, "NumberOfCores");
                var threads = ComHelper.GetWmiString(cpu, "NumberOfLogicalProcessors");
                var maxMhz = ComHelper.GetWmiProperty(cpu, "MaxClockSpeed");
                var socket = ComHelper.GetWmiString(cpu, "SocketDesignation");
                var l2 = ComHelper.GetWmiProperty(cpu, "L2CacheSize");
                var l3 = ComHelper.GetWmiProperty(cpu, "L3CacheSize");
                var virt = ComHelper.GetWmiProperty(cpu, "VirtualizationFirmwareEnabled");

                s.Items.Add(new SystemSpecItem { Label = "Model", Value = name });
                s.Items.Add(new SystemSpecItem { Label = "Cores / Threads", Value = $"{cores} Cores / {threads} Logical Processors" });
                if (maxMhz is not null && double.TryParse(maxMhz.ToString(), out var mhz))
                    s.Items.Add(new SystemSpecItem { Label = "Base / Max Clock", Value = $"{mhz:0} MHz ({mhz / 1000.0:0.00} GHz)" });
                if (!string.IsNullOrWhiteSpace(socket))
                    s.Items.Add(new SystemSpecItem { Label = "Socket", Value = socket });
                if (l2 is not null && l3 is not null)
                    s.Items.Add(new SystemSpecItem { Label = "Cache (L2 / L3)", Value = $"{FormatKb(l2)} / {FormatKb(l3)}" });
                if (virt is bool vb)
                    s.Items.Add(new SystemSpecItem { Label = "Hardware Virtualization", Value = vb ? "Enabled" : "Disabled" });
            }
        }
        else
        {
            // Registry fallback
            try
            {
                using var cpuKey = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                var name = cpuKey?.GetValue("ProcessorNameString")?.ToString()?.Trim() ?? "Unknown CPU";
                var mhz = cpuKey?.GetValue("~MHz")?.ToString() ?? string.Empty;
                s.Items.Add(new SystemSpecItem { Label = "Model", Value = name });
                s.Items.Add(new SystemSpecItem { Label = "Logical Processors", Value = Environment.ProcessorCount.ToString() });
                if (!string.IsNullOrWhiteSpace(mhz))
                    s.Items.Add(new SystemSpecItem { Label = "Clock Speed", Value = $"{mhz} MHz" });
            }
            catch { }
        }

        return s;
    }

    private static SystemInfoSection BuildGpuSection(object? wmi)
    {
        var s = new SystemInfoSection { Title = "Graphics (GPU)", Icon = "🎮" };

        // Read accurate 64-bit VRAM from Registry Display class (WMI AdapterRAM caps at 4 GB!)
        var regVramMap = ReadRegistryGpuInfo();

        var gpus = QueryWmi(wmi, "SELECT Name, DriverVersion, DriverDate, AdapterRAM, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate, VideoProcessor FROM Win32_VideoController");
        if (gpus.Count > 0)
        {
            int idx = 1;
            foreach (var gpu in gpus)
            {
                var name = ComHelper.GetWmiString(gpu, "Name");
                if (string.IsNullOrWhiteSpace(name)) continue;

                var drvVer = ComHelper.GetWmiString(gpu, "DriverVersion");
                var drvDate = ComHelper.GetWmiString(gpu, "DriverDate");
                var w = ComHelper.GetWmiProperty(gpu, "CurrentHorizontalResolution");
                var h = ComHelper.GetWmiProperty(gpu, "CurrentVerticalResolution");
                var hz = ComHelper.GetWmiProperty(gpu, "CurrentRefreshRate");

                ulong vramBytes = 0;
                if (regVramMap.TryGetValue(name, out var regGpu) && regGpu.VramBytes > 0)
                    vramBytes = regGpu.VramBytes;
                else if (ComHelper.GetWmiProperty(gpu, "AdapterRAM") is object ramObj && ulong.TryParse(ramObj.ToString(), out var wmiRam))
                    vramBytes = wmiRam;

                var prefix = gpus.Count > 1 ? $"GPU #{idx} " : string.Empty;
                s.Items.Add(new SystemSpecItem { Label = $"{prefix}Adapter", Value = name });
                if (vramBytes > 0)
                    s.Items.Add(new SystemSpecItem { Label = $"{prefix}VRAM", Value = FormatBytes((long)vramBytes) });
                if (!string.IsNullOrWhiteSpace(drvVer))
                    s.Items.Add(new SystemSpecItem { Label = $"{prefix}Driver Version", Value = FormatGpuDriverVersion(name, drvVer) });
                if (drvDate.Length >= 8)
                    s.Items.Add(new SystemSpecItem { Label = $"{prefix}Driver Date", Value = $"{drvDate[..4]}-{drvDate[4..6]}-{drvDate[6..8]}" });
                if (w is not null && h is not null && Convert.ToInt32(w) > 0)
                    s.Items.Add(new SystemSpecItem { Label = $"{prefix}Display Mode", Value = $"{w} × {h} @ {hz ?? 60} Hz" });
                idx++;
            }
        }
        else if (regVramMap.Count > 0)
        {
            foreach (var kvp in regVramMap)
            {
                s.Items.Add(new SystemSpecItem { Label = "Adapter", Value = kvp.Key });
                if (kvp.Value.VramBytes > 0)
                    s.Items.Add(new SystemSpecItem { Label = "VRAM", Value = FormatBytes((long)kvp.Value.VramBytes) });
                if (!string.IsNullOrWhiteSpace(kvp.Value.DriverVersion))
                    s.Items.Add(new SystemSpecItem { Label = "Driver Version", Value = FormatGpuDriverVersion(kvp.Key, kvp.Value.DriverVersion) });
            }
        }

        return s;
    }

    private static SystemInfoSection BuildRamSection(object? wmi)
    {
        var s = new SystemInfoSection { Title = "Memory (RAM)", Icon = "⚡" };

        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            var used = mem.ullTotalPhys - mem.ullAvailPhys;
            s.Items.Add(new SystemSpecItem { Label = "Total Physical RAM", Value = FormatBytes((long)mem.ullTotalPhys) });
            s.Items.Add(new SystemSpecItem { Label = "In Use / Available", Value = $"{FormatBytes((long)used)} used ({mem.dwMemoryLoad}%) · {FormatBytes((long)mem.ullAvailPhys)} free" });
            s.Items.Add(new SystemSpecItem { Label = "Pagefile / Commit", Value = $"{FormatBytes((long)(mem.ullTotalPageFile - mem.ullAvailPageFile))} / {FormatBytes((long)mem.ullTotalPageFile)}" });
        }

        var dimms = QueryWmi(wmi, "SELECT DeviceLocator, Capacity, ConfiguredClockSpeed, Speed, Manufacturer, PartNumber FROM Win32_PhysicalMemory");
        int slotIdx = 1;
        foreach (var d in dimms)
        {
            var capObj = ComHelper.GetWmiProperty(d, "Capacity");
            long cap = capObj is not null && long.TryParse(capObj.ToString(), out var c) ? c : 0;
            var speed = ComHelper.GetWmiString(d, "ConfiguredClockSpeed");
            if (string.IsNullOrWhiteSpace(speed) || speed == "0")
                speed = ComHelper.GetWmiString(d, "Speed");
            var mfg = ComHelper.GetWmiString(d, "Manufacturer");
            var part = ComHelper.GetWmiString(d, "PartNumber");
            var loc = ComHelper.GetWmiString(d, "DeviceLocator");

            var label = string.IsNullOrWhiteSpace(loc) ? $"DIMM #{slotIdx}" : $"Slot {loc}";
            var details = $"{FormatBytes(cap)} @ {speed} MT/s" +
                          (!string.IsNullOrWhiteSpace(mfg) ? $" · {mfg}" : "") +
                          (!string.IsNullOrWhiteSpace(part) ? $" ({part})" : "");
            s.Items.Add(new SystemSpecItem { Label = label, Value = details });
            slotIdx++;
        }

        return s;
    }

    private static SystemInfoSection BuildMotherboardSection(object? wmi)
    {
        var s = new SystemInfoSection { Title = "Motherboard & BIOS", Icon = "🧩" };

        string mfg = string.Empty, product = string.Empty, biosVer = string.Empty, biosDate = string.Empty;
        try
        {
            using var b = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            if (b is not null)
            {
                mfg = b.GetValue("BaseBoardManufacturer")?.ToString()?.Trim() ?? string.Empty;
                product = b.GetValue("BaseBoardProduct")?.ToString()?.Trim() ?? string.Empty;
                biosVer = b.GetValue("BIOSVersion")?.ToString()?.Trim() ?? string.Empty;
                biosDate = b.GetValue("BIOSReleaseDate")?.ToString()?.Trim() ?? string.Empty;
            }
        }
        catch { }

        var boards = QueryWmi(wmi, "SELECT Manufacturer, Product, Version FROM Win32_BaseBoard");
        if (boards.Count > 0)
        {
            var wm = ComHelper.GetWmiString(boards[0], "Manufacturer");
            var wp = ComHelper.GetWmiString(boards[0], "Product");
            if (!string.IsNullOrWhiteSpace(wm)) mfg = wm;
            if (!string.IsNullOrWhiteSpace(wp)) product = wp;
        }

        var biosList = QueryWmi(wmi, "SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS");
        if (biosList.Count > 0)
        {
            var bv = ComHelper.GetWmiString(biosList[0], "SMBIOSBIOSVersion");
            if (!string.IsNullOrWhiteSpace(bv)) biosVer = bv;
        }

        s.Items.Add(new SystemSpecItem { Label = "Manufacturer", Value = string.IsNullOrWhiteSpace(mfg) ? "Unknown" : mfg });
        s.Items.Add(new SystemSpecItem { Label = "Model", Value = string.IsNullOrWhiteSpace(product) ? "Unknown" : product });
        s.Items.Add(new SystemSpecItem { Label = "BIOS Version", Value = string.IsNullOrWhiteSpace(biosVer) ? "Unknown" : biosVer });
        if (!string.IsNullOrWhiteSpace(biosDate))
            s.Items.Add(new SystemSpecItem { Label = "BIOS Release Date", Value = biosDate });

        return s;
    }

    private static SystemInfoSection BuildStorageSection(object? wmi)
    {
        var s = new SystemInfoSection { Title = "Storage Drives & Volumes", Icon = "💾" };

        var disks = QueryWmi(wmi, "SELECT Model, InterfaceType, Size, MediaType FROM Win32_DiskDrive");
        int dIdx = 1;
        foreach (var disk in disks)
        {
            var model = ComHelper.GetWmiString(disk, "Model");
            var iface = ComHelper.GetWmiString(disk, "InterfaceType");
            var sizeObj = ComHelper.GetWmiProperty(disk, "Size");
            long size = sizeObj is not null && long.TryParse(sizeObj.ToString(), out var sz) ? sz : 0;
            s.Items.Add(new SystemSpecItem
            {
                Label = $"Physical Disk #{dIdx}",
                Value = $"{model} ({FormatBytes(size)}{(string.IsNullOrWhiteSpace(iface) ? "" : $" · {iface}")})"
            });
            dIdx++;
        }

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady))
        {
            try
            {
                long total = drive.TotalSize;
                long free = drive.AvailableFreeSpace;
                long used = total - free;
                double pct = total > 0 ? (double)used / total * 100.0 : 0;
                var volLabel = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Local Disk" : drive.VolumeLabel;
                s.Items.Add(new SystemSpecItem
                {
                    Label = $"Volume {drive.Name.TrimEnd('\\')} ({volLabel})",
                    Value = $"{FormatBytes(free)} free of {FormatBytes(total)} ({pct:0.0}% used) · {drive.DriveFormat}"
                });
            }
            catch { }
        }

        return s;
    }

    private static SystemInfoSection BuildNetworkSection()
    {
        var s = new SystemInfoSection { Title = "Network Adapters", Icon = "🌐" };
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel))
            {
                var props = nic.GetIPProperties();
                var ipv4 = props.UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "—";
                var speed = nic.Speed > 0 ? FormatLinkSpeed(nic.Speed) : "Unknown";
                var mac = string.Join(":", nic.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")));

                s.Items.Add(new SystemSpecItem
                {
                    Label = nic.Name,
                    Value = $"{nic.Description} · {speed} · IPv4: {ipv4}" + (string.IsNullOrWhiteSpace(mac) ? "" : $" · MAC: {mac}")
                });
            }
        }
        catch { }

        if (s.Items.Count == 0)
            s.Items.Add(new SystemSpecItem { Label = "Status", Value = "No active network adapters detected." });

        return s;
    }

    private static SystemInfoSection BuildAudioSection(object? wmi)
    {
        var s = new SystemInfoSection { Title = "Audio Devices", Icon = "🔊" };
        var audio = QueryWmi(wmi, "SELECT Name, Manufacturer, Status FROM Win32_SoundDevice");
        int idx = 1;
        foreach (var a in audio)
        {
            var name = ComHelper.GetWmiString(a, "Name");
            if (string.IsNullOrWhiteSpace(name)) continue;
            s.Items.Add(new SystemSpecItem { Label = $"Audio #{idx}", Value = name });
            idx++;
        }
        return s;
    }

    private sealed record RegGpuEntry(ulong VramBytes, string DriverVersion);

    private static Dictionary<string, RegGpuEntry> ReadRegistryGpuInfo()
    {
        var map = new Dictionary<string, RegGpuEntry>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (key is null) return map;

            foreach (var sub in key.GetSubKeyNames())
            {
                if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                try
                {
                    using var gpuKey = key.OpenSubKey(sub);
                    if (gpuKey is null) continue;
                    var desc = gpuKey.GetValue("DriverDesc")?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(desc)) continue;

                    ulong vram = 0;
                    var qw = gpuKey.GetValue("HardwareInformation.qwMemorySize");
                    if (qw is long l && l > 0) vram = (ulong)l;
                    else if (qw is ulong ul && ul > 0) vram = ul;
                    else if (gpuKey.GetValue("HardwareInformation.MemorySize") is byte[] bytes && bytes.Length >= 4)
                        vram = BitConverter.ToUInt32(bytes, 0);

                    var drv = gpuKey.GetValue("DriverVersion")?.ToString()?.Trim() ?? string.Empty;
                    map[desc] = new RegGpuEntry(vram, drv);
                }
                catch { }
            }
        }
        catch { }
        return map;
    }

    private static string FormatGpuDriverVersion(string gpuName, string wddm)
    {
        if (gpuName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
        {
            var parts = wddm.Split('.');
            if (parts.Length == 4 && parts[2].Length >= 1 && parts[3].Length == 4)
            {
                return $"{parts[2][^1]}{parts[3][..2]}.{parts[3][2..]} ({wddm})";
            }
        }
        return wddm;
    }

    private static string FormatFullReport(List<SystemInfoSection> sections)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== Windows 11 System Information ===");
        sb.AppendLine($"Captured: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine();

        foreach (var sec in sections)
        {
            sb.AppendLine($"[{sec.Title}]");
            foreach (var item in sec.Items)
                sb.AppendLine($"  {item.Label}: {item.Value}");
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    private static string BuildShortSummary(
        SystemInfoSection os, SystemInfoSection cpu, SystemInfoSection gpu, SystemInfoSection ram, SystemInfoSection board)
    {
        string First(SystemInfoSection s, string key) => s.Items.FirstOrDefault(i => i.Label.Contains(key, StringComparison.OrdinalIgnoreCase))?.Value ?? "Unknown";
        return $"OS: {First(os, "Edition")} ({First(os, "Build")})\r\n" +
               $"CPU: {First(cpu, "Model")}\r\n" +
               $"GPU: {First(gpu, "Adapter")} ({First(gpu, "VRAM")})\r\n" +
               $"RAM: {First(ram, "Total")}\r\n" +
               $"Motherboard: {First(board, "Manufacturer")} {First(board, "Model")} (BIOS {First(board, "BIOS Version")})";
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 B";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double val = bytes;
        int idx = 0;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024;
            idx++;
        }
        return $"{val:0.##} {units[idx]}";
    }

    private static string FormatKb(object kbObj)
    {
        if (long.TryParse(kbObj.ToString(), out var kb))
            return kb >= 1024 ? $"{kb / 1024.0:0.#} MB" : $"{kb} KB";
        return kbObj.ToString() ?? "—";
    }

    private static string FormatLinkSpeed(long bitsPerSec)
    {
        if (bitsPerSec >= 1_000_000_000) return $"{bitsPerSec / 1_000_000_000.0:0.#} Gbps";
        if (bitsPerSec >= 1_000_000) return $"{bitsPerSec / 1_000_000.0:0} Mbps";
        return $"{bitsPerSec / 1000.0:0} Kbps";
    }
}
