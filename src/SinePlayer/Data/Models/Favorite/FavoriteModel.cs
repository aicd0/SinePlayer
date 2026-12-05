// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

using SinePlayer.Common.Misc;
using SinePlayer.Core.Database.JSON;

namespace SinePlayer.Data.Models.Favorite;

class FavoriteModel : JsonDatabase<FavoriteModel.JsonModel>
{
    private const string TYPE_ITEM = "Item";
    private const string TYPE_FILTER = "Filter";

    public static readonly FavoriteModel Instance = new();

    private FavoriteModel() : base(new SimpleConfigDatabaseLayer("Favorites.json")) { }

    protected override JsonModel InitializeModel(JsonModel? model)
    {
        model ??= new();
        return model;
    }

    public IReadOnlyList<FavoriteNode> GetNodes()
    {
        return Read(model =>
        {
            List<FavoriteNode> nodes = [];
            if (model.Children is not null)
            {
                foreach (JsonNodeModel? child in model.Children)
                {
                    FavoriteNode? node = ConvertToDomainNode(child);
                    if (node is not null)
                    {
                        nodes.Add(node);
                    }
                }
            }
            return nodes;
        });
    }

    public void SetNodes(IReadOnlyList<FavoriteNode> nodes)
    {
        Write(m =>
        {
            m.Children = [.. nodes.Select(ConvertToJsonNode)];
        });
        Save();
        DispatchUpdateEvent();
    }

    public bool Contains(long mediaId)
    {
        return Read(model => FromMediaIdNoLock(model, mediaId) != null);
    }

    public IReadOnlySet<long> GetAllMediaIds()
    {
        return Read(model =>
        {
            HashSet<long> ids = [];
            CollectItemIds(model.Children, ids);
            return ids;
        });

        static void CollectItemIds(List<JsonNodeModel?>? nodes, HashSet<long> ids)
        {
            if (nodes is null)
            {
                return;
            }

            foreach (JsonNodeModel? node in nodes)
            {
                if (node is null)
                {
                    continue;
                }

                if (node.Type == TYPE_ITEM)
                {
                    if (node.MediaId.HasValue)
                    {
                        ids.Add(node.MediaId.Value);
                    }
                }
                else
                {
                    CollectItemIds(node.Children, ids);
                }
            }
        }
    }

    public bool RemoveWithMediaId(long mediaId, bool sendEvent)
    {
        bool helper(List<JsonNodeModel?>? e)
        {
            if (e is null)
            {
                return false;
            }

            for (int i = 0; i < e.Count; ++i)
            {
                JsonNodeModel? node = e[i];
                if (node is null)
                {
                    continue;
                }

                if (node.Type == TYPE_ITEM)
                {
                    if (node.MediaId == mediaId)
                    {
                        e.RemoveAt(i);
                        return true;
                    }
                }
                else if (helper(node.Children))
                {
                    return true;
                }
            }

            return false;
        }

        bool result = Write(model => helper(model.Children));
        Save();

        if (sendEvent)
        {
            DispatchUpdateEvent();
        }

        return result;
    }

    public void BatchRemoveWithMediaIds(List<long> mediaIds)
    {
        if (mediaIds == null || mediaIds.Count == 0)
        {
            return;
        }

        bool helper(List<JsonNodeModel?>? e)
        {
            if (e is null)
            {
                return false;
            }

            bool updated = false;
            for (int i = e.Count - 1; i >= 0; --i)
            {
                JsonNodeModel? node = e[i];
                if (node is null)
                {
                    continue;
                }

                if (node.Type == TYPE_ITEM)
                {
                    if (node.MediaId.HasValue && mediaIds.Contains(node.MediaId.Value))
                    {
                        e.RemoveAt(i);
                        updated = true;
                    }
                }
                else if (helper(node.Children))
                {
                    updated = true;
                }
            }

            return updated;
        }

        bool updated = Write(model => helper(model.Children));
        if (updated)
        {
            Save();
            DispatchUpdateEvent();
        }
    }

