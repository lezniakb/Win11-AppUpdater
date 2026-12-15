using System.Runtime.InteropServices;
using Microsoft.Win32;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed record RestorePointResult(bool Success, string Message, long SequenceNumber = 0);

public sealed class RestorePointService
{
    private const int BEGIN_SYSTEM_CHANGE = 100;
    private const int END_SYSTEM_CHANGE = 101;
    private const int APPLICATION_INSTALL = 0;
    private const int DEVICE_DRIVER_INSTALL = 10;
    private const int MODIFY_SETTINGS = 12;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    private struct RESTOREPOINTINFOW
    {
        public int dwEventType;
        public int dwRestorePtType;
        public long llSequenceNumber;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szDescription;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct STATEMGRSTATUS
    {
        public int nStatus;
        public long llSequenceNumber;
    }

    [DllImport("srclient.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SRSetRestorePointW(ref RESTOREPOINTINFOW pRestorePtSpec, out STATEMGRSTATUS pSMgrStatus);

    public async Task<List<RestorePointInfo>> GetExistingRestorePointsAsync(CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var list = new List<RestorePointInfo>();
            object? locatorObj = null;
            try
            {
                var locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
                if (locatorType is null) return list;
                locatorObj = Activator.CreateInstance(locatorType);
                if (locatorObj is null) return list;

                var services = ComHelper.Invoke(locatorObj, "ConnectServer", ".", @"root\default");
                var items = ComHelper.Invoke(services, "ExecQuery", "SELECT SequenceNumber, Description, CreationTime, RestorePointType FROM SystemRestore");

                foreach (var item in ComHelper.EnumerateCollection(items))
                {
                    try
                    {
                        var seqObj = ComHelper.GetWmiProperty(item, "SequenceNumber");
                        if (seqObj is null) continue;
                        int seq = Convert.ToInt32(seqObj);
                        string desc = ComHelper.GetWmiString(item, "Description");
                        string rawTime = ComHelper.GetWmiString(item, "CreationTime");
                        int typeCode = Convert.ToInt32(ComHelper.GetWmiProperty(item, "RestorePointType") ?? 0);

                        DateTime created = DateTime.MinValue;
                        if (rawTime.Length >= 14 &&
                            DateTime.TryParseExact(rawTime[..14], "yyyyMMddHHmmss", null, System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed))
                        {
                            created = parsed.ToLocalTime();
                        }

                        string typeName = typeCode switch
                        {
                            0 => "Application Install",
                            1 => "Application Uninstall",
                            10 => "Device Driver Install",
                            12 => "Modify Settings",
                            _ => $"Type {typeCode}"
                        };

                        list.Add(new RestorePointInfo
                        {
                            SequenceNumber = seq,
                            Description = desc,
                            CreatedAt = created,
                            RestorePointType = typeName
                        });
                    }
                    catch { }
                }
            }
            catch
            {
                // System Restore WMI class may be empty or disabled
            }
            finally
            {
                if (locatorObj is not null && Marshal.IsComObject(locatorObj))
                    Marshal.ReleaseComObject(locatorObj);
            }

            return list.OrderByDescending(r => r.SequenceNumber).ToList();
        }, ct);
    }

    public async Task<RestorePointResult> CreateRestorePointAsync(
        string description,
        bool isDriverUpdate,
        bool bypass24HourLimit,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            const string regPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
            const string freqValName = "SystemRestorePointCreationFrequency";
            object? previousFreqValue = null;
            bool modifiedReg = false;

            try
            {
                if (bypass24HourLimit)
                {
                    try
                    {
                        using var key = Registry.LocalMachine.OpenSubKey(regPath, writable: true);
                        if (key is not null)
                        {
                            previousFreqValue = key.GetValue(freqValName);
                            key.SetValue(freqValName, 0, RegistryValueKind.DWord);
                            modifiedReg = true;
                            onLog?.Invoke("Temporarily bypassed 24-hour System Restore frequency limit (per user setting).");
                        }
                    }
                    catch (Exception ex)
                    {
                        onLog?.Invoke($"Could not adjust restore point frequency registry key: {ex.Message}");
                    }
                }

                onLog?.Invoke($"Creating Windows System Restore Point: \"{description}\"...");

                var safeDesc = description.Length > 240 ? description[..240] : description;
                var info = new RESTOREPOINTINFOW
                {
                    dwEventType = BEGIN_SYSTEM_CHANGE,
                    dwRestorePtType = isDriverUpdate ? DEVICE_DRIVER_INSTALL : APPLICATION_INSTALL,
                    llSequenceNumber = 0,
                    szDescription = safeDesc
                };

                bool ok = SRSetRestorePointW(ref info, out var status);
                if (!ok)
                {
                    return status.nStatus switch
                    {
                        1058 => new RestorePointResult(false, "System Protection / Restore Service is disabled on this PC. Enable System Protection on drive C: first."),
                        1260 => new RestorePointResult(false, "System Restore is blocked by Group Policy."),
                        5 => new RestorePointResult(false, "Access Denied. Administrator privileges are required to create a restore point."),
                        _ => new RestorePointResult(false, $"Windows could not create a restore point (Win32 status {status.nStatus}). Note: Windows enforces a 24-hour cooldown unless overridden in Options.")
                    };
                }

                // Close the restore point transaction cleanly
                var endInfo = new RESTOREPOINTINFOW
                {
                    dwEventType = END_SYSTEM_CHANGE,
                    dwRestorePtType = info.dwRestorePtType,
                    llSequenceNumber = status.llSequenceNumber,
                    szDescription = string.Empty
                };
                SRSetRestorePointW(ref endInfo, out _);

                onLog?.Invoke($"System Restore Point created successfully (Sequence #{status.llSequenceNumber}).");
                return new RestorePointResult(true, $"Restore point created (#{status.llSequenceNumber}): {safeDesc}", status.llSequenceNumber);
            }
            catch (Exception ex)
            {
                return new RestorePointResult(false, $"Restore point creation error: {ex.Message}");
            }
            finally
            {
                if (modifiedReg)
                {
                    try
                    {
                        using var key = Registry.LocalMachine.OpenSubKey(regPath, writable: true);
                        if (key is not null)
                        {
                            if (previousFreqValue is null)
                                key.DeleteValue(freqValName, throwOnMissingValue: false);
                            else
                                key.SetValue(freqValName, previousFreqValue, RegistryValueKind.DWord);
                        }
                    }
                    catch { }
                }
            }
        }, ct);
    }

    public async Task<(bool Success, string Message)> EnableSystemProtectionOnDriveCAsync(CancellationToken ct = default)
    {
        var res = await ProcessRunner.RunAsync(
            "powershell.exe",
            "-NoProfile -ExecutionPolicy Bypass -Command \"Enable-ComputerRestore -Drive 'C:\\'\"",
            timeoutMs: 30_000,
            cancellationToken: ct);

        return res.ExitCode == 0
            ? (true, "System Protection has been enabled on drive C:.")
            : (false, $"Failed to enable System Protection: {res.StandardError.Trim()}");
    }
}
