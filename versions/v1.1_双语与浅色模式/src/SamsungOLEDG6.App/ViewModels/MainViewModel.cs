using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using SamsungOLEDG6.App.Localization;
using SamsungOLEDG6.App.Services;
using SamsungOLEDG6.Core.Logging;
using SamsungOLEDG6.Core.Models;
using SamsungOLEDG6.Core.Services;

namespace SamsungOLEDG6.App.ViewModels;

public sealed class NavItemVm : ObservableObject
{
    private bool _isSelected;

    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Glyph { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}

public sealed class GameModeVm : ObservableObject
{
    private bool _isApplied;

    public required string Key { get; init; }
    public required string Name { get; init; }
    public required string Subtitle { get; init; }
    public required string Glyph { get; init; }
    public required string ParamsText { get; init; }
    public double Brightness { get; init; }
    public double Contrast { get; init; }
    public double Sharpness { get; init; }
    public byte? ColorPreset { get; init; }
    public uint? Refresh { get; init; }
    public bool? Hdr { get; init; }

    public bool IsApplied
    {
        get => _isApplied;
        set => Set(ref _isApplied, value);
    }
}

/// <summary>
/// 主视图模型：把真实的显示器能力（EDID / CCD / DDC-CI）映射为界面状态。
/// 所有“不可用”的能力都会显式标注原因，不会出现只有按钮没有功能的控件。
/// </summary>
public sealed class MainViewModel : ObservableObject, IDisposable
{
    private const string AppVersion = "V1.1";
    private const string ProductName = "Samsung OLED G6 Control Center";

    private readonly FileLogger _log;
    private readonly MonitorService _monitorService;
    private readonly DisplayModeService _modeService;
    private readonly GpuService _gpuService;
    private readonly IccService _iccService;
    private readonly ProfileService _profileService;
    private readonly SettingsService _settingsService;
    private readonly OledGuardian _oled;
    private readonly StartupService _startup;
    private readonly AppProfileSwitcher _switcher;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _liveTimer;
    private readonly DispatcherTimer _saveDebounce;
    private readonly List<double> _brightnessSamples = new();

    private DdcSession? _ddc;
    private readonly object _ddcGate = new();
    private string _ddcDeviceKey = string.Empty;
    private DateTime _nextDdcRetry = DateTime.MinValue;
    private int _loadToken;
    private MonitorDevice? _selectedMonitor;
    private string _currentPage = "Home";
    private string _statusMessage = "正在读取显示器…";
    private bool _statusIsError;
    private bool _isBusy;
    private int _sampleCounter;

    private string _monitorName = "正在识别…";
    private string _monitorModel = "-";
    private string _serialNumber = "-";
    private string _manufactureDate = "-";
    private string _panelInfo = "-";
    private string _edidVersion = "-";
    private string _connectionName = "-";
    private string _resolutionText = "-";
    private string _refreshText = "-";
    private string _hdrText = "-";
    private string _ddcText = "-";
    private string _ddcShort = "DDC/CI 检测中";
    private string _gpuName = "-";
    private string _gpuDriver = "-";
    private string _panelBitDepth = "-";
    private bool _isTargetModel;
    private bool _isHdrSupported;
    private bool _isHdrEnabled;
    private string _brightnessText = "-";
    private string _colorTempText = "-";
    private string _usageTimeText = "不支持读取";
    private string _vrrText = "-";
    private OledStatus _oledStatus = new() { ProtectScore = 100 };
    private string _reminderTitle = string.Empty;
    private string _reminderMessage = string.Empty;
    private bool _isReminderVisible;
    private string _currentIcc = "读取中…";
    private IccProfileInfo? _selectedIcc;
    private string _newProfileName = "我的配置";
    private bool _autoSwitchEnabled;
    private string _diagnosticSummary = string.Empty;

    public MainViewModel()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        _log = new FileLogger();
        _settingsService = new SettingsService(_log);
        var settings = _settingsService.Load();
        LocalizationService.Instance.SetLanguage(settings.Language);
        _profileService = new ProfileService(_log, _settingsService.DataDirectory);
        _monitorService = new MonitorService(_log);
        _modeService = new DisplayModeService(_log);
        _gpuService = new GpuService();
        _iccService = new IccService(_log);
        _startup = new StartupService(_log);
        _switcher = new AppProfileSwitcher(_log);

        Monitors = new ObservableCollection<MonitorDevice>();
        PictureParameters = new ObservableCollection<ParameterVm>();
        ColorPresets = new ObservableCollection<ChoiceVm>();
        InputSources = new ObservableCollection<ChoiceVm>();
        RefreshOptions = new ObservableCollection<RefreshOptionVm>();
        ResolutionOptions = new ObservableCollection<ResolutionOptionVm>();
        Profiles = new ObservableCollection<MonitorProfile>();
        IccProfiles = new ObservableCollection<IccProfileInfo>();
        VcpRows = new ObservableCollection<VcpRowVm>();
        Rules = new ObservableCollection<RuleVm>();
        LogLines = new ObservableCollection<string>();
        GameModes = BuildGameModes();
        NavItems = BuildNavItems();

        BrightnessHistory = new ObservableCollection<double>();
        BuildCommands();

        _oled = new OledGuardian(_log, _settingsService.DataDirectory)
        {
            StaticThresholdMinutes = settings.StaticReminderMinutes,
            RestReminderMinutes = settings.ScreenOffReminderMinutes,
            RemindersEnabled = settings.OledRemindersEnabled,
            GameExitReminder = settings.GameExitReminder
        };
        _oled.Updated += s => _dispatcher.BeginInvoke(() => OledStatus = s);
        _oled.Reminder += (title, message) => _dispatcher.BeginInvoke(() => ShowReminder(title, message));
        _oled.BrightnessProvider = () =>
            BrightnessParameter is { IsSupported: true } p && p.Maximum > 0
                ? p.Value / p.Maximum * 100
                : 0;

        _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _liveTimer.Tick += (_, _) => LiveTick();
        _liveTimer.Start();

        _saveDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _saveDebounce.Tick += (_, _) =>
        {
            _saveDebounce.Stop();
            _settingsService.Save();
        };

        ToggleStartWithWindows = settings.StartWithWindows;
        MinimizeToTray = settings.MinimizeToTray;
        CloseToTray = settings.CloseToTray;
        AutoSwitchEnabled = settings.AutoSwitchProfiles;
        StaticReminderMinutes = settings.StaticReminderMinutes;
        ScreenOffReminderMinutes = settings.ScreenOffReminderMinutes;
        OledRemindersEnabled = settings.OledRemindersEnabled;
        GameExitReminder = settings.GameExitReminder;
        TaskbarDimEnabled = settings.TaskbarDimEnabled;
        TaskbarDimOpacity = settings.TaskbarDimOpacity;
        DarkDesktopHint = settings.DarkDesktopHint;
        SelectedAppearance = ModeToLabel(settings.AppearanceMode);
        SelectedLanguage = string.Equals(settings.Language, "en-US", StringComparison.OrdinalIgnoreCase) ? "English" : "中文";
        ThemeManager.ThemeChanged += (_, _) =>
            _dispatcher.BeginInvoke(new Action(() => ThemeStatusText = BuildThemeStatus(ThemeManager.Mode)));
        CurrentPage = string.IsNullOrWhiteSpace(settings.LastPage) ? "Home" : settings.LastPage;

        RefreshHardware(initial: true);
        _nextDdcRetry = DateTime.UtcNow.AddSeconds(12);
        ApplyStartupSetting();

        _switcher.Enabled = AutoSwitchEnabled;
        _switcher.RulesProvider = () => _profileService.Rules;
        _switcher.ProfileResolver = id => _profileService.Find(id);
        _switcher.ProfileTriggered += (profile, process) =>
            _dispatcher.BeginInvoke(() =>
            {
                ApplyProfile(profile);
                ShowReminder("已按应用切换配置", $"检测到 {process}，已应用配置「{profile.Name}」。");
            });
        _switcher.Start();
        _oled.Start();

        _log.Info($"{ProductName} {AppVersion} 启动");
    }

    // ------------------------------------------------------------------
    // 集合
    // ------------------------------------------------------------------
    public ObservableCollection<NavItemVm> NavItems { get; }
    public ObservableCollection<MonitorDevice> Monitors { get; }
    public ObservableCollection<ParameterVm> PictureParameters { get; }
    public ObservableCollection<ChoiceVm> ColorPresets { get; }
    public ObservableCollection<ChoiceVm> InputSources { get; }
    public ObservableCollection<RefreshOptionVm> RefreshOptions { get; }
    public ObservableCollection<ResolutionOptionVm> ResolutionOptions { get; }
    public ObservableCollection<MonitorProfile> Profiles { get; }
    public ObservableCollection<IccProfileInfo> IccProfiles { get; }
    public ObservableCollection<VcpRowVm> VcpRows { get; }
    public ObservableCollection<RuleVm> Rules { get; }
    public ObservableCollection<string> LogLines { get; }
    public ObservableCollection<double> BrightnessHistory { get; }
    public ObservableCollection<GameModeVm> GameModes { get; }

