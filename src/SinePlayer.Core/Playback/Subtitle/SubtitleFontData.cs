// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Collections.ObjectModel;

using Windows.UI.Text;

namespace SinePlayer.Core.Playback.Subtitle;

internal readonly record struct FontFileSignature(long Length, long LastWriteTimeUtcTicks);

internal readonly record struct FontFileKey(string Path, FontFileSignature Signature);

internal readonly record struct FontFileEntry(FontFileKey Key, FontFileMetadata Metadata);

internal readonly record struct FontFaceSelection(string FilePath, string FamilyName, int Weight, FontStyle Style);

internal sealed class FontFaceMetadata(string[] familyNames, string displayName, int weight, FontStyle style)
{
    private readonly ReadOnlyCollection<string> _familyNames = Array.AsReadOnly(familyNames);

    internal IReadOnlyList<string> FamilyNames => _familyNames;

    internal string DisplayName { get; } = displayName;

    internal int Weight { get; } = weight;

    internal FontStyle Style { get; } = style;
}

internal sealed class FontFileMetadata(FontFaceMetadata[] faces)
{
    private readonly ReadOnlyCollection<FontFaceMetadata> _faces = Array.AsReadOnly(faces);

    internal static FontFileMetadata Empty { get; } = new([]);

    internal IReadOnlyList<FontFaceMetadata> Faces => _faces;
}

internal sealed class SubtitleFontSnapshotKey : IEquatable<SubtitleFontSnapshotKey>
{
    private readonly FontFileKey[] _files;
    private readonly int _hashCode;

    internal SubtitleFontSnapshotKey(FontFileKey[] files)
    {
        _files = [.. files];

        HashCode hash = new();
        foreach (FontFileKey file in _files)
        {
            hash.Add(file.Path, StringComparer.OrdinalIgnoreCase);
            hash.Add(file.Signature);
        }

        _hashCode = hash.ToHashCode();
    }

    public bool Equals(SubtitleFontSnapshotKey? other)
    {
        if (other is null || _files.Length != other._files.Length)
        {
            return false;
        }

        for (int i = 0; i < _files.Length; i++)
        {
            if (!string.Equals(_files[i].Path, other._files[i].Path, StringComparison.OrdinalIgnoreCase) ||
                _files[i].Signature != other._files[i].Signature)
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as SubtitleFontSnapshotKey);
    }

    public override int GetHashCode()
    {
        return _hashCode;
    }
}
