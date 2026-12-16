// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Collections.ObjectModel;

using Windows.UI.Text;

namespace SinePlayer.Core.Playback.Subtitle;

public sealed class SubtitleFontSnapshot
{
    private readonly ReadOnlyCollection<string> _externalFontPaths;
    private readonly ReadOnlyCollection<FontFileEntry> _entries;
    private readonly IReadOnlyList<string>? _families;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<int>> _externalWeights;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<FontFaceSelection>> _facesByFamily;

    internal SubtitleFontSnapshot(FontFileEntry[] entries)
    {
        _entries = Array.AsReadOnly(entries);
        _externalFontPaths = BuildExternalFontPaths(entries);

        ExternalFontIndex index = BuildExternalIndex(entries);
        if (index.Families.Count == 0)
        {
            // No external font shadows anything: the system collections are immutable and shared, so they are reused.
            _families = null;
            _externalWeights = EmptyWeights;
            _facesByFamily = EmptyFaces;
            return;
        }

        _families = MergeFamilies(index.Families);
        // Only the families an external file names can differ from the system answer, so only those are merged here.
        _externalWeights = MergeWeights(index.Weights);
        _facesByFamily = FreezeFaces(index.Faces);
    }

    private static ReadOnlyDictionary<string, IReadOnlyList<int>> EmptyWeights { get; } = new(new Dictionary<string, IReadOnlyList<int>>(StringComparer.OrdinalIgnoreCase));

    private static ReadOnlyDictionary<string, IReadOnlyList<FontFaceSelection>> EmptyFaces { get; } = new(new Dictionary<string, IReadOnlyList<FontFaceSelection>>(StringComparer.OrdinalIgnoreCase));

    public IReadOnlyList<string> ExternalFontPaths => _externalFontPaths;

    internal IReadOnlyList<FontFileEntry> Entries => _entries;

    public IReadOnlyList<string> GetFamilies()
    {
        return _families ?? SubtitleFontCatalog.GetSystemFamilies();
    }

    public IReadOnlyList<int> GetWeights(string? family)
    {
        if (string.IsNullOrEmpty(family))
        {
            // The Default setting does not take an external font named "Segoe UI".
            return SubtitleFontCatalog.FindSystemWeights(null);
        }

        if (_externalWeights.TryGetValue(family, out IReadOnlyList<int>? found) && found.Count > 0)
        {
            return found;
        }

        return SubtitleFontCatalog.FindSystemWeights(family);
    }

    /// <summary>
    /// The external face a presentation asks for, or null when no external font declares the family. An exact style beats
    /// a closer weight, then the nearest weight wins; equal candidates keep the first, because the candidates arrive in
    /// the host's font-list order and then face order. The caller turns the returned path and family into whatever syntax
    /// its renderer uses.
    /// </summary>
    internal FontFaceSelection? ResolveFace(string? family, int weight, FontStyle style)
    {
        if (string.IsNullOrEmpty(family) || _facesByFamily.Count == 0)
        {
            return null;
        }

        if (!_facesByFamily.TryGetValue(family, out IReadOnlyList<FontFaceSelection>? candidates) || candidates.Count == 0)
        {
            return null;
        }

        int targetWeight = weight > 0 ? weight : SubtitleFontCatalog.DefaultFontWeight;
        FontFaceSelection best = candidates[0];
        int bestStyleRank = best.Style == style ? 0 : 1;
        int bestWeightDifference = Math.Abs(best.Weight - targetWeight);
        for (int i = 1; i < candidates.Count; i++)
        {
            FontFaceSelection candidate = candidates[i];
            int styleRank = candidate.Style == style ? 0 : 1;
            int weightDifference = Math.Abs(candidate.Weight - targetWeight);
            if (styleRank < bestStyleRank || (styleRank == bestStyleRank && weightDifference < bestWeightDifference))
            {
                best = candidate;
                bestStyleRank = styleRank;
                bestWeightDifference = weightDifference;
            }
        }

        return best;
    }

    private static ReadOnlyCollection<string> BuildExternalFontPaths(FontFileEntry[] entries)
    {
        string[] paths = new string[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            paths[i] = entries[i].Key.Path;
        }

        return Array.AsReadOnly(paths);
    }

    private static ExternalFontIndex BuildExternalIndex(FontFileEntry[] entries)
    {
        HashSet<string> families = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, HashSet<int>> weights = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, List<FontFaceSelection>> faces = new(StringComparer.OrdinalIgnoreCase);
        for (int pathPriority = 0; pathPriority < entries.Length; pathPriority++)
        {
            FontFileEntry entry = entries[pathPriority];
            IReadOnlyList<FontFaceMetadata> entryFaces = entry.Metadata.Faces;
            for (int faceIndex = 0; faceIndex < entryFaces.Count; faceIndex++)
            {
                FontFaceMetadata face = entryFaces[faceIndex];
                families.Add(face.DisplayName);
                foreach (string alias in face.FamilyNames)
                {
                    if (!weights.TryGetValue(alias, out HashSet<int>? familyWeights))
                    {
                        familyWeights = [];
                        weights[alias] = familyWeights;
                    }

                    familyWeights.Add(face.Weight);

                    if (!faces.TryGetValue(alias, out List<FontFaceSelection>? candidates))
                    {
                        candidates = [];
                        faces[alias] = candidates;
                    }

                    candidates.Add(new FontFaceSelection(entry.Key.Path, alias, face.Weight, face.Style));
                }
            }
        }

        return new ExternalFontIndex(families, weights, faces);
    }

    private sealed record ExternalFontIndex(HashSet<string> Families, Dictionary<string, HashSet<int>> Weights, Dictionary<string, List<FontFaceSelection>> Faces);

    private static ReadOnlyDictionary<string, IReadOnlyList<FontFaceSelection>> FreezeFaces(Dictionary<string, List<FontFaceSelection>> faces)
    {
        Dictionary<string, IReadOnlyList<FontFaceSelection>> frozen = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, List<FontFaceSelection>> pair in faces)
        {
            frozen[pair.Key] = Array.AsReadOnly(pair.Value.ToArray());
        }

        return new ReadOnlyDictionary<string, IReadOnlyList<FontFaceSelection>>(frozen);
    }

    private static IReadOnlyList<string> MergeFamilies(HashSet<string> externalFamilies)
    {
        HashSet<string> families = new(SubtitleFontCatalog.GetSystemFamilies(), StringComparer.OrdinalIgnoreCase);
        families.UnionWith(externalFamilies);
        return Array.AsReadOnly((string[])[.. families.Order(StringComparer.CurrentCultureIgnoreCase)]);
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<int>> MergeWeights(Dictionary<string, HashSet<int>> externalWeights)
    {
        IReadOnlyDictionary<string, IReadOnlyList<int>> systemWeights = SubtitleFontCatalog.GetSystemWeightsMap();
        Dictionary<string, IReadOnlyList<int>> merged = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, HashSet<int>> pair in externalWeights)
        {
            if (systemWeights.TryGetValue(pair.Key, out IReadOnlyList<int>? systemFamilyWeights))
            {
                pair.Value.UnionWith(systemFamilyWeights);
            }

            merged[pair.Key] = Array.AsReadOnly((int[])[.. pair.Value.Order()]);
        }

        return new ReadOnlyDictionary<string, IReadOnlyList<int>>(merged);
    }
}