    public string ProductNameText => ProductName;
    public string VersionText => AppVersion;
    public string InstallDirectory => AppContext.BaseDirectory.TrimEnd('\\');
    public string DataDirectory => _settingsService.DataDirectory;
    public string LogDirectory => _log.LogDirectory;

    // ------------------------------------------------------------------
    // 命令
    // ------------------------------------------------------------------
    public RelayCommand NavigateCommand { get; private set; } = null!;
    public RelayCommand RefreshCommand { get; private set; } = null!;
    public RelayCommand ToggleHdrCommand { get; private set; } = null!;
    public RelayCommand ApplyRefreshCommand { get; private set; } = null!;
    public RelayCommand ApplyResolutionCommand { get; private set; } = null!;
    public RelayCommand ApplyColorPresetCommand { get; private set; } = null!;
    public RelayCommand ApplyInputSourceCommand { get; private set; } = null!;
    public RelayCommand ApplyProfileCommand { get; private set; } = null!;
    public RelayCommand SaveProfileCommand { get; private set; } = null!;
    public RelayCommand DeleteProfileCommand { get; private set; } = null!;
    public RelayCommand ExportProfilesCommand { get; private set; } = null!;
    public RelayCommand ImportProfilesCommand { get; private set; } = null!;
    public RelayCommand ResetProfilesCommand { get; private set; } = null!;
    public RelayCommand ApplyIccCommand { get; private set; } = null!;
    public RelayCommand ImportIccCommand { get; private set; } = null!;
    public RelayCommand BackupIccCommand { get; private set; } = null!;
    public RelayCommand RestoreIccCommand { get; private set; } = null!;
    public RelayCommand OpenColorManagementCommand { get; private set; } = null!;
    public RelayCommand MarkPanelRefreshCommand { get; private set; } = null!;
    public RelayCommand ApplyGameModeCommand { get; private set; } = null!;
    public RelayCommand OpenOsdGuideCommand { get; private set; } = null!;
    public RelayCommand OpenUriCommand { get; private set; } = null!;
    public RelayCommand OpenLogFolderCommand { get; private set; } = null!;
    public RelayCommand OpenDataFolderCommand { get; private set; } = null!;
    public RelayCommand BackupSettingsCommand { get; private set; } = null!;
    public RelayCommand RestoreSettingsCommand { get; private set; } = null!;
    public RelayCommand DismissReminderCommand { get; private set; } = null!;
    public RelayCommand AddRuleCommand { get; private set; } = null!;
    public RelayCommand RemoveRuleCommand { get; private set; } = null!;
    public RelayCommand CopyDiagnosticsCommand { get; private set; } = null!;
    public RelayCommand SelectMonitorCommand { get; private set; } = null!;

    private void BuildCommands()
    {
        NavigateCommand = new RelayCommand(p => Navigate(p as string ?? "Home"));
        RefreshCommand = new RelayCommand(() => RefreshHardware(force: true));
        ToggleHdrCommand = new RelayCommand(() => SetHdr(!IsHdrEnabled));
        ApplyRefreshCommand = new RelayCommand(p =>
        {
            if (p is RefreshOptionVm option) ApplyRefresh(option.Hz);
        });
        ApplyResolutionCommand = new RelayCommand(p =>
        {
            if (p is ResolutionOptionVm option) ApplyResolution(option.Width, option.Height);
        });
        ApplyColorPresetCommand = new RelayCommand(p =>
        {
            if (p is ChoiceVm choice) ApplyColorPreset(choice);
        });
        ApplyInputSourceCommand = new RelayCommand(p =>
        {
            if (p is ChoiceVm choice) ApplyInputSource(choice);
        });
        ApplyProfileCommand = new RelayCommand(p =>
        {
            if (p is MonitorProfile profile) ApplyProfile(profile);
        });
        SaveProfileCommand = new RelayCommand(SaveCurrentAsProfile);
        DeleteProfileCommand = new RelayCommand(p =>
        {
            if (p is MonitorProfile profile) DeleteProfile(profile);
        });
        ExportProfilesCommand = new RelayCommand(ExportProfiles);
        ImportProfilesCommand = new RelayCommand(ImportProfiles);
        ResetProfilesCommand = new RelayCommand(ResetProfiles);
        ApplyIccCommand = new RelayCommand(p =>
        {
            if (p is IccProfileInfo info) ApplyIcc(info);
        });
        ImportIccCommand = new RelayCommand(ImportIcc);
        BackupIccCommand = new RelayCommand(BackupIcc);
        RestoreIccCommand = new RelayCommand(RestoreIcc);
        OpenColorManagementCommand = new RelayCommand(() => _iccService.OpenColorManagement());
        MarkPanelRefreshCommand = new RelayCommand(() =>
        {
            _oled.MarkPanelRefresh();
            ShowReminder("已记录面板刷新", "OLED 静态累计已清零，保护评分已重新计算。");
        });
        ApplyGameModeCommand = new RelayCommand(p =>
        {
            if (p is GameModeVm mode) ApplyGameMode(mode);
        });
        OpenOsdGuideCommand = new RelayCommand(p => RequestGuide?.Invoke(p as string ?? "general"));
        OpenUriCommand = new RelayCommand(p => OpenUri(p as string ?? string.Empty));
        OpenLogFolderCommand = new RelayCommand(() => OpenUri(_log.LogDirectory));
        OpenDataFolderCommand = new RelayCommand(() => OpenUri(_settingsService.DataDirectory));
        BackupSettingsCommand = new RelayCommand(BackupSettings);
        RestoreSettingsCommand = new RelayCommand(RestoreSettings);
        DismissReminderCommand = new RelayCommand(() => IsReminderVisible = false);
        AddRuleCommand = new RelayCommand(AddRule);
        RemoveRuleCommand = new RelayCommand(p =>
        {
            if (p is RuleVm rule)
            {
                var item = _profileService.Rules.FirstOrDefault(r =>
                    r.ProfileId == rule.ProfileId &&
                    string.Equals(r.ProcessName, rule.ProcessName, StringComparison.OrdinalIgnoreCase));
                if (item is not null)
                {
                    _profileService.Rules.Remove(item);
                    _profileService.Save();
                    LoadRules();
                }
            }
        });
        CopyDiagnosticsCommand = new RelayCommand(() =>
        {
            try
            {
                Clipboard.SetText(DiagnosticSummary);
                StatusMessage = "诊断信息已复制到剪贴板";
            }
            catch
            {
                StatusMessage = "复制失败：剪贴板被占用";
            }
        });
        SelectMonitorCommand = new RelayCommand(p =>
        {
            if (p is MonitorDevice device) SelectedMonitor = device;
        });
    }

    public event Action<string>? RequestGuide;

