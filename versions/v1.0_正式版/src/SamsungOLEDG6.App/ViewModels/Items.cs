using System.Windows.Threading;
using SamsungOLEDG6.Core.Services;

namespace SamsungOLEDG6.App.ViewModels;

/// <summary>单个可调参数的界面模型。值变化后做 260ms 防抖，再写入显示器并回读校验。</summary>
public sealed class ParameterVm : ObservableObject
{
    private readonly DispatcherTimer _debounce;
    private bool _suppress;
    private double _value;
    private double _maximum = 100;
    private bool _isSupported;
    private string _statusText = "读取中…";

    public ParameterVm(byte vcpCode, string label, string hint, string unit = "")
    {
        VcpCode = vcpCode;
        Label = label;
        Hint = hint;
        Unit = unit;
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            if (!_suppress && IsSupported) Commit?.Invoke(this, Value);
        };
    }

    public byte VcpCode { get; }
    public string Label { get; }
    public string Hint { get; }
    public string Unit { get; }
    public string CodeText => $"VCP 0x{VcpCode:X2}";
    public Action<ParameterVm, double>? Commit { get; set; }

    public bool IsSupported
    {
        get => _isSupported;
        private set => Set(ref _isSupported, value, nameof(IsSupported), nameof(DisplayValue), nameof(StatusText));
    }

    public double Minimum => 0;

    public double Maximum
    {
        get => _maximum;
        private set => Set(ref _maximum, value, nameof(Maximum), nameof(RangeText));
    }

    public double Value
    {
        get => _value;
        set
        {
            if (!Set(ref _value, value, nameof(Value), nameof(DisplayValue))) return;
            if (!_suppress && IsSupported)
            {
                _debounce.Stop();
                _debounce.Start();
            }
        }
    }

    public string DisplayValue => IsSupported ? $"{Value:F0}{(string.IsNullOrEmpty(Unit) ? string.Empty : " " + Unit)}" : "不支持读取";

    public string StatusText
    {
        get => _isSupported ? $"范围 {Minimum:F0} – {Maximum:F0} · {CodeText}" : _statusText;
        private set => Set(ref _statusText, value, nameof(StatusText));
    }

    public string RangeText => IsSupported ? $"{Minimum:F0} – {Maximum:F0}" : _statusText;

    public void ApplyReading(VcpReading reading)
    {
        if (!reading.Supported)
        {
            MarkUnsupported(reading.Error ?? "显示器未开放该参数");
            return;
        }

        _suppress = true;
        Maximum = reading.Maximum == 0 ? 100 : reading.Maximum;
        Value = reading.Current;
        _suppress = false;
        IsSupported = true;
        StatusText = $"范围 {Minimum:F0} – {Maximum:F0} · {CodeText}";
        OnPropertyChanged(nameof(DisplayValue));
    }

    public void MarkUnsupported(string reason)
    {
        _suppress = true;
        IsSupported = false;
        _statusText = reason;
        _suppress = false;
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(DisplayValue));
        OnPropertyChanged(nameof(RangeText));
    }
}

public sealed class ChoiceVm : ObservableObject
{
    private bool _isCurrent;

    public required byte Value { get; init; }
    public required string Label { get; init; }
    public string? Detail { get; init; }
    public string ValueText => $"0x{Value:X2}";

    public bool IsCurrent
    {
        get => _isCurrent;
        set => Set(ref _isCurrent, value);
    }
}

public sealed class RefreshOptionVm : ObservableObject
{
    private bool _isCurrent;
    private bool _isSupported;

    public required uint Hz { get; init; }
    public bool IsSupported
    {
        get => _isSupported;
        set => Set(ref _isSupported, value, nameof(StatusText));
    }

    public bool IsCurrent
    {
        get => _isCurrent;
        set => Set(ref _isCurrent, value);
    }

    public string Label => $"{Hz} Hz";
    public string StatusText => IsCurrent ? "当前" : IsSupported ? "可用" : "不支持";
    public string Note => IsSupported ? $"{Hz} Hz" : "显示器 / 显卡未提供该刷新率";
}

public sealed class ResolutionOptionVm : ObservableObject
{
    private bool _isCurrent;

    public required uint Width { get; init; }
    public required uint Height { get; init; }
    public bool IsCurrent
    {
        get => _isCurrent;
        set => Set(ref _isCurrent, value);
    }

    public string Label => $"{Width} × {Height}";
    public string SubText => Width == 2560 && Height == 1440 ? "2K QHD · 推荐" : "扩展分辨率";
    public string Key => $"{Width}x{Height}";
}

public sealed class VcpRowVm
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Advertised { get; init; }
    public required string Current { get; init; }
    public required string Maximum { get; init; }
    public string Kind { get; init; } = "标准";
}

public sealed class RuleVm : ObservableObject
{
    public required string ProcessName { get; init; }
    public required string ProfileName { get; init; }
    public required string ProfileId { get; init; }
}
