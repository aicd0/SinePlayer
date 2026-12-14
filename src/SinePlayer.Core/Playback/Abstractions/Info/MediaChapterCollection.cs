// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Collections;

namespace SinePlayer.Core.Playback.Abstractions.Info;

public sealed partial class MediaChapterCollection : IReadOnlyList<MediaChapter>
{
    public static MediaChapterCollection Empty { get; } = new([]);

    private readonly MediaChapter[] _chapters;

    public MediaChapterCollection(IEnumerable<MediaChapter> chapters)
    {
        ArgumentNullException.ThrowIfNull(chapters);

        _chapters = [.. chapters.Where(chapter => chapter.Start >= TimeSpan.Zero).OrderBy(chapter => chapter.Start)];
    }

    public int Count => _chapters.Length;

    public MediaChapter this[int index] => _chapters[index];

    public MediaChapter? FindChapterAt(TimeSpan position)
    {
        int found = FindLastIndexAtOrBefore(position);
        if (found < 0)
        {
            return null;
        }

        MediaChapter chapter = _chapters[found];
        TimeSpan? end;
        if (chapter.End is { } explicitEnd && explicitEnd > chapter.Start)
        {
            end = explicitEnd;
        }
        else
        {
            end = found + 1 < _chapters.Length ? _chapters[found + 1].Start : null;
        }

        return end is { } effectiveEnd && position >= effectiveEnd ? null : chapter;
    }

    public MediaChapter? FindPreviousChapter(TimeSpan position, TimeSpan threshold)
    {
        int found = FindLastIndexAtOrBefore(position);
        if (found < 0)
        {
            return null;
        }

        MediaChapter current = _chapters[found];
        return found == 0 || position - current.Start > threshold ? current : _chapters[found - 1];
    }

    public MediaChapter? FindNextChapter(TimeSpan position)
    {
        int found = FindFirstIndexAfter(position);
        return found < 0 ? null : _chapters[found];
    }

    private int FindLastIndexAtOrBefore(TimeSpan position)
    {
        int low = 0;
        int high = _chapters.Length - 1;
        int found = -1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            if (_chapters[middle].Start <= position)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return found;
    }

    private int FindFirstIndexAfter(TimeSpan position)
    {
        int low = 0;
        int high = _chapters.Length - 1;
        int found = -1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            if (_chapters[middle].Start > position)
            {
                found = middle;
                high = middle - 1;
            }
            else
            {
                low = middle + 1;
            }
        }

        return found;
    }

    public IEnumerator<MediaChapter> GetEnumerator()
    {
        return ((IEnumerable<MediaChapter>)_chapters).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
