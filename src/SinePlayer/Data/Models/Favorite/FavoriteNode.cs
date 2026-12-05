// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Collections.Generic;

namespace SinePlayer.Data.Models.Favorite;

internal enum FavoriteNodeType
{
    Item,
    Filter,
}

internal sealed class FavoriteNode(FavoriteNodeType type, string name, long mediaId, IReadOnlyList<FavoriteNode> children)
{
    public FavoriteNodeType Type { get; } = type;
    public string Name { get; } = name;
    public long MediaId { get; } = mediaId;
    public IReadOnlyList<FavoriteNode> Children { get; } = children;
}
