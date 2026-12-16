using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using System.Windows.Data;
using Win11UpdateChecker.Models;
using Win11UpdateChecker.Services;
using Win11UpdateChecker.Views;

namespace Win11UpdateChecker.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly SettingsService _settingsService;
    private readonly WingetService _wingetService;
    private readonly AppDiscoveryService _discoveryService;
    private readonly VersionCheckService _versionCheckService;
    private readonly AppInstallerService _installerService;
    private readonly DriverScannerService _driverScannerService;
    private readonly WindowsUpdateService _windowsUpdateService;
    private readonly RestorePointService _restorePointService;
    private readonly CatalogService _catalogService;
    private readonly SystemInfoService _systemInfoService;
    private readonly RuntimeCatalogService _runtimeCatalogService;
    private readonly InstallMeCatalogService _installMeCatalogService;

    private List<RegistryAppRecord> _cachedRegistryApps = new();
    private List<WingetPackageInfo> _cachedWingetInstalled = new();
    private CancellationTokenSource? _activeScanCts;
    private SystemInfoReport? _lastSystemInfoReport;

    private int _selectedTabIndex;
    private bool _isBusy;
    private string _statusMessage = "Ready";
    private string _lastScanSummary = "Not scanned yet";
    private string _latestRestorePointSummary = "Checking...";
    private string _windowsUpdatesStatusText = "Not scanned yet (Read-Only mode).";
    private string _systemInfoStatusText = "Collecting system hardware & OS details...";
    private bool _showLogDrawer;
    private bool _showOnlyErrorAndWarnLogs;
    private int _errorLogCount;
    private int _warnLogCount;
    private LogEntry? _selectedLogEntry;

    // Applications filters
    private string _appSearchText = string.Empty;
    private string _selectedAppCategory = "All Categories";
    private string _selectedAppStatusFilter = "All Statuses";

    // Drivers filters
    private string _driverSearchText = string.Empty;
    private string _selectedDriverClass = "All Classes";
    private bool _showOnlyProposedDrivers;
    private bool _showInboxDrivers;

    // Catalog filters
    private string _catalogSearchText = string.Empty;
    private string _selectedCatalogCategory = "All Categories";
    private bool _isSearchingWinget;

    // Runtimes & SDKs filters
    private string _runtimeSearchText = string.Empty;
    private string _selectedRuntimeCategory = "All Categories";
    private bool _showOnlyMissingRuntimes;
    private bool _runtimesDetectedOnce;

    // Recommended Setup filters
    private string _recommendedSearchText = string.Empty;
    private string _selectedRecommendedCategory = "All Categories";
    private bool _showOnlyMissingRecommended;

    // Install Me (Post-Format, unmonitored) filters
    private string _installMeSearchText = string.Empty;
    private string _selectedInstallMeCategory = "All Categories";
    private bool _showOnlyMissingInstallMe;
    private bool _installMeDetectedOnce;

    public Window? OwnerWindow { get; set; }

    public AppSettings Settings { get; private set; }

    public ObservableCollection<AppEntry> MonitoredApps { get; } = new();
    public ObservableCollection<DriverEntry> Drivers { get; } = new();
    public ObservableCollection<WindowsUpdateEntry> WindowsUpdates { get; } = new();
    public ObservableCollection<WindowsUpdateEntry> WindowsUpdateHistory { get; } = new();
    public ObservableCollection<CatalogApp> CatalogApps { get; } = new();
    public ObservableCollection<RecommendedAppItem> RecommendedApps { get; } = new();
    public ObservableCollection<InstallMeItem> InstallMeApps { get; } = new();
    public ObservableCollection<RuntimeLibraryItem> RuntimeLibraries { get; } = new();
    public ObservableCollection<SystemInfoSection> SystemInfoSections { get; } = new();
    public ObservableCollection<LogEntry> ActivityLogs { get; } = new();
    public ObservableCollection<string> ScanFolders { get; } = new();
    public ObservableCollection<string> ExtraExcludedFolders { get; } = new();
    public ObservableCollection<string> DriverClasses { get; } = new() { "All Classes" };
    public ObservableCollection<string> RecommendedCategories { get; } = new() { "All Categories" };

    public ICollectionView AppsView { get; }
    public ICollectionView DriversView { get; }
    public ICollectionView CatalogView { get; }
    public ICollectionView ActionableAppsView { get; }
    public ICollectionView RecommendedView { get; }
    public ICollectionView InstallMeView { get; }
    public ICollectionView RuntimesView { get; }
    public ICollectionView LogsView { get; }

    public string[] AllCategories => CatalogService.Categories;
    public string[] RuntimeCategories => RuntimeCatalogService.Categories;
    public string[] InstallMeCategories => InstallMeCatalogService.Categories;
    public string[] AppStatusFilters { get; } = { "All Statuses", "Update Available", "Not Installed", "Up to Date", "Manual Check", "Error" };
    public AppThemeMode[] ThemeModes { get; } = { AppThemeMode.Dark, AppThemeMode.Light, AppThemeMode.System };

    public bool IsAdministrator { get; }
    public string AdminBadgeText => IsAdministrator ? "Administrator" : "Standard User";
    public string WindowsVersionLabel { get; }
    public bool WingetAvailable => _wingetService.IsAvailable;
    public string WingetBadgeText => WingetAvailable ? "winget Ready" : "winget Not Found";

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            if (SetProperty(ref _selectedTabIndex, value))
            {
                if (value == 4 && _cachedRegistryApps.Count == 0)
                    _ = SyncRecommendedStateAsync(forceFreshRegistry: true);
                else if (value == 5 && !_installMeDetectedOnce)
                    _ = RefreshInstallMeDetectionAsync();
                else if (value == 6 && !_runtimesDetectedOnce)
                    _ = RefreshRuntimesDetectionAsync();
                else if (value == 8 && SystemInfoSections.Count == 0)
                    _ = RefreshSystemInfoAsync();
            }
        }
    }

    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public string LastScanSummary { get => _lastScanSummary; set => SetProperty(ref _lastScanSummary, value); }
    public string LatestRestorePointSummary { get => _latestRestorePointSummary; set => SetProperty(ref _latestRestorePointSummary, value); }
    public string WindowsUpdatesStatusText { get => _windowsUpdatesStatusText; set => SetProperty(ref _windowsUpdatesStatusText, value); }
    public string SystemInfoStatusText { get => _systemInfoStatusText; set => SetProperty(ref _systemInfoStatusText, value); }

    public bool ShowLogDrawer
    {
        get => _showLogDrawer;
        set
        {
            if (SetProperty(ref _showLogDrawer, value))
            {
                Settings.ShowActivityLogDrawer = value;
                _settingsService.Save(Settings);
            }
        }
    }

    public bool ShowOnlyErrorAndWarnLogs
    {
        get => _showOnlyErrorAndWarnLogs;
        set { if (SetProperty(ref _showOnlyErrorAndWarnLogs, value)) LogsView.Refresh(); }
    }

    public LogEntry? SelectedLogEntry
    {
        get => _selectedLogEntry;
        set => SetProperty(ref _selectedLogEntry, value);
    }

    public int ErrorLogCount
    {
        get => _errorLogCount;
        set { if (SetProperty(ref _errorLogCount, value)) OnPropertyChanged(nameof(LogDrawerButtonText)); }
    }

    public int WarnLogCount
    {
        get => _warnLogCount;
        set { if (SetProperty(ref _warnLogCount, value)) OnPropertyChanged(nameof(LogDrawerButtonText)); }
    }

    public string LogDrawerButtonText => ErrorLogCount > 0
        ? $"Activity Log ({ErrorLogCount} error{(ErrorLogCount == 1 ? "" : "s")})"
        : WarnLogCount > 0
            ? $"Activity Log ({WarnLogCount} warn)"
            : "Activity Log";

    public bool EnableVerboseLogging
    {
        get => Settings.EnableVerboseLogging;
        set
        {
            Settings.EnableVerboseLogging = value;
            DiagnosticLogger.VerboseEnabled = value;
            OnPropertyChanged();
        }
    }

    public bool AutoOpenLogOnError
    {
        get => Settings.AutoOpenLogOnError;
        set { Settings.AutoOpenLogOnError = value; OnPropertyChanged(); }
    }

    // KPI Counters
    public int AppsUpdateCount => MonitoredApps.Count(a => a.Status == AppUpdateStatus.UpdateAvailable);
    public int AppsNotInstalledCount => MonitoredApps.Count(a => a.Status == AppUpdateStatus.NotInstalled);
    public int AppsTotalCount => MonitoredApps.Count;
    public int DriversProposedCount => Drivers.Count(d => d.Status == DriverUpdateStatus.UpdateProposed);
    public int DriversTotalCount => Drivers.Count;
    public int WindowsUpdatesCount => WindowsUpdates.Count;
    public int RecommendedInstalledCount => RecommendedApps.Count(r => r.IsInstalled);
    public int RecommendedMissingCount => RecommendedApps.Count(r => !r.IsInstalled);
    public int RecommendedTotalCount => RecommendedApps.Count;
    public int RuntimesInstalledCount => RuntimeLibraries.Count(r => r.IsInstalled);
    public int RuntimesTotalCount => RuntimeLibraries.Count;
    public int InstallMeInstalledCount => InstallMeApps.Count(i => i.IsInstalled);
    public int InstallMeTotalCount => InstallMeApps.Count;

    public string RuntimeSearchText { get => _runtimeSearchText; set { if (SetProperty(ref _runtimeSearchText, value)) RuntimesView.Refresh(); } }
    public string SelectedRuntimeCategory { get => _selectedRuntimeCategory; set { if (SetProperty(ref _selectedRuntimeCategory, value)) RuntimesView.Refresh(); } }
    public bool ShowOnlyMissingRuntimes { get => _showOnlyMissingRuntimes; set { if (SetProperty(ref _showOnlyMissingRuntimes, value)) RuntimesView.Refresh(); } }

    public string RecommendedSearchText { get => _recommendedSearchText; set { if (SetProperty(ref _recommendedSearchText, value)) RecommendedView.Refresh(); } }
    public string SelectedRecommendedCategory { get => _selectedRecommendedCategory; set { if (SetProperty(ref _selectedRecommendedCategory, value)) RecommendedView.Refresh(); } }
    public bool ShowOnlyMissingRecommended { get => _showOnlyMissingRecommended; set { if (SetProperty(ref _showOnlyMissingRecommended, value)) RecommendedView.Refresh(); } }

    public string InstallMeSearchText { get => _installMeSearchText; set { if (SetProperty(ref _installMeSearchText, value)) InstallMeView.Refresh(); } }
    public string SelectedInstallMeCategory { get => _selectedInstallMeCategory; set { if (SetProperty(ref _selectedInstallMeCategory, value)) InstallMeView.Refresh(); } }
    public bool ShowOnlyMissingInstallMe { get => _showOnlyMissingInstallMe; set { if (SetProperty(ref _showOnlyMissingInstallMe, value)) InstallMeView.Refresh(); } }

    // Filters
    public string AppSearchText { get => _appSearchText; set { if (SetProperty(ref _appSearchText, value)) AppsView.Refresh(); } }
    public string SelectedAppCategory { get => _selectedAppCategory; set { if (SetProperty(ref _selectedAppCategory, value)) AppsView.Refresh(); } }
    public string SelectedAppStatusFilter { get => _selectedAppStatusFilter; set { if (SetProperty(ref _selectedAppStatusFilter, value)) AppsView.Refresh(); } }

    public string DriverSearchText { get => _driverSearchText; set { if (SetProperty(ref _driverSearchText, value)) DriversView.Refresh(); } }
    public string SelectedDriverClass { get => _selectedDriverClass; set { if (SetProperty(ref _selectedDriverClass, value)) DriversView.Refresh(); } }
    public bool ShowOnlyProposedDrivers { get => _showOnlyProposedDrivers; set { if (SetProperty(ref _showOnlyProposedDrivers, value)) DriversView.Refresh(); } }
    public bool ShowInboxDrivers { get => _showInboxDrivers; set { if (SetProperty(ref _showInboxDrivers, value)) DriversView.Refresh(); } }

    public string CatalogSearchText { get => _catalogSearchText; set { if (SetProperty(ref _catalogSearchText, value)) CatalogView.Refresh(); } }
    public string SelectedCatalogCategory { get => _selectedCatalogCategory; set { if (SetProperty(ref _selectedCatalogCategory, value)) CatalogView.Refresh(); } }
    public bool IsSearchingWinget { get => _isSearchingWinget; set => SetProperty(ref _isSearchingWinget, value); }

    // Options Bindings
    public AppThemeMode SelectedTheme
    {
        get => Settings.Theme;
        set
        {
            if (Settings.Theme != value)
            {
                Settings.Theme = value;
                ThemeService.ApplyTheme(value);
                _settingsService.Save(Settings);
                OnPropertyChanged();
                Log("INFO", "Theme", $"Switched theme to {value}.");
            }
        }
    }

    public string DefaultPortableRoot
    {
        get => Settings.DefaultPortableRoot;
        set
        {
            Settings.DefaultPortableRoot = value;
            OnPropertyChanged();
            UpdateRecommendedTargetPaths();
        }
    }

    public bool AddPortableToUserPathByDefault
    {
        get => Settings.AddPortableToUserPathByDefault;
        set { Settings.AddPortableToUserPathByDefault = value; OnPropertyChanged(); }
    }

    public bool AutoEnsurePortableInPathOnUpdate
    {
        get => Settings.AutoEnsurePortableInPathOnUpdate;
        set { Settings.AutoEnsurePortableInPathOnUpdate = value; OnPropertyChanged(); }
    }

    public bool CreateStartMenuShortcutsForTools
    {
        get => Settings.CreateStartMenuShortcutsForTools;
        set { Settings.CreateStartMenuShortcutsForTools = value; OnPropertyChanged(); }
    }

    public bool CreateDesktopShortcutsForApps
    {
        get => Settings.CreateDesktopShortcutsForApps;
        set { Settings.CreateDesktopShortcutsForApps = value; OnPropertyChanged(); }
    }

    public string ExclusionsFolderPath
    {
        get => Settings.ExclusionsFolderPath;
        set { Settings.ExclusionsFolderPath = value; OnPropertyChanged(); }
    }

    public bool AskRestorePointBeforeDriverUpdates
    {
        get => Settings.AskRestorePointBeforeDriverUpdates;
        set { Settings.AskRestorePointBeforeDriverUpdates = value; OnPropertyChanged(); }
    }

    public bool AskRestorePointBeforeSystemAppUpdates
    {
        get => Settings.AskRestorePointBeforeSystemAppUpdates;
        set { Settings.AskRestorePointBeforeSystemAppUpdates = value; OnPropertyChanged(); }
    }

    public bool AskRestorePointBeforeStandardAppUpdates
    {
        get => Settings.AskRestorePointBeforeStandardAppUpdates;
        set { Settings.AskRestorePointBeforeStandardAppUpdates = value; OnPropertyChanged(); }
    }

    public string RestorePointPrefix
    {
        get => Settings.RestorePointPrefix;
        set { Settings.RestorePointPrefix = value; OnPropertyChanged(); }
    }

    public bool Bypass24HourRestorePointLimit
    {
        get => Settings.Bypass24HourRestorePointLimit;
        set { Settings.Bypass24HourRestorePointLimit = value; OnPropertyChanged(); }
    }

    public bool AutoScanAppsOnLaunch
    {
        get => Settings.AutoScanAppsOnLaunch;
        set { Settings.AutoScanAppsOnLaunch = value; OnPropertyChanged(); }
    }

    public bool AutoScanDriversOnLaunch
    {
        get => Settings.AutoScanDriversOnLaunch;
        set { Settings.AutoScanDriversOnLaunch = value; OnPropertyChanged(); }
    }

    public bool AutoScanWindowsUpdatesReadOnlyOnLaunch
    {
        get => Settings.AutoScanWindowsUpdatesReadOnlyOnLaunch;
        set { Settings.AutoScanWindowsUpdatesReadOnlyOnLaunch = value; OnPropertyChanged(); }
    }

    public bool UseWingetSource
    {
        get => Settings.UseWingetSource;
        set { Settings.UseWingetSource = value; OnPropertyChanged(); }
    }

    public bool UseGitHubAndOfficialFeeds
    {
        get => Settings.UseGitHubAndOfficialFeeds;
        set { Settings.UseGitHubAndOfficialFeeds = value; OnPropertyChanged(); }
    }

    public bool IncludePreReleases
    {
        get => Settings.IncludePreReleases;
        set { Settings.IncludePreReleases = value; OnPropertyChanged(); }
    }

    public string GitHubPersonalAccessToken
    {
        get => Settings.GitHubPersonalAccessToken;
        set { Settings.GitHubPersonalAccessToken = value; OnPropertyChanged(); }
    }

    public bool ShowMicrosoftInboxDriversDefault
    {
        get => Settings.ShowMicrosoftInboxDrivers;
        set { Settings.ShowMicrosoftInboxDrivers = value; ShowInboxDrivers = value; OnPropertyChanged(); }
    }

    public bool EnableGpuVendorChecks
    {
        get => Settings.EnableGpuVendorChecks;
        set { Settings.EnableGpuVendorChecks = value; OnPropertyChanged(); }
    }

    public bool ShowWindowsUpdatesOnDashboard
    {
        get => Settings.ShowWindowsUpdatesOnDashboard;
        set { Settings.ShowWindowsUpdatesOnDashboard = value; OnPropertyChanged(); }
    }

    // Commands
    public AsyncRelayCommand ScanAppsCommand { get; }
    public AsyncRelayCommand ScanDriversCommand { get; }
    public AsyncRelayCommand ScanWindowsUpdatesCommand { get; }
    public AsyncRelayCommand FullScanCommand { get; }
    public AsyncRelayCommand UpdateAllAppsCommand { get; }
    public AsyncRelayCommand CreateRestorePointNowCommand { get; }
    public AsyncRelayCommand SearchWingetOnlineCommand { get; }
    public AsyncRelayCommand OpenDiscoveredAppsCommand { get; }
    public AsyncRelayCommand RefreshSystemInfoCommand { get; }
    public AsyncRelayCommand RefreshRecommendedCommand { get; }
    public AsyncRelayCommand InstallSelectedRecommendedCommand { get; }
    public AsyncRelayCommand InstallSingleRecommendedCommand { get; }
    public AsyncRelayCommand RefreshRuntimesCommand { get; }
    public AsyncRelayCommand InstallSelectedRuntimesCommand { get; }
    public AsyncRelayCommand InstallSingleRuntimeCommand { get; }
    public AsyncRelayCommand InstallRecommendedRuntimesCommand { get; }
    public RelayCommand SelectRecommendedRuntimesCommand { get; }
    public RelayCommand SelectGamingRuntimesCommand { get; }
    public RelayCommand SelectJavaDotNetRuntimesCommand { get; }
    public RelayCommand SelectDevRuntimesCommand { get; }
    public RelayCommand DeselectAllRuntimesCommand { get; }

    // Install Me (Post-Format, unmonitored) commands
    public AsyncRelayCommand RefreshInstallMeCommand { get; }
    public AsyncRelayCommand InstallSelectedInstallMeCommand { get; }
    public AsyncRelayCommand InstallSingleInstallMeCommand { get; }
    public AsyncRelayCommand DetectAndAddPcAppsToInstallMeCommand { get; }
    public RelayCommand SelectBrowsersInstallMeCommand { get; }
    public RelayCommand SelectGamingInstallMeCommand { get; }
    public RelayCommand SelectEssentialsInstallMeCommand { get; }
    public RelayCommand DeselectAllInstallMeCommand { get; }
    public RelayCommand RemoveInstallMeCommand { get; }
    public RelayCommand RestoreRemovedInstallMeCommand { get; }
    public RelayCommand ExportInstallMeProfileCommand { get; }
    public RelayCommand ImportInstallMeProfileCommand { get; }

    public RelayCommand AddCustomAppCommand { get; }
    public RelayCommand CancelScanCommand { get; }
    public RelayCommand ToggleLogDrawerCommand { get; }
    public RelayCommand ClearLogsCommand { get; }
    public RelayCommand CopyAllLogsCommand { get; }
    public RelayCommand InspectSelectedLogCommand { get; }
    public RelayCommand OpenLogFileCommand { get; }
    public RelayCommand OpenLogsFolderCommand { get; }
    public RelayCommand SaveSettingsCommand { get; }
    public RelayCommand BrowsePortableRootCommand { get; }
    public RelayCommand AddScanFolderCommand { get; }
    public RelayCommand RemoveScanFolderCommand { get; }
    public RelayCommand BrowseExclusionsFolderCommand { get; }
    public RelayCommand CreateOpenExclusionsFolderCommand { get; }
    public RelayCommand AddExtraExcludedFolderCommand { get; }
    public RelayCommand RemoveExtraExcludedFolderCommand { get; }
    public RelayCommand OpenConfigFolderCommand { get; }
    public RelayCommand ExportSettingsCommand { get; }
    public RelayCommand ImportSettingsCommand { get; }
    public RelayCommand ResetSettingsCommand { get; }
    public RelayCommand OpenWindowsUpdateSettingsCommand { get; }
    public RelayCommand NavigateTabCommand { get; }

    // Recommended Configuration commands
    public AsyncRelayCommand DetectAllPcAppsToRecommendedCommand { get; }
    public RelayCommand SelectAllMissingRecommendedCommand { get; }
    public RelayCommand SelectAllRecommendedCommand { get; }
    public RelayCommand DeselectAllRecommendedCommand { get; }
    public RelayCommand RemoveRecommendedCommand { get; }
    public RelayCommand RestoreRemovedRecommendedCommand { get; }
    public RelayCommand SnapshotDetectedToRecommendedCommand { get; }
    public RelayCommand ExportRecommendedProfileCommand { get; }
    public RelayCommand ImportRecommendedProfileCommand { get; }

    // System Info clipboard commands
    public RelayCommand CopyFullSystemInfoCommand { get; }
    public RelayCommand CopyShortSystemInfoCommand { get; }

    // Per-row commands
    public AsyncRelayCommand AppPrimaryActionCommand { get; }
    public RelayCommand AddAppToPathCommand { get; }
    public RelayCommand OpenAppFolderCommand { get; }
    public RelayCommand OpenAppReleaseCommand { get; }
    public RelayCommand RemoveAppCommand { get; }
    public AsyncRelayCommand DriverActionCommand { get; }
    public RelayCommand AddCatalogAppToMonitorCommand { get; }
    public AsyncRelayCommand InstallCatalogAppCommand { get; }
    public RelayCommand OpenUrlCommand { get; }

    public MainViewModel(SettingsService settingsService, AppSettings settings)
    {
        _settingsService = settingsService;
        Settings = settings;
        _wingetService = new WingetService();
        _discoveryService = new AppDiscoveryService();
        _versionCheckService = new VersionCheckService(_wingetService);
        _installerService = new AppInstallerService(_wingetService);
        _driverScannerService = new DriverScannerService();
        _windowsUpdateService = new WindowsUpdateService();
        _restorePointService = new RestorePointService();
        _catalogService = new CatalogService();
        _systemInfoService = new SystemInfoService();
        _runtimeCatalogService = new RuntimeCatalogService();
        _installMeCatalogService = new InstallMeCatalogService();

        IsAdministrator = CheckIsAdministrator();
        WindowsVersionLabel = $"Windows 11 (Build {Environment.OSVersion.Version.Build})";
        _showLogDrawer = settings.ShowActivityLogDrawer;
        _showInboxDrivers = settings.ShowMicrosoftInboxDrivers;

        foreach (var f in settings.AdditionalScanFolders)
            ScanFolders.Add(f);
        foreach (var ef in settings.ExtraExcludedFolders)
            ExtraExcludedFolders.Add(ef);

        // Ensure default Exclusions folder path exists in settings
        if (string.IsNullOrWhiteSpace(Settings.ExclusionsFolderPath))
            Settings.ExclusionsFolderPath = Path.Combine(Settings.DefaultPortableRoot, "Exclusions");

        AppsView = CollectionViewSource.GetDefaultView(MonitoredApps);
        AppsView.Filter = FilterApp;
        AppsView.SortDescriptions.Add(new SortDescription(nameof(AppEntry.Name), ListSortDirection.Ascending));

        ActionableAppsView = new ListCollectionView(MonitoredApps)
        {
            Filter = obj => obj is AppEntry a && (a.Status == AppUpdateStatus.UpdateAvailable || a.Status == AppUpdateStatus.NotInstalled)
        };
        ActionableAppsView.SortDescriptions.Add(new SortDescription(nameof(AppEntry.Name), ListSortDirection.Ascending));

        DriversView = CollectionViewSource.GetDefaultView(Drivers);
        DriversView.Filter = FilterDriver;

        CatalogView = CollectionViewSource.GetDefaultView(CatalogApps);
        CatalogView.Filter = FilterCatalog;
        CatalogView.SortDescriptions.Add(new SortDescription(nameof(CatalogApp.Name), ListSortDirection.Ascending));

        RecommendedView = CollectionViewSource.GetDefaultView(RecommendedApps);
        RecommendedView.Filter = FilterRecommended;
        RecommendedView.SortDescriptions.Add(new SortDescription(nameof(RecommendedAppItem.Name), ListSortDirection.Ascending));

        InstallMeView = CollectionViewSource.GetDefaultView(InstallMeApps);
        InstallMeView.Filter = FilterInstallMe;
        InstallMeView.SortDescriptions.Add(new SortDescription(nameof(InstallMeItem.Name), ListSortDirection.Ascending));

        RuntimesView = CollectionViewSource.GetDefaultView(RuntimeLibraries);
        RuntimesView.Filter = FilterRuntime;
        RuntimesView.SortDescriptions.Add(new SortDescription(nameof(RuntimeLibraryItem.Name), ListSortDirection.Ascending));

        LogsView = CollectionViewSource.GetDefaultView(ActivityLogs);
        LogsView.Filter = FilterLog;

        DiagnosticLogger.EntryLogged += OnDiagnosticEntryLogged;

        // Wire commands
        ScanAppsCommand = new AsyncRelayCommand(ScanAppsAsync);
        ScanDriversCommand = new AsyncRelayCommand(ScanDriversAsync);
        ScanWindowsUpdatesCommand = new AsyncRelayCommand(ScanWindowsUpdatesReadOnlyAsync);
        FullScanCommand = new AsyncRelayCommand(RunFullScanAsync);
        UpdateAllAppsCommand = new AsyncRelayCommand(UpdateAllAvailableAppsAsync);
        CreateRestorePointNowCommand = new AsyncRelayCommand(CreateRestorePointManualAsync);
        SearchWingetOnlineCommand = new AsyncRelayCommand(SearchWingetCatalogOnlineAsync);
        OpenDiscoveredAppsCommand = new AsyncRelayCommand(OpenDiscoveredAppsDialogAsync);
        RefreshSystemInfoCommand = new AsyncRelayCommand(RefreshSystemInfoAsync);
        RefreshRecommendedCommand = new AsyncRelayCommand(async () => await SyncRecommendedStateAsync(forceFreshRegistry: true));
        InstallSelectedRecommendedCommand = new AsyncRelayCommand(InstallSelectedRecommendedAppsAsync);
        InstallSingleRecommendedCommand = new AsyncRelayCommand(async p => { if (p is RecommendedAppItem item) await InstallSingleRecommendedAsync(item); });

        RefreshRuntimesCommand = new AsyncRelayCommand(RefreshRuntimesDetectionAsync);
        InstallSelectedRuntimesCommand = new AsyncRelayCommand(InstallSelectedRuntimesAsync);
        InstallSingleRuntimeCommand = new AsyncRelayCommand(async p => { if (p is RuntimeLibraryItem rt) await InstallSingleRuntimeAsync(rt); });
        InstallRecommendedRuntimesCommand = new AsyncRelayCommand(InstallRecommendedRuntimesAsync);
        SelectRecommendedRuntimesCommand = new RelayCommand(SelectRecommendedRuntimes);
        SelectGamingRuntimesCommand = new RelayCommand(() => { foreach (var r in RuntimeLibraries) r.IsSelected = r.IsGamingEssential && !r.IsInstalled; });
        SelectJavaDotNetRuntimesCommand = new RelayCommand(() => { foreach (var r in RuntimeLibraries) r.IsSelected = r.IsJavaDotNetEssential && !r.IsInstalled; });
        SelectDevRuntimesCommand = new RelayCommand(() => { foreach (var r in RuntimeLibraries) r.IsSelected = r.IsDevEssential && !r.IsInstalled; });
        DeselectAllRuntimesCommand = new RelayCommand(() => { foreach (var r in RuntimeLibraries) r.IsSelected = false; });

        RefreshInstallMeCommand = new AsyncRelayCommand(RefreshInstallMeDetectionAsync);
        InstallSelectedInstallMeCommand = new AsyncRelayCommand(InstallSelectedInstallMeAsync);
        InstallSingleInstallMeCommand = new AsyncRelayCommand(async p => { if (p is InstallMeItem item) await InstallSingleInstallMeAsync(item); });
        DetectAndAddPcAppsToInstallMeCommand = new AsyncRelayCommand(DetectAndAddPcAppsToInstallMeAsync);
        SelectBrowsersInstallMeCommand = new RelayCommand(() => { foreach (var i in InstallMeApps) i.IsSelected = i.IsBrowserPreset && !i.IsInstalled; });
        SelectGamingInstallMeCommand = new RelayCommand(() => { foreach (var i in InstallMeApps) i.IsSelected = i.IsGamingPreset && !i.IsInstalled; });
        SelectEssentialsInstallMeCommand = new RelayCommand(() => { foreach (var i in InstallMeApps) i.IsSelected = i.IsEssentialsPreset && !i.IsInstalled; });
        DeselectAllInstallMeCommand = new RelayCommand(() => { foreach (var i in InstallMeApps) i.IsSelected = false; });
        RemoveInstallMeCommand = new RelayCommand(p => { if (p is InstallMeItem item) RemoveInstallMeItem(item); });
        RestoreRemovedInstallMeCommand = new RelayCommand(RestoreRemovedInstallMe);
        ExportInstallMeProfileCommand = new RelayCommand(ExportInstallMeProfile);
        ImportInstallMeProfileCommand = new RelayCommand(ImportInstallMeProfile);

        AddCustomAppCommand = new RelayCommand(OpenCustomAppDialog);
        CancelScanCommand = new RelayCommand(() => { _activeScanCts?.Cancel(); StatusMessage = "Cancelling active scan..."; });
        ToggleLogDrawerCommand = new RelayCommand(() => ShowLogDrawer = !ShowLogDrawer);
        ClearLogsCommand = new RelayCommand(() => { ActivityLogs.Clear(); ErrorLogCount = 0; WarnLogCount = 0; });
        CopyAllLogsCommand = new RelayCommand(CopyAllLogsToClipboard);
        InspectSelectedLogCommand = new RelayCommand(InspectSelectedLogEntry);
        OpenLogFileCommand = new RelayCommand(() =>
        {
            if (File.Exists(DiagnosticLogger.CurrentLogFilePath)) ProcessRunner.OpenUrl(DiagnosticLogger.CurrentLogFilePath);
            else ProcessRunner.OpenFolder(DiagnosticLogger.LogsDirectory);
        });
        OpenLogsFolderCommand = new RelayCommand(() => ProcessRunner.OpenFolder(DiagnosticLogger.LogsDirectory));
        SaveSettingsCommand = new RelayCommand(SaveOptions);
        BrowsePortableRootCommand = new RelayCommand(BrowsePortableRoot);
        AddScanFolderCommand = new RelayCommand(AddScanFolder);
        RemoveScanFolderCommand = new RelayCommand(RemoveScanFolder);
        BrowseExclusionsFolderCommand = new RelayCommand(BrowseExclusionsFolder);
        CreateOpenExclusionsFolderCommand = new RelayCommand(CreateAndOpenExclusionsFolder);
        AddExtraExcludedFolderCommand = new RelayCommand(AddExtraExcludedFolder);
        RemoveExtraExcludedFolderCommand = new RelayCommand(RemoveExtraExcludedFolder);
        OpenConfigFolderCommand = new RelayCommand(() => ProcessRunner.OpenFolder(_settingsService.ConfigDirectory));
        ExportSettingsCommand = new RelayCommand(ExportSettings);
        ImportSettingsCommand = new RelayCommand(ImportSettings);
        ResetSettingsCommand = new RelayCommand(ResetSettings);
        OpenWindowsUpdateSettingsCommand = new RelayCommand(() => ProcessRunner.OpenUrl("ms-settings:windowsupdate"));
        NavigateTabCommand = new RelayCommand(p => { if (int.TryParse(p?.ToString(), out int idx)) SelectedTabIndex = idx; });

        DetectAllPcAppsToRecommendedCommand = new AsyncRelayCommand(DetectAllPcAppsToRecommendedAsync);
        SelectAllMissingRecommendedCommand = new RelayCommand(() => { foreach (var r in RecommendedApps) r.IsSelected = !r.IsInstalled; });
        SelectAllRecommendedCommand = new RelayCommand(() => { foreach (var r in RecommendedApps) r.IsSelected = true; });
        DeselectAllRecommendedCommand = new RelayCommand(() => { foreach (var r in RecommendedApps) r.IsSelected = false; });
        RemoveRecommendedCommand = new RelayCommand(p => { if (p is RecommendedAppItem r) RemoveRecommendedItem(r); });
        RestoreRemovedRecommendedCommand = new RelayCommand(RestoreRemovedRecommended);
        SnapshotDetectedToRecommendedCommand = new RelayCommand(SnapshotDetectedAppsToRecommended);
        ExportRecommendedProfileCommand = new RelayCommand(ExportRecommendedProfile);
        ImportRecommendedProfileCommand = new RelayCommand(ImportRecommendedProfile);

        CopyFullSystemInfoCommand = new RelayCommand(CopyFullSystemInfoToClipboard);
        CopyShortSystemInfoCommand = new RelayCommand(CopyShortSystemInfoToClipboard);

        AppPrimaryActionCommand = new AsyncRelayCommand(async p => { if (p is AppEntry app) await HandleAppPrimaryActionAsync(app); });
        AddAppToPathCommand = new RelayCommand(p => { if (p is AppEntry app) EnsureAppInUserPath(app); });
        OpenAppFolderCommand = new RelayCommand(p => { if (p is AppEntry app) ProcessRunner.OpenFolder(app.InstallPath); });
        OpenAppReleaseCommand = new RelayCommand(p => { if (p is AppEntry app) ProcessRunner.OpenUrl(app.ReleaseNotesUrl ?? app.HomepageUrl); });
        RemoveAppCommand = new RelayCommand(p => { if (p is AppEntry app) RemoveMonitoredApp(app); });
        DriverActionCommand = new AsyncRelayCommand(async p => { if (p is DriverEntry d) await HandleDriverActionAsync(d); });
        AddCatalogAppToMonitorCommand = new RelayCommand(p => { if (p is CatalogApp c) AddCatalogAppToMonitored(c); });
        InstallCatalogAppCommand = new AsyncRelayCommand(async p => { if (p is CatalogApp c) await InstallCatalogAppAsync(c); });
        OpenUrlCommand = new RelayCommand(p => ProcessRunner.OpenUrl(p?.ToString()));

        InitializeMonitoredAppsAndCatalog();
    }

    public async Task InitializeOnWindowLoadedAsync()
    {
        Log("INFO", "Startup", $"Started on {WindowsVersionLabel} | Elevated: {IsAdministrator} | winget: {WingetAvailable}");
        EnsureExclusionsFolderExistsSilently();

        await Task.WhenAll(RefreshRestorePointSummaryAsync(), RefreshSystemInfoAsync());

        if (Settings.AutoScanAppsOnLaunch)
            await ScanAppsAsync();

        if (Settings.AutoScanWindowsUpdatesReadOnlyOnLaunch)
            await ScanWindowsUpdatesReadOnlyAsync();

        if (Settings.AutoScanDriversOnLaunch)
            await ScanDriversAsync();
    }

    private List<string> GetAllExcludedFolders()
    {
        var list = new List<string>();
        if (!string.IsNullOrWhiteSpace(Settings.ExclusionsFolderPath))
            list.Add(Settings.ExclusionsFolderPath);
        foreach (var f in ExtraExcludedFolders)
        {
            if (!string.IsNullOrWhiteSpace(f))
                list.Add(f);
        }
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void EnsureExclusionsFolderExistsSilently()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(Settings.ExclusionsFolderPath) && !Directory.Exists(Settings.ExclusionsFolderPath))
            {
                Directory.CreateDirectory(Settings.ExclusionsFolderPath);
                Log("INFO", "Exclusions", $"Created Exclusions folder at {Settings.ExclusionsFolderPath} (never scanned).");
            }
        }
        catch { }
    }

    private void InitializeMonitoredAppsAndCatalog()
    {
        MonitoredApps.Clear();
        var removed = new HashSet<string>(Settings.RemovedDefaultAppIds, StringComparer.OrdinalIgnoreCase);

        foreach (var core in _discoveryService.GetCoreRequestedApps())
        {
            if (!removed.Contains(core.Id))
                MonitoredApps.Add(core);
        }

        foreach (var custom in Settings.CustomMonitoredApps)
        {
            KnownAppsResolver.EnrichApp(custom);
            if (!IsAlreadyMonitored(custom))
                MonitoredApps.Add(custom);
        }

        CatalogApps.Clear();
        foreach (var cat in _catalogService.GetCuratedCatalog())
            CatalogApps.Add(cat);

        RuntimeLibraries.Clear();
        foreach (var rt in _runtimeCatalogService.GetCatalog())
            RuntimeLibraries.Add(rt);

        RebuildInstallMeApps();
        RebuildRecommendedApps();
        SyncCatalogState();
        NotifyCountersChanged();
    }

    private bool IsInstallMeRemoved(string? id, string? name)
    {
        if (Settings.RemovedInstallMeIds.Count == 0) return false;
        if (!string.IsNullOrWhiteSpace(id) && Settings.RemovedInstallMeIds.Contains(id, StringComparer.OrdinalIgnoreCase))
            return true;
        if (!string.IsNullOrWhiteSpace(name))
        {
            var normKey = "name:" + KnownAppsResolver.NormalizeAppName(name);
            if (Settings.RemovedInstallMeIds.Contains(normKey, StringComparer.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private bool IsRecommendedRemoved(string? id, string? name)
    {
        if (Settings.RemovedRecommendedIds.Count == 0) return false;
        if (!string.IsNullOrWhiteSpace(id) && Settings.RemovedRecommendedIds.Contains(id, StringComparer.OrdinalIgnoreCase))
            return true;
        if (!string.IsNullOrWhiteSpace(name))
        {
            var normKey = "name:" + KnownAppsResolver.NormalizeAppName(name);
            if (Settings.RemovedRecommendedIds.Contains(normKey, StringComparer.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private void RebuildInstallMeApps()
    {
        InstallMeApps.Clear();
        var addedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var addedWinget = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var addedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(InstallMeItem im)
        {
            if (IsInstallMeRemoved(im.Id, im.Name)) return;
            var normName = KnownAppsResolver.NormalizeAppName(im.Name);
            if (!addedIds.Add(im.Id)) return;
            if (!string.IsNullOrWhiteSpace(im.WingetId) && !KnownAppsResolver.IsSyntheticWingetId(im.WingetId) && !addedWinget.Add(im.WingetId)) return;
            if (!string.IsNullOrWhiteSpace(normName) && !addedNames.Add(normName)) return;

            im.CurrentOrTargetLocation = im.GetDefaultTargetLocation(Settings.DefaultPortableRoot);
            InstallMeApps.Add(im);
        }

        foreach (var im in _installMeCatalogService.GetCatalog())
            TryAdd(im);

        foreach (var custom in Settings.CustomInstallMeApps)
            TryAdd(custom);

        InstallMeView.Refresh();
        NotifyCountersChanged();
    }

    private bool IsAlreadyMonitored(AppEntry candidate)
    {
        var candNorm = KnownAppsResolver.NormalizeAppName(candidate.Name);
        return MonitoredApps.Any(a =>
            a.Id.Equals(candidate.Id, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrWhiteSpace(candidate.WingetId) &&
             !KnownAppsResolver.IsSyntheticWingetId(candidate.WingetId) &&
             string.Equals(a.WingetId, candidate.WingetId, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(candNorm) &&
             KnownAppsResolver.NormalizeAppName(a.Name).Equals(candNorm, StringComparison.OrdinalIgnoreCase)));
    }

    private void RebuildRecommendedApps()
    {
        RecommendedApps.Clear();

        var addedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var addedWinget = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var addedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddFromEntry(AppEntry a)
        {
            if (IsRecommendedRemoved(a.Id, a.Name)) return;
            var normName = KnownAppsResolver.NormalizeAppName(a.Name);
            if (!addedIds.Add(a.Id)) return;
            if (!string.IsNullOrWhiteSpace(a.WingetId) && !KnownAppsResolver.IsSyntheticWingetId(a.WingetId) && !addedWinget.Add(a.WingetId)) return;
            if (!string.IsNullOrWhiteSpace(normName) && !addedNames.Add(normName)) return;

            var installed = a.Status != AppUpdateStatus.NotInstalled && !string.IsNullOrWhiteSpace(a.InstalledVersion);
            var item = new RecommendedAppItem
            {
                Id = a.Id,
                Name = a.Name,
                Category = a.Category,
                Description = a.Description,
                WingetId = a.WingetId,
                GithubRepo = a.GithubRepo,
                GithubAssetPattern = a.GithubAssetPattern,
                ExecutableName = a.ExecutableName,
                RegistryMatchName = a.RegistryMatchName,
                HomepageUrl = a.HomepageUrl,
                IsPortable = a.IsPortable,
                IsSystemCritical = a.IsSystemCritical,
                IsSystemService = a.IsSystemService,
                SystemInstallCommand = a.SystemInstallCommand,
                SystemInstallArgs = a.SystemInstallArgs,
                DefaultFolderName = a.DefaultFolderName,
                UpdateMethod = a.UpdateMethod,
                IsInstalled = installed,
                InstalledVersion = installed ? (a.InstalledVersion ?? "Installed") : "Not installed",
                IsSelected = !installed,
                StatusMessage = installed ? "Detected on this PC" : "Ready to install"
            };
            item.CurrentOrTargetFolder = installed && !string.IsNullOrWhiteSpace(a.InstallPath)
                ? a.InstallPath
                : item.GetDefaultTargetPath(Settings.DefaultPortableRoot);
            RecommendedApps.Add(item);
        }

        // 1. All currently monitored apps
        foreach (var app in MonitoredApps)
            AddFromEntry(app);

        // 2. Storytold Craft Suite + curated creative/gaming tools
        var defaultCatalogIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cat-photocraft", "cat-filmcraft", "cat-lightcraft", "cat-printcraft",
            "cat-wordcraft", "cat-gridcraft", "cat-deckcraft", "cat-pdfcraft",
            "cat-dlss-swapper", "cat-staxrip", "cat-openrgb", "cat-bcuninstaller"
        };
        foreach (var cat in CatalogApps.Where(c => defaultCatalogIds.Contains(c.Id)))
            AddFromEntry(_catalogService.ToAppEntry(cat));

        // 3. Full PC + Post-Format catalog (Signal, Firefox, Brave, Steam, Discord, launchers, IDEs, portable tools, services)
        //    User can permanently delete any they don't want with one click!
        foreach (var im in _installMeCatalogService.GetCatalog())
            AddFromEntry(im.ToAppEntry());

        // 4. User's persisted custom/imported Recommended Setup apps
        foreach (var customCat in Settings.CustomRecommendedApps)
            AddFromEntry(_catalogService.ToAppEntry(customCat));

        RefreshRecommendedCategories();
        RecommendedView.Refresh();
        NotifyCountersChanged();
    }

    private void RefreshRecommendedCategories()
    {
        var current = SelectedRecommendedCategory;
        RecommendedCategories.Clear();
        RecommendedCategories.Add("All Categories");
        foreach (var cat in RecommendedApps.Select(r => r.Category).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c))
            RecommendedCategories.Add(cat);

        if (!RecommendedCategories.Contains(current))
            SelectedRecommendedCategory = "All Categories";
    }

    private bool FilterRecommended(object obj)
    {
        if (obj is not RecommendedAppItem r) return false;
        if (ShowOnlyMissingRecommended && r.IsInstalled) return false;
        if (SelectedRecommendedCategory != "All Categories" && !r.Category.Equals(SelectedRecommendedCategory, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.IsNullOrWhiteSpace(RecommendedSearchText))
        {
            var q = RecommendedSearchText.Trim();
            return r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   r.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   r.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   (r.WingetId?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   r.CurrentOrTargetFolder.Contains(q, StringComparison.OrdinalIgnoreCase);
        }
        return true;
    }

    private async Task SyncRecommendedStateAsync(bool forceFreshRegistry = false)
    {
        if (forceFreshRegistry || _cachedRegistryApps.Count == 0)
            _cachedRegistryApps = await Task.Run(() => _discoveryService.ReadRegistryApps());

        var excludedFolders = GetAllExcludedFolders();
        var scanFolders = Settings.AdditionalScanFolders
            .Append(Settings.DefaultPortableRoot)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var wingetInstalledMap = _cachedWingetInstalled
            .GroupBy(w => w.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        // 1. Ensure every monitored app (unless permanently deleted by user) is reflected in RecommendedApps
        foreach (var app in MonitoredApps)
        {
            if (IsRecommendedRemoved(app.Id, app.Name)) continue;

            var rec = RecommendedApps.FirstOrDefault(r =>
                r.Id.Equals(app.Id, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(app.WingetId) && !KnownAppsResolver.IsSyntheticWingetId(app.WingetId) &&
                 app.WingetId.Equals(r.WingetId, StringComparison.OrdinalIgnoreCase)) ||
                KnownAppsResolver.NormalizeAppName(app.Name).Equals(KnownAppsResolver.NormalizeAppName(r.Name), StringComparison.OrdinalIgnoreCase));

            bool installed = app.Status != AppUpdateStatus.NotInstalled && !string.IsNullOrWhiteSpace(app.InstalledVersion);
            if (rec is null)
            {
                var item = new RecommendedAppItem
                {
                    Id = app.Id,
                    Name = app.Name,
                    Category = app.Category,
                    Description = app.Description,
                    WingetId = app.WingetId,
                    GithubRepo = app.GithubRepo,
                    GithubAssetPattern = app.GithubAssetPattern,
                    ExecutableName = app.ExecutableName,
                    RegistryMatchName = app.RegistryMatchName,
                    HomepageUrl = app.HomepageUrl,
                    IsPortable = app.IsPortable,
                    IsSystemCritical = app.IsSystemCritical,
                    IsSystemService = app.IsSystemService,
                    SystemInstallCommand = app.SystemInstallCommand,
                    SystemInstallArgs = app.SystemInstallArgs,
                    DefaultFolderName = app.DefaultFolderName,
                    UpdateMethod = app.UpdateMethod,
                    IsInstalled = installed,
                    InstalledVersion = installed ? (app.InstalledVersion ?? "Installed") : "Not installed",
                    IsSelected = !installed,
                    StatusMessage = installed ? "Detected on this PC" : "Ready to install"
                };
                item.CurrentOrTargetFolder = installed && !string.IsNullOrWhiteSpace(app.InstallPath)
                    ? app.InstallPath
                    : item.GetDefaultTargetPath(Settings.DefaultPortableRoot);
                RecommendedApps.Add(item);
            }
            else if (installed)
            {
                rec.IsInstalled = true;
                rec.InstalledVersion = app.InstalledVersion ?? "Installed";
                rec.CurrentOrTargetFolder = !string.IsNullOrWhiteSpace(app.InstallPath)
                    ? app.InstallPath
                    : rec.GetDefaultTargetPath(Settings.DefaultPortableRoot);
                rec.StatusMessage = "Detected on this PC";
                rec.IsSelected = false;
            }
        }

        // 2. Actively detect EVERY RecommendedAppItem across the ENTIRE PC (Program Files, Registry 64/32, PATH, E:\Software, C:\Tools, winget)
        //    so apps installed anywhere outside C:\Tools are properly recognized as Installed!
        foreach (var rec in RecommendedApps)
        {
            var probe = rec.ToAppEntry();
            KnownAppsResolver.EnrichApp(probe);
            await _discoveryService.DetectLocalInstallationAsync(probe, _cachedRegistryApps, scanFolders, wingetInstalledMap, excludedFolders);

            bool detected = probe.Status != AppUpdateStatus.NotInstalled &&
                            (!string.IsNullOrWhiteSpace(probe.InstalledVersion) || !string.IsNullOrWhiteSpace(probe.InstallPath));

            // Special DLL check for DirectX End-User Runtime (d3dx9_43.dll)
            if (!detected && (rec.WingetId?.Equals("Microsoft.DirectX", StringComparison.OrdinalIgnoreCase) == true || rec.Id.Equals("im-directx", StringComparison.OrdinalIgnoreCase)))
            {
                if (File.Exists(@"C:\Windows\System32\d3dx9_43.dll"))
                {
                    detected = true;
                    probe.InstalledVersion = "Installed (System DLL)";
                    probe.InstallPath = @"C:\Windows\System32";
                    probe.DetectionSource = "System32";
                }
            }

            // Preserve explicit system-service flag from catalog even if KnownAppsResolver didn't have an entry
            if (probe.IsSystemService) rec.IsSystemService = true;
            if (!string.IsNullOrWhiteSpace(probe.SystemInstallCommand)) rec.SystemInstallCommand = probe.SystemInstallCommand;
            if (!string.IsNullOrWhiteSpace(probe.SystemInstallArgs)) rec.SystemInstallArgs = probe.SystemInstallArgs;

            if (detected)
            {
                rec.IsInstalled = true;
                rec.InstalledVersion = probe.InstalledVersion ?? "Installed";
                rec.CurrentOrTargetFolder = !string.IsNullOrWhiteSpace(probe.InstallPath)
                    ? probe.InstallPath
                    : "Detected (Registry / PATH)";
                rec.StatusMessage = $"Detected ({probe.DetectionSource})";
                rec.IsSelected = false;
            }
            else
            {
                rec.IsInstalled = false;
                rec.InstalledVersion = "Not installed";
                rec.CurrentOrTargetFolder = rec.GetDefaultTargetPath(Settings.DefaultPortableRoot);
                rec.StatusMessage = "Ready to install";
            }
        }

        RefreshRecommendedCategories();
        RecommendedView.Refresh();
        NotifyCountersChanged();
    }

    private void UpdateRecommendedTargetPaths()
    {
        foreach (var r in RecommendedApps)
        {
            if (!r.IsInstalled)
                r.CurrentOrTargetFolder = r.GetDefaultTargetPath(Settings.DefaultPortableRoot);
        }
        foreach (var im in InstallMeApps)
        {
            if (!im.IsInstalled)
                im.CurrentOrTargetLocation = im.GetDefaultTargetLocation(Settings.DefaultPortableRoot);
        }
    }

    private async Task RunFullScanAsync()
    {
        await ScanAppsAsync();
        await ScanDriversAsync();
        await ScanWindowsUpdatesReadOnlyAsync();
        await RefreshSystemInfoAsync();
    }

    public async Task ScanAppsAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        _activeScanCts = new CancellationTokenSource();
        var ct = _activeScanCts.Token;

        try
        {
            StatusMessage = "Scanning Registry, portable folders, and winget...";
            Log("INFO", "Apps", "Starting hybrid application scan (Registry + Portable Folders + winget + GitHub Releases)...");

            var excludedFolders = GetAllExcludedFolders();
            var scanFolders = Settings.AdditionalScanFolders
                .Append(Settings.DefaultPortableRoot)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var regTask = Task.Run(() => _discoveryService.ReadRegistryApps(), ct);
            var wingetListTask = Settings.UseWingetSource
                ? _wingetService.GetInstalledPackagesAsync(ct)
                : Task.FromResult(new List<WingetPackageInfo>());
            var wingetUpgradesTask = Settings.UseWingetSource
                ? _wingetService.GetUpgradesAsync(ct)
                : Task.FromResult(new Dictionary<string, WingetPackageInfo>(StringComparer.OrdinalIgnoreCase));

            await Task.WhenAll(regTask, wingetListTask, wingetUpgradesTask);

            _cachedRegistryApps = regTask.Result;
            _cachedWingetInstalled = wingetListTask.Result;
            var wingetUpgrades = wingetUpgradesTask.Result;

            var wingetInstalledMap = _cachedWingetInstalled
                .GroupBy(w => w.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var removed = new HashSet<string>(Settings.RemovedDefaultAppIds, StringComparer.OrdinalIgnoreCase);
            foreach (var profile in _discoveryService.GetAutoDetectProfiles())
            {
                if (removed.Contains(profile.Id)) continue;
                if (IsAlreadyMonitored(profile)) continue;

                await _discoveryService.DetectLocalInstallationAsync(profile, _cachedRegistryApps, scanFolders, wingetInstalledMap, excludedFolders, ct);
                if (profile.Status != AppUpdateStatus.NotInstalled)
                {
                    MonitoredApps.Add(profile);
                    Log("INFO", "AutoDetect", $"Detected '{profile.Name}' ({profile.InstalledVersion}) on your PC — added to Monitored Apps.");
                }
            }

            StatusMessage = $"Checking latest versions for {MonitoredApps.Count} applications...";
            using var sem = new SemaphoreSlim(Math.Max(1, Settings.MaxConcurrentChecks));

            var tasks = MonitoredApps.Select(async app =>
            {
                await sem.WaitAsync(ct);
                try
                {
                    await _discoveryService.DetectLocalInstallationAsync(app, _cachedRegistryApps, scanFolders, wingetInstalledMap, excludedFolders, ct);
                    await _versionCheckService.CheckLatestVersionAsync(app, Settings, wingetUpgrades, msg => Log("WARN", "VersionCheck", msg), ct);
                }
                finally
                {
                    sem.Release();
                }
            }).ToList();

            await Task.WhenAll(tasks);

            // Persist any newly auto-resolved WingetIds / GitHub repos for custom apps
            _settingsService.Save(Settings);

            SyncCatalogState();
            await SyncRecommendedStateAsync();
            AppsView.Refresh();
            ActionableAppsView.Refresh();
            NotifyCountersChanged();

            LastScanSummary = $"Last checked: {DateTime.Now:HH:mm:ss}";
            StatusMessage = $"Application scan complete — {AppsUpdateCount} update(s) available, {AppsNotInstalledCount} not installed.";
            Log("INFO", "Apps", StatusMessage);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Application scan cancelled.";
            Log("WARN", "Apps", StatusMessage);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Application scan failed: {ex.Message}";
            Log("ERROR", "Apps", ex.Message);
        }
        finally
        {
            IsBusy = false;
            _activeScanCts?.Dispose();
            _activeScanCts = null;
        }
    }

    public async Task ScanDriversAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        _activeScanCts = new CancellationTokenSource();
        var ct = _activeScanCts.Token;

        try
        {
            StatusMessage = "Scanning all hardware drivers (WMI + Registry), WUA Driver catalog, and GPU vendor feeds...";
            Log("INFO", "Drivers", "Starting full hardware & driver update scan...");

            var list = await _driverScannerService.ScanDriversAsync(Settings, msg => Log("INFO", "Drivers", msg), ct);

            Drivers.Clear();
            foreach (var d in list)
                Drivers.Add(d);

            DriverClasses.Clear();
            DriverClasses.Add("All Classes");
            foreach (var cls in list.Select(d => d.DeviceClass).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c))
                DriverClasses.Add(cls);
            SelectedDriverClass = "All Classes";

            DriversView.Refresh();
            NotifyCountersChanged();

            LastScanSummary = $"Last checked: {DateTime.Now:HH:mm:ss}";
            StatusMessage = $"Driver scan complete — {Drivers.Count} devices detected, {DriversProposedCount} update(s) proposed.";
            Log("INFO", "Drivers", StatusMessage);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Driver scan cancelled.";
            Log("WARN", "Drivers", StatusMessage);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Driver scan failed: {ex.Message}";
            Log("ERROR", "Drivers", ex.Message);
        }
        finally
        {
            IsBusy = false;
            _activeScanCts?.Dispose();
            _activeScanCts = null;
        }
    }

    public async Task ScanWindowsUpdatesReadOnlyAsync()
    {
        try
        {
            StatusMessage = "Detecting pending Windows 11 OS updates (Read-Only)...";
            WindowsUpdatesStatusText = "Querying Windows Update Agent (Read-Only)...";

            var result = await _windowsUpdateService.ScanWindowsUpdatesReadOnlyAsync(msg => Log("INFO", "Win11-RO", msg));

            WindowsUpdates.Clear();
            foreach (var u in result.PendingUpdates)
                WindowsUpdates.Add(u);

            WindowsUpdateHistory.Clear();
            foreach (var h in result.RecentHistory)
                WindowsUpdateHistory.Add(h);

            WindowsUpdatesStatusText = result.StatusSummary;
            NotifyCountersChanged();
            StatusMessage = result.StatusSummary;
        }
        catch (Exception ex)
        {
            WindowsUpdatesStatusText = $"Read-only check failed: {ex.Message}";
            Log("ERROR", "Win11-RO", WindowsUpdatesStatusText);
        }
    }

    public async Task RefreshSystemInfoAsync()
    {
        try
        {
            SystemInfoStatusText = "Collecting CPU, GPU, RAM, Motherboard, BIOS, Storage & Network specs...";
            var report = await _systemInfoService.CollectSystemInfoAsync(msg => Log("INFO", "SysInfo", msg));
            _lastSystemInfoReport = report;

            SystemInfoSections.Clear();
            foreach (var sec in report.Sections)
                SystemInfoSections.Add(sec);

            SystemInfoStatusText = $"Captured {report.Sections.Count} hardware/OS categories at {report.CapturedAt:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            SystemInfoStatusText = $"System info error: {ex.Message}";
            Log("ERROR", "SysInfo", ex.Message);
        }
    }

    private void CopyFullSystemInfoToClipboard()
    {
        if (_lastSystemInfoReport is null || string.IsNullOrWhiteSpace(_lastSystemInfoReport.PlainTextReport))
            return;
        System.Windows.Clipboard.SetText(_lastSystemInfoReport.PlainTextReport);
        StatusMessage = "Copied full System Information report to clipboard.";
        Log("INFO", "SysInfo", StatusMessage);
    }

    private void CopyShortSystemInfoToClipboard()
    {
        if (_lastSystemInfoReport is null || string.IsNullOrWhiteSpace(_lastSystemInfoReport.ShortSummary))
            return;
        System.Windows.Clipboard.SetText(_lastSystemInfoReport.ShortSummary);
        StatusMessage = "Copied compact PC specs summary (OS / CPU / GPU / RAM / Motherboard) to clipboard.";
        Log("INFO", "SysInfo", StatusMessage);
    }

    private async Task HandleAppPrimaryActionAsync(AppEntry app)
    {
        if (app.IsBusy) return;

        // Case 0: Unlisted app with no automated feed -> open its homepage or web search
        if (app.Status == AppUpdateStatus.NoFeedFound)
        {
            var url = !string.IsNullOrWhiteSpace(app.ReleaseNotesUrl) ? app.ReleaseNotesUrl
                : !string.IsNullOrWhiteSpace(app.HomepageUrl) ? app.HomepageUrl
                : $"https://www.google.com/search?q={Uri.EscapeDataString(app.Name + " latest release download")}";
            ProcessRunner.OpenUrl(url);
            return;
        }

        // Case 1: Not Installed or lacks a dedicated folder -> require explicit user acceptance in PrepareInstallDialog!
        if (app.Status == AppUpdateStatus.NotInstalled || (app.IsPortable && string.IsNullOrWhiteSpace(app.InstallPath)))
        {
            var dlg = new PrepareInstallDialog(app, Settings) { Owner = OwnerWindow };
            if (dlg.ShowDialog() != true || dlg.ResultRequest is null)
            {
                Log("INFO", "Install", $"User cancelled installation/folder setup for {app.Name}.");
                return;
            }

            if (!PromptRestorePointIfConfigured(app.Name, isDriver: false, isSystemCritical: app.IsSystemCritical))
                return;

            StatusMessage = $"Installing {app.Name} into {dlg.ResultRequest.TargetFolder}...";
            var (ok, msg) = await _installerService.InstallAndPrepareAppAsync(dlg.ResultRequest, line => Log("INFO", app.Name, line));
            StatusMessage = msg;
            Log(ok ? "INFO" : "ERROR", "Install", msg);

            // Refresh ONLY this single app in-place (no full list refresh!)
            await RescanSingleAppInPlaceAsync(app);

            if (ok)
                System.Windows.MessageBox.Show(OwnerWindow, msg, "Installation Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            else
                ShowErrorDialog($"Installation Failed: {app.Name}", $"Could not install {app.Name} into {dlg.ResultRequest.TargetFolder}.", msg);
            return;
        }

        // Case 2: Update or Reinstall existing app
        if (!PromptRestorePointIfConfigured(app.Name, isDriver: false, isSystemCritical: app.IsSystemCritical))
            return;

        StatusMessage = $"Updating {app.Name}...";
        var oldVersion = app.InstalledVersion;
        var (updOk, updMsg) = await _installerService.UpdateExistingAppAsync(app, Settings, line => Log("INFO", app.Name, line));
        Log(updOk ? "INFO" : "ERROR", "Update", updMsg);

        // Immediately verify & refresh ONLY this one app's version in-place (NEVER refreshes the full list!)
        StatusMessage = $"Verifying updated version of {app.Name}...";
        await RescanSingleAppInPlaceAsync(app);

        StatusMessage = $"{app.Name}: {app.DisplayInstalledVersion} ({app.StatusLabel})";

        if (updOk)
        {
            var verifySummary = $"{updMsg}\n\nDetected version: {oldVersion ?? "Unknown"} → {app.DisplayInstalledVersion} ({app.StatusLabel})";
            System.Windows.MessageBox.Show(OwnerWindow, verifySummary, "Update Verification", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            ShowErrorDialog($"Update Failed: {app.Name}", $"Failed to update {app.Name} (current: {app.DisplayInstalledVersion}).", updMsg);
        }
    }

    private void EnsureAppInUserPath(AppEntry app)
    {
        if (string.IsNullOrWhiteSpace(app.InstallPath) || !Directory.Exists(app.InstallPath))
        {
            System.Windows.MessageBox.Show(OwnerWindow, $"No local folder is currently detected for {app.Name}.", "Add to PATH", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var pathDir = Directory.Exists(Path.Combine(app.InstallPath, "bin"))
            ? Path.Combine(app.InstallPath, "bin")
            : app.InstallPath;

        AppInstallerService.AddDirectoryToUserPath(pathDir, msg => Log("INFO", "PATH", msg), prepend: true);
        StatusMessage = $"Ensured '{pathDir}' is at the front of your User PATH (new terminals will use this version).";
        System.Windows.MessageBox.Show(OwnerWindow,
            $"'{pathDir}' has been added/prioritized in your User PATH.\n\nOpen a new terminal window to use the latest '{app.ExecutableName ?? app.Name}' immediately.",
            "PATH Updated", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>
    /// Targeted, fast single-app refresh after updating or installing.
    /// Updates ONLY the target AppEntry's properties via INotifyPropertyChanged — never reloads or flickers the full Applications grid.
    /// </summary>
    private async Task RescanSingleAppInPlaceAsync(AppEntry app)
    {
        app.Status = AppUpdateStatus.Checking;
        app.StatusDetail = "Verifying installed version...";

        var excludedFolders = GetAllExcludedFolders();
        var scanFolders = Settings.AdditionalScanFolders
            .Append(Settings.DefaultPortableRoot)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var reg = await Task.Run(() => _discoveryService.ReadRegistryApps());
        _cachedRegistryApps = reg;

        var singleWingetInstalled = new Dictionary<string, WingetPackageInfo>(StringComparer.OrdinalIgnoreCase);
        var singleWingetUpgrades = new Dictionary<string, WingetPackageInfo>(StringComparer.OrdinalIgnoreCase);

        if (Settings.UseWingetSource && !string.IsNullOrWhiteSpace(app.WingetId))
        {
            var instTask = _wingetService.GetSingleInstalledPackageAsync(app.WingetId);
            var upgTask = _wingetService.GetSingleUpgradeAsync(app.WingetId);
            await Task.WhenAll(instTask, upgTask);

            if (instTask.Result is not null)
                singleWingetInstalled[app.WingetId] = instTask.Result;
            if (upgTask.Result is not null)
                singleWingetUpgrades[app.WingetId] = upgTask.Result;
        }

        await _discoveryService.DetectLocalInstallationAsync(app, reg, scanFolders, singleWingetInstalled, excludedFolders);
        await _versionCheckService.CheckLatestVersionAsync(app, Settings, singleWingetUpgrades, msg => Log("WARN", "Verify", msg));

        // Do NOT call AppsView.Refresh() so only this single row updates smoothly in-place!
        ActionableAppsView.Refresh();
        SyncCatalogState();
        await SyncRecommendedStateAsync();
        NotifyCountersChanged();
    }

    private async Task UpdateAllAvailableAppsAsync()
    {
        var updatable = MonitoredApps.Where(a => a.Status == AppUpdateStatus.UpdateAvailable).ToList();
        if (updatable.Count == 0)
        {
            System.Windows.MessageBox.Show(OwnerWindow, "All monitored installed applications are already up to date.", "No Updates Pending", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        bool anyCritical = updatable.Any(a => a.IsSystemCritical);
        if (!PromptRestorePointIfConfigured($"{updatable.Count} applications", isDriver: false, isSystemCritical: anyCritical))
            return;

        IsBusy = true;
        int succeeded = 0;
        try
        {
            foreach (var app in updatable)
            {
                StatusMessage = $"Updating {app.Name} ({succeeded + 1}/{updatable.Count})...";
                var (ok, msg) = await _installerService.UpdateExistingAppAsync(app, Settings, line => Log("INFO", app.Name, line));
                Log(ok ? "INFO" : "ERROR", "BatchUpdate", msg);
                await RescanSingleAppInPlaceAsync(app);
                if (ok) succeeded++;
            }
        }
        finally
        {
            IsBusy = false;
        }

        StatusMessage = $"Batch update finished: {succeeded}/{updatable.Count} updated.";
    }

    private async Task InstallSelectedRecommendedAppsAsync()
    {
        var selected = RecommendedApps.Where(r => r.IsSelected).ToList();
        if (selected.Count == 0)
        {
            System.Windows.MessageBox.Show(OwnerWindow, "Select at least one application to install from your Recommended Configuration.", "Nothing Selected", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var root = string.IsNullOrWhiteSpace(Settings.DefaultPortableRoot) ? @"C:\Tools" : Settings.DefaultPortableRoot;
        var summaryList = string.Join("\n", selected.Select(s => $"• {s.Name}  →  {(s.IsPortable ? s.GetDefaultTargetPath(root) : s.SourceSummary)}"));
        var confirm = System.Windows.MessageBox.Show(
            OwnerWindow,
            $"Ready to download & install {selected.Count} application(s):\n\n{summaryList}\n\nPortable & uninstalled CLI tools will be placed in {root}\\<AppName> and added to User PATH automatically. Proceed?",
            "Confirm Recommended Setup Installation",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
            return;

        bool anyCritical = selected.Any(s => s.IsSystemCritical);
        if (!PromptRestorePointIfConfigured($"Recommended Setup ({selected.Count} apps)", isDriver: false, isSystemCritical: anyCritical))
            return;

        IsBusy = true;
        int okCount = 0;
        try
        {
            for (int i = 0; i < selected.Count; i++)
            {
                var item = selected[i];
                StatusMessage = $"Installing Recommended Setup ({i + 1}/{selected.Count}): {item.Name}...";
                var ok = await InstallRecommendedCoreAsync(item);
                if (ok) okCount++;
            }
        }
        finally
        {
            IsBusy = false;
        }

        StatusMessage = $"Recommended Setup complete: {okCount}/{selected.Count} installed.";
        System.Windows.MessageBox.Show(OwnerWindow,
            $"Recommended Setup finished: {okCount} of {selected.Count} applications installed.\n\nCheck the Activity Log for full details.",
            "Recommended Setup Complete", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async Task InstallSingleRecommendedAsync(RecommendedAppItem item)
    {
        var entry = MonitoredApps.FirstOrDefault(a => a.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase)) ?? item.ToAppEntry();
        if (entry.IsPortable && !string.IsNullOrWhiteSpace(entry.GithubRepo) && string.IsNullOrWhiteSpace(entry.DirectDownloadUrl))
        {
            await _versionCheckService.CheckLatestVersionAsync(entry, Settings, new Dictionary<string, WingetPackageInfo>());
        }

        var dlg = new PrepareInstallDialog(entry, Settings) { Owner = OwnerWindow };
        if (dlg.ShowDialog() != true || dlg.ResultRequest is null)
            return;

        if (!PromptRestorePointIfConfigured(entry.Name, isDriver: false, isSystemCritical: entry.IsSystemCritical))
            return;

        item.IsBusy = true;
        item.StatusMessage = "Installing...";
        try
        {
            var (ok, msg) = await _installerService.InstallAndPrepareAppAsync(dlg.ResultRequest, line => Log("INFO", item.Name, line));
            item.StatusMessage = ok ? "Installed" : "Install failed";
            Log(ok ? "INFO" : "ERROR", "Recommended", msg);
            if (ok)
            {
                bool alreadyMonitored = MonitoredApps.Any(a => a.Id.Equals(entry.Id, StringComparison.OrdinalIgnoreCase));
                bool isUnmonitoredSelfUpdating = item.Id.StartsWith("im-", StringComparison.OrdinalIgnoreCase) && !item.IsPortable && !item.IsSystemService;
                if (alreadyMonitored)
                {
                    await RescanSingleAppInPlaceAsync(entry);
                }
                else if (!isUnmonitoredSelfUpdating)
                {
                    MonitoredApps.Add(entry);
                    await RescanSingleAppInPlaceAsync(entry);
                }
                else
                {
                    await SyncRecommendedStateAsync(forceFreshRegistry: true);
                }
            }
            System.Windows.MessageBox.Show(OwnerWindow, msg, ok ? "Installed" : "Install Issue", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    private async Task<bool> InstallRecommendedCoreAsync(RecommendedAppItem item)
    {
        item.IsBusy = true;
        item.StatusMessage = "Preparing...";
        try
        {
            var entry = MonitoredApps.FirstOrDefault(a => a.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase)) ?? item.ToAppEntry();
            if (entry.IsPortable && !string.IsNullOrWhiteSpace(entry.GithubRepo) && string.IsNullOrWhiteSpace(entry.DirectDownloadUrl))
            {
                await _versionCheckService.CheckLatestVersionAsync(entry, Settings, new Dictionary<string, WingetPackageInfo>());
            }

            var targetFolder = entry.IsSystemService ? string.Empty : item.GetDefaultTargetPath(Settings.DefaultPortableRoot);
            var useDirect = !entry.IsSystemService && entry.IsPortable && !string.IsNullOrWhiteSpace(entry.DirectDownloadUrl);
            var req = new InstallRequest(
                entry,
                targetFolder,
                AddToUserPath: !entry.IsSystemService && entry.IsPortable && Settings.AddPortableToUserPathByDefault,
                UsePortableDirectDownload: useDirect,
                CreateStartMenuShortcut: !entry.IsSystemService && entry.IsPortable && Settings.CreateStartMenuShortcutsForTools,
                CreateDesktopShortcut: !entry.IsSystemService && Settings.CreateDesktopShortcutsForApps);

            item.StatusMessage = "Downloading & installing...";
            var (ok, msg) = await _installerService.InstallAndPrepareAppAsync(req, line => Log("INFO", item.Name, line));
            item.StatusMessage = ok ? "Installed successfully" : "Failed (see log)";
            Log(ok ? "INFO" : "ERROR", "Recommended", msg);

            if (ok)
            {
                bool alreadyMonitored = MonitoredApps.Any(a => a.Id.Equals(entry.Id, StringComparison.OrdinalIgnoreCase));
                bool isUnmonitoredSelfUpdating = item.Id.StartsWith("im-", StringComparison.OrdinalIgnoreCase) && !item.IsPortable && !item.IsSystemService;
                if (alreadyMonitored)
                {
                    await RescanSingleAppInPlaceAsync(entry);
                }
                else if (!isUnmonitoredSelfUpdating)
                {
                    MonitoredApps.Add(entry);
                    await RescanSingleAppInPlaceAsync(entry);
                }
                else
                {
                    item.IsInstalled = true;
                    item.IsSelected = false;
                }
            }
            return ok;
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    private void RemoveRecommendedItem(RecommendedAppItem item)
    {
        RecommendedApps.Remove(item);
        Settings.CustomRecommendedApps.RemoveAll(c =>
            c.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase) ||
            KnownAppsResolver.NormalizeAppName(c.Name).Equals(KnownAppsResolver.NormalizeAppName(item.Name), StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(item.Id) && !Settings.RemovedRecommendedIds.Contains(item.Id, StringComparer.OrdinalIgnoreCase))
            Settings.RemovedRecommendedIds.Add(item.Id);

        var normKey = "name:" + KnownAppsResolver.NormalizeAppName(item.Name);
        if (!Settings.RemovedRecommendedIds.Contains(normKey, StringComparer.OrdinalIgnoreCase))
            Settings.RemovedRecommendedIds.Add(normKey);

        _settingsService.Save(Settings);
        RefreshRecommendedCategories();
        RecommendedView.Refresh();
        NotifyCountersChanged();
        StatusMessage = $"Permanently removed '{item.Name}' from Recommended Setup (use 'Restore Deleted' anytime to bring defaults back).";
        Log("INFO", "Recommended", StatusMessage);
    }

    private void RestoreRemovedRecommended()
    {
        if (Settings.RemovedRecommendedIds.Count == 0)
        {
            StatusMessage = "No deleted Recommended Setup apps to restore.";
            return;
        }

        Settings.RemovedRecommendedIds.Clear();
        _settingsService.Save(Settings);
        RebuildRecommendedApps();
        _ = SyncRecommendedStateAsync(forceFreshRegistry: true);
        StatusMessage = "Restored all previously deleted default apps to Recommended Setup.";
        Log("INFO", "Recommended", StatusMessage);
    }

    private async Task DetectAllPcAppsToRecommendedAsync()
    {
        try
        {
            StatusMessage = "Scanning entire PC (Registry + E:\\Software + C:\\Tools) for additional installed apps...";
            _cachedRegistryApps = await Task.Run(() => _discoveryService.ReadRegistryApps());
            if (_cachedWingetInstalled.Count == 0 && Settings.UseWingetSource)
                _cachedWingetInstalled = await _wingetService.GetInstalledPackagesAsync();

            var excludedFolders = GetAllExcludedFolders();
            var scanFolders = Settings.AdditionalScanFolders
                .Append(Settings.DefaultPortableRoot)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var candidates = _discoveryService.BuildDiscoveredCandidates(_cachedRegistryApps, scanFolders, _cachedWingetInstalled, Array.Empty<AppEntry>(), excludedFolders);

            int added = 0;
            foreach (var c in candidates)
            {
                if (IsRecommendedRemoved(null, c.Name)) continue;

                var normName = KnownAppsResolver.NormalizeAppName(c.Name);
                bool exists = RecommendedApps.Any(r =>
                    KnownAppsResolver.NormalizeAppName(r.Name).Equals(normName, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(c.WingetId) && !KnownAppsResolver.IsSyntheticWingetId(c.WingetId) &&
                     string.Equals(r.WingetId, c.WingetId, StringComparison.OrdinalIgnoreCase)));

                if (exists) continue;

                var sig = KnownAppsResolver.FindSignature(c.Name);
                var folderName = CatalogService.SanitizeFolderName(c.Name);
                var id = "pc-rec-" + folderName.ToLowerInvariant();
                if (IsRecommendedRemoved(id, c.Name)) continue;

                bool isPortable = c.IsPortable;
                bool isService = sig?.IsSystemService ?? false;
                var catApp = new CatalogApp
                {
                    Id = id,
                    Name = c.Name,
                    Category = isPortable ? "Portable Tools (C:\\Tools)" : (sig?.Category ?? "Detected on This PC"),
                    Description = isPortable
                        ? $"Portable app detected in {c.InstallLocation} (deploys to C:\\Tools\\{folderName})"
                        : $"Detected on this PC ({c.Publisher ?? c.Source})",
                    WingetId = c.WingetId ?? sig?.WingetId,
                    GithubRepo = sig?.GithubRepo,
                    ExecutableName = sig?.ExecutableName,
                    RegistryMatchName = c.Name,
                    HomepageUrl = sig?.HomepageUrl,
                    IsPortable = isPortable,
                    IsSystemCritical = sig?.IsSystemCritical ?? false,
                    IsSystemService = isService,
                    SystemInstallCommand = sig?.SystemInstallCommand,
                    SystemInstallArgs = sig?.SystemInstallArgs,
                    DefaultFolderName = folderName,
                    PreferredMethod = !string.IsNullOrWhiteSpace(c.WingetId ?? sig?.WingetId) ? AppUpdateMethod.Winget : AppUpdateMethod.ManualDownload
                };

                Settings.CustomRecommendedApps.Add(catApp);

                RecommendedApps.Add(new RecommendedAppItem
                {
                    Id = catApp.Id,
                    Name = catApp.Name,
                    Category = catApp.Category,
                    Description = catApp.Description,
                    WingetId = catApp.WingetId,
                    GithubRepo = catApp.GithubRepo,
                    ExecutableName = catApp.ExecutableName,
                    RegistryMatchName = catApp.RegistryMatchName,
                    HomepageUrl = catApp.HomepageUrl,
                    IsPortable = catApp.IsPortable,
                    IsSystemCritical = catApp.IsSystemCritical,
                    IsSystemService = catApp.IsSystemService,
                    SystemInstallCommand = catApp.SystemInstallCommand,
                    SystemInstallArgs = catApp.SystemInstallArgs,
                    DefaultFolderName = catApp.DefaultFolderName,
                    UpdateMethod = catApp.PreferredMethod,
                    IsInstalled = true,
                    InstalledVersion = string.IsNullOrWhiteSpace(c.Version) ? "Installed" : c.Version,
                    CurrentOrTargetFolder = !string.IsNullOrWhiteSpace(c.InstallLocation) ? c.InstallLocation : Path.Combine(Settings.DefaultPortableRoot, folderName),
                    StatusMessage = $"Detected ({c.Source})",
                    IsSelected = false
                });
                added++;
            }

            if (added > 0)
            {
                _settingsService.Save(Settings);
                RefreshRecommendedCategories();
                RecommendedView.Refresh();
                NotifyCountersChanged();
            }

            StatusMessage = added > 0
                ? $"Detected and added {added} more PC app(s) to Recommended Setup! Click ✕ on any you don't want."
                : "No additional undetected PC apps found — your Recommended Setup already includes them.";
            Log("INFO", "Recommended", StatusMessage);
        }
        catch (Exception ex)
        {
            StatusMessage = $"PC app scan error: {ex.Message}";
            Log("ERROR", "Recommended", DiagnosticLogger.FormatException(ex));
        }
    }

    private void SnapshotDetectedAppsToRecommended()
    {
        int added = 0;
        foreach (var app in MonitoredApps.Where(a => a.Status != AppUpdateStatus.NotInstalled))
        {
            if (RecommendedApps.Any(r => r.Id.Equals(app.Id, StringComparison.OrdinalIgnoreCase)))
                continue;

            RecommendedApps.Add(new RecommendedAppItem
            {
                Id = app.Id,
                Name = app.Name,
                Category = app.Category,
                Description = app.Description,
                WingetId = app.WingetId,
                GithubRepo = app.GithubRepo,
                GithubAssetPattern = app.GithubAssetPattern,
                ExecutableName = app.ExecutableName,
                RegistryMatchName = app.RegistryMatchName,
                HomepageUrl = app.HomepageUrl,
                IsPortable = app.IsPortable,
                IsSystemCritical = app.IsSystemCritical,
                DefaultFolderName = app.DefaultFolderName,
                UpdateMethod = app.UpdateMethod,
                IsInstalled = true,
                InstalledVersion = app.InstalledVersion ?? "Installed",
                CurrentOrTargetFolder = app.InstallPath ?? Path.Combine(Settings.DefaultPortableRoot, app.DefaultFolderName),
                StatusMessage = "Snapshotted from PC"
            });
            added++;
        }

        StatusMessage = added > 0
            ? $"Added {added} detected PC app(s) to Recommended Configuration."
            : "All currently detected monitored apps are already in your Recommended Configuration.";
        NotifyCountersChanged();
    }

    private void ExportRecommendedProfile()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Recommended Setup JSON (*.json)|*.json",
            FileName = "Win11-Recommended-Setup.json"
        };
        if (dlg.ShowDialog() != true) return;

        var list = RecommendedApps.Select(r => new CatalogApp
        {
            Id = r.Id,
            Name = r.Name,
            Category = r.Category,
            Description = r.Description,
            WingetId = r.WingetId,
            GithubRepo = r.GithubRepo,
            GithubAssetPattern = r.GithubAssetPattern,
            ExecutableName = r.ExecutableName,
            RegistryMatchName = r.RegistryMatchName,
            HomepageUrl = r.HomepageUrl,
            IsPortable = r.IsPortable,
            IsSystemCritical = r.IsSystemCritical,
            DefaultFolderName = r.DefaultFolderName,
            PreferredMethod = r.UpdateMethod
        }).ToList();

        var json = JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(dlg.FileName, json);
        StatusMessage = $"Exported {list.Count} recommended apps to {dlg.FileName}.";
        Log("INFO", "Recommended", StatusMessage);
    }

    private void ImportRecommendedProfile()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Recommended Setup JSON (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var json = File.ReadAllText(dlg.FileName);
            var list = JsonSerializer.Deserialize<List<CatalogApp>>(json);
            if (list is null || list.Count == 0) return;

            Settings.CustomRecommendedApps = list;
            _settingsService.Save(Settings);
            RebuildRecommendedApps();
            _ = SyncRecommendedStateAsync(forceFreshRegistry: true);
            StatusMessage = $"Imported {list.Count} apps into Recommended Configuration and verified local installations.";
            Log("INFO", "Recommended", StatusMessage);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(OwnerWindow, $"Failed to import profile: {ex.Message}", "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task HandleDriverActionAsync(DriverEntry driver)
    {
        if (driver.IsBusy) return;

        if (string.IsNullOrWhiteSpace(driver.WuaUpdateId) && string.IsNullOrWhiteSpace(driver.VendorDownloadUrl))
        {
            System.Windows.MessageBox.Show(OwnerWindow, $"{driver.DeviceName} currently has no external update link.", "Driver Current", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // Always prompt for System Restore Point before updating drivers!
        if (Settings.AskRestorePointBeforeDriverUpdates)
        {
            var dlg = new RestorePointDialog(
                _restorePointService,
                driver.DeviceName,
                isDriverUpdate: true,
                Settings.RestorePointPrefix,
                Settings.Bypass24HourRestorePointLimit,
                msg => Log("INFO", "RestorePoint", msg))
            {
                Owner = OwnerWindow
            };

            if (dlg.ShowDialog() != true || dlg.Decision == RestorePointDialogDecision.Cancel)
            {
                Log("INFO", "Drivers", $"Driver update cancelled for {driver.DeviceName} at Restore Point prompt.");
                return;
            }

            if (dlg.Decision == RestorePointDialogDecision.CreatedAndProceed)
                await RefreshRestorePointSummaryAsync();
        }

        if (!string.IsNullOrWhiteSpace(driver.WuaUpdateId))
        {
            driver.IsBusy = true;
            StatusMessage = $"Installing Microsoft-signed driver for {driver.DeviceName}...";
            try
            {
                var (ok, msg) = await _driverScannerService.InstallWuaDriverAsync(driver.WuaUpdateId, line => Log("INFO", "DriverInstall", line));
                StatusMessage = ok ? msg : $"Driver update failed for {driver.DeviceName}.";
                Log(ok ? "INFO" : "ERROR", "DriverInstall", msg);
                if (ok)
                    System.Windows.MessageBox.Show(OwnerWindow, msg, "Driver Updated", MessageBoxButton.OK, MessageBoxImage.Information);
                else
                    ShowErrorDialog($"Driver Update Failed: {driver.DeviceName}", $"Windows Update Agent could not install the driver for {driver.DeviceName}.", msg);

                if (ok)
                {
                    driver.Status = DriverUpdateStatus.UpToDate;
                    driver.WuaUpdateId = null;
                    driver.ProposedVersion = null;
                    NotifyCountersChanged();
                }
            }
            finally
            {
                driver.IsBusy = false;
            }
        }
        else if (!string.IsNullOrWhiteSpace(driver.VendorDownloadUrl))
        {
            Log("INFO", "Drivers", $"Opening driver update source for {driver.DeviceName}: {driver.VendorDownloadUrl}");
            ProcessRunner.OpenUrl(driver.VendorDownloadUrl);
        }
    }

    private bool PromptRestorePointIfConfigured(string targetName, bool isDriver, bool isSystemCritical)
    {
        bool shouldAsk = isDriver
            ? Settings.AskRestorePointBeforeDriverUpdates
            : (isSystemCritical && Settings.AskRestorePointBeforeSystemAppUpdates) || Settings.AskRestorePointBeforeStandardAppUpdates;

        if (!shouldAsk) return true;

        var dlg = new RestorePointDialog(
            _restorePointService,
            targetName,
            isDriver,
            Settings.RestorePointPrefix,
            Settings.Bypass24HourRestorePointLimit,
            msg => Log("INFO", "RestorePoint", msg))
        {
            Owner = OwnerWindow
        };

        if (dlg.ShowDialog() != true || dlg.Decision == RestorePointDialogDecision.Cancel)
            return false;

        if (dlg.Decision == RestorePointDialogDecision.CreatedAndProceed)
            _ = RefreshRestorePointSummaryAsync();

        return true;
    }

    private async Task CreateRestorePointManualAsync()
    {
        var dlg = new RestorePointDialog(
            _restorePointService,
            "Manual Snapshot",
            isDriverUpdate: true,
            Settings.RestorePointPrefix,
            Settings.Bypass24HourRestorePointLimit,
            msg => Log("INFO", "RestorePoint", msg))
        {
            Owner = OwnerWindow
        };

        if (dlg.ShowDialog() == true && dlg.Decision == RestorePointDialogDecision.CreatedAndProceed)
        {
            await RefreshRestorePointSummaryAsync();
            StatusMessage = "System Restore Point created successfully.";
        }
    }

    private async Task RefreshRestorePointSummaryAsync()
    {
        try
        {
            var points = await _restorePointService.GetExistingRestorePointsAsync();
            LatestRestorePointSummary = points.Count > 0
                ? $"Latest: {points[0].FormattedDate} ({points.Count} saved)"
                : "No restore points found";
        }
        catch
        {
            LatestRestorePointSummary = "Status unavailable";
        }
    }

    private async Task OpenDiscoveredAppsDialogAsync()
    {
        if (_cachedRegistryApps.Count == 0)
            _cachedRegistryApps = await Task.Run(() => _discoveryService.ReadRegistryApps());

        var excludedFolders = GetAllExcludedFolders();
        var scanFolders = Settings.AdditionalScanFolders.Append(Settings.DefaultPortableRoot).ToList();
        var candidates = _discoveryService.BuildDiscoveredCandidates(_cachedRegistryApps, scanFolders, _cachedWingetInstalled, MonitoredApps, excludedFolders);

        var dlg = new DiscoveredAppsDialog(candidates) { Owner = OwnerWindow };
        if (dlg.ShowDialog() == true && dlg.SelectedCandidates.Count > 0)
        {
            var newlyAdded = new List<AppEntry>();
            foreach (var c in dlg.SelectedCandidates)
            {
                var sig = KnownAppsResolver.FindSignature(c.Name);
                var entry = new AppEntry
                {
                    Id = "pc-" + CatalogService.SanitizeFolderName(c.Name).ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N")[..4],
                    Name = c.Name,
                    Category = sig?.Category ?? "Utilities",
                    WingetId = c.WingetId ?? sig?.WingetId,
                    GithubRepo = sig?.GithubRepo,
                    OfficialVersionUrl = sig?.OfficialVersionUrl,
                    ExecutableName = sig?.ExecutableName,
                    VersionArguments = sig?.VersionArgs ?? "--version",
                    HomepageUrl = sig?.HomepageUrl,
                    RegistryMatchName = c.Name,
                    DefaultFolderName = CatalogService.SanitizeFolderName(c.Name),
                    InstallPath = c.InstallLocation,
                    InstalledVersion = c.Version,
                    IsPortable = c.IsPortable,
                    IsSystemCritical = sig?.IsSystemCritical ?? false,
                    IsCustom = true,
                    UpdateMethod = !string.IsNullOrWhiteSpace(c.WingetId ?? sig?.WingetId) ? AppUpdateMethod.Winget : AppUpdateMethod.ManualDownload
                };

                KnownAppsResolver.EnrichApp(entry);
                MonitoredApps.Add(entry);
                Settings.CustomMonitoredApps.Add(entry);
                newlyAdded.Add(entry);
                Log("INFO", "Apps", $"Added detected PC app '{entry.Name}' to Monitored Apps (winget: {entry.WingetId ?? "auto-resolve"}).");
            }

            _settingsService.Save(Settings);
            NotifyCountersChanged();

            // Check newly added apps concurrently so they resolve immediately instead of staying Pending!
            using var sem = new SemaphoreSlim(Math.Max(1, Settings.MaxConcurrentChecks));
            await Task.WhenAll(newlyAdded.Select(async a =>
            {
                await sem.WaitAsync();
                try { await RescanSingleAppInPlaceAsync(a); }
                finally { sem.Release(); }
            }));
            _settingsService.Save(Settings);
        }
    }

    private void OpenCustomAppDialog()
    {
        var dlg = new CustomAppDialog { Owner = OwnerWindow };
        if (dlg.ShowDialog() == true && dlg.CreatedApp is not null)
        {
            MonitoredApps.Add(dlg.CreatedApp);
            Settings.CustomMonitoredApps.Add(dlg.CreatedApp);
            _settingsService.Save(Settings);
            NotifyCountersChanged();
            Log("INFO", "Apps", $"Added custom monitored app: {dlg.CreatedApp.Name}");
            _ = RescanSingleAppInPlaceAsync(dlg.CreatedApp);
        }
    }

    private void RemoveMonitoredApp(AppEntry app)
    {
        var confirm = System.Windows.MessageBox.Show(
            OwnerWindow,
            $"Remove '{app.Name}' from your monitored list? (This will NOT uninstall the application from your PC.)",
            "Remove from Monitored Apps",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        MonitoredApps.Remove(app);
        Settings.CustomMonitoredApps.RemoveAll(c => c.Id.Equals(app.Id, StringComparison.OrdinalIgnoreCase));
        if (!app.IsCustom && !Settings.RemovedDefaultAppIds.Contains(app.Id, StringComparer.OrdinalIgnoreCase))
            Settings.RemovedDefaultAppIds.Add(app.Id);

        _settingsService.Save(Settings);
        SyncCatalogState();
        NotifyCountersChanged();
        Log("INFO", "Apps", $"Removed '{app.Name}' from monitored list.");
    }

    private void AddCatalogAppToMonitored(CatalogApp cat)
    {
        var existing = MonitoredApps.FirstOrDefault(a =>
            (!string.IsNullOrWhiteSpace(cat.WingetId) && cat.WingetId.Equals(a.WingetId, StringComparison.OrdinalIgnoreCase)) ||
            a.Name.Equals(cat.Name, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            cat.IsMonitored = true;
            StatusMessage = $"{cat.Name} is already in your Monitored Applications list.";
            return;
        }

        var entry = _catalogService.ToAppEntry(cat);
        MonitoredApps.Add(entry);
        Settings.CustomMonitoredApps.Add(entry);
        Settings.RemovedDefaultAppIds.RemoveAll(id => id.Equals(entry.Id, StringComparison.OrdinalIgnoreCase));
        _settingsService.Save(Settings);

        cat.IsMonitored = true;
        NotifyCountersChanged();
        Log("INFO", "Catalog", $"Added '{cat.Name}' from Catalog to Monitored Applications.");
        _ = RescanSingleAppInPlaceAsync(entry);
    }

    private async Task InstallCatalogAppAsync(CatalogApp cat)
    {
        var entry = MonitoredApps.FirstOrDefault(a =>
            (!string.IsNullOrWhiteSpace(cat.WingetId) && cat.WingetId.Equals(a.WingetId, StringComparison.OrdinalIgnoreCase)) ||
            a.Name.Equals(cat.Name, StringComparison.OrdinalIgnoreCase));

        if (entry is null)
        {
            entry = _catalogService.ToAppEntry(cat);
            if (entry.IsPortable && !string.IsNullOrWhiteSpace(entry.GithubRepo))
                await _versionCheckService.CheckLatestVersionAsync(entry, Settings, new Dictionary<string, WingetPackageInfo>());
        }

        var dlg = new PrepareInstallDialog(entry, Settings) { Owner = OwnerWindow };
        if (dlg.ShowDialog() != true || dlg.ResultRequest is null)
            return;

        if (!PromptRestorePointIfConfigured(entry.Name, isDriver: false, isSystemCritical: entry.IsSystemCritical))
            return;

        cat.IsBusy = true;
        StatusMessage = $"Installing {entry.Name}...";
        try
        {
            var (ok, msg) = await _installerService.InstallAndPrepareAppAsync(dlg.ResultRequest, line => Log("INFO", entry.Name, line));
            StatusMessage = msg;
            Log(ok ? "INFO" : "ERROR", "CatalogInstall", msg);

            if (ok)
            {
                if (!MonitoredApps.Contains(entry))
                {
                    MonitoredApps.Add(entry);
                    Settings.CustomMonitoredApps.Add(entry);
                    _settingsService.Save(Settings);
                }
                cat.IsInstalled = true;
                cat.IsMonitored = true;
                await RescanSingleAppInPlaceAsync(entry);
            }

            System.Windows.MessageBox.Show(OwnerWindow, msg, ok ? "Installation Complete" : "Installation Issue",
                MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally
        {
            cat.IsBusy = false;
        }
    }

    private async Task SearchWingetCatalogOnlineAsync()
    {
        var q = CatalogSearchText.Trim();
        if (string.IsNullOrWhiteSpace(q))
        {
            System.Windows.MessageBox.Show(OwnerWindow, "Type an app name or keyword in the search box first to search the online winget repository.", "Search Winget Online", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        IsSearchingWinget = true;
        StatusMessage = $"Searching online winget repository for \"{q}\"...";
        try
        {
            var results = await _wingetService.SearchAsync(q, limit: 20);
            var previousOnline = CatalogApps.Where(c => c.SourceBadge == "winget Online").ToList();
            foreach (var old in previousOnline)
                CatalogApps.Remove(old);

            int added = 0;
            foreach (var r in results)
            {
                if (CatalogApps.Any(c => !string.IsNullOrWhiteSpace(c.WingetId) && c.WingetId.Equals(r.Id, StringComparison.OrdinalIgnoreCase)))
                    continue;

                CatalogApps.Add(new CatalogApp
                {
                    Id = "winget-" + r.Id.ToLowerInvariant(),
                    Name = r.Name,
                    Category = SelectedCatalogCategory == "All Categories" ? "Utilities" : SelectedCatalogCategory,
                    Description = $"Package from Windows Package Manager (winget) · Latest listed version: {r.Version}",
                    Tags = $"{r.Id} {q}",
                    WingetId = r.Id,
                    DefaultFolderName = CatalogService.SanitizeFolderName(r.Name),
                    SourceBadge = "winget Online"
                });
                added++;
            }

            SyncCatalogState();
            CatalogView.Refresh();
            StatusMessage = $"winget search returned {results.Count} package(s) ({added} new entries added to list).";
            Log("INFO", "WingetSearch", StatusMessage);
        }
        catch (Exception ex)
        {
            StatusMessage = $"winget search error: {ex.Message}";
            Log("ERROR", "WingetSearch", ex.Message);
        }
        finally
        {
            IsSearchingWinget = false;
        }
    }

    private void SyncCatalogState()
    {
        foreach (var cat in CatalogApps)
        {
            var matched = MonitoredApps.FirstOrDefault(a =>
                (!string.IsNullOrWhiteSpace(cat.WingetId) && cat.WingetId.Equals(a.WingetId, StringComparison.OrdinalIgnoreCase)) ||
                a.Name.Equals(cat.Name, StringComparison.OrdinalIgnoreCase));

            cat.IsMonitored = matched is not null;
            cat.IsInstalled = (matched is not null && matched.Status != AppUpdateStatus.NotInstalled) ||
                              _cachedRegistryApps.Any(r => !string.IsNullOrWhiteSpace(cat.RegistryMatchName) &&
                                                           r.DisplayName.Contains(cat.RegistryMatchName, StringComparison.OrdinalIgnoreCase));
        }
    }

    private void SaveOptions()
    {
        Settings.AdditionalScanFolders = ScanFolders.ToList();
        Settings.ExtraExcludedFolders = ExtraExcludedFolders.ToList();
        _settingsService.Save(Settings);
        StatusMessage = "Options saved.";
        Log("INFO", "Options", "Saved user configuration to settings.json.");
    }

    private void BrowsePortableRoot()
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Select default root folder for portable tools (e.g. C:\\Tools)",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        if (Directory.Exists(DefaultPortableRoot)) dlg.SelectedPath = DefaultPortableRoot;
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            DefaultPortableRoot = dlg.SelectedPath;
            if (!ScanFolders.Any(f => f.Equals(dlg.SelectedPath, StringComparison.OrdinalIgnoreCase)))
                ScanFolders.Add(dlg.SelectedPath);
            SaveOptions();
        }
    }

    private void BrowseExclusionsFolder()
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Select Exclusions folder (NEVER scanned for applications or updates)",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        if (Directory.Exists(ExclusionsFolderPath)) dlg.SelectedPath = ExclusionsFolderPath;
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            ExclusionsFolderPath = dlg.SelectedPath;
            SaveOptions();
            Log("INFO", "Exclusions", $"Exclusions folder set to: {ExclusionsFolderPath}");
        }
    }

    private void CreateAndOpenExclusionsFolder()
    {
        if (string.IsNullOrWhiteSpace(ExclusionsFolderPath))
            ExclusionsFolderPath = Path.Combine(DefaultPortableRoot, "Exclusions");
        try
        {
            Directory.CreateDirectory(ExclusionsFolderPath);
            SaveOptions();
            ProcessRunner.OpenFolder(ExclusionsFolderPath);
            StatusMessage = $"Exclusions folder ready: {ExclusionsFolderPath}";
            Log("INFO", "Exclusions", $"Created/opened Exclusions folder: {ExclusionsFolderPath}");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(OwnerWindow, $"Could not create folder: {ex.Message}", "Exclusions Folder", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AddExtraExcludedFolder()
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Select additional folder to exclude from scanning",
            UseDescriptionForTitle = true
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            if (!ExtraExcludedFolders.Any(f => f.Equals(dlg.SelectedPath, StringComparison.OrdinalIgnoreCase)))
            {
                ExtraExcludedFolders.Add(dlg.SelectedPath);
                SaveOptions();
            }
        }
    }

    private void RemoveExtraExcludedFolder(object? param)
    {
        if (param is string folder && ExtraExcludedFolders.Contains(folder))
        {
            ExtraExcludedFolders.Remove(folder);
            SaveOptions();
        }
    }

    private void AddScanFolder()
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Add folder to scan for portable applications",
            UseDescriptionForTitle = true
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            if (!ScanFolders.Any(f => f.Equals(dlg.SelectedPath, StringComparison.OrdinalIgnoreCase)))
            {
                ScanFolders.Add(dlg.SelectedPath);
                SaveOptions();
            }
        }
    }

    private void RemoveScanFolder(object? param)
    {
        if (param is string folder && ScanFolders.Contains(folder))
        {
            ScanFolders.Remove(folder);
            SaveOptions();
        }
    }

    private void ExportSettings()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "JSON Config (*.json)|*.json",
            FileName = "Win11UpdateChecker-Config.json"
        };
        if (dlg.ShowDialog() == true)
        {
            _settingsService.ExportToFile(Settings, dlg.FileName);
            StatusMessage = $"Exported settings to {dlg.FileName}";
            Log("INFO", "Options", StatusMessage);
        }
    }

    private void ImportSettings()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "JSON Config (*.json)|*.json" };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                var imported = _settingsService.ImportFromFile(dlg.FileName);
                if (imported is not null)
                {
                    Settings = imported;
                    _settingsService.Save(Settings);
                    ThemeService.ApplyTheme(Settings.Theme);
                    ScanFolders.Clear();
                    foreach (var f in Settings.AdditionalScanFolders) ScanFolders.Add(f);
                    ExtraExcludedFolders.Clear();
                    foreach (var ef in Settings.ExtraExcludedFolders) ExtraExcludedFolders.Add(ef);
                    InitializeMonitoredAppsAndCatalog();
                    RefreshAllOptionProperties();
                    StatusMessage = "Settings imported successfully.";
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(OwnerWindow, $"Import failed: {ex.Message}", "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ResetSettings()
    {
        var confirm = System.Windows.MessageBox.Show(
            OwnerWindow,
            "Reset all options and monitored app list back to default values?",
            "Reset Options",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes) return;

        Settings = new AppSettings();
        _settingsService.Save(Settings);
        ThemeService.ApplyTheme(Settings.Theme);
        ScanFolders.Clear();
        foreach (var f in Settings.AdditionalScanFolders) ScanFolders.Add(f);
        ExtraExcludedFolders.Clear();
        InitializeMonitoredAppsAndCatalog();
        RefreshAllOptionProperties();
        StatusMessage = "Settings reset to defaults.";
    }

    private void RefreshAllOptionProperties()
    {
        OnPropertyChanged(nameof(SelectedTheme));
        OnPropertyChanged(nameof(DefaultPortableRoot));
        OnPropertyChanged(nameof(AddPortableToUserPathByDefault));
        OnPropertyChanged(nameof(AutoEnsurePortableInPathOnUpdate));
        OnPropertyChanged(nameof(CreateStartMenuShortcutsForTools));
        OnPropertyChanged(nameof(CreateDesktopShortcutsForApps));
        OnPropertyChanged(nameof(ExclusionsFolderPath));
        OnPropertyChanged(nameof(AskRestorePointBeforeDriverUpdates));
        OnPropertyChanged(nameof(AskRestorePointBeforeSystemAppUpdates));
        OnPropertyChanged(nameof(AskRestorePointBeforeStandardAppUpdates));
        OnPropertyChanged(nameof(RestorePointPrefix));
        OnPropertyChanged(nameof(Bypass24HourRestorePointLimit));
        OnPropertyChanged(nameof(AutoScanAppsOnLaunch));
        OnPropertyChanged(nameof(AutoScanDriversOnLaunch));
        OnPropertyChanged(nameof(AutoScanWindowsUpdatesReadOnlyOnLaunch));
        OnPropertyChanged(nameof(UseWingetSource));
        OnPropertyChanged(nameof(UseGitHubAndOfficialFeeds));
        OnPropertyChanged(nameof(IncludePreReleases));
        OnPropertyChanged(nameof(GitHubPersonalAccessToken));
        OnPropertyChanged(nameof(ShowMicrosoftInboxDriversDefault));
        OnPropertyChanged(nameof(EnableGpuVendorChecks));
        OnPropertyChanged(nameof(ShowWindowsUpdatesOnDashboard));
        OnPropertyChanged(nameof(EnableVerboseLogging));
        OnPropertyChanged(nameof(AutoOpenLogOnError));
    }

    private void ShowErrorDialog(string title, string summary, string verboseDetails)
    {
        var dlg = new ErrorDetailsDialog(title, summary, verboseDetails) { Owner = OwnerWindow };
        dlg.ShowDialog();
    }

    private void CopyAllLogsToClipboard()
    {
        if (ActivityLogs.Count == 0) return;
        var text = string.Join(Environment.NewLine, ActivityLogs.Reverse().Select(l => l.FormattedLine));
        System.Windows.Clipboard.SetText(text);
        StatusMessage = $"Copied {ActivityLogs.Count} diagnostic log line(s) to clipboard.";
    }

    private void InspectSelectedLogEntry()
    {
        if (SelectedLogEntry is null) return;
        ShowErrorDialog(
            $"[{SelectedLogEntry.Level}] {SelectedLogEntry.Source} ({SelectedLogEntry.Timestamp:HH:mm:ss})",
            "Full diagnostic log entry:",
            SelectedLogEntry.Message);
    }

    private bool FilterLog(object obj)
    {
        if (obj is not LogEntry entry) return false;
        if (!ShowOnlyErrorAndWarnLogs) return true;
        return entry.Level.Equals("ERROR", StringComparison.OrdinalIgnoreCase) ||
               entry.Level.Equals("WARN", StringComparison.OrdinalIgnoreCase);
    }

    private bool FilterApp(object obj)
    {
        if (obj is not AppEntry a) return false;

        if (SelectedAppCategory != "All Categories" && !a.Category.Equals(SelectedAppCategory, StringComparison.OrdinalIgnoreCase))
            return false;

        if (SelectedAppStatusFilter != "All Statuses")
        {
            var match = SelectedAppStatusFilter switch
            {
                "Update Available" => a.Status == AppUpdateStatus.UpdateAvailable,
                "Not Installed" => a.Status == AppUpdateStatus.NotInstalled,
                "Up to Date" => a.Status == AppUpdateStatus.UpToDate,
                "Manual Check" => a.Status == AppUpdateStatus.NoFeedFound,
                "Error" => a.Status == AppUpdateStatus.Error,
                _ => true
            };
            if (!match) return false;
        }

        if (!string.IsNullOrWhiteSpace(AppSearchText))
        {
            var q = AppSearchText.Trim();
            return a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   a.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   (a.WingetId?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   (a.InstallPath?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
        }

        return true;
    }

    private bool FilterDriver(object obj)
    {
        if (obj is not DriverEntry d) return false;

        if (!ShowInboxDrivers && d.IsMicrosoftInbox && d.Status != DriverUpdateStatus.UpdateProposed)
            return false;

        if (ShowOnlyProposedDrivers && d.Status != DriverUpdateStatus.UpdateProposed)
            return false;

        if (SelectedDriverClass != "All Classes" && !d.DeviceClass.Equals(SelectedDriverClass, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrWhiteSpace(DriverSearchText))
        {
            var q = DriverSearchText.Trim();
            return d.DeviceName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   d.Manufacturer.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   d.DriverProvider.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   d.DeviceClass.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   d.DriverVersion.Contains(q, StringComparison.OrdinalIgnoreCase);
        }

        return true;
    }

    private async Task RefreshInstallMeDetectionAsync()
    {
        try
        {
            StatusMessage = "Checking which post-format apps are already installed across PC, C:\\Tools, and scan folders...";
            if (_cachedRegistryApps.Count == 0)
                _cachedRegistryApps = await Task.Run(() => _discoveryService.ReadRegistryApps());

            var wingetMap = _cachedWingetInstalled
                .GroupBy(w => w.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var excludedFolders = GetAllExcludedFolders();
            var scanFolders = Settings.AdditionalScanFolders
                .Append(Settings.DefaultPortableRoot)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            await Task.Run(() => _installMeCatalogService.DetectInstalledItems(
                InstallMeApps, _cachedRegistryApps, wingetMap, scanFolders, Settings.DefaultPortableRoot, excludedFolders));
            _installMeDetectedOnce = true;
            InstallMeView.Refresh();
            NotifyCountersChanged();
            StatusMessage = $"Install Me scan complete — {InstallMeInstalledCount} of {InstallMeTotalCount} already installed.";
            Log("INFO", "InstallMe", StatusMessage);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Install Me detection error: {ex.Message}";
            Log("ERROR", "InstallMe", DiagnosticLogger.FormatException(ex));
        }
    }

    private void RemoveInstallMeItem(InstallMeItem item)
    {
        InstallMeApps.Remove(item);
        Settings.CustomInstallMeApps.RemoveAll(c =>
            c.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase) ||
            KnownAppsResolver.NormalizeAppName(c.Name).Equals(KnownAppsResolver.NormalizeAppName(item.Name), StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(item.Id) && !Settings.RemovedInstallMeIds.Contains(item.Id, StringComparer.OrdinalIgnoreCase))
            Settings.RemovedInstallMeIds.Add(item.Id);

        var normKey = "name:" + KnownAppsResolver.NormalizeAppName(item.Name);
        if (!Settings.RemovedInstallMeIds.Contains(normKey, StringComparer.OrdinalIgnoreCase))
            Settings.RemovedInstallMeIds.Add(normKey);

        _settingsService.Save(Settings);
        InstallMeView.Refresh();
        NotifyCountersChanged();
        StatusMessage = $"Permanently deleted '{item.Name}' from Install Me (use 'Restore Deleted' anytime to bring defaults back).";
        Log("INFO", "InstallMe", StatusMessage);
    }

    private void RestoreRemovedInstallMe()
    {
        if (Settings.RemovedInstallMeIds.Count == 0)
        {
            StatusMessage = "No deleted Install Me items to restore.";
            return;
        }

        Settings.RemovedInstallMeIds.Clear();
        _settingsService.Save(Settings);
        RebuildInstallMeApps();
        _ = RefreshInstallMeDetectionAsync();
        StatusMessage = "Restored all previously deleted default apps to Install Me.";
        Log("INFO", "InstallMe", StatusMessage);
    }

    private async Task DetectAndAddPcAppsToInstallMeAsync()
    {
        try
        {
            StatusMessage = "Scanning PC Registry & portable folders for additional installed apps to add to Install Me...";
            _cachedRegistryApps = await Task.Run(() => _discoveryService.ReadRegistryApps());
            if (_cachedWingetInstalled.Count == 0 && Settings.UseWingetSource)
                _cachedWingetInstalled = await _wingetService.GetInstalledPackagesAsync();

            var excludedFolders = GetAllExcludedFolders();
            var scanFolders = Settings.AdditionalScanFolders
                .Append(Settings.DefaultPortableRoot)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var candidates = _discoveryService.BuildDiscoveredCandidates(_cachedRegistryApps, scanFolders, _cachedWingetInstalled, Array.Empty<AppEntry>(), excludedFolders);

            int added = 0;
            foreach (var c in candidates)
            {
                if (IsInstallMeRemoved(null, c.Name)) continue;

                var normName = KnownAppsResolver.NormalizeAppName(c.Name);
                bool exists = InstallMeApps.Any(i =>
                    KnownAppsResolver.NormalizeAppName(i.Name).Equals(normName, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(c.WingetId) && !KnownAppsResolver.IsSyntheticWingetId(c.WingetId) &&
                     string.Equals(i.WingetId, c.WingetId, StringComparison.OrdinalIgnoreCase)));

                if (exists) continue;

                var sig = KnownAppsResolver.FindSignature(c.Name);
                var folderName = CatalogService.SanitizeFolderName(c.Name);
                var id = "im-pc-" + folderName.ToLowerInvariant();
                if (IsInstallMeRemoved(id, c.Name)) continue;

                bool isPortable = c.IsPortable;
                bool isService = sig?.IsSystemService ?? false;
                var newItem = new InstallMeItem
                {
                    Id = id,
                    Name = c.Name,
                    Category = isService
                        ? "System Services & Runtimes"
                        : isPortable
                            ? "Portable Tools (C:\\Tools)"
                            : "Dev, IDEs & Utilities",
                    Description = isPortable
                        ? $"Portable folder detected at {c.InstallLocation} — installs to C:\\Tools\\{folderName}"
                        : $"Detected on this PC ({c.Publisher ?? c.Source})",
                    Tags = $"{c.Publisher} {c.Source} pc-detected".Trim(),
                    WingetId = c.WingetId ?? sig?.WingetId,
                    GithubRepo = sig?.GithubRepo,
                    ExecutableName = sig?.ExecutableName,
                    RegistryMatchPattern = System.Text.RegularExpressions.Regex.Escape(KnownAppsResolver.NormalizeAppName(c.Name)),
                    HomepageUrl = sig?.HomepageUrl,
                    DefaultFolderName = folderName,
                    IsPortable = isPortable,
                    IsSystemService = isService,
                    SystemInstallCommand = sig?.SystemInstallCommand,
                    SystemInstallArgs = sig?.SystemInstallArgs,
                    AutoUpdatesBuiltIn = !isPortable && !isService,
                    IsInstalled = true,
                    DetectedVersion = string.IsNullOrWhiteSpace(c.Version) ? "Installed" : c.Version,
                    CurrentOrTargetLocation = !string.IsNullOrWhiteSpace(c.InstallLocation)
                        ? c.InstallLocation
                        : (isPortable ? Path.Combine(Settings.DefaultPortableRoot, folderName) : (c.WingetId ?? "Detected on PC")),
                    StatusMessage = "Detected on this PC"
                };

                Settings.CustomInstallMeApps.Add(newItem);
                InstallMeApps.Add(newItem);
                added++;
            }

            if (added > 0)
            {
                _settingsService.Save(Settings);
                InstallMeView.Refresh();
                NotifyCountersChanged();
            }

            StatusMessage = added > 0
                ? $"Detected and added {added} additional PC app(s) to Install Me! Click ✕ on any you don't want."
                : "No additional undetected PC apps found — your Install Me list already covers them.";
            Log("INFO", "InstallMe", StatusMessage);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Install Me PC scan error: {ex.Message}";
            Log("ERROR", "InstallMe", DiagnosticLogger.FormatException(ex));
        }
    }

    private void ExportInstallMeProfile()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Install Me Profile JSON (*.json)|*.json",
            FileName = "Win11-InstallMe-List.json"
        };
        if (dlg.ShowDialog() != true) return;

        var json = JsonSerializer.Serialize(InstallMeApps.ToList(), new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(dlg.FileName, json);
        StatusMessage = $"Exported {InstallMeApps.Count} Install Me apps to {dlg.FileName}.";
        Log("INFO", "InstallMe", StatusMessage);
    }

    private void ImportInstallMeProfile()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Install Me Profile JSON (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var json = File.ReadAllText(dlg.FileName);
            var list = JsonSerializer.Deserialize<List<InstallMeItem>>(json);
            if (list is null || list.Count == 0) return;

            Settings.CustomInstallMeApps = list;
            _settingsService.Save(Settings);
            RebuildInstallMeApps();
            _ = RefreshInstallMeDetectionAsync();
            StatusMessage = $"Imported {list.Count} apps into Install Me.";
            Log("INFO", "InstallMe", StatusMessage);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(OwnerWindow, $"Failed to import Install Me list: {ex.Message}", "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task InstallSingleInstallMeAsync(InstallMeItem item)
    {
        if (item.IsBusy) return;
        bool hasAutoSource = !string.IsNullOrWhiteSpace(item.WingetId) ||
                             !string.IsNullOrWhiteSpace(item.GithubRepo) ||
                             !string.IsNullOrWhiteSpace(item.SystemInstallCommand);
        if (!hasAutoSource)
        {
            ProcessRunner.OpenUrl(item.HomepageUrl);
            return;
        }

        var targetSummary = item.GetDefaultTargetLocation(Settings.DefaultPortableRoot);
        var confirm = System.Windows.MessageBox.Show(
            OwnerWindow,
            $"Install '{item.Name}'?\n\nMode: {item.InstallModeLabel}\nTarget: {targetSummary}\n\nNote: This app will NOT be added to your Monitored Applications list.",
            "Install Application",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        var (ok, msg) = await ExecuteInstallMeCoreAsync(item);
        _cachedRegistryApps = await Task.Run(() => _discoveryService.ReadRegistryApps());
        await RefreshInstallMeDetectionAsync();

        if (ok)
            System.Windows.MessageBox.Show(OwnerWindow, msg, "Installation Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        else
            ShowErrorDialog($"Install Failed: {item.Name}", $"Could not install {item.Name}.", msg);
    }

    private async Task InstallSelectedInstallMeAsync()
    {
        var selected = InstallMeApps.Where(i => i.IsSelected).ToList();
        if (selected.Count == 0)
        {
            System.Windows.MessageBox.Show(OwnerWindow, "Check one or more apps (or click a quick preset like Browsers or Fresh Format Essentials) first.", "Nothing Selected", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var listText = string.Join("\n", selected.Select(i => $"• {i.Name}  →  {i.GetDefaultTargetLocation(Settings.DefaultPortableRoot)}"));
        var confirm = System.Windows.MessageBox.Show(
            OwnerWindow,
            $"Ready to install {selected.Count} app(s):\n\n{listText}\n\nPortable apps go to {Settings.DefaultPortableRoot}\\<AppName> (+ PATH & Shortcuts), system services install natively, and NONE are added to Monitored Applications. Proceed?",
            "Confirm Post-Format Batch Install",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        bool anyService = selected.Any(i => i.IsSystemService);
        if (!PromptRestorePointIfConfigured($"Install Me ({selected.Count} apps)", isDriver: false, isSystemCritical: anyService))
            return;

        IsBusy = true;
        int okCount = 0;
        var failures = new List<string>();
        try
        {
            for (int i = 0; i < selected.Count; i++)
            {
                var item = selected[i];
                StatusMessage = $"Installing ({i + 1}/{selected.Count}): {item.Name}...";
                var (ok, msg) = await ExecuteInstallMeCoreAsync(item);
                if (ok) okCount++;
                else failures.Add($"=== {item.Name} ===\n{msg}");
            }
        }
        finally
        {
            IsBusy = false;
        }

        _cachedRegistryApps = await Task.Run(() => _discoveryService.ReadRegistryApps());
        await RefreshInstallMeDetectionAsync();

        if (failures.Count == 0)
            System.Windows.MessageBox.Show(OwnerWindow, $"All {okCount} selected app(s) installed cleanly!", "Install Me Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        else
            ShowErrorDialog("Batch Install Completed With Issues", $"{okCount}/{selected.Count} succeeded; {failures.Count} failed.", string.Join("\n\n", failures));
    }

    private async Task<(bool Success, string Message)> ExecuteInstallMeCoreAsync(InstallMeItem item)
    {
        item.IsBusy = true;
        item.StatusMessage = "Preparing...";
        try
        {
            var entry = item.ToAppEntry();

            // Resolve latest portable release download URL from GitHub when deploying into C:\Tools
            if (entry.IsPortable && !string.IsNullOrWhiteSpace(entry.GithubRepo) && string.IsNullOrWhiteSpace(entry.DirectDownloadUrl))
            {
                await _versionCheckService.CheckLatestVersionAsync(entry, Settings, new Dictionary<string, WingetPackageInfo>());
            }

            var targetFolder = entry.IsPortable
                ? Path.Combine(string.IsNullOrWhiteSpace(Settings.DefaultPortableRoot) ? @"C:\Tools" : Settings.DefaultPortableRoot,
                    string.IsNullOrWhiteSpace(entry.DefaultFolderName) ? CatalogService.SanitizeFolderName(entry.Name) : entry.DefaultFolderName)
                : string.Empty;

            var useDirect = !entry.IsSystemService && entry.IsPortable && !string.IsNullOrWhiteSpace(entry.DirectDownloadUrl);
            var req = new InstallRequest(
                entry,
                targetFolder,
                AddToUserPath: !entry.IsSystemService && entry.IsPortable && Settings.AddPortableToUserPathByDefault,
                UsePortableDirectDownload: useDirect,
                CreateStartMenuShortcut: !entry.IsSystemService && entry.IsPortable && Settings.CreateStartMenuShortcutsForTools,
                CreateDesktopShortcut: !entry.IsSystemService && Settings.CreateDesktopShortcutsForApps);

            item.StatusMessage = entry.IsSystemService
                ? "Installing system service..."
                : entry.IsPortable
                    ? $"Deploying to {targetFolder}..."
                    : "Installing...";

            var (ok, msg) = await _installerService.InstallAndPrepareAppAsync(req, l => Log("INFO", item.Name, l));
            if (ok)
            {
                item.IsInstalled = true;
                item.IsSelected = false;
                item.StatusMessage = "Installed";
                if (entry.IsPortable && !string.IsNullOrWhiteSpace(targetFolder))
                    item.CurrentOrTargetLocation = targetFolder;
                return (true, $"{msg}\n\n(Not added to Monitored Applications.)");
            }

            item.StatusMessage = "Failed";
            return (false, msg);
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    private bool FilterInstallMe(object obj)
    {
        if (obj is not InstallMeItem i) return false;
        if (ShowOnlyMissingInstallMe && i.IsInstalled) return false;
        if (SelectedInstallMeCategory != "All Categories" && !i.Category.Equals(SelectedInstallMeCategory, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.IsNullOrWhiteSpace(InstallMeSearchText))
        {
            var q = InstallMeSearchText.Trim();
            return i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   i.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   i.Tags.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   i.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   (i.WingetId?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
        }
        return true;
    }

    private async Task RefreshRuntimesDetectionAsync()
    {
        try
        {
            StatusMessage = "Scanning installed .NET, Visual C++, DirectX, Java, Python & SDK runtimes...";
            if (_cachedRegistryApps.Count == 0)
                _cachedRegistryApps = await Task.Run(() => _discoveryService.ReadRegistryApps());

            var wingetMap = _cachedWingetInstalled
                .GroupBy(w => w.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            await _runtimeCatalogService.DetectInstalledRuntimesAsync(RuntimeLibraries, _cachedRegistryApps, wingetMap);
            _runtimesDetectedOnce = true;
            RuntimesView.Refresh();
            NotifyCountersChanged();
            StatusMessage = $"Runtimes & SDKs scan complete — {RuntimesInstalledCount} of {RuntimesTotalCount} detected as installed.";
            Log("INFO", "Runtimes", StatusMessage);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Runtime detection error: {ex.Message}";
            Log("ERROR", "Runtimes", DiagnosticLogger.FormatException(ex));
        }
    }

    private async Task InstallSingleRuntimeAsync(RuntimeLibraryItem rt)
    {
        if (rt.IsBusy) return;

        if (string.IsNullOrWhiteSpace(rt.WingetId) && string.IsNullOrWhiteSpace(rt.SystemInstallCommand))
        {
            ProcessRunner.OpenUrl(rt.HomepageUrl);
            return;
        }

        var confirm = System.Windows.MessageBox.Show(
            OwnerWindow,
            $"Install / repair '{rt.Name}'?\n\nSource: {rt.PackageSourceLabel}",
            "Confirm Runtime / SDK Installation",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        if (!PromptRestorePointIfConfigured(rt.Name, isDriver: false, isSystemCritical: true))
            return;

        var (ok, msg) = await ExecuteRuntimeInstallAsync(rt);
        await RefreshRuntimesDetectionAsync();

        if (ok)
            System.Windows.MessageBox.Show(OwnerWindow, msg, "Runtime Installed", MessageBoxButton.OK, MessageBoxImage.Information);
        else
            ShowErrorDialog($"Runtime Install Failed: {rt.Name}", $"Could not install {rt.Name}.", msg);
    }

    private void SelectRecommendedRuntimes()
    {
        // Smart conflict avoidance: if ANY Java JDK/JRE is already installed, skip adding a second Java!
        var existingJava = RuntimeLibraries.FirstOrDefault(r =>
            r.Category == "Java (JRE & JDK)" &&
            r.IsInstalled &&
            !r.Id.Contains("maven", StringComparison.OrdinalIgnoreCase) &&
            !r.Id.Contains("gradle", StringComparison.OrdinalIgnoreCase));

        int selectedCount = 0;
        foreach (var r in RuntimeLibraries)
        {
            if (r.Id == "temurin-21-jdk" && existingJava is not null)
            {
                r.IsSelected = false;
                continue;
            }

            r.IsSelected = r.IsRecommended && !r.IsInstalled;
            if (r.IsSelected) selectedCount++;
        }

        var javaNote = existingJava is not null
            ? $" (skipped Temurin 21 since '{existingJava.Name}' is already installed)"
            : string.Empty;

        StatusMessage = selectedCount > 0
            ? $"Selected {selectedCount} missing recommended essential runtime(s){javaNote}."
            : $"All recommended essential runtimes are already installed{javaNote}!";
    }

    private async Task InstallRecommendedRuntimesAsync()
    {
        if (!_runtimesDetectedOnce)
            await RefreshRuntimesDetectionAsync();

        SelectRecommendedRuntimes();

        var selected = RuntimeLibraries.Where(r => r.IsSelected).ToList();
        if (selected.Count == 0)
        {
            System.Windows.MessageBox.Show(
                OwnerWindow,
                "All recommended essential runtimes (.NET 8 & 10 Desktop, VC++ 2015–2022 & 2013, DirectX Legacy, WebView2, and Java) are already installed on your PC!",
                "Already Up to Date",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        await InstallSelectedRuntimesAsync();
    }

    private async Task InstallSelectedRuntimesAsync()
    {
        var selected = RuntimeLibraries.Where(r => r.IsSelected).ToList();
        if (selected.Count == 0)
        {
            System.Windows.MessageBox.Show(OwnerWindow, "Select one or more runtimes/SDKs (or click a preset bundle like 'Gaming Essentials') first.", "Nothing Selected", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var listText = string.Join("\n", selected.Select(r => $"• {r.Name} ({r.PackageSourceLabel})"));
        var confirm = System.Windows.MessageBox.Show(
            OwnerWindow,
            $"Ready to install {selected.Count} runtime(s) / SDK(s):\n\n{listText}\n\nProceed?",
            "Confirm Batch Runtime Installation",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        if (!PromptRestorePointIfConfigured($"{selected.Count} Runtimes & SDKs", isDriver: false, isSystemCritical: true))
            return;

        IsBusy = true;
        int okCount = 0;
        var failures = new List<string>();
        try
        {
            for (int i = 0; i < selected.Count; i++)
            {
                var rt = selected[i];
                StatusMessage = $"Installing runtime ({i + 1}/{selected.Count}): {rt.Name}...";
                var (ok, msg) = await ExecuteRuntimeInstallAsync(rt);
                if (ok) okCount++;
                else failures.Add($"=== {rt.Name} ===\n{msg}");
            }
        }
        finally
        {
            IsBusy = false;
        }

        _cachedRegistryApps = await Task.Run(() => _discoveryService.ReadRegistryApps());
        await RefreshRuntimesDetectionAsync();

        if (failures.Count == 0)
        {
            System.Windows.MessageBox.Show(OwnerWindow, $"All {okCount} selected runtime(s)/SDK(s) installed successfully!", "Runtimes Installed", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            ShowErrorDialog("Batch Runtime Install Completed With Issues", $"{okCount}/{selected.Count} succeeded; {failures.Count} failed.", string.Join("\n\n", failures));
        }
    }

    private async Task<(bool Success, string Message)> ExecuteRuntimeInstallAsync(RuntimeLibraryItem rt)
    {
        rt.IsBusy = true;
        rt.StatusMessage = "Installing...";
        try
        {
            if (!string.IsNullOrWhiteSpace(rt.SystemInstallCommand))
            {
                var args = rt.SystemInstallArgs ?? string.Empty;
                Log("INFO", "Runtimes", $"Executing system feature install: {rt.SystemInstallCommand} {args}");
                var sysRes = await ProcessRunner.RunAsync(rt.SystemInstallCommand, args, timeoutMs: 600_000, onOutputLine: l => Log("INFO", rt.Name, l));
                if (sysRes.ExitCode is 0 or 3010)
                {
                    rt.StatusMessage = "Installed";
                    return (true, $"{rt.Name} installed successfully.");
                }
                rt.StatusMessage = "Failed";
                return (false, DiagnosticLogger.FormatProcessFailure(rt.SystemInstallCommand, args, sysRes));
            }

            if (!string.IsNullOrWhiteSpace(rt.WingetId) && _wingetService.IsAvailable)
            {
                var res = await _wingetService.InstallPackageAsync(rt.WingetId, customLocation: null, onLog: l => Log("INFO", rt.Name, l));
                if (res.ExitCode is 0 or 3010 or WingetService.ExitCodeNoApplicableUpdate)
                {
                    rt.StatusMessage = "Installed";
                    return (true, $"{rt.Name} installed/verified via winget ({rt.WingetId}).");
                }
                rt.StatusMessage = "Failed";
                return (false, DiagnosticLogger.FormatProcessFailure("winget", $"install --id \"{rt.WingetId}\" -e", res));
            }

            ProcessRunner.OpenUrl(rt.HomepageUrl);
            rt.StatusMessage = "Opened official page";
            return (true, $"Opened official download page for {rt.Name}.");
        }
        finally
        {
            rt.IsBusy = false;
        }
    }

    private bool FilterRuntime(object obj)
    {
        if (obj is not RuntimeLibraryItem r) return false;
        if (ShowOnlyMissingRuntimes && r.IsInstalled) return false;
        if (SelectedRuntimeCategory != "All Categories" && !r.Category.Equals(SelectedRuntimeCategory, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.IsNullOrWhiteSpace(RuntimeSearchText))
        {
            var q = RuntimeSearchText.Trim();
            return r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   r.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   r.Tags.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   r.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   (r.WingetId?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
        }
        return true;
    }

    private bool FilterCatalog(object obj)
    {
        if (obj is not CatalogApp c) return false;

        if (SelectedCatalogCategory != "All Categories" && !c.Category.Equals(SelectedCatalogCategory, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrWhiteSpace(CatalogSearchText))
        {
            var q = CatalogSearchText.Trim();
            return c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   c.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   c.Tags.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   c.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   (c.WingetId?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
        }

        return true;
    }

    private void NotifyCountersChanged()
    {
        OnPropertyChanged(nameof(AppsUpdateCount));
        OnPropertyChanged(nameof(AppsNotInstalledCount));
        OnPropertyChanged(nameof(AppsTotalCount));
        OnPropertyChanged(nameof(DriversProposedCount));
        OnPropertyChanged(nameof(DriversTotalCount));
        OnPropertyChanged(nameof(WindowsUpdatesCount));
        OnPropertyChanged(nameof(RecommendedInstalledCount));
        OnPropertyChanged(nameof(RecommendedMissingCount));
        OnPropertyChanged(nameof(RecommendedTotalCount));
        OnPropertyChanged(nameof(RuntimesInstalledCount));
        OnPropertyChanged(nameof(RuntimesTotalCount));
        OnPropertyChanged(nameof(InstallMeInstalledCount));
        OnPropertyChanged(nameof(InstallMeTotalCount));
    }

    public void Log(string level, string source, string message)
    {
        DiagnosticLogger.Write(level, source, message);
    }

    private void OnDiagnosticEntryLogged(LogEntry entry)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        void AddToUi()
        {
            ActivityLogs.Insert(0, entry);
            if (ActivityLogs.Count > 800) ActivityLogs.RemoveAt(ActivityLogs.Count - 1);

            if (entry.Level.Equals("ERROR", StringComparison.OrdinalIgnoreCase))
            {
                ErrorLogCount++;
                if (Settings.AutoOpenLogOnError && !ShowLogDrawer)
                    ShowLogDrawer = true;
            }
            else if (entry.Level.Equals("WARN", StringComparison.OrdinalIgnoreCase))
            {
                WarnLogCount++;
            }
        }

        if (dispatcher is null || dispatcher.CheckAccess())
            AddToUi();
        else
            dispatcher.BeginInvoke(AddToUi);
    }

    private static bool CheckIsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
