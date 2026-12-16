// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Globalization;

using Microsoft.Graphics.Canvas.Text;

using SinePlayer.Core.Common.DebugTools;
using SinePlayer.Core.Common.Threading;

using Windows.UI.Text;

namespace SinePlayer.Core.Playback.Subtitle;

public static class SubtitleFontCatalog
{
    private const string TAG = nameof(SubtitleFontCatalog);

    internal const string DefaultFontFamily = "Segoe UI";
    internal const ushort DefaultFontWeight = 400;

    internal static readonly int[] StandardWeights = [100, 200, 300, 400, 500, 600, 700, 800, 900];

    #region Active snapshot

    private static readonly Lock _activeLock = new();
    private static string[] _activeFontPaths = [];
    private static SubtitleFontSnapshot? _activeSnapshot;

    public static SubtitleFontSnapshot EmptySnapshot => Resolve([]);

    public static SubtitleFontSnapshot GetSnapshot()
    {
        if (MainThreadUtils.IsMainThread())
        {
            throw new InvalidOperationException("The font snapshot must not be read on the UI thread.");
        }

        while (true)
        {
            string[] fontPaths;
            lock (_activeLock)
            {
                if (_activeSnapshot is { } snapshot)
                {
                    return snapshot;
                }

                fontPaths = _activeFontPaths;
            }

            SubtitleFontSnapshot resolved = Resolve(fontPaths);
            lock (_activeLock)
            {
                if (!ReferenceEquals(_activeFontPaths, fontPaths))
                {
                    continue;
                }

                if (_activeSnapshot is { } existing)
                {
                    return existing;
                }

                _activeSnapshot = resolved;
                return resolved;
            }
        }
    }

    public static void SetFontPaths(IReadOnlyList<string> fontPaths)
    {
        lock (_activeLock)
        {
            _activeFontPaths = [.. fontPaths];
            _activeSnapshot = null;
        }
    }

    #endregion

    #region Font caches

    private const int FileMetadataCacheLimit = 64;
    private const int SnapshotCacheLimit = 32;

    private static readonly Lock sCacheLock = new();
    private static readonly Dictionary<string, CachedFontFile> sFiles = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<SubtitleFontSnapshotKey, SubtitleFontSnapshot> sSnapshots = [];

    internal static SubtitleFontSnapshot Resolve(IReadOnlyList<string> fontPaths)
    {
        ArgumentNullException.ThrowIfNull(fontPaths);

        List<FontFileKey> files = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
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
                Logger.E(TAG, $"The font path '{rawPath}' is not valid", ex);
                continue;
            }

            // The same file twice would give libass two copies of it and the picker two faces of one font.
            if (!seen.Add(path))
            {
                continue;
            }

            if (ReadSignature(path) is not { } signature)
            {
                continue;
            }

