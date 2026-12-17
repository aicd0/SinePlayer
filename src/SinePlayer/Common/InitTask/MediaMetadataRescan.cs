// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using SinePlayer.Common.Misc;
using SinePlayer.Core.Common.DebugTools;
using SinePlayer.Core.Common.ErrorHandling;
using SinePlayer.Core.Common.Lifecycle.Utils;
using SinePlayer.Core.Common.Threading;
using SinePlayer.Core.Common.Utils;
using SinePlayer.Core.Database.SqlHelpers;
using SinePlayer.Core.Helpers;
using SinePlayer.Core.Playback.Abstractions.Source;
using SinePlayer.Core.Playback.Backends.FFmpeg;
using SinePlayer.Data.Models.Media;
using SinePlayer.Data.Tables;

namespace SinePlayer.Common.InitTask;

internal static class MediaMetadataRescan
{
    private const string TAG = nameof(MediaMetadataRescan);

    private static readonly FFmpegSourceProviderFactory _sourceProviderFactory = new();
    private static readonly Lock _lock = new();
    private static bool _isRunning = false;
    private static bool _isScanPending = false;

    public static void Initialize()
    {
        GlobalEvent.LibraryScanCompleted.Observe(AlwaysActiveLifecycleOwner.Instance, _ => RescanMediaMetadata());
    }

    private static void RescanMediaMetadata()
    {
        bool shouldStartWorker;
        lock (_lock)
        {
            _isScanPending = true;

            shouldStartWorker = !_isRunning;
            if (shouldStartWorker)
            {
                _isRunning = true;
            }
        }

        if (shouldStartWorker)
        {
            TaskDispatcher.LongRunningThreadPool.SubmitAsync(MetadataRescanWorker);
        }
    }

    private static async Task MetadataRescanWorker()
    {
        while (true)
        {
            lock (_lock)
            {
                if (!_isScanPending)
                {
                    _isRunning = false;
                    return;
                }

                _isScanPending = false;
            }

            await RescanMediaMetadataInternal();
        }
    }

    private static async Task RescanMediaMetadataInternal()
    {
        List<MissingMetadataItem> items = await MediaHandle.Enqueue(() =>
        {
            SelectCommand command = SelectCommand.Create(MediaTable.Instance)
                .AppendCondition(MediaHandle.CreateLibraryMediaCondition())
                .AppendCondition(MediaTable.ColumnDurationMs, MediaHandle.DURATION_UNKNOWN);
            IReaderToken<long> idToken = command.PutQueryInt64(MediaTable.ColumnId);
            IReaderToken<string> locationToken = command.PutQueryString(MediaTable.ColumnLocation);

            List<MissingMetadataItem> items = [];
            using SelectCommand.IReader reader = command.Execute();
            while (reader.Read())
            {
                items.Add(new MissingMetadataItem(idToken.GetValue(), locationToken.GetValue()));
            }

            return items;
        });

        if (items.Count == 0)
        {
            return;
        }

        Logger.I(TAG, $"Found {items.Count} media items with missing metadata");

        foreach (MissingMetadataItem item in items)
        {
            lock (_lock)
            {
                if (_isScanPending)
                {
                    return;
                }
            }

            if (!File.Exists(item.Location))
            {
                continue;
            }

            long durationMs = ReadDuration(item.Location);
            MediaModel? media = await MediaModel.FromId(item.Id);
            if (media is null || !string.Equals(media.Location, item.Location, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            await media.SetDuration(durationMs);
        }
    }

    private static long ReadDuration(string location)
    {
        OperationResult<TimeSpan> probed = MediaDurationHelper.TryProbe(_sourceProviderFactory, MediaLocator.Parse(location));
        if (!probed.IsSuccessful)
        {
            Logger.W(TAG, $"Unable to read duration from '{location}': {probed.ErrorMessage}");
            return MediaHandle.DURATION_FAILED;
        }

        long durationMs = probed.Result.Ticks / TimeSpan.TicksPerMillisecond;
        if (durationMs > 0)
        {
            return durationMs;
        }

        Logger.W(TAG, $"Unable to read duration from '{location}'");
        return MediaHandle.DURATION_FAILED;
    }

    private readonly record struct MissingMetadataItem(long Id, string Location);
}
