// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using SinePlayer.Core.Common.ErrorHandling;
using SinePlayer.Core.Playback.Abstractions.Info;
using SinePlayer.Core.Playback.Abstractions.Registry;
using SinePlayer.Core.Playback.Abstractions.Source;

namespace SinePlayer.Core.Helpers;

public static class MediaDurationHelper
{
    public static OperationResult<TimeSpan> TryProbe(ISourceProviderFactory sourceFactory, MediaLocator locator)
    {
        ArgumentNullException.ThrowIfNull(sourceFactory);
        ArgumentNullException.ThrowIfNull(locator);

        OperationResult opened = sourceFactory.TryOpen(locator, out IMediaSource? source);
        if (!opened.IsSuccessful || source is null)
        {
            return OperationResult<TimeSpan>.Failure($"Unable to open the media file: {opened.ErrorMessage}");
        }

        using (source)
        {
            TimeSpan duration = ResolveDuration(source.Info);
            return duration > TimeSpan.Zero
                ? OperationResult<TimeSpan>.Success(duration)
                : OperationResult<TimeSpan>.Failure("The media file reports no duration.");
        }
    }

    private static TimeSpan ResolveDuration(MediaInfo info)
    {
        TimeSpan longest = TimeSpan.Zero;
        foreach (VideoStreamInfo stream in info.VideoStreams)
        {
            if (stream.Duration > longest)
            {
                longest = stream.Duration;
            }
        }

        foreach (AudioStreamInfo stream in info.AudioStreams)
        {
            if (stream.Duration > longest)
            {
                longest = stream.Duration;
            }
        }

        return longest > TimeSpan.Zero ? longest : info.Duration;
    }
}
