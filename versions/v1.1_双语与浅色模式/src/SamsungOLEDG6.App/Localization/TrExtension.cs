using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace SamsungOLEDG6.App.Localization;

/// <summary>静态文案：XAML 中写 {loc:Tr 中文原文}，切换语言时自动刷新。</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension : MarkupExtension
{
    public TrExtension()
    {
    }

    public TrExtension(string key)
    {
        Key = key;
    }

    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding(nameof(LocalizationService.LanguageVersion))
        {
            Source = LocalizationService.Instance,
            Mode = BindingMode.OneWay,
            Converter = TrConverter.Instance,
            ConverterParameter = Key
        };
        return binding.ProvideValue(serviceProvider);
    }
}

/// <summary>数据绑定：{loc:TrBind {Binding Foo}}，把绑定结果按字典翻译，语言切换时刷新。</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrBindExtension : MarkupExtension
{
    public TrBindExtension()
    {
    }

    public TrBindExtension(BindingBase inner)
    {
        Inner = inner;
    }

    public BindingBase? Inner { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        if (Inner is null) return string.Empty;
        var multi = new MultiBinding
        {
            Mode = BindingMode.OneWay,
            Converter = TrMultiConverter.Instance
        };
        multi.Bindings.Add(Inner);
        multi.Bindings.Add(new Binding(nameof(LocalizationService.LanguageVersion))
        {
            Source = LocalizationService.Instance,
            Mode = BindingMode.OneWay
        });
        return multi.ProvideValue(serviceProvider);
    }
}

internal sealed class TrConverter : IValueConverter
{
    public static readonly TrConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        LocalizationService.Instance.T(parameter as string);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

internal sealed class TrMultiConverter : IMultiValueConverter
{
    public static readonly TrMultiConverter Instance = new();

    public object? Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length == 0) return null;
        var value = values[0];
        if (value is string text) return LocalizationService.Instance.T(text);
        return value;
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