            files.Add(new FontFileKey(path, signature));
        }

        var key = new SubtitleFontSnapshotKey([.. files]);
        lock (sCacheLock)
        {
            if (sSnapshots.TryGetValue(key, out SubtitleFontSnapshot? cached))
            {
                return cached;
            }
        }

        var entries = new FontFileEntry[files.Count];
        for (int i = 0; i < files.Count; i++)
        {
            FontFileKey file = files[i];

            // Existing readable files stay available to libass even when Win2D cannot use them for metadata.
            entries[i] = new FontFileEntry(file, GetFileMetadata(file.Path, file.Signature));
        }

        SubtitleFontSnapshot snapshot = new(entries);
        lock (sCacheLock)
        {
            // Another thread may have built the same snapshot while this one was parsing: the cached one wins so the
            // same paths and signatures always answer with the same instance.
            if (sSnapshots.TryGetValue(key, out SubtitleFontSnapshot? existing))
            {
                return existing;
            }

            // Eviction is arbitrary rather than recency-based: snapshot identity is stable only while its entry is cached.
            if (sSnapshots.Count >= SnapshotCacheLimit)
            {
                SubtitleFontSnapshotKey? evict = null;
                foreach (SubtitleFontSnapshotKey candidate in sSnapshots.Keys)
                {
                    if (!candidate.Equals(key))
                    {
                        evict = candidate;
                        break;
                    }
                }

                if (evict is not null)
                {
                    sSnapshots.Remove(evict);
                }
            }

            sSnapshots[key] = snapshot;
            return snapshot;
        }
    }

    private static FontFileSignature? ReadSignature(string path)
    {
        try
        {
            FileInfo info = new(path);
            if (!info.Exists)
            {
                return null;
            }

            return new FontFileSignature(info.Length, info.LastWriteTimeUtc.Ticks);
        }
        catch (Exception ex)
        {
            Logger.E(TAG, $"The font file '{path}' could not be read", ex);
            return null;
        }
    }

    private static FontFileMetadata GetFileMetadata(string path, FontFileSignature signature)
    {
        lock (sCacheLock)
        {
            if (sFiles.TryGetValue(path, out CachedFontFile? cached) && cached.Signature == signature)
            {
                return cached.Metadata;
            }
        }

        FontFileMetadata metadata = ParseFontFile(path);
        lock (sCacheLock)
        {
            if (sFiles.TryGetValue(path, out CachedFontFile? existing) && existing.Signature == signature)
            {
                return existing.Metadata;
            }

            // Eviction is arbitrary rather than recency-based; a dropped file is simply parsed again when next needed.
            if (sFiles.Count >= FileMetadataCacheLimit)
            {
                string? evict = null;
                foreach (string candidate in sFiles.Keys)
                {
                    if (!string.Equals(candidate, path, StringComparison.OrdinalIgnoreCase))
                    {
                        evict = candidate;
                        break;
                    }
                }

                if (evict is not null)
                {
                    sFiles.Remove(evict);
                }
            }

            sFiles[path] = new CachedFontFile(signature, metadata);
            return metadata;
        }
    }

    private static FontFileMetadata ParseFontFile(string path)
    {
        List<RawFontFace>? rawFaces = ReadRawFaces(path);
        if (rawFaces is null || rawFaces.Count == 0)
        {
            return FontFileMetadata.Empty;
        }

        List<FontFaceMetadata> faces = [];
        foreach (RawFontFace raw in rawFaces)
        {
            string[] familyNames = [.. raw.Names.Values.Distinct(StringComparer.OrdinalIgnoreCase)];
            if (familyNames.Length == 0)
            {
                continue;
            }

            faces.Add(new FontFaceMetadata(familyNames, ChooseDisplayName(raw.Names, familyNames), raw.Weight, raw.Style));
        }

        return faces.Count == 0 ? FontFileMetadata.Empty : new FontFileMetadata([.. faces]);
    }

    /// <summary>
    /// The Win2D/WinRT side of reading a font file: everything that can fail because the file is not a font or cannot be
    /// opened lives here, and the caller maps the plain copies it returns.
    /// </summary>
    private static List<RawFontFace>? ReadRawFaces(string path)
    {
        try
        {
            List<RawFontFace> faces = [];
            using CanvasFontSet set = new(new Uri(path));
            foreach (CanvasFontFace face in set.Fonts)
            {
                int weight = face.Weight.Weight;
                if (weight <= 0)
                {
                    continue;
                }

                Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, string> pair in face.FamilyNames)
                {
                    if (!string.IsNullOrEmpty(pair.Key) && !string.IsNullOrEmpty(pair.Value))
                    {
                        names[pair.Key] = pair.Value;
                    }
                }

                faces.Add(new RawFontFace(names, weight, face.Style));
            }

            return faces;
        }
        catch (Exception ex)
        {
            Logger.E(TAG, $"The font file '{path}' could not be read for its families", ex);
            return null;
        }
    }

    private sealed record RawFontFace(Dictionary<string, string> Names, int Weight, FontStyle Style);

    private static string ChooseDisplayName(Dictionary<string, string> names, string[] familyNames)
    {
        CultureInfo culture = CultureInfo.CurrentUICulture;
        return FindDisplayName(names, culture.Name)
            ?? FindDisplayName(names, culture.TwoLetterISOLanguageName)
            ?? FindDisplayName(names, "en-us")
            ?? FindDisplayName(names, "en")
            ?? familyNames[0];
    }

    private static string? FindDisplayName(Dictionary<string, string> names, string language)
    {
        if (string.IsNullOrEmpty(language))
        {
            return null;
        }

        // DirectWrite language tags are commonly lower case, while CultureInfo names are canonicalized, so the dictionary
        // is case-insensitive.
        return names.TryGetValue(language, out string? name) && !string.IsNullOrEmpty(name) ? name : null;
    }

    private sealed record CachedFontFile(FontFileSignature Signature, FontFileMetadata Metadata);

    #endregion

    #region System font metadata

    private static readonly Lock sMetadataLock = new();
    private static IReadOnlyList<string>? sSystemFamilies;
    private static IReadOnlyDictionary<string, IReadOnlyList<int>>? sSystemWeights;

    internal static IReadOnlyList<string> GetSystemFamilies()
    {
        lock (sMetadataLock)
        {
            return sSystemFamilies ??= ReadFamilies();
        }
    }

    internal static IReadOnlyDictionary<string, IReadOnlyList<int>> GetSystemWeightsMap()
    {
        lock (sMetadataLock)
        {
            return sSystemWeights ??= ReadWeights();
        }
    }

    internal static IReadOnlyList<int> FindSystemWeights(string? family)
    {
        string target = string.IsNullOrEmpty(family) ? DefaultFontFamily : family;

        IReadOnlyDictionary<string, IReadOnlyList<int>> weights = GetSystemWeightsMap();
        if (weights.TryGetValue(target, out IReadOnlyList<int>? found) && found.Count > 0)
        {
            return found;
        }

        Logger.E(TAG, $"No weights were found for '{target}'");
        return StandardWeights;
    }

    private static IReadOnlyList<string> ReadFamilies()
    {
        try
        {
            string[] families = CanvasTextFormat.GetSystemFontFamilies();
            if (families.Length == 0)
            {
                return [];
            }

            return (List<string>)[.. families.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (Exception ex)
        {
            Logger.E(TAG, "Could not read the installed fonts", ex);
            return [];
        }
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<int>> ReadWeights()
    {
        Dictionary<string, IReadOnlyList<int>> weights = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            Dictionary<string, HashSet<int>> collected = new(StringComparer.OrdinalIgnoreCase);
            using var set = CanvasFontSet.GetSystemFontSet();
            foreach (CanvasFontFace face in set.Fonts)
            {
                int weight = face.Weight.Weight;
                if (weight <= 0)
                {
                    continue;
                }

                // A family answers to the name it has in each language it names itself in, and a picker hands back
                // whichever of them it showed.
                foreach (string name in face.FamilyNames.Values)
                {
                    if (string.IsNullOrEmpty(name))
                    {
                        continue;
                    }

                    if (!collected.TryGetValue(name, out HashSet<int>? familyWeights))
                    {
                        familyWeights = [];
                        collected[name] = familyWeights;
                    }

                    familyWeights.Add(weight);
                }
            }

            foreach (KeyValuePair<string, HashSet<int>> pair in collected)
            {
                weights[pair.Key] = (List<int>)[.. pair.Value.Order()];
            }
        }
        catch (Exception ex)
        {
            Logger.E(TAG, "Could not read the installed font weights", ex);
        }

        return weights;
    }

    #endregion
}
