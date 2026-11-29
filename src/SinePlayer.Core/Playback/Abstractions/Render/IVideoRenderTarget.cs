// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

namespace SinePlayer.Core.Playback.Abstractions.Render;

public interface IVideoRenderTarget
{
    int SurfaceWidth { get; }

    int SurfaceHeight { get; }

    double RasterizationScale { get; }

    event Action? SurfaceSizeChanged;

    void AttachPresentationSurface(nint swapChain);
}