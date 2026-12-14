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
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MediaChapterCollection.Empty.FindChapterAt(TimeSpan.Zero), Is.Null);
            Assert.That(MediaChapterCollection.Empty.FindPreviousChapter(TimeSpan.Zero, TimeSpan.FromSeconds(3)), Is.Null);
            Assert.That(MediaChapterCollection.Empty.FindNextChapter(TimeSpan.Zero), Is.Null);
        }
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

    [Test]
    public void PreviousChapterUsesCurrentStartAfterThreshold()
    {
        MediaChapterCollection chapters = CreateNavigationChapters();
        var threshold = TimeSpan.FromSeconds(3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chapters.FindPreviousChapter(TimeSpan.FromSeconds(-1), threshold), Is.Null, "there is no chapter before the first");
            Assert.That(chapters.FindPreviousChapter(TimeSpan.Zero, threshold)?.Title, Is.EqualTo("One"), "the first chapter goes to its own start");
            Assert.That(chapters.FindPreviousChapter(TimeSpan.FromSeconds(5), threshold)?.Title, Is.EqualTo("One"), "a first chapter always goes to its own start");
            Assert.That(chapters.FindPreviousChapter(TimeSpan.FromSeconds(12.999), threshold)?.Title, Is.EqualTo("One"), "under three seconds goes to the previous chapter");
            Assert.That(chapters.FindPreviousChapter(TimeSpan.FromSeconds(13), threshold)?.Title, Is.EqualTo("One"), "exactly three seconds still goes to the previous chapter");
            Assert.That(chapters.FindPreviousChapter(TimeSpan.FromSeconds(13.001), threshold)?.Title, Is.EqualTo("Two"), "over three seconds goes to the current chapter start");
        }
    }

    [Test]
    public void NavigationIgnoresGapsAfterExplicitEnds()
    {
        MediaChapterCollection chapters = new(new MediaChapter[]
        {
            new() { Start = TimeSpan.Zero, End = TimeSpan.FromSeconds(5), Title = "One" },
            new() { Start = TimeSpan.FromSeconds(10), End = TimeSpan.FromSeconds(15), Title = "Two" },
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chapters.FindPreviousChapter(TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(3))?.Title, Is.EqualTo("One"));
            Assert.That(chapters.FindNextChapter(TimeSpan.FromSeconds(7))?.Title, Is.EqualTo("Two"));
            Assert.That(chapters.FindPreviousChapter(TimeSpan.FromSeconds(18), TimeSpan.FromSeconds(3))?.Title, Is.EqualTo("Two"));
        }
    }

    [Test]
    public void NextChapterUsesStrictlyLaterStart()
    {
        MediaChapterCollection chapters = CreateNavigationChapters();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chapters.FindNextChapter(TimeSpan.FromSeconds(-1))?.Title, Is.EqualTo("One"));
            Assert.That(chapters.FindNextChapter(TimeSpan.Zero)?.Title, Is.EqualTo("Two"), "the current chapter is not the next one");
            Assert.That(chapters.FindNextChapter(TimeSpan.FromSeconds(5))?.Title, Is.EqualTo("Two"));
            Assert.That(chapters.FindNextChapter(TimeSpan.FromSeconds(10))?.Title, Is.EqualTo("Three"));
            Assert.That(chapters.FindNextChapter(TimeSpan.FromSeconds(19.999))?.Title, Is.EqualTo("Three"));
            Assert.That(chapters.FindNextChapter(TimeSpan.FromSeconds(20)), Is.Null);
            Assert.That(chapters.FindNextChapter(TimeSpan.FromMinutes(5)), Is.Null);
        }
    }

    private static MediaChapterCollection CreateNavigationChapters()
    {
        return new(new MediaChapter[]
        {
            new() { Start = TimeSpan.Zero, Title = "One" },
            new() { Start = TimeSpan.FromSeconds(10), Title = "Two" },
            new() { Start = TimeSpan.FromSeconds(20), Title = "Three" },
        });
    }
}
