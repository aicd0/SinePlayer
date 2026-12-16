// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using Microsoft.Graphics.Canvas;

using SinePlayer.Core.Common.ErrorHandling;

namespace SinePlayer.Core.Playback.Subtitle;

internal interface ISubtitleSurface : IDisposable
{
    CanvasDevice? CanvasDevice { get; }

    double CompositionScale { get; }

    OperationResult EnsureSurface();

    void SetOrder(int order);

    OperationResult DrawAndPresent(Action<CanvasDrawingSession, int, int> draw);
}
