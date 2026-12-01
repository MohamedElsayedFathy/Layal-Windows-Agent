using System;
using System.Globalization;
using System.Windows.Data;

namespace Layal.Services;

/// <summary>
/// Renders a stored skill validation status in the current interface language.
/// The language is read on every conversion, so switching language re-renders the text
/// without touching <see cref="Layal.Models.SkillRecord.ValidationStatus"/> or the
/// stored skills index.
/// </summary>
public sealed class SkillValidationStatusConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        SkillValidationStatusText.Describe(value as string, AppRuntime.Settings?.Language == "ar");

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