    public void Add(long mediaId, string title, bool sendEvent)
    {
        bool updated = Write(model =>
        {
            JsonNodeModel? node = FromMediaIdNoLock(model, mediaId);
            if (node != null)
            {
                return false;
            }

            node = new JsonNodeModel
            {
                Type = TYPE_ITEM,
                Name = title,
                MediaId = mediaId
            };
            model.Children ??= [];
            model.Children.Add(node);
            return true;
        });

        if (updated)
        {
            Save();

            if (sendEvent)
            {
                DispatchUpdateEvent();
            }
        }
    }

    public void BatchAdd(List<FavoriteItem> items)
    {
        if (items == null || items.Count == 0)
        {
            return;
        }

        bool updated = Write(model =>
        {
            bool updated = false;
            foreach (FavoriteItem item in items)
            {
                JsonNodeModel? node = FromMediaIdNoLock(model, item.MediaId);
                if (node != null)
                {
                    continue;
                }

                node = new JsonNodeModel
                {
                    Type = TYPE_ITEM,
                    Name = item.Title,
                    MediaId = item.MediaId
                };
                model.Children ??= [];
                model.Children.Add(node);
                updated = true;
            }
            return updated;
        });

        if (updated)
        {
            Save();
            DispatchUpdateEvent();
        }
    }

    private static JsonNodeModel? FromMediaIdNoLock(JsonModel model, long mediaId)
    {
        JsonNodeModel? helper(List<JsonNodeModel?>? e)
        {
            if (e is null)
            {
                return null;
            }

            foreach (JsonNodeModel? node in e)
            {
                if (node is null)
                {
                    continue;
                }

                if (node.Type == TYPE_ITEM)
                {
                    if (node.MediaId == mediaId)
                    {
                        return node;
                    }
                }
                else
                {
                    JsonNodeModel? result = helper(node.Children);
                    if (result != null)
                    {
                        return result;
                    }
                }
            }

            return null;
        }

        return helper(model.Children);
    }

    private static void DispatchUpdateEvent()
    {
        GlobalEvent.Instance.FavoriteUpdated.Emit(0);
    }

    private static FavoriteNode? ConvertToDomainNode(JsonNodeModel? node)
    {
        if (node is null || !node.MediaId.HasValue || string.IsNullOrEmpty(node.Type) || string.IsNullOrEmpty(node.Name))
        {
            return null;
        }

        List<FavoriteNode> children = [];
        if (node.Children is not null)
        {
            foreach (JsonNodeModel? child in node.Children)
            {
                FavoriteNode? childNode = ConvertToDomainNode(child);
                if (childNode is not null)
                {
                    children.Add(childNode);
                }
            }
        }

        FavoriteNodeType type = node.Type == TYPE_ITEM ? FavoriteNodeType.Item : FavoriteNodeType.Filter;
        return new FavoriteNode(type, node.Name, node.MediaId.Value, children);
    }

    private static JsonNodeModel ConvertToJsonNode(FavoriteNode node)
    {
        List<JsonNodeModel?> children = [];
        foreach (FavoriteNode child in node.Children)
        {
            children.Add(ConvertToJsonNode(child));
        }

        return new JsonNodeModel
        {
            Type = node.Type == FavoriteNodeType.Item ? TYPE_ITEM : TYPE_FILTER,
            Name = node.Name,
            MediaId = node.MediaId,
            Children = children,
        };
    }

    public struct FavoriteItem
    {
        public string Title;
        public long MediaId;
    }

    internal sealed class JsonModel
    {
        [JsonPropertyName("Children")]
        public List<JsonNodeModel?>? Children { get; set; }
    }

    internal sealed class JsonNodeModel
    {
        [JsonPropertyName("Type")]
        public string? Type { get; set; }

        [JsonPropertyName("Name")]
        public string? Name { get; set; }

        [JsonPropertyName("MediaId")]
        public long? MediaId { get; set; }

        [JsonPropertyName("Children")]
        public List<JsonNodeModel?>? Children { get; set; }
    }
}
