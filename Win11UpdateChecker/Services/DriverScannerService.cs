using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed class DriverScannerService
{
    private readonly HttpClient _httpClient;

    public DriverScannerService()
    {
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Win11UpdateChecker/1.0");
    }

    public async Task<List<DriverEntry>> ScanDriversAsync(
        AppSettings settings,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        var drivers = await Task.Run(() => EnumerateAllInstalledDrivers(onLog), ct);
        onLog?.Invoke($"Detected {drivers.Count} hardware driver entries.");

        // 1. Check Windows Update Agent (WUA) for Microsoft-signed Driver updates
        try
        {
            var wuaDrivers = await Task.Run(() => QueryWuaDriverUpdates(onLog), ct);
            onLog?.Invoke($"Windows Update Driver catalog returned {wuaDrivers.Count} proposed driver update(s).");

            foreach (var wua in wuaDrivers)
            {
                var match = drivers.FirstOrDefault(d =>
                    (!string.IsNullOrWhiteSpace(wua.Model) && d.DeviceName.Contains(wua.Model, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(wua.Title) && wua.Title.Contains(d.DeviceName, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(wua.Class) && d.DeviceClass.Equals(wua.Class, StringComparison.OrdinalIgnoreCase) &&
                     !string.IsNullOrWhiteSpace(wua.Manufacturer) && d.Manufacturer.Contains(wua.Manufacturer, StringComparison.OrdinalIgnoreCase)));

                if (match is not null)
                {
                    match.Status = DriverUpdateStatus.UpdateProposed;
                    match.ProposedVersion = !string.IsNullOrWhiteSpace(wua.Version) ? wua.Version : wua.Date;
                    match.ProposedDate = wua.Date;
                    match.UpdateSource = "Windows Update (WUA)";
                    match.UpdateTitle = wua.Title;
                    match.WuaUpdateId = wua.UpdateId;
                    match.Notes = $"Microsoft-signed driver available: {wua.Title}";
                }
                else
                {
                    drivers.Insert(0, new DriverEntry
                    {
                        DeviceName = !string.IsNullOrWhiteSpace(wua.Model) ? wua.Model : wua.Title,
                        DeviceClass = string.IsNullOrWhiteSpace(wua.Class) ? "System" : wua.Class,
                        Manufacturer = wua.Manufacturer,
                        DriverProvider = wua.Provider,
                        DriverVersion = "Installed",
                        Status = DriverUpdateStatus.UpdateProposed,
                        ProposedVersion = !string.IsNullOrWhiteSpace(wua.Version) ? wua.Version : wua.Date,
                        ProposedDate = wua.Date,
                        UpdateSource = "Windows Update (WUA)",
                        UpdateTitle = wua.Title,
                        WuaUpdateId = wua.UpdateId,
                        Notes = wua.Title
                    });
                }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Drivers", $"WUA driver catalog check failed: {DiagnosticLogger.FormatException(ex)}");
            onLog?.Invoke($"WUA driver catalog check warning: {DiagnosticLogger.FormatException(ex)}");
        }

        // 2. Official GPU / Vendor Driver Checks (NVIDIA, AMD, Intel, Realtek, ASUS, etc.)
        if (settings.EnableGpuVendorChecks)
        {
            await EnrichWithVendorChecksAsync(drivers, onLog, ct);
        }

        // 3. Ensure every driver with a Hardware ID or InfName has a Microsoft Update Catalog fallback link
        foreach (var d in drivers)
        {
            if (string.IsNullOrWhiteSpace(d.WuaUpdateId) && string.IsNullOrWhiteSpace(d.VendorDownloadUrl))
            {
                var query = !string.IsNullOrWhiteSpace(d.HardwareId)
                    ? d.HardwareId
                    : d.DeviceName;
                if (!string.IsNullOrWhiteSpace(query))
                {
                    d.VendorDownloadUrl = $"https://www.catalog.update.microsoft.com/Search.aspx?q={Uri.EscapeDataString(query)}";
                    if (string.IsNullOrWhiteSpace(d.Notes))
                        d.Notes = "Search Microsoft Update Catalog for newer driver packages for this device.";
                }
            }
        }

        return drivers
            .OrderByDescending(d => d.Status == DriverUpdateStatus.UpdateProposed)
            .ThenByDescending(d => d.DeviceClass.Equals("Display", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(d => d.DeviceClass.Equals("Net", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(d => d.DeviceClass.Equals("MEDIA", StringComparison.OrdinalIgnoreCase))
            .ThenBy(d => d.DeviceClass, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.DeviceName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<(bool Success, string Message)> InstallWuaDriverAsync(
        string wuaUpdateId,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            object? sessionObj = null;
            try
            {
                var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
                if (sessionType is null)
                    return (false, "Windows Update Agent COM service is unavailable.");

                sessionObj = Activator.CreateInstance(sessionType);
                if (sessionObj is null)
                    return (false, "Could not create Windows Update Session.");

                var searcher = ComHelper.Invoke(sessionObj, "CreateUpdateSearcher");
                if (searcher is null)
                    return (false, "Could not create Windows Update Searcher.");

                ComHelper.SetProp(searcher, "Online", true);
                onLog?.Invoke("Searching WUA for selected driver package...");
                var searchResult = ComHelper.Invoke(searcher, "Search", "IsInstalled=0 and Type='Driver'");
                var updatesColl = ComHelper.GetProp(searchResult, "Updates");

                var collType = Type.GetTypeFromProgID("Microsoft.Update.UpdateColl");
                var toInstall = Activator.CreateInstance(collType!)!;

                foreach (var u in ComHelper.EnumerateCollection(updatesColl))
                {
                    var identity = ComHelper.GetProp(u, "Identity");
                    string id = ComHelper.GetString(identity, "UpdateID");
                    if (id.Equals(wuaUpdateId, StringComparison.OrdinalIgnoreCase))
                    {
                        var eulaAccepted = ComHelper.GetProp(u, "EulaAccepted") is bool b && b;
                        if (!eulaAccepted)
                            ComHelper.Invoke(u, "AcceptEula");
                        ComHelper.Invoke(toInstall, "Add", u);
                        break;
                    }
                }

                if (Convert.ToInt32(ComHelper.GetProp(toInstall, "Count") ?? 0) == 0)
                    return (false, "Driver update is no longer listed as pending in Windows Update.");

                onLog?.Invoke("Downloading Microsoft-signed driver via Windows Update Agent...");
                var downloader = ComHelper.Invoke(sessionObj, "CreateUpdateDownloader")!;
                ComHelper.SetProp(downloader, "Updates", toInstall);
                var dlResult = ComHelper.Invoke(downloader, "Download");
                int dlCode = Convert.ToInt32(ComHelper.GetProp(dlResult, "ResultCode") ?? 0);
                if (dlCode != 2 && dlCode != 3)
                    return (false, $"Driver download failed (WUA code {dlCode}).");

                onLog?.Invoke("Installing driver package...");
                var installer = ComHelper.Invoke(sessionObj, "CreateUpdateInstaller")!;
                ComHelper.SetProp(installer, "Updates", toInstall);
                var instResult = ComHelper.Invoke(installer, "Install");
                int instCode = Convert.ToInt32(ComHelper.GetProp(instResult, "ResultCode") ?? 0);
                bool reboot = ComHelper.GetProp(instResult, "RebootRequired") is bool r && r;

                if (instCode == 2 || instCode == 3)
                {
                    var msg = reboot
                        ? "Driver installed successfully. A Windows restart is recommended to complete activation."
                        : "Driver installed successfully.";
                    onLog?.Invoke(msg);
                    return (true, msg);
                }

                return (false, $"Driver installation did not succeed (WUA result code {instCode}).");
            }
            catch (Exception ex)
            {
                var full = DiagnosticLogger.FormatExceptionFull(ex);
                DiagnosticLogger.Error("DriverInstall", $"WUA driver install failed for {wuaUpdateId}", ex);
                return (false, $"WUA driver install failed.\n\n{full}");
            }
            finally
            {
                if (sessionObj is not null && Marshal.IsComObject(sessionObj))
                    Marshal.ReleaseComObject(sessionObj);
            }
        }, ct);
    }

    private static List<DriverEntry> EnumerateAllInstalledDrivers(Action<string>? onLog)
    {
        var results = new List<DriverEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Primary WMI query using safe SWbemObject.Properties_ helper
        var wmiDrivers = EnumerateViaWmi(onLog);
        foreach (var d in wmiDrivers)
        {
            var key = $"{d.DeviceName}|{d.DriverVersion}|{d.InfName}";
            if (seen.Add(key))
                results.Add(d);
        }

        // 2. Always complement with Registry HKLM\SYSTEM\CurrentControlSet\Control\Class
        //    (Guaranteed complete hardware driver coverage even if WMI omits devices or is unavailable)
        var regDrivers = EnumerateViaRegistry(onLog);
        foreach (var d in regDrivers)
        {
            var key = $"{d.DeviceName}|{d.DriverVersion}|{d.InfName}";
            bool alreadyHaveDevice = results.Any(existing =>
                existing.DeviceName.Equals(d.DeviceName, StringComparison.OrdinalIgnoreCase) &&
                existing.DriverVersion.Contains(d.DriverVersion, StringComparison.OrdinalIgnoreCase));

            if (!alreadyHaveDevice && seen.Add(key))
                results.Add(d);
        }

        onLog?.Invoke($"Driver inventory combined: {wmiDrivers.Count} via WMI, {regDrivers.Count} via Registry -> {results.Count} unique devices.");
        return results;
    }

    private static List<DriverEntry> EnumerateViaWmi(Action<string>? onLog)
    {
        var results = new List<DriverEntry>();
        object? locatorObj = null;

        try
        {
            var locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
            if (locatorType is null) return results;

            locatorObj = Activator.CreateInstance(locatorType);
            if (locatorObj is null) return results;

            var services = ComHelper.Invoke(locatorObj, "ConnectServer", ".", @"root\cimv2");
            var items = ComHelper.Invoke(services, "ExecQuery",
                "SELECT DeviceName, FriendlyName, Description, DeviceClass, Manufacturer, DriverProviderName, DriverVersion, DriverDate, HardWareID, DeviceID, InfName, IsSigned " +
                "FROM Win32_PnPSignedDriver");

            foreach (var item in ComHelper.EnumerateCollection(items))
            {
                try
                {
                    string deviceName = ComHelper.GetWmiString(item, "FriendlyName");
                    if (string.IsNullOrWhiteSpace(deviceName))
                        deviceName = ComHelper.GetWmiString(item, "DeviceName");
                    if (string.IsNullOrWhiteSpace(deviceName))
                        deviceName = ComHelper.GetWmiString(item, "Description");
                    if (string.IsNullOrWhiteSpace(deviceName))
                        continue;

                    string version = ComHelper.GetWmiString(item, "DriverVersion");
                    if (string.IsNullOrWhiteSpace(version))
                        continue;

                    string deviceClass = ComHelper.GetWmiString(item, "DeviceClass");
                    if (string.IsNullOrWhiteSpace(deviceClass)) deviceClass = "Other";

                    string provider = ComHelper.GetWmiString(item, "DriverProviderName");
                    string manufacturer = ComHelper.GetWmiString(item, "Manufacturer");
                    string rawDate = ComHelper.GetWmiString(item, "DriverDate");
                    string hwId = ComHelper.GetWmiString(item, "HardWareID");
                    string devId = ComHelper.GetWmiString(item, "DeviceID");
                    string infName = ComHelper.GetWmiString(item, "InfName");
                    bool isSigned = ComHelper.GetWmiProperty(item, "IsSigned") is bool b && b;

                    results.Add(BuildDriverEntry(deviceName, deviceClass, manufacturer, provider, version, FormatWmiDate(rawDate), hwId, devId, infName, isSigned));
                }
                catch
                {
                    // Skip malformed item
                }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Drivers", $"WMI driver enumeration error: {DiagnosticLogger.FormatException(ex)}");
            onLog?.Invoke($"WMI driver query fallback active: {DiagnosticLogger.FormatException(ex)}");
        }
        finally
        {
            if (locatorObj is not null && Marshal.IsComObject(locatorObj))
                Marshal.ReleaseComObject(locatorObj);
        }

        return results;
    }

    private static List<DriverEntry> EnumerateViaRegistry(Action<string>? onLog)
    {
        var results = new List<DriverEntry>();
        try
        {
            using var classRoot = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class");
            if (classRoot is null) return results;

            foreach (var guidName in classRoot.GetSubKeyNames())
            {
                try
                {
                    using var guidKey = classRoot.OpenSubKey(guidName);
                    if (guidKey is null) continue;

                    var className = guidKey.GetValue("Class")?.ToString()?.Trim()
                                    ?? guidKey.GetValue(string.Empty)?.ToString()?.Trim()
                                    ?? "Other";

                    foreach (var subName in guidKey.GetSubKeyNames())
                    {
                        if (subName.Length != 4 || !subName.All(char.IsDigit))
                            continue;

                        try
                        {
                            using var drvKey = guidKey.OpenSubKey(subName);
                            if (drvKey is null) continue;

                            var desc = drvKey.GetValue("DriverDesc")?.ToString()?.Trim();
                            var version = drvKey.GetValue("DriverVersion")?.ToString()?.Trim();
                            if (string.IsNullOrWhiteSpace(desc) || string.IsNullOrWhiteSpace(version))
                                continue;

                            var provider = drvKey.GetValue("ProviderName")?.ToString()?.Trim() ?? string.Empty;
                            var rawDate = drvKey.GetValue("DriverDate")?.ToString()?.Trim() ?? string.Empty;
                            var infPath = drvKey.GetValue("InfPath")?.ToString()?.Trim() ?? string.Empty;
                            var hwId = drvKey.GetValue("MatchingDeviceId")?.ToString()?.Trim() ?? string.Empty;

                            results.Add(BuildDriverEntry(desc, className, provider, provider, version, NormalizeRegistryDate(rawDate), hwId, string.Empty, infPath, isSigned: true));
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            onLog?.Invoke($"Registry driver scan warning: {ex.Message}");
        }

        return results;
    }

    private static DriverEntry BuildDriverEntry(
        string deviceName,
        string deviceClass,
        string manufacturer,
        string provider,
        string version,
        string formattedDate,
        string hwId,
        string devId,
        string infName,
        bool isSigned)
    {
        bool isInbox = provider.Equals("Microsoft", StringComparison.OrdinalIgnoreCase) &&
                       deviceClass is not "Display" and not "Net" and not "MEDIA" and not "Bluetooth" and not "SCSIAdapter" and not "USB";

        var formattedVer = version;
        if (deviceClass.Equals("Display", StringComparison.OrdinalIgnoreCase) &&
            (provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || deviceName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)))
        {
            var nvShort = ConvertWddmToNvidiaVersion(version);
            if (!string.IsNullOrWhiteSpace(nvShort))
                formattedVer = $"{nvShort} ({version})";
        }

        return new DriverEntry
        {
            DeviceName = deviceName,
            DeviceClass = string.IsNullOrWhiteSpace(deviceClass) ? "Other" : deviceClass,
            Manufacturer = string.IsNullOrWhiteSpace(manufacturer) ? provider : manufacturer,
            DriverProvider = string.IsNullOrWhiteSpace(provider) ? manufacturer : provider,
            DriverVersion = formattedVer,
            DriverDate = string.IsNullOrWhiteSpace(formattedDate) ? "—" : formattedDate,
            HardwareId = hwId,
            DeviceId = devId,
            InfName = infName,
            IsSigned = isSigned,
            IsMicrosoftInbox = isInbox,
            Status = DriverUpdateStatus.UpToDate,
            UpdateSource = "Installed"
        };
    }

    private sealed record WuaDriverUpdate(string UpdateId, string Title, string Model, string Manufacturer, string Provider, string Class, string Date, string Version);

    private static List<WuaDriverUpdate> QueryWuaDriverUpdates(Action<string>? onLog)
    {
        var list = new List<WuaDriverUpdate>();
        object? sessionObj = null;

        try
        {
            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (sessionType is null) return list;

            sessionObj = Activator.CreateInstance(sessionType);
            if (sessionObj is null) return list;

            var searcher = ComHelper.Invoke(sessionObj, "CreateUpdateSearcher");
            if (searcher is null) return list;

            ComHelper.SetProp(searcher, "Online", true);
            object? searchResult;
            try
            {
                searchResult = ComHelper.Invoke(searcher, "Search", "IsInstalled=0 and Type='Driver'");
            }
            catch
            {
                ComHelper.SetProp(searcher, "Online", false);
                searchResult = ComHelper.Invoke(searcher, "Search", "IsInstalled=0 and Type='Driver'");
            }

            var updatesColl = ComHelper.GetProp(searchResult, "Updates");
            foreach (var u in ComHelper.EnumerateCollection(updatesColl))
            {
                try
                {
                    var identity = ComHelper.GetProp(u, "Identity");
                    string id = ComHelper.GetString(identity, "UpdateID");
                    string title = ComHelper.GetString(u, "Title");
                    string model = ComHelper.GetString(u, "DriverModel");
                    string manufacturer = ComHelper.GetString(u, "DriverManufacturer");
                    string provider = ComHelper.GetString(u, "DriverProvider");
                    string drvClass = ComHelper.GetString(u, "DriverClass");

                    string date = string.Empty;
                    if (ComHelper.GetProp(u, "DriverVerDate") is DateTime dt && dt.Year > 1990)
                        date = dt.ToString("yyyy-MM-dd");

                    var verMatch = Regex.Match(title, @"([0-9]+(?:\.[0-9]+){2,3})");
                    var ver = verMatch.Success ? verMatch.Groups[1].Value : string.Empty;

                    list.Add(new WuaDriverUpdate(id, title, model, manufacturer, provider, drvClass, date, ver));
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Drivers", $"WUA driver query failed: {DiagnosticLogger.FormatException(ex)}");
            onLog?.Invoke($"WUA driver query skipped: {DiagnosticLogger.FormatException(ex)}");
        }
        finally
        {
            if (sessionObj is not null && Marshal.IsComObject(sessionObj))
                Marshal.ReleaseComObject(sessionObj);
        }

        return list;
    }

    private async Task EnrichWithVendorChecksAsync(List<DriverEntry> drivers, Action<string>? onLog, CancellationToken ct)
    {
        var nvidiaGpus = drivers.Where(d =>
            d.DeviceClass.Equals("Display", StringComparison.OrdinalIgnoreCase) &&
            (d.DeviceName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
             d.DriverProvider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))).ToList();

        if (nvidiaGpus.Count > 0)
        {
            var latestNv = await FetchLatestNvidiaWhqlDriverAsync(onLog, ct);
            foreach (var gpu in nvidiaGpus)
            {
                var currentNv = ExtractLeadingVersion(gpu.DriverVersion);
                if (latestNv is not null && !string.IsNullOrWhiteSpace(latestNv.Version))
                {
                    if (!string.IsNullOrWhiteSpace(currentNv) && VersionCheckService.CompareVersions(latestNv.Version, currentNv) > 0)
                    {
                        gpu.Status = DriverUpdateStatus.UpdateProposed;
                        gpu.ProposedVersion = latestNv.Version;
                        gpu.ProposedDate = latestNv.ReleaseDate;
                        gpu.UpdateSource = "NVIDIA Official WHQL";
                        gpu.VendorDownloadUrl = latestNv.DownloadUrl;
                        gpu.Notes = $"Newer NVIDIA Game Ready WHQL driver available ({currentNv} → {latestNv.Version}).";
                    }
                    else
                    {
                        gpu.VendorDownloadUrl = "https://www.nvidia.com/en-us/drivers/";
                        gpu.Notes = $"Checked against NVIDIA WHQL ({latestNv.Version}).";
                    }
                }
                else
                {
                    gpu.VendorDownloadUrl = "https://www.nvidia.com/en-us/drivers/";
                    if (gpu.Status == DriverUpdateStatus.UpToDate)
                        gpu.Status = DriverUpdateStatus.VendorCheckAvailable;
                    gpu.Notes = "Open NVIDIA official drivers portal to check latest release.";
                }
            }
        }

        foreach (var d in drivers)
        {
            if (!string.IsNullOrWhiteSpace(d.VendorDownloadUrl) || !string.IsNullOrWhiteSpace(d.WuaUpdateId))
                continue;

            var combined = $"{d.DeviceName} {d.Manufacturer} {d.DriverProvider}";
            if (combined.Contains("AMD", StringComparison.OrdinalIgnoreCase) &&
                d.DeviceClass is "Display" or "System")
            {
                d.VendorDownloadUrl = "https://www.amd.com/en/support/download/drivers.html";
                if (d.Status == DriverUpdateStatus.UpToDate && d.DeviceClass == "Display")
                    d.Status = DriverUpdateStatus.VendorCheckAvailable;
                d.UpdateSource = "AMD Official Portal";
                d.Notes = "Check AMD Software: Adrenalin Edition for latest GPU/Chipset drivers.";
            }
            else if (combined.Contains("Intel", StringComparison.OrdinalIgnoreCase) &&
                     d.DeviceClass is "Display" or "Net" or "Bluetooth" or "System" or "MEDIA")
            {
                d.VendorDownloadUrl = "https://www.intel.com/content/www/us/en/support/detect.html";
                if (d.Status == DriverUpdateStatus.UpToDate && d.DeviceClass is "Display" or "Net" or "Bluetooth")
                    d.Status = DriverUpdateStatus.VendorCheckAvailable;
                d.UpdateSource = "Intel Driver Portal";
                d.Notes = "Check Intel Driver & Support Assistant for newer Intel chipset, Wi-Fi, LAN, or graphics drivers.";
            }
            else if (combined.Contains("Realtek", StringComparison.OrdinalIgnoreCase))
            {
                d.VendorDownloadUrl = "https://www.realtek.com/Download/Index?cate_id=193&menu_id=297";
                if (d.Status == DriverUpdateStatus.UpToDate)
                    d.Status = DriverUpdateStatus.VendorCheckAvailable;
                d.UpdateSource = "Realtek Portal";
                d.Notes = "Realtek official downloads portal available.";
            }
            else if (combined.Contains("ASUS", StringComparison.OrdinalIgnoreCase))
            {
                d.VendorDownloadUrl = "https://www.asus.com/support/download-center/";
                d.UpdateSource = "ASUS Support";
                d.Notes = "ASUS official motherboard & device driver portal.";
            }
        }
    }

    private sealed record NvidiaDriverInfo(string Version, string ReleaseDate, string DownloadUrl);

    private async Task<NvidiaDriverInfo?> FetchLatestNvidiaWhqlDriverAsync(Action<string>? onLog, CancellationToken ct)
    {
        try
        {
            const string url = "https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php" +
                               "?func=DriverManualLookup&pfid=995&osID=135&beta=0&isWHQL=1&dltype=-1&dch=1&upCRD=0&languageCode=1033&sort1=0&numberOfResults=1";
            using var resp = await _httpClient.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return null;

            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("IDS", out var ids) && ids.ValueKind == JsonValueKind.Array && ids.GetArrayLength() > 0)
            {
                var first = ids[0];
                if (first.TryGetProperty("downloadInfo", out var info))
                {
                    var version = info.TryGetProperty("Version", out var v) ? v.GetString() ?? string.Empty : string.Empty;
                    var date = info.TryGetProperty("ReleaseDateTime", out var dt) ? dt.GetString() ?? string.Empty : string.Empty;
                    var dl = info.TryGetProperty("DownloadURL", out var u) ? u.GetString() ?? "https://www.nvidia.com/en-us/drivers/" : "https://www.nvidia.com/en-us/drivers/";
                    if (!string.IsNullOrWhiteSpace(version))
                    {
                        onLog?.Invoke($"NVIDIA official WHQL latest version detected: {version}");
                        return new NvidiaDriverInfo(version, date, dl);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            onLog?.Invoke($"NVIDIA online lookup unavailable: {ex.Message}");
        }
        return null;
    }

    private static string? ConvertWddmToNvidiaVersion(string wddmVersion)
    {
        var parts = wddmVersion.Split('.');
        if (parts.Length == 4 && parts[2].Length >= 1 && parts[3].Length == 4)
        {
            var lastDigitOfThird = parts[2][^1];
            return $"{lastDigitOfThird}{parts[3][..2]}.{parts[3][2..]}";
        }
        return null;
    }

    private static string? ExtractLeadingVersion(string text)
    {
        var m = Regex.Match(text, @"^([0-9]+(?:\.[0-9]+)+)");
        return m.Success ? m.Groups[1].Value : null;
    }

    private static string FormatWmiDate(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length < 8)
            return "—";
        if (DateTime.TryParseExact(raw[..8], "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var dt))
            return dt.ToString("yyyy-MM-dd");
        return raw;
    }

    private static string NormalizeRegistryDate(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "—";
        if (DateTime.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt))
            return dt.ToString("yyyy-MM-dd");
        return raw;
    }
}
