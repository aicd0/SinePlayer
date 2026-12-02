// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

namespace SinePlayer.Data.Models.Misc;

internal enum ViewTypeEnum
{
    LargePortrait,
    LargeLandscape,
    Medium,
}

internal static class ViewTypeEnumExt
{
    public const string VIEW_TYPE_LARGE_PORTRAIT = "LargePortrait";
    public const string VIEW_TYPE_LARGE_LANDSCAPE = "LargeLandscape";
    public const string VIEW_TYPE_MEDIUM = "Medium";

    public static string ViewTypeToString(ViewTypeEnum value)
    {
        return value switch
        {
            ViewTypeEnum.LargePortrait => VIEW_TYPE_LARGE_PORTRAIT,
            ViewTypeEnum.LargeLandscape => VIEW_TYPE_LARGE_LANDSCAPE,
            ViewTypeEnum.Medium => VIEW_TYPE_MEDIUM,
            _ => VIEW_TYPE_LARGE_PORTRAIT,
        };
    }

    public static ViewTypeEnum StringToViewType(string? value)
    {
        return value switch
        {
            VIEW_TYPE_LARGE_PORTRAIT => ViewTypeEnum.LargePortrait,
            VIEW_TYPE_LARGE_LANDSCAPE => ViewTypeEnum.LargeLandscape,
            VIEW_TYPE_MEDIUM => ViewTypeEnum.Medium,
            _ => ViewTypeEnum.LargeLandscape,
        };
    }
}
