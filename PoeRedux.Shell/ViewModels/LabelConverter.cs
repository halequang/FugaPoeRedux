using Avalonia.Data.Converters;
using PoeRedux.Services;
using System.Globalization;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>
/// Words for the values of a list, such as the choices of a filter. The list does not say when the language changes, so a
/// second binding, to any <see cref="Views.TExtension"/>, makes it ask again.
/// </summary>
public sealed class LabelConverter : IMultiValueConverter
{
    public static LabelConverter Instance { get; } = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => LabelOf(values[0]).ToString();

    /// <summary>The word for an enum value; other values speak for themselves.</summary>
    public static Phrase LabelOf(object? value) => value switch
    {
        LineFilter.All => T("All lines"),
        LineFilter.Colored => T("Colored"),
        LineFilter.NotColored => T("Not colored"),
        LineFilter.New => T("New"),
        UniqueFilter.All => T("All items"),
        UniqueFilter.Selected => T("Selected"),
        UniqueFilter.Unselected => T("Unselected"),
        FoundInstall { Launcher: "Standalone" } => T("Standalone"),
        FoundInstall install => Raw(install.Launcher),
        _ => Raw(value?.ToString() ?? ""),
    };
}
