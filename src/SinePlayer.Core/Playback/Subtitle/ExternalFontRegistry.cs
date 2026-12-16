// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using SinePlayer.Core.Playback.Utils;

using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace SinePlayer.Core.Playback.Subtitle;

/// <summary>
/// Owns the process-wide private font registrations. A font file is added to the process font table when the first
/// lease asks for it and removed when the last lease lets it go.
/// </summary>
internal static class ExternalFontRegistry
{
    private const string TAG = nameof(ExternalFontRegistry);

    private static readonly Lock sLock = new();
    private static readonly Dictionary<string, int> sRegistrations = new(StringComparer.OrdinalIgnoreCase);

    internal static Lease Acquire(IReadOnlyList<string> fontPaths)
    {
        ArgumentNullException.ThrowIfNull(fontPaths);

        List<string> acquired = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        lock (sLock)
        {
            foreach (string rawPath in fontPaths)
            {
                if (string.IsNullOrWhiteSpace(rawPath))
                {
                    continue;
                }

                string path;
                try
                {
                    path = Path.GetFullPath(rawPath);
                }
                catch (Exception ex)
                {
                    PlaybackLogger.W(TAG, $"The font path '{rawPath}' is not valid: {ex.Message}");
                    continue;
                }

                if (!seen.Add(path))
                {
                    continue;
                }

                if (sRegistrations.TryGetValue(path, out int count))
                {
                    sRegistrations[path] = count + 1;
                    acquired.Add(path);
                    continue;
                }

                if (PInvoke.AddFontResourceEx(path, FONT_RESOURCE_CHARACTERISTICS.FR_PRIVATE) == 0)
                {
                    PlaybackLogger.W(TAG, $"The font '{path}' could not be registered as a private font");
                    continue;
                }

                sRegistrations[path] = 1;
                acquired.Add(path);
            }
        }

        return new Lease([.. acquired]);
    }

    internal static int GetRegistrationCount(string fontPath)
    {
        if (string.IsNullOrWhiteSpace(fontPath))
        {
            return 0;
        }

        string path;
        try
        {
            path = Path.GetFullPath(fontPath);
        }
        catch (Exception)
        {
            return 0;
        }

        lock (sLock)
        {
            return sRegistrations.TryGetValue(path, out int count) ? count : 0;
        }
    }

    private static void Release(string[] paths)
    {
        lock (sLock)
        {
            foreach (string path in paths)
            {
                if (!sRegistrations.TryGetValue(path, out int count))
                {
                    continue;
                }

                if (count > 1)
                {
                    sRegistrations[path] = count - 1;
                    continue;
                }

                if (!PInvoke.RemoveFontResourceEx(path, (uint)FONT_RESOURCE_CHARACTERISTICS.FR_PRIVATE))
                {
                    PlaybackLogger.W(TAG, $"The private font '{path}' could not be released");
                }

                sRegistrations.Remove(path);
            }
        }
    }

    internal sealed class Lease : IDisposable
    {
        private string[]? _paths;

        internal Lease(string[] paths)
        {
            _paths = paths;
            Count = paths.Length;
        }

        internal int Count { get; }

        public void Dispose()
        {
            string[]? released = Interlocked.Exchange(ref _paths, null);
            if (released is not null)
            {
                Release(released);
            }
        }
    }
}
