// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using SinePlayer.Common.Storage;

namespace SinePlayer.Data.Models.Media;

internal static class MediaExt
{
    public const string BACKGROUND_IMAGE = "BackgroundImage";
    public const string COVER_IMAGE = "CoverImage";
    public const string LINKS = "Links";
    public const string PLAYER_SETTINGS = "PlayerSettings";
    public const string RELEASE_DATE_FORMAT = "ReleaseDateFormat";
    public const string RESOURCE_UUID = "ResourceUuid";
    public const string TRACK_SELECTION = "TrackSelection";

    public static string? GetCoverImageUri(MediaModel media)
    {
        string? coverImage = media.GetExt(COVER_IMAGE);

        if (media.IsCollection || !string.IsNullOrEmpty(coverImage))
        {
            return coverImage;
        }

        return ResourceUri.CreateMediaThumbnail(media.Id).ToString();
    }
}
