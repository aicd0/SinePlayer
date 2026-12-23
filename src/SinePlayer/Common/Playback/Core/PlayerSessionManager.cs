// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;
using System.Threading;

namespace SinePlayer.Common.Playback.Core;

internal static class PlayerSessionManager
{
    private static readonly Lock _lock = new();
    private static readonly Dictionary<string, Entry> _sessions = new(StringComparer.Ordinal);

    public static event Action<PlayerSession>? SessionCreated;

    public static event Action<PlayerSession>? SessionReleased;

    public static PlayerSession Acquire(string id, out bool created)
    {
        PlayerSession session;
        lock (_lock)
        {
            if (_sessions.TryGetValue(id, out Entry? entry))
            {
                entry.Pages++;
                created = false;
                return entry.Session;
            }

            session = new(id);
            _sessions[id] = new Entry(session);
            created = true;
        }

        SessionCreated?.Invoke(session);
        return session;
    }

    public static void Release(string id)
    {
        PlayerSession? ended;
        lock (_lock)
        {
            if (!_sessions.TryGetValue(id, out Entry? entry))
            {
                return;
            }

            entry.Pages--;
            if (entry.Pages > 0)
            {
                return;
            }

            _sessions.Remove(id);
            ended = entry.Session;
        }

        ended.Dispose();
        SessionReleased?.Invoke(ended);
    }

    private sealed class Entry(PlayerSession session)
    {
        public PlayerSession Session { get; } = session;

        public int Pages { get; set; } = 1;
    }
}
