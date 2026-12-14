// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

namespace SinePlayer.Common.Plugins;

internal class PluginMetaEntry
{
    public required string Version { get; init; }
    public string Publisher { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
}
