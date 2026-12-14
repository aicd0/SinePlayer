// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;

namespace SinePlayer.UserControls.TimelineOverlay;

/// <summary>
/// One drawable item on a timeline. A null <see cref="End"/> is a point marker; a value makes a range.
/// </summary>
internal sealed class TimelineOverlayItem
{
    public required TimeSpan Start { get; init; }

    public TimeSpan? End { get; init; }
}