    // ------------------------------------------------------------------
    // 导航与页面
    // ------------------------------------------------------------------
    public string CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (!Set(ref _currentPage, value, nameof(CurrentPage), nameof(PageTitle), nameof(PageSubtitle))) return;
            foreach (var nav in NavItems) nav.IsSelected = nav.Key == value;
            _settingsService.Current.LastPage = value;
            _settingsService.Save();
            if (value == "Hardware") LoadLogs();
        }
    }

    public string PageTitle => CurrentPage switch
    {
        "Display" => "显示器控制",
        "Oled" => "OLED 保护",
        "Game" => "游戏优化",
        "Refresh" => "刷新率管理",
        "Color" => "色彩管理",
        "Hardware" => "硬件监控",
        "Profiles" => "配置文件",
        "Settings" => "软件设置",
        _ => "首页"
    };

    public string PageSubtitle => CurrentPage switch
    {
        "Display" => "仅显示并控制显示器通过 DDC/CI 实际开放的参数",
        "Oled" => "基于系统输入事件的静态画面监测与面板维护提醒",
        "Game" => "使用真实可写参数组合出的游戏预设",
        "Refresh" => "只列出显卡与显示器真实支持的刷新率",
        "Color" => "系统色彩配置管理与显示器色彩预设",
        "Hardware" => "全部读数来自 EDID / CCD / DDC-CI 实时查询",
        "Profiles" => "保存、导出与应用完整显示配置",
        "Settings" => "启动、托盘、提醒与数据管理",
        _ => "Samsung Odyssey OLED G6 · 专业显示控制台"
    };

    private void Navigate(string key)
    {
        CurrentPage = key;
        if (key is "Profiles") LoadProfiles();
        if (key is "Color") LoadIcc();
        if (key is "Hardware") LoadVcpTable();
        if (key is "Settings" or "Profiles") LoadRules();
    }

    private static ObservableCollection<NavItemVm> BuildNavItems() => new()
    {
        new NavItemVm { Key = "Home", Title = "首页", Glyph = "\uE80F" },
        new NavItemVm { Key = "Display", Title = "显示器控制", Glyph = "\uE7F4" },
        new NavItemVm { Key = "Oled", Title = "OLED 保护", Glyph = "\uE7B8" },
        new NavItemVm { Key = "Game", Title = "游戏优化", Glyph = "\uE7FC" },
        new NavItemVm { Key = "Refresh", Title = "刷新率管理", Glyph = "\uE916" },
        new NavItemVm { Key = "Color", Title = "色彩管理", Glyph = "\uE790" },
        new NavItemVm { Key = "Hardware", Title = "硬件监控", Glyph = "\uE9D9" },
        new NavItemVm { Key = "Profiles", Title = "配置文件", Glyph = "\uE8F1" },
        new NavItemVm { Key = "Settings", Title = "软件设置", Glyph = "\uE713" }
    };

    // ------------------------------------------------------------------
    // 显示器与实时数据
    // ------------------------------------------------------------------
    public MonitorDevice? SelectedMonitor
    {
        get => _selectedMonitor;
        set
        {
            if (!Set(ref _selectedMonitor, value)) return;
            _ddc?.Dispose();
            _ddc = null;
            if (value is null) return;
            LoadMonitor(value, force: true);
            _settingsService.Current.LastMonitorKey = value.IdentityKey;
            _settingsService.Save();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => Set(ref _isBusy, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => Set(ref _statusMessage, value);
    }

    public bool StatusIsError
    {
        get => _statusIsError;
        private set => Set(ref _statusIsError, value);
    }

    private void SetStatus(string message, bool error = false)
    {
        StatusMessage = message;
        StatusIsError = error;
        if (error) _log.Warn(message);
    }

    /// <summary>供宿主窗口写入状态栏。</summary>
    public void ShowStatus(string message, bool error = false) => SetStatus(message, error);

    /// <summary>供宿主窗口请求托盘气泡提醒。</summary>
    public void Notify(string title, string message) => NotificationRequested?.Invoke(title, message);

    private void RefreshHardware(bool initial = false, bool force = false)
    {
        IsBusy = true;
        Task.Run(() =>
        {
            try
            {
                var list = _monitorService.EnumerateMonitors(force);
                _dispatcher.BeginInvoke(() =>
                {
                    var keep = SelectedMonitor?.IdentityKey;
                    Monitors.Clear();
                    foreach (var item in list) Monitors.Add(item);

                    var target = Monitors.FirstOrDefault(m => m.IdentityKey == keep)
                                 ?? Monitors.FirstOrDefault(m => m.IsSamsung)
                                 ?? Monitors.FirstOrDefault();

                    if (target is not null)
                    {
                        _selectedMonitor = target;
                        OnPropertyChanged(nameof(SelectedMonitor));
                        LoadMonitor(target, force);
                        if (initial)
                        {
                            SetStatus($"已识别 {target.DisplayName} · {target.ResolutionText} @ {target.RefreshText} · {target.DdcStatus}");
                        }
                    }

                    IsBusy = false;
                    if (target is null) SetStatus("未检测到可识别的显示器，请检查连接与 DDC/CI 设置", true);
                });
            }
            catch (Exception ex)
            {
                _dispatcher.BeginInvoke(() =>
                {
                    IsBusy = false;
                    SetStatus($"枚举显示器失败：{ex.Message}", true);
                });
            }
        });
    }

    private void LoadMonitor(MonitorDevice device, bool force)
    {
        _monitorName = device.DisplayName;
        _monitorModel = $"{device.Edid.ManufacturerId} 0x{device.Edid.ProductCode:X4} · LS27DG610";
        _serialNumber = device.SerialText;
        _manufactureDate = device.Edid.ManufactureDate;
        _panelInfo = $"{device.Edid.DiagonalText} · {(device.Edid.DigitalBitDepth > 0 ? device.Edid.DigitalBitDepth + " bit 面板" : "色深未声明")}";
        _edidVersion = $"{device.Edid.EdidVersionText} · CTA-861 {(device.Edid.HasCtaExtension ? "已声明" : "未声明")}";
        _connectionName = device.ConnectionText;
        _resolutionText = device.ResolutionText;
        _refreshText = device.RefreshText;
        _hdrText = device.HdrText;
        _ddcText = device.DdcStatus;
        _ddcShort = device.DdcAvailable ? "DDC/CI 已连接" : "DDC/CI 不可用";
        _panelBitDepth = device.Edid.DigitalBitDepth > 0 ? $"{device.Edid.DigitalBitDepth} bit" : "未声明";
        _isTargetModel = device.IsSamsung &&
                         (device.DisplayName.Contains("G61SD", StringComparison.OrdinalIgnoreCase) ||
                          device.DisplayName.Contains("G60SD", StringComparison.OrdinalIgnoreCase) ||
                          device.Edid.ProductCode is 0x7779 or 0x7778);
        _isHdrSupported = device.AdvancedColorSupported;
        _isHdrEnabled = device.AdvancedColorEnabled;
        _vrrText = device.Edid.HasVariableRefreshRange
            ? $"EDID 声明 {device.Edid.RefreshRangeText}；开关由显卡驱动协商，Windows 无公开读取接口"
            : "未在 EDID 中读取到可变刷新范围";

        var gpu = _gpuService.ResolveForAdapter(device.AdapterDevicePath);
        _gpuName = gpu?.Name ?? "不支持读取";
        _gpuDriver = gpu is null ? "不支持读取" : $"{gpu.DriverVersionText}（{gpu.DriverDateText}）";

        RaiseMonitorProps();

        // 同一台显示器复用已打开的 DDC 会话：每次都重开会让显示驱动来不及回收句柄，
        // 相邻刷新之间会互相打断（表现为“系统未返回物理显示器”）。
        var key = device.IdentityKey;
        var token = ++_loadToken;
        var existing = _ddc;
        var reuse = existing is { IsOpen: true } && _ddcDeviceKey == key;

        Task.Run(() =>
        {
            DdcSession? session = null;
            string? error = null;
            var reused = reuse;

            if (reused)
            {
                session = existing;
            }
            else
            {
                // 枚举阶段刚关闭过 DDC 会话，显示驱动需要一点时间回收句柄；
                // 立刻重开是“系统未返回物理显示器”的主要来源。
                if (_ddc is null) Thread.Sleep(700);

                lock (_ddcGate)
                {
                    session = _monitorService.OpenDdc(device, out var openError);
                    error = openError;
                    // 枚举阶段往往已经读过能力字符串；同一会话不重复请求，避免把 DDC 通道占满。
                    if (session is not null && session.Capabilities.VcpCodes.Count == 0)
                    {
                        session.LoadCapabilities(out _);
                    }
                }
            }

            _dispatcher.BeginInvoke(() =>
            {
                if (token != _loadToken) return; // 已有更新的加载请求，丢弃本次结果

                if (!reused)
                {
                    lock (_ddcGate)
                    {
                        _ddc?.Dispose();
                        _ddc = session;
                        _ddcDeviceKey = session is null ? string.Empty : key;
                    }
                }

                if (session is null)
                {
                    SetStatus($"DDC/CI 通道不可用：{error}", true);
                    // 显示器固件回收 DDC 通道需要时间，短时间内反复重开会一直失败
                    _nextDdcRetry = DateTime.UtcNow.AddSeconds(10);
                    foreach (var p in PictureParameters) p.MarkUnsupported("DDC/CI 未连接");
                }

                LoadParameters(device);
                AddBrightnessSample();
                LoadModes(device);
                LoadIccInternal();
                LoadVcpTable();
                LoadProfiles();
                LoadRules();
            });
        });
    }

    private void RaiseMonitorProps()
    {
        foreach (var name in new[]
                 {
                     nameof(MonitorName), nameof(MonitorModel), nameof(SerialNumber), nameof(ManufactureDate),
                     nameof(PanelInfo), nameof(EdidVersion), nameof(ConnectionName), nameof(ResolutionText),
                     nameof(RefreshText), nameof(HdrText), nameof(DdcText), nameof(DdcShort),
                     nameof(GpuName), nameof(GpuDriver), nameof(PanelBitDepth), nameof(IsTargetModel),
                     nameof(IsHdrSupported), nameof(IsHdrEnabled), nameof(BrightnessText),
                     nameof(ColorTempText), nameof(UsageTimeText), nameof(VrrText),
                     nameof(HomeBrightnessPercent)
                 })
        {
            OnPropertyChanged(name);
        }
    }

    public string MonitorName => _monitorName;
    public string MonitorModel => _monitorModel;
    public string SerialNumber => _serialNumber;
    public string ManufactureDate => _manufactureDate;
    public string PanelInfo => _panelInfo;
    public string EdidVersion => _edidVersion;
    public string ConnectionName => _connectionName;
    public string ResolutionText => _resolutionText;
    public string RefreshText => _refreshText;
    public string HdrText => _hdrText;
    public string DdcText => _ddcText;
    public string DdcShort => _ddcShort;
    public string GpuName => _gpuName;
    public string GpuDriver => _gpuDriver;
    public string PanelBitDepth => _panelBitDepth;
    public bool IsTargetModel => _isTargetModel;
    public string VrrText => _vrrText;
    public string ColorTempText => _colorTempText;
    public string UsageTimeText => _usageTimeText;
    public string BrightnessText => BrightnessParameter?.IsSupported == true
        ? $"{BrightnessParameter.Value:F0} / {BrightnessParameter.Maximum:F0}"
        : "不支持读取";

    public ParameterVm? BrightnessParameter => PictureParameters.Count > 0 ? PictureParameters[0] : null;

    public double HomeBrightnessPercent
    {
        get => BrightnessParameter is { IsSupported: true } p && p.Maximum > 0 ? p.Value / p.Maximum * 100 : 0;
        set
        {
            var p = BrightnessParameter;
            if (p is null || !p.IsSupported) return;
            p.Value = Math.Round(Math.Clamp(value, 0, 100) / 100.0 * p.Maximum);
            OnPropertyChanged();
        }
    }

    private void LoadParameters(MonitorDevice device)
    {
        PictureParameters.Clear();
        if (_ddc is null)
        {
            BuildParameters(null);
            return;
        }

        BuildParameters(_ddc);

        var reading = _ddc.Read(0x10);
        if (reading.Supported)
        {
            _brightnessText = $"{reading.Current} / {reading.Maximum}";
            if (_isHdrEnabled) _brightnessText += "（HDR 下由显示器接管）";
        }

        var preset = _ddc.Read(0x14);
        _colorTempText = preset.Supported ? $"由 OSD 控制（当前色彩预设 0x{preset.Current:X2}）" : "不支持读取";
        OnPropertyChanged(nameof(ColorTempText));
        OnPropertyChanged(nameof(BrightnessText));

        // 色温 / 色彩预设：只展示能力字符串里真实声明的取值，没有声明就不提供选项
        ColorPresets.Clear();
        var values = _ddc.Capabilities.GetValues(0x14);
        foreach (var v in values.OrderBy(x => x))
        {
            ColorPresets.Add(new ChoiceVm
            {
                Value = v,
                Label = ColorPresetName(v),
                Detail = $"MCCS 0x{v:X2}",
                IsCurrent = preset.Supported && preset.Current == v
            });
        }

        // 输入源：同样只使用能力字符串中声明的端口
        InputSources.Clear();
        var inputs = _ddc.Capabilities.GetValues(0x60);
        foreach (var v in inputs.Distinct().OrderBy(x => x))
        {
            InputSources.Add(new ChoiceVm
            {
                Value = v,
                Label = InputSourceName(v),
                Detail = $"MCCS 0x{v:X2}",
                IsCurrent = false
            });
        }

        // 使用时间（若显示器开放）
        var usage = _ddc.Read(0xB6);
        // MCCS 0xB6 的有效量程应为小时级大范围；G61SD 返回 3/9 这类小值属于无效读数，不展示。
        _usageTimeText = usage.Supported && usage.Maximum >= 1000 && usage.Current <= usage.Maximum
            ? $"{usage.Current} 小时（显示器内部计时）"
            : "不支持读取";

        // 音频音量（若有）
        var volume = _ddc.Read(0x62);
        VolumeText = volume.Supported ? $"{volume.Current} / {volume.Maximum}" : "不支持读取";
        OnPropertyChanged(nameof(VolumeText));
        OnPropertyChanged(nameof(UsageTimeText));
    }

    private string VolumeText { get; set; } = "不支持读取";

    private void BuildParameters(DdcSession? session)
    {
        var defs = new (byte Code, string Label, string Hint)[]
        {
            (0x10, "屏幕亮度", "显示器背光 / OLED 亮度（DDC VCP 0x10）"),
            (0x12, "对比度", "显示器对比度（DDC VCP 0x12）"),
            (0x87, "锐度", "显示器锐度（DDC VCP 0x87）"),
            (0x16, "红色增益", "白平衡红色增益（DDC VCP 0x16）"),
            (0x18, "绿色增益", "白平衡绿色增益（DDC VCP 0x18）"),
            (0x1A, "蓝色增益", "白平衡蓝色增益（DDC VCP 0x1A）")
        };

        foreach (var (code, label, hint) in defs)
        {
            var vm = new ParameterVm(code, label, hint) { Commit = CommitParameter };
            if (session is null)
            {
                vm.MarkUnsupported("DDC/CI 未连接");
            }
            else
            {
                var reading = session.Read(code);
                if (reading.Supported) vm.ApplyReading(reading);
                else vm.MarkUnsupported(reading.Error ?? "显示器未开放该参数");
            }

            PictureParameters.Add(vm);
        }

        OnPropertyChanged(nameof(BrightnessParameter));
        OnPropertyChanged(nameof(HomeBrightnessPercent));
    }

    private void CommitParameter(ParameterVm parameter, double value)
    {
        var session = _ddc;
        if (session is null) return;

        var raw = (uint)Math.Round(value);
        Task.Run(() =>
        {
            var ok = session.Write(parameter.VcpCode, raw, out var error);
            var reading = session.Read(parameter.VcpCode);
            _dispatcher.BeginInvoke(() =>
            {
                if (reading.Supported) parameter.ApplyReading(reading);
                if (ok)
                {
                    SetStatus($"{parameter.Label} 已写入 {raw}（回读 {reading.Current}）");
                    if (parameter.VcpCode == 0x10) AddBrightnessSample();
                }
                else
                {
                    SetStatus($"{parameter.Label} 写入失败：{error}", true);
                }

                OnPropertyChanged(nameof(BrightnessText));
                OnPropertyChanged(nameof(HomeBrightnessPercent));
            });
        });
    }

    private void LoadModes(MonitorDevice device)
    {
        var modes = _modeService.GetSupportedModes(device.GdiDeviceName);
        var refreshList = modes
            .Where(m => m.Width == device.CurrentWidth && m.Height == device.CurrentHeight)
            .Select(m => m.RefreshRate)
            .Distinct()
            .OrderBy(x => x)
            .ToList();

        if (refreshList.Count == 0)
        {
            refreshList = modes.Select(m => m.RefreshRate).Distinct().OrderBy(x => x).ToList();
        }

        RefreshOptions.Clear();
        var ladder = new uint[] { 60, 120, 144, 165, 200, 240 };
        foreach (var hz in ladder)
        {
            var supported = refreshList.Contains(hz);
            RefreshOptions.Add(new RefreshOptionVm
            {
                Hz = hz,
                IsSupported = supported,
                IsCurrent = supported && hz == device.CurrentRefreshRate
            });
        }

        var extras = refreshList.Where(hz => !ladder.Contains(hz)).ToList();
        foreach (var hz in extras)
        {
            RefreshOptions.Add(new RefreshOptionVm
            {
                Hz = hz,
                IsSupported = true,
                IsCurrent = hz == device.CurrentRefreshRate
            });
        }

        RefreshSupportNote = $"当前接口与显卡提供：{string.Join(" / ", refreshList)} Hz" +
                             (extras.Count > 0 ? $"，另有 {string.Join(" / ", extras)} Hz" : string.Empty) +
                             "。未出现在列表中的刷新率表示显示器或显卡不支持。";

        ResolutionOptions.Clear();
        foreach (var group in modes.GroupBy(m => (m.Width, m.Height)).OrderByDescending(g => g.Key.Width * g.Key.Height))
        {
            ResolutionOptions.Add(new ResolutionOptionVm
            {
                Width = group.Key.Width,
                Height = group.Key.Height,
                IsCurrent = group.Key.Width == device.CurrentWidth && group.Key.Height == device.CurrentHeight
            });
        }
    }

    private string _refreshSupportNote = string.Empty;
    public string RefreshSupportNote
    {
        get => _refreshSupportNote;
        private set => Set(ref _refreshSupportNote, value);
    }

    // ------------------------------------------------------------------
    // 硬件信息
    // ------------------------------------------------------------------
    public bool IsHdrSupported
    {
        get => _isHdrSupported;
        private set => Set(ref _isHdrSupported, value);
    }

    public bool IsHdrEnabled
    {
        get => _isHdrEnabled;
        set
        {
            if (!Set(ref _isHdrEnabled, value)) return;
            if (!IsHdrSupported)
            {
                SetStatus("该显示器或显卡未报告支持 Windows HDR", true);
                return;
            }

            var device = SelectedMonitor;
            if (device is null) return;
            var target = value;
            Task.Run(() =>
            {
                var ok = _monitorService.DisplayConfig.SetHdr(device.GdiDeviceName, target, out var error);
                _dispatcher.BeginInvoke(() =>
                {
                    if (ok)
                    {
                        SetStatus($"HDR 已{(target ? "开启" : "关闭")}");
                        RefreshHardware();
                    }
                    else
                    {
                        SetStatus($"HDR 切换失败：{error}", true);
                        _isHdrEnabled = !target;
                        OnPropertyChanged(nameof(IsHdrEnabled));
                    }
                });
            });
        }
    }

    public void SetHdr(bool enable) => IsHdrEnabled = enable;

    private void LiveTick()
    {
        _sampleCounter += 2;
        if (_sampleCounter >= Math.Max(5, _settingsService.Current.SamplingSeconds / 2))
        {
            _sampleCounter = 0;
            AddBrightnessSample();
        }

        if (CurrentPage == "Hardware" && _ddc is not null)
        {
            var device = SelectedMonitor;
            if (device is null) return;
            var mode = _monitorService.GetCurrentMode(device.GdiDeviceName);
            if (mode.Refresh != device.CurrentRefreshRate || mode.Width != device.CurrentWidth)
            {
                RefreshHardware();
            }
        }

        // DDC 首次打开失败后，每隔一段时间自动重试一次，而不是一直停在“不可用”。
        if (_ddc is null && SelectedMonitor is not null && DateTime.UtcNow >= _nextDdcRetry)
        {
            _nextDdcRetry = DateTime.UtcNow.AddSeconds(15);
            RefreshHardware();
        }
    }

    private void AddBrightnessSample()
    {
        var p = BrightnessParameter;
        if (p is not { IsSupported: true } || p.Maximum <= 0) return;

        _brightnessSamples.Add(Math.Round(p.Value / p.Maximum * 100, 1));
        if (_brightnessSamples.Count > 90) _brightnessSamples.RemoveAt(0);

        BrightnessHistory.Clear();
        foreach (var v in _brightnessSamples) BrightnessHistory.Add(v);
    }

    // ------------------------------------------------------------------
    // 操作：刷新率 / 分辨率 / 预设 / 输入源
    // ------------------------------------------------------------------
    private void ApplyRefresh(uint hz)
    {
        var device = SelectedMonitor;
        if (device is null) return;

        var option = RefreshOptions.FirstOrDefault(o => o.Hz == hz);
        if (option is null || !option.IsSupported)
        {
            SetStatus($"{hz} Hz 不在显示器与显卡支持的刷新率列表内，已阻止切换", true);
            return;
        }

        Task.Run(() =>
        {
            var result = _modeService.SetMode(device.GdiDeviceName, device.CurrentWidth, device.CurrentHeight, hz);
            _dispatcher.BeginInvoke(() =>
            {
                SetStatus(result.Message, !result.Success);
                if (result.Success) RefreshHardware();
            });
        });
    }

    private void ApplyResolution(uint width, uint height)
    {
        var device = SelectedMonitor;
        if (device is null) return;

        var targetRefresh = device.CurrentRefreshRate;
        var available = _modeService.GetSupportedModes(device.GdiDeviceName)
            .Where(m => m.Width == width && m.Height == height)
            .Select(m => m.RefreshRate)
            .ToList();

        if (available.Count == 0)
        {
            SetStatus($"{width} × {height} 不被当前显示器支持", true);
            return;
        }

        if (!available.Contains(targetRefresh)) targetRefresh = available.Max();

        Task.Run(() =>
        {
            var result = _modeService.SetMode(device.GdiDeviceName, width, height, targetRefresh);
            _dispatcher.BeginInvoke(() =>
            {
                SetStatus(result.Message, !result.Success);
                if (result.Success) RefreshHardware();
            });
        });
    }

    private void ApplyColorPreset(ChoiceVm choice)
    {
        var session = _ddc;
        if (session is null) return;

        Task.Run(() =>
        {
            var ok = session.Write(0x14, choice.Value, out var error);
            var reading = session.Read(0x14);
            _dispatcher.BeginInvoke(() =>
            {
                if (!ok)
                {
                    SetStatus($"色彩预设写入失败：{error}", true);
                    return;
                }

                foreach (var item in ColorPresets) item.IsCurrent = item.Value == reading.Current;
                SetStatus($"色彩预设已切换为 {choice.Label}（0x{reading.Current:X2}）");
                _colorTempText = $"预设 0x{reading.Current:X2}";
                OnPropertyChanged(nameof(ColorTempText));
            });
        });
    }

    private void ApplyInputSource(ChoiceVm choice)
    {
        var device = SelectedMonitor;
        if (device is null) return;

        var result = MessageBox.Show(
            $"确定将显示器输入源切换为 {choice.Label}？\n\n如果当前接口不是该输入源，画面会立即失去信号，需要等待显示器自动回切或手动按机身按键恢复。",
            "切换输入源", MessageBoxButton.OKCancel, MessageBoxImage.Warning);

        if (result != MessageBoxResult.OK) return;

        var session = _ddc;
        if (session is null) return;

        Task.Run(() =>
        {
            var ok = session.Write(0x60, choice.Value, out var error);
            _dispatcher.BeginInvoke(() =>
            {
                SetStatus(ok ? $"已请求切换输入源：{choice.Label}" : $"输入源切换失败：{error}", !ok);
            });
        });
    }

    // ------------------------------------------------------------------
    // 游戏模式
    // ------------------------------------------------------------------
    private static ObservableCollection<GameModeVm> BuildGameModes() => new()
    {
        new GameModeVm
        {
            Key = "FPS", Name = "FPS 射击", Subtitle = "高亮 + 高锐度 + 240Hz", Glyph = "\uE7FC",
            ParamsText = "亮度 65% · 对比 75% · 锐度 60% · 6500K · 240Hz · HDR 关",
            Brightness = 65, Contrast = 75, Sharpness = 60, ColorPreset = 0x05, Refresh = 240, Hdr = false
        },
        new GameModeVm
        {
            Key = "RPG", Name = "RPG 角色扮演", Subtitle = "色彩氛围优先", Glyph = "\uE7B8",
            ParamsText = "亮度 55% · 对比 70% · 锐度 50% · 6500K · 120Hz",
            Brightness = 55, Contrast = 70, Sharpness = 50, ColorPreset = 0x05, Refresh = 120
        },
        new GameModeVm
        {
            Key = "RTS", Name = "RTS 策略", Subtitle = "清晰单位与地图", Glyph = "\uE9D9",
            ParamsText = "亮度 60% · 对比 70% · 锐度 65% · 6500K · 240Hz",
            Brightness = 60, Contrast = 70, Sharpness = 65, ColorPreset = 0x05, Refresh = 240
        },
        new GameModeVm
        {
            Key = "Esports", Name = "竞技模式", Subtitle = "最低延迟优先级", Glyph = "\uE945",
            ParamsText = "亮度 70% · 对比 80% · 锐度 70% · 9300K · 240Hz",
            Brightness = 70, Contrast = 80, Sharpness = 70, ColorPreset = 0x08, Refresh = 240
        },
        new GameModeVm
        {
            Key = "Movie", Name = "电影模式", Subtitle = "暗室观影调校", Glyph = "\uE8B2",
            ParamsText = "亮度 45% · 对比 70% · 锐度 40% · 6500K · 120Hz",
            Brightness = 45, Contrast = 70, Sharpness = 40, ColorPreset = 0x05, Refresh = 120
        },
        new GameModeVm
        {
            Key = "Office", Name = "日常办公", Subtitle = "均衡与舒适", Glyph = "\uE821",
            ParamsText = "亮度 55% · 对比 60% · 锐度 50% · 6500K · 120Hz",
            Brightness = 55, Contrast = 60, Sharpness = 50, ColorPreset = 0x05, Refresh = 120
        },
        new GameModeVm
        {
            Key = "Reading", Name = "阅读模式", Subtitle = "低亮度低对比", Glyph = "\uE736",
            ParamsText = "亮度 35% · 对比 45% · 锐度 30% · 6500K · 60Hz",
            Brightness = 35, Contrast = 45, Sharpness = 30, ColorPreset = 0x05, Refresh = 60
        },
        new GameModeVm
        {
            Key = "HdrGame", Name = "HDR 游戏", Subtitle = "开启 Windows HDR", Glyph = "\uE7F8",
            ParamsText = "亮度 85% · 对比 80% · HDR 开 · 240Hz",
            Brightness = 85, Contrast = 80, Sharpness = 50, ColorPreset = 0x05, Refresh = 240, Hdr = true
        }
    };

    private void ApplyGameMode(GameModeVm mode)
    {
        var device = SelectedMonitor;
        if (device is null) return;

        Task.Run(() =>
        {
            var applied = new List<string>();
            var skipped = new List<string>();

            if (_ddc is not null)
            {
                foreach (var (code, pct) in new[]
                         {
                             (0x10, mode.Brightness), (0x12, mode.Contrast), (0x87, mode.Sharpness)
                         })
                {
                    var param = PictureParameters.FirstOrDefault(p => p.VcpCode == code);
                    if (param is null || !param.IsSupported) { skipped.Add(param?.Label ?? $"0x{code:X2}"); continue; }

                    var raw = (uint)Math.Round(pct / 100.0 * param.Maximum);
                    if (_ddc.Write((byte)code, raw, out var error))
                    {
                        var reading = _ddc.Read((byte)code);
                        _dispatcher.Invoke(() => { if (reading.Supported) param.ApplyReading(reading); });
                        applied.Add(param.Label);
                    }
                    else
                    {
                        skipped.Add($"{param.Label}（{error}）");
                    }
                }

                if (mode.ColorPreset is { } preset)
                {
                    if (_ddc.Write(0x14, preset, out var e2)) applied.Add("色彩预设");
                    else skipped.Add($"色彩预设（{e2}）");
                }
            }

            if (mode.Refresh is { } hz)
            {
                var supported = RefreshOptions.Any(o => o.Hz == hz && o.IsSupported);
                if (supported)
                {
                    var r = _modeService.SetMode(device.GdiDeviceName, device.CurrentWidth, device.CurrentHeight, hz);
                    if (r.Success) applied.Add($"{hz}Hz"); else skipped.Add($"{hz}Hz");
                }
                else
                {
                    skipped.Add($"{hz}Hz 不支持");
                }
            }

            if (mode.Hdr is { } hdr && IsHdrSupported && hdr != IsHdrEnabled)
            {
                if (_monitorService.DisplayConfig.SetHdr(device.GdiDeviceName, hdr, out var hdrError)) applied.Add(hdr ? "HDR 开" : "HDR 关");
                else skipped.Add($"HDR（{hdrError}）");
            }

            _dispatcher.BeginInvoke(() =>
            {
                foreach (var m in GameModes) m.IsApplied = m.Key == mode.Key;
                var text = $"已应用「{mode.Name}」：{string.Join("、", applied)}";
                if (skipped.Count > 0) text += $"；未应用：{string.Join("、", skipped)}";
                SetStatus(text, skipped.Count > 0);
                if (mode.Hdr is not null) RefreshHardware();
                _settingsService.Save();
            });
        });
    }

    // ------------------------------------------------------------------
    // 配置文件
    // ------------------------------------------------------------------
    public string NewProfileName
    {
        get => _newProfileName;
        set => Set(ref _newProfileName, value);
    }

    private void LoadProfiles()
    {
        Profiles.Clear();
        foreach (var p in _profileService.Profiles) Profiles.Add(p);
    }

    private void SaveCurrentAsProfile()
    {
        var name = string.IsNullOrWhiteSpace(NewProfileName) ? "我的配置" : NewProfileName.Trim();
        var profile = new MonitorProfile
        {
            Name = name,
            Category = "自定义",
            BrightnessPercent = Pct(0x10, 60),
            ContrastPercent = Pct(0x12, 60),
            SharpnessPercent = Pct(0x87, 50),
            RedPercent = Pct(0x16, 50),
            GreenPercent = Pct(0x18, 50),
            BluePercent = Pct(0x1A, 55),
            ColorPreset = ColorPresets.FirstOrDefault(c => c.IsCurrent)?.Value,
            RefreshRate = SelectedMonitor?.CurrentRefreshRate,
            HdrEnabled = IsHdrEnabled,
            Width = SelectedMonitor?.CurrentWidth,
            Height = SelectedMonitor?.CurrentHeight
        };

        _profileService.Profiles.Add(profile);
        _profileService.Save();
        LoadProfiles();
        SetStatus($"配置「{name}」已保存，包含当前全部可读参数");
    }

    private double Pct(byte code, double fallback)
    {
        var p = PictureParameters.FirstOrDefault(x => x.VcpCode == code);
        return p is { IsSupported: true } && p.Maximum > 0 ? Math.Round(p.Value / p.Maximum * 100) : fallback;
    }

    private void ApplyProfile(MonitorProfile profile)
    {
        var device = SelectedMonitor;
        if (device is null) return;

        Task.Run(() =>
        {
            var applied = new List<string>();
            var skipped = new List<string>();

            if (_ddc is not null)
            {
                foreach (var (code, pct) in new[]
                         {
                             (0x10, profile.BrightnessPercent), (0x12, profile.ContrastPercent),
                             (0x87, profile.SharpnessPercent), (0x16, profile.RedPercent),
                             (0x18, profile.GreenPercent), (0x1A, profile.BluePercent)
                         })
                {
                    var param = PictureParameters.FirstOrDefault(p => p.VcpCode == code);
                    if (param is null || !param.IsSupported)
                    {
                        skipped.Add(param?.Label ?? $"0x{code:X2}");
                        continue;
                    }

                    var raw = (uint)Math.Round(pct / 100.0 * param.Maximum);
                    if (_ddc.Write((byte)code, raw, out _))
                    {
                        var reading = _ddc.Read((byte)code);
                        _dispatcher.Invoke(() => { if (reading.Supported) param.ApplyReading(reading); });
                        applied.Add(param.Label);
                    }
                    else
                    {
                        skipped.Add(param.Label);
                    }
                }

                if (profile.ColorPreset is { } preset)
                {
                    if (_ddc.Write(0x14, preset, out _)) applied.Add("色彩预设");
                    else skipped.Add("色彩预设");
                }
            }

            if (profile.RefreshRate is { } hz && hz != device.CurrentRefreshRate)
            {
                var r = _modeService.SetMode(device.GdiDeviceName,
                    profile.Width ?? device.CurrentWidth, profile.Height ?? device.CurrentHeight, hz);
                if (r.Success) applied.Add($"{hz}Hz"); else skipped.Add($"{hz}Hz");
            }

            if (profile.HdrEnabled is { } hdr && IsHdrSupported && hdr != IsHdrEnabled)
            {
                if (_monitorService.DisplayConfig.SetHdr(device.GdiDeviceName, hdr, out _))
                    applied.Add(hdr ? "HDR 开" : "HDR 关");
                else skipped.Add("HDR");
            }

            _dispatcher.BeginInvoke(() =>
            {
                var text = $"已应用配置「{profile.Name}」：{string.Join("、", applied)}";
                if (skipped.Count > 0) text += $"；未应用：{string.Join("、", skipped)}（显示器未开放）";
                SetStatus(text, skipped.Count > 0);
                OnPropertyChanged(nameof(BrightnessText));
                OnPropertyChanged(nameof(HomeBrightnessPercent));
                if (profile.HdrEnabled is not null) RefreshHardware();
            });
        });
    }

    private void DeleteProfile(MonitorProfile profile)
    {
        if (profile.IsBuiltIn)
        {
            SetStatus("内置配置不可删除，可通过「恢复默认」重置", true);
            return;
        }

        if (MessageBox.Show($"确定删除配置「{profile.Name}」？", "删除配置",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        _profileService.Delete(profile.Id);
        LoadProfiles();
        LoadRules();
        SetStatus($"已删除配置「{profile.Name}」");
    }

    private void ExportProfiles()
    {
        var dialog = new SaveFileDialog
        {
            Title = "导出配置档案",
            FileName = $"G6-Profiles-{DateTime.Now:yyyyMMdd}.json",
            Filter = "配置文件 (*.json)|*.json"
        };
        if (dialog.ShowDialog() != true) return;

        if (_profileService.Export(dialog.FileName, out var error))
            SetStatus($"配置已导出：{dialog.FileName}");
        else
            SetStatus($"导出失败：{error}", true);
    }

    private void ImportProfiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "导入配置档案",
            Filter = "配置文件 (*.json)|*.json"
        };
        if (dialog.ShowDialog() != true) return;

        var count = _profileService.Import(dialog.FileName, out var error);
        if (count > 0)
        {
            LoadProfiles();
            LoadRules();
            SetStatus($"已导入 {count} 个配置");
        }
        else
        {
            SetStatus($"导入失败：{error}", true);
        }
    }

    private void ResetProfiles()
    {
        if (MessageBox.Show("将删除自定义配置并恢复 6 套内置配置，是否继续？", "恢复默认",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;

        _profileService.ResetToDefaults();
        LoadProfiles();
        LoadRules();
        SetStatus("配置档案已恢复默认");
    }

    // ------------------------------------------------------------------
    // 按应用切换
    // ------------------------------------------------------------------
    public bool AutoSwitchEnabled
    {
        get => _autoSwitchEnabled;
        set
        {
            if (!Set(ref _autoSwitchEnabled, value)) return;
            _switcher.Enabled = value;
            _settingsService.Current.AutoSwitchProfiles = value;
            _settingsService.Save();
            SetStatus(value ? "已开启按应用自动切换（可通过本开关随时关闭）" : "已关闭按应用自动切换");
        }
    }

    private void LoadRules()
    {
        Rules.Clear();
        foreach (var rule in _profileService.Rules)
        {
            var profile = _profileService.Find(rule.ProfileId);
            Rules.Add(new RuleVm
            {
                ProcessName = rule.ProcessName,
                ProfileId = rule.ProfileId,
                ProfileName = profile?.Name ?? "（配置已删除）"
            });
        }
    }

    private void AddRule()
    {
        var processes = Process.GetProcesses()
            .Where(p => !string.IsNullOrWhiteSpace(p.MainWindowTitle))
            .Select(p =>
            {
                try { return p.ProcessName; }
                finally { p.Dispose(); }
            })
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n)
            .ToList();

        if (processes.Count == 0)
        {
            SetStatus("没有可用于规则的前台进程，请先打开目标程序", true);
            return;
        }

        var window = new Views.RuleEditorWindow(processes, _profileService.Profiles.ToList())
        {
            Owner = Application.Current.MainWindow
        };

        if (window.ShowDialog() != true) return;

        _profileService.Rules.RemoveAll(r =>
            string.Equals(r.ProcessName, window.SelectedProcess, StringComparison.OrdinalIgnoreCase));
        _profileService.Rules.Add(new AppProfileRule
        {
            ProcessName = window.SelectedProcess,
            ProfileId = window.SelectedProfileId
        });
        _profileService.Save();
        LoadRules();
        SetStatus($"规则已保存：{window.SelectedProcess} → {window.SelectedProfileName}");
    }

    // ------------------------------------------------------------------
    // 色彩
    // ------------------------------------------------------------------
    public string CurrentIccText
    {
        get => _currentIcc;
        private set => Set(ref _currentIcc, value);
    }

    public IccProfileInfo? SelectedIcc
    {
        get => _selectedIcc;
        set => Set(ref _selectedIcc, value);
    }

    private void LoadIccInternal()
    {
        var device = SelectedMonitor;
        if (device is null) return;

        var current = _iccService.GetCurrentProfile(device.GdiDeviceName);
        CurrentIccText = string.IsNullOrWhiteSpace(current) ? "未应用（使用系统默认 sRGB）" : current!;
        IccProfiles.Clear();
        foreach (var p in _iccService.ListProfiles(current)) IccProfiles.Add(p);
        SelectedIcc = IccProfiles.FirstOrDefault(p => p.IsCurrent) ?? IccProfiles.FirstOrDefault();
    }

    private void LoadIcc() => LoadIccInternal();

    private void ApplyIcc(IccProfileInfo info)
    {
        var device = SelectedMonitor;
        if (device is null) return;

        if (_iccService.ApplyProfile(device.GdiDeviceName, info.FullPath, out var error))
        {
            SetStatus($"已应用 ICC 配置：{info.FileName}");
            LoadIccInternal();
        }
        else
        {
            SetStatus($"应用 ICC 失败：{error}", true);
        }
    }

    private void ImportIcc()
    {
        var dialog = new OpenFileDialog
        {
            Title = "导入 ICC 配置文件",
            Filter = "色彩配置文件 (*.icc;*.icm)|*.icc;*.icm"
        };
        if (dialog.ShowDialog() != true) return;

        if (_iccService.Import(dialog.FileName, out var stored, out var error))
        {
            SetStatus($"已导入：{Path.GetFileName(stored)}（可在列表中应用）");
            LoadIccInternal();
        }
        else
        {
            SetStatus($"导入失败：{error}", true);
        }
    }

    private void BackupIcc()
    {
        var dialog = new SaveFileDialog
        {
            Title = "备份色彩配置",
            FileName = $"G6-ICC-Backup-{DateTime.Now:yyyyMMdd}.json",
            Filter = "色彩备份 (*.json)|*.json"
        };
        if (dialog.ShowDialog() != true) return;

        var device = SelectedMonitor;
        var current = device is null ? null : _iccService.GetCurrentProfile(device.GdiDeviceName);
        if (_iccService.Backup(dialog.FileName, current, out var error))
            SetStatus($"色彩配置已备份：{dialog.FileName}");
        else
            SetStatus($"备份失败：{error}", true);
    }

    private void RestoreIcc()
    {
        var dialog = new OpenFileDialog
        {
            Title = "恢复色彩配置",
            Filter = "色彩备份 (*.json)|*.json"
        };
        if (dialog.ShowDialog() != true) return;

        var count = _iccService.Restore(dialog.FileName, out var error);
        if (count > 0)
        {
            SetStatus($"已恢复 {count} 个色彩配置文件");
            LoadIccInternal();
        }
        else
        {
            SetStatus($"恢复失败：{error}", true);
        }
    }

    // ------------------------------------------------------------------
    // OLED / 提醒
    // ------------------------------------------------------------------
    public OledStatus OledStatus
    {
        get => _oledStatus;
        private set
        {
            if (!Set(ref _oledStatus, value)) return;
            OnPropertyChanged(nameof(ProtectionScoreText));
            OnPropertyChanged(nameof(RiskLevel));
            OnPropertyChanged(nameof(StaticText));
            OnPropertyChanged(nameof(TodayStaticText));
            OnPropertyChanged(nameof(SessionText));
            OnPropertyChanged(nameof(LastRefreshText));
            OnPropertyChanged(nameof(ForegroundText));
        }
    }

    public string ProtectionScoreText => $"{OledStatus.ProtectScore}";
    public string RiskLevel => OledStatus.RiskLevel;
    public string StaticText => OledStatus.ContinuousText;
    public string TodayStaticText => OledStatus.TodayStaticText;
    public string SessionText => OledStatus.SessionText;
    public string LastRefreshText => OledStatus.LastRefreshText;
    public string ForegroundText => string.IsNullOrWhiteSpace(OledStatus.ForegroundTitle)
        ? "未检测到前台窗口"
        : OledStatus.ForegroundTitle;

    public bool IsReminderVisible
    {
        get => _isReminderVisible;
        private set => Set(ref _isReminderVisible, value);
    }

    public string ReminderTitle
    {
        get => _reminderTitle;
        private set => Set(ref _reminderTitle, value);
    }

    public string ReminderMessage
    {
        get => _reminderMessage;
        private set => Set(ref _reminderMessage, value);
    }

    private void ShowReminder(string title, string message)
    {
        ReminderTitle = title;
        ReminderMessage = message;
        IsReminderVisible = true;
        NotificationRequested?.Invoke(title, message);
    }

    public event Action<string, string>? NotificationRequested;

    // ------------------------------------------------------------------
    // 设置项
    // ------------------------------------------------------------------
    private bool _toggleStartWithWindows;
    private bool _minimizeToTray;
    private bool _closeToTray;
    private int _staticReminderMinutes;
    private int _screenOffReminderMinutes;
    private bool _oledRemindersEnabled;
    private bool _gameExitReminder;
    private bool _taskbarDimEnabled;
    private double _taskbarDimOpacity;
    private bool _darkDesktopHint;
    private string _selectedAppearance = "跟随系统";
    private string _themeStatusText = "深色";
    private string _selectedLanguage = "中文";

    public bool ToggleStartWithWindows
    {
        get => _toggleStartWithWindows;
        set
        {
            if (!Set(ref _toggleStartWithWindows, value)) return;
            _settingsService.Current.StartWithWindows = value;
            ApplyStartupSetting();
            ScheduleSave();
        }
    }

    public bool MinimizeToTray
    {
        get => _minimizeToTray;
        set
        {
            if (!Set(ref _minimizeToTray, value)) return;
            _settingsService.Current.MinimizeToTray = value;
            ScheduleSave();
        }
    }

    public bool CloseToTray
    {
        get => _closeToTray;
        set
        {
            if (!Set(ref _closeToTray, value)) return;
            _settingsService.Current.CloseToTray = value;
            ScheduleSave();
        }
    }

    public int StaticReminderMinutes
    {
        get => _staticReminderMinutes;
        set
        {
            if (!Set(ref _staticReminderMinutes, value)) return;
            _oled.StaticThresholdMinutes = value;
            _settingsService.Current.StaticReminderMinutes = value;
            ScheduleSave();
        }
    }

    public int ScreenOffReminderMinutes
    {
        get => _screenOffReminderMinutes;
        set
        {
            if (!Set(ref _screenOffReminderMinutes, value)) return;
            _oled.RestReminderMinutes = value;
            _settingsService.Current.ScreenOffReminderMinutes = value;
            ScheduleSave();
        }
    }

    public bool OledRemindersEnabled
    {
        get => _oledRemindersEnabled;
        set
        {
            if (!Set(ref _oledRemindersEnabled, value)) return;
            _oled.RemindersEnabled = value;
            _settingsService.Current.OledRemindersEnabled = value;
            ScheduleSave();
        }
    }

    public bool GameExitReminder
    {
        get => _gameExitReminder;
        set
        {
            if (!Set(ref _gameExitReminder, value)) return;
            _oled.GameExitReminder = value;
            _settingsService.Current.GameExitReminder = value;
            ScheduleSave();
        }
    }

    public bool TaskbarDimEnabled
    {
        get => _taskbarDimEnabled;
        set
        {
            if (!Set(ref _taskbarDimEnabled, value)) return;
            _settingsService.Current.TaskbarDimEnabled = value;
            TaskbarDimChanged?.Invoke(value, TaskbarDimOpacity);
            ScheduleSave();
        }
    }

    public double TaskbarDimOpacity
    {
        get => _taskbarDimOpacity;
        set
        {
            if (!Set(ref _taskbarDimOpacity, value)) return;
            _settingsService.Current.TaskbarDimOpacity = value;
            if (TaskbarDimEnabled) TaskbarDimChanged?.Invoke(true, value);
            ScheduleSave();
        }
    }

    public bool DarkDesktopHint
    {
        get => _darkDesktopHint;
        set
        {
            if (!Set(ref _darkDesktopHint, value)) return;
            _settingsService.Current.DarkDesktopHint = value;
            ScheduleSave();
        }
    }

    public event Action<bool, double>? TaskbarDimChanged;

    // ---------------- 外观（浅色 / 深色 / 跟随系统） ----------------

    public IReadOnlyList<string> AppearanceOptions { get; } = new[] { "跟随系统", "浅色", "深色" };

    public string SelectedAppearance
    {
        get => _selectedAppearance;
        set
        {
            var mode = LabelToMode(value);
            var changed = Set(ref _selectedAppearance, value);
            if (changed)
            {
                _settingsService.Current.AppearanceMode = mode;
                ScheduleSave();
            }

            ThemeManager.SetMode(mode);
            ThemeStatusText = BuildThemeStatus(mode);
        }
    }

    public string ThemeStatusText
    {
        get => _themeStatusText;
        private set => Set(ref _themeStatusText, value);
    }

    // ---------------- 界面语言（中文 / English） ----------------

    public IReadOnlyList<string> LanguageOptions { get; } = new[] { "中文", "English" };

    public string SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            var code = string.Equals(value, "English", StringComparison.OrdinalIgnoreCase) ? "en-US" : "zh-CN";
            var changed = Set(ref _selectedLanguage, value);
            LocalizationService.Instance.SetLanguage(code);
            if (changed)
            {
                _settingsService.Current.Language = code;
                ScheduleSave();
            }
        }
    }

    private static string LabelToMode(string? label) => label switch
    {
        "浅色" => "Light",
        "深色" => "Dark",
        _ => "System"
    };

    private static string ModeToLabel(string? mode) => mode switch
    {
        "Light" => "浅色",
        "Dark" => "深色",
        _ => "跟随系统"
    };

    private static string BuildThemeStatus(string mode)
    {
        var current = ThemeManager.IsLight ? "浅色" : "深色";
        return mode == "System" ? $"跟随系统 · 当前{current}" : $"固定{current}";
    }

    private void ScheduleSave()
    {
        _saveDebounce.Stop();
        _saveDebounce.Start();
    }

    private void ApplyStartupSetting()
    {
        var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "SamsungOLEDG6ControlCenter.exe");
        _startup.SetEnabled(ToggleStartWithWindows, exe);
        _settingsService.Current.StartWithWindows = ToggleStartWithWindows;
    }

    // ------------------------------------------------------------------
    // 硬件监控 / 诊断
    // ------------------------------------------------------------------
    private void LoadVcpTable()
    {
        var device = SelectedMonitor;
        var session = _ddc;
        if (device is null || session is null)
        {
            VcpRows.Clear();
            return;
        }

        var codes = session.Capabilities.VcpCodes.OrderBy(c => c).ToList();
        var token = _loadToken;

        // 逐条读取 30+ 个 VCP 需要一两秒，放到后台线程做，避免硬件监控页卡住界面。
        Task.Run(() =>
        {
            var rows = new List<VcpRowVm>();
            foreach (var code in codes)
            {
                var reading = session.Read(code);
                var (name, kind) = VcpName(code);
                // MCCS 规定的“恢复出厂”类参数只接受写入，显示器不会返回当前值，
                // 这类代码不应显示成读取错误。
                var writeOnly = code is 0x02 or 0x04 or 0x05 or 0x06 or 0x08;
                rows.Add(new VcpRowVm
                {
                    Code = $"0x{code:X2}",
                    Name = name,
                    Kind = kind,
                    Advertised = "是",
                    Current = writeOnly ? "写入专用" : reading.Supported ? reading.Current.ToString() : "读取失败",
                    Maximum = writeOnly ? "—" : reading.Supported ? reading.Maximum.ToString() : "-"
                });
            }

            _dispatcher.BeginInvoke(() =>
            {
                if (token != _loadToken) return;
                VcpRows.Clear();
                foreach (var row in rows) VcpRows.Add(row);
                DiagnosticSummary = BuildDiagnostics(device);
            });
        });
    }

    private static (string Name, string Kind) VcpName(byte code) => code switch
    {
        0x10 => ("亮度", "标准"),
        0x12 => ("对比度", "标准"),
        0x14 => ("色彩预设 / 色温", "标准"),
        0x16 => ("红色增益", "标准"),
        0x18 => ("绿色增益", "标准"),
        0x1A => ("蓝色增益", "标准"),
        0x60 => ("输入源", "标准"),
        0x62 => ("音频音量", "标准"),
        0x87 => ("锐度", "标准"),
        0x8D => ("音频 / 静音控制", "标准"),
        0xCC => ("OSD 语言", "标准"),
        0xD6 => ("电源模式", "标准"),
        0xAC => ("水平频率", "标准"),
        0xAE => ("垂直频率", "标准"),
        0xB6 => ("显示器使用时间", "标准"),
        0xDF => ("VCP 版本", "标准"),
        >= 0xE0 => ("厂商私有参数（Samsung）", "厂商私有"),
        _ => ("MCCS 保留 / 厂商自定义", "其他")
    };

    private static string ColorPresetName(byte value) => value switch
    {
        0x01 => "sRGB",
        0x02 => "原生色域",
        0x03 => "4000 K",
        0x04 => "5000 K",
        0x05 => "6500 K",
        0x06 => "7500 K",
        0x07 => "8200 K",
        0x08 => "9300 K",
        0x09 => "10000 K",
        0x0A => "11500 K",
        0x0B => "用户预设 1",
        0x0C => "用户预设 2",
        _ => $"预设 0x{value:X2}"
    };

    private static string InputSourceName(byte value) => value switch
    {
        0x01 => "模拟输入 1",
        0x03 => "DVI 1",
        0x0F => "DisplayPort 1",
        0x10 => "DisplayPort 2",
        0x11 => "HDMI 1",
        0x12 => "HDMI 2",
        _ => $"输入源 0x{value:X2}"
    };

    private string BuildDiagnostics(MonitorDevice device)
    {
        var lines = new List<string>
        {
            $"软件: {ProductName} {AppVersion}",
            $"时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
            $"显示器: {device.DisplayName} ({device.GdiDeviceName})",
            $"EDID: {device.Edid.ManufacturerId} 0x{device.Edid.ProductCode:X4}, SN={device.SerialText}, {device.Edid.EdidVersionText}",
            $"模式: {device.ResolutionText} @ {device.RefreshText}, {device.CurrentBitsPerPel}bit",
            $"接口: {device.ConnectionText}, HDR={device.HdrText}",
            $"DDC/CI: {device.DdcStatus}",
            $"VCP: {_ddc?.Capabilities.Raw}",
            $"显卡: {GpuName} / {GpuDriver}",
            $"日志: {_log.LogDirectory}"
        };
        return string.Join(Environment.NewLine, lines);
    }

    public string DiagnosticSummary
    {
        get => _diagnosticSummary;
        private set => Set(ref _diagnosticSummary, value);
    }

    private void LoadLogs()
    {
        LogLines.Clear();
        foreach (var line in _log.ReadRecent(120)) LogLines.Add(line);
    }

    // ------------------------------------------------------------------
    // 系统操作
    // ------------------------------------------------------------------
    private void OpenUri(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus($"无法打开：{target}（{ex.Message}）", true);
        }
    }

    private void BackupSettings()
    {
        var dialog = new SaveFileDialog
        {
            Title = "备份软件设置",
            FileName = $"G6-Settings-{DateTime.Now:yyyyMMdd}.json",
            Filter = "设置备份 (*.json)|*.json"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dialog.FileName)!);
            File.Copy(_settingsService.SettingsPath, dialog.FileName, true);
            File.Copy(_profileService.ProfilesPath, Path.Combine(Path.GetDirectoryName(dialog.FileName)!,
                Path.GetFileNameWithoutExtension(dialog.FileName) + "-profiles.json"), true);
            SetStatus("设置与配置档案已备份");
        }
        catch (Exception ex)
        {
            SetStatus($"备份失败：{ex.Message}", true);
        }
    }

    private void RestoreSettings()
    {
        var dialog = new OpenFileDialog { Title = "恢复软件设置", Filter = "设置备份 (*.json)|*.json" };
        if (dialog.ShowDialog() != true) return;

        try
        {
            File.Copy(dialog.FileName, _settingsService.SettingsPath, true);
            _settingsService.Load();
            SetStatus("设置已恢复，重启软件后全部生效");
        }
        catch (Exception ex)
        {
            SetStatus($"恢复失败：{ex.Message}", true);
        }
    }

    public void Dispose()
    {
        _liveTimer.Stop();
        _saveDebounce.Stop();
        _switcher.Dispose();
        _oled.Dispose();
        _ddc?.Dispose();
        _settingsService.Save();
    }
}
