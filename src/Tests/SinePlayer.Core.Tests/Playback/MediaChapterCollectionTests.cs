// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using SinePlayer.Core.Playback.Abstractions.Info;

namespace SinePlayer.Core.Tests.Playback;

[TestFixture]
public class MediaChapterCollectionTests
{
    [Test]
    public void EmptyCollectionHasNoChapter()
    {
        Assert.That(MediaChapterCollection.Empty.FindChapterAt(TimeSpan.Zero), Is.Null);
    }

    [Test]
    public void FindsChapterWithinExplicitRange()
    {
        MediaChapterCollection chapters = new(new MediaChapter[]
        {
            new() { Start = TimeSpan.Zero, End = TimeSpan.FromSeconds(10), Title = "One" },
            new() { Start = TimeSpan.FromSeconds(10), End = TimeSpan.FromSeconds(20), Title = "Two" },
            new() { Start = TimeSpan.FromSeconds(30), Title = "Three" },
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chapters.FindChapterAt(TimeSpan.FromSeconds(-1)), Is.Null, "nothing is current before the first chapter");
            Assert.That(chapters.FindChapterAt(TimeSpan.Zero)?.Title, Is.EqualTo("One"));
            Assert.That(chapters.FindChapterAt(TimeSpan.FromSeconds(9.999))?.Title, Is.EqualTo("One"));
            Assert.That(chapters.FindChapterAt(TimeSpan.FromSeconds(10))?.Title, Is.EqualTo("Two"));
            Assert.That(chapters.FindChapterAt(TimeSpan.FromSeconds(20)), Is.Null, "a gap after an explicit end belongs to no chapter");
            Assert.That(chapters.FindChapterAt(TimeSpan.FromSeconds(29.999)), Is.Null);
            Assert.That(chapters.FindChapterAt(TimeSpan.FromSeconds(30))?.Title, Is.EqualTo("Three"));
            Assert.That(chapters.FindChapterAt(TimeSpan.FromMinutes(5))?.Title, Is.EqualTo("Three"), "the last open chapter stays current");
        }
    }

    [Test]
    public void UsesNextStartWhenEndIsMissingOrInvalid()
    {
        MediaChapterCollection chapters = new(new MediaChapter[]
        {
            new() { Start = TimeSpan.Zero, End = TimeSpan.Zero, Title = "One" },
            new() { Start = TimeSpan.FromSeconds(10), Title = "Two" },
            new() { Start = TimeSpan.FromSeconds(20), Title = "Three" },
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chapters.FindChapterAt(TimeSpan.FromSeconds(5))?.Title, Is.EqualTo("One"));
            Assert.That(chapters.FindChapterAt(TimeSpan.FromSeconds(10))?.Title, Is.EqualTo("Two"));
            Assert.That(chapters.FindChapterAt(TimeSpan.FromSeconds(15))?.Title, Is.EqualTo("Two"));
            Assert.That(chapters.FindChapterAt(TimeSpan.FromSeconds(20))?.Title, Is.EqualTo("Three"));
        }
    }

    [Test]
    public void SortsAndDropsNegativeStarts()
    {
        MediaChapterCollection chapters = new(new MediaChapter[]
        {
            new() { Start = TimeSpan.FromSeconds(20), Title = "Later" },
            new() { Start = TimeSpan.FromSeconds(-1), Title = "Negative" },
            new() { Start = TimeSpan.FromSeconds(10), Title = "Earlier" },
        });

        Assert.That(chapters.Select(chapter => chapter.Title), Is.EqualTo(new[] { "Earlier", "Later" }));
        Assert.That(chapters.FindChapterAt(TimeSpan.FromSeconds(15))?.Title, Is.EqualTo("Earlier"));
    }
}
