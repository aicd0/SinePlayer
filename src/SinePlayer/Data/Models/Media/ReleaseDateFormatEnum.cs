// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Globalization;

using SinePlayer.Core.Common.AppEnvironment;
using SinePlayer.Data.Models.Misc;

namespace SinePlayer.Data.Models.Media;

internal enum ReleaseDateFormatEnum
{
    Default,
    Short,
    Long,
    Year,
}

internal static class ReleaseDateFormatEnumExt
{
    public const string RELEASE_DATE_FORMAT_SHORT = "Short";
    public const string RELEASE_DATE_FORMAT_LONG = "Long";
    public const string RELEASE_DATE_FORMAT_YEAR = "Year";

    public static string? ReleaseDateFormatToString(ReleaseDateFormatEnum value)
    {
        return value switch
        {
            ReleaseDateFormatEnum.Short => RELEASE_DATE_FORMAT_SHORT,
            ReleaseDateFormatEnum.Long => RELEASE_DATE_FORMAT_LONG,
            ReleaseDateFormatEnum.Year => RELEASE_DATE_FORMAT_YEAR,
            _ => null,
        };
    }

    public static ReleaseDateFormatEnum StringToReleaseDateFormat(string? value)
    {
        return value switch
        {
            RELEASE_DATE_FORMAT_SHORT => ReleaseDateFormatEnum.Short,
            RELEASE_DATE_FORMAT_LONG => ReleaseDateFormatEnum.Long,
            RELEASE_DATE_FORMAT_YEAR => ReleaseDateFormatEnum.Year,
            _ => ReleaseDateFormatEnum.Default,
        };
    }

    public static string Format(DateTime date, ReleaseDateFormatEnum value)
    {
        if (value == ReleaseDateFormatEnum.Default)
        {
            value = AppSettingsModel.DefaultReleaseDateFormat;
        }

        CultureInfo culture = EnvironmentProvider.Instance.GetCurrentAppLanguageInfo();
        return value switch
        {
            ReleaseDateFormatEnum.Long => date.ToString(GetLongDatePatternWithoutWeekday(culture), culture),
            ReleaseDateFormatEnum.Year => date.ToString("yyyy", culture),
            _ => date.ToString("d", culture),
        };
    }

    private static string GetLongDatePatternWithoutWeekday(CultureInfo culture)
    {
        string pattern = culture.DateTimeFormat.LongDatePattern
            .Replace("dddd", string.Empty)
            .Replace("ddd", string.Empty);
        pattern = string.Join(' ', pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return pattern.Trim(' ', ',');
    }
}
