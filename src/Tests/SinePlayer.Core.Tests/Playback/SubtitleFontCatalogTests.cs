// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using SinePlayer.Core.Playback.Abstractions.Render;
using SinePlayer.Core.Playback.Backends.Win2D;
using SinePlayer.Core.Playback.Subtitle;

using Windows.UI.Text;

namespace SinePlayer.Core.Tests.Playback;

[TestFixture]
public class SubtitleFontCatalogTests
{
    [Test]
    public void ReadsExternalFontMetadataAndSkipsMissingFiles()
    {
        if (!TryFindFont(out string sourcePath, out string family))
        {
            Assert.Ignore("This machine has no font to copy.");
            return;
        }

        string folder = CreateTemporaryFolder();
        try
        {
            string path = Path.Combine(folder, "font copy.ttf");
            File.Copy(sourcePath, path);
            string missing = Path.Combine(folder, "missing.ttf");

            SubtitleFontSnapshot snapshot = Snapshot(path, missing);
            bool hasFamily = snapshot.GetFamilies().Any(candidate => string.Equals(candidate, family, StringComparison.OrdinalIgnoreCase));
            IReadOnlyList<string> systemFamilies = SubtitleFontCatalog.EmptySnapshot.GetFamilies();
            bool hasSystemFamilies = systemFamilies.All(candidate => snapshot.GetFamilies().Contains(candidate, StringComparer.OrdinalIgnoreCase));
            IReadOnlyList<int> systemWeights = SubtitleFontCatalog.EmptySnapshot.GetWeights(family);
            bool hasSystemWeights = systemWeights.All(weight => snapshot.GetWeights(family).Contains(weight));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(snapshot.ExternalFontPaths, Is.EqualTo((string[])[path]), "only readable files are kept, in order");
                Assert.That(hasFamily, Is.True, "the external family is listed");
                Assert.That(hasSystemFamilies, Is.True, "the system families stay in the merged list");
                Assert.That(snapshot.GetWeights(family), Does.Contain(400));
                Assert.That(hasSystemWeights, Is.True, "the system weights stay in the merged weights");
                FontFaceSelection? face = snapshot.ResolveFace(family, 400, FontStyle.Normal);
                Assert.That(face, Is.Not.Null);
                Assert.That(face?.FilePath, Is.EqualTo(path).IgnoreCase);
            }
        }
        finally
        {
            DeleteTemporaryFolder(folder);
        }
    }

    [Test]
    public void ReusesSnapshotUntilAFileChanges()
    {
        if (!TryFindFont(out string sourcePath, out _))
        {
            Assert.Ignore("This machine has no font to copy.");
            return;
        }

        string folder = CreateTemporaryFolder();
        try
        {
            string path = Path.Combine(folder, "font copy.ttf");
            File.Copy(sourcePath, path);

            SubtitleFontSnapshot first = Snapshot(path);
            SubtitleFontSnapshot second = Snapshot(path);
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5));
            SubtitleFontSnapshot changed = Snapshot(path);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(second, Is.SameAs(first), "unchanged files reuse the snapshot");
                Assert.That(changed, Is.Not.SameAs(first), "a changed file signature produces a new snapshot");
            }
        }
        finally
        {
            DeleteTemporaryFolder(folder);
        }
    }

    [Test]
    public void FollowsThePathsLastSet()
    {
        if (!TryFindFont(out string sourcePath, out _))
        {
            Assert.Ignore("This machine has no font to copy.");
            return;
        }

        string folder = CreateTemporaryFolder();
        try
        {
            string first = Path.Combine(folder, "first.ttf");
            string second = Path.Combine(folder, "second.ttf");
            File.Copy(sourcePath, first);
            File.Copy(sourcePath, second);

            SubtitleFontCatalog.SetFontPaths((string[])[first]);
            SubtitleFontSnapshot firstSnapshot = SubtitleFontCatalog.GetSnapshot();
            SubtitleFontCatalog.SetFontPaths((string[])[second]);
            SubtitleFontSnapshot secondSnapshot = SubtitleFontCatalog.GetSnapshot();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(firstSnapshot.ExternalFontPaths, Is.EqualTo((string[])[first]), "the first list resolves to its font");
                Assert.That(secondSnapshot.ExternalFontPaths, Is.EqualTo((string[])[second]), "a new list replaces the active snapshot");
                Assert.That(secondSnapshot, Is.Not.SameAs(firstSnapshot));
            }
        }
        finally
        {
            DeleteTemporaryFolder(folder);
        }
    }

    [Test]
    public void KeepsReadableFilesThatCannotBeParsedAsFonts()
    {
        string folder = CreateTemporaryFolder();
        try
        {
            string path = Path.Combine(folder, "not a font.ttf");
            File.WriteAllBytes(path, [1, 2, 3, 4]);

            SubtitleFontSnapshot snapshot = Snapshot(path);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(snapshot.ExternalFontPaths, Is.EqualTo((string[])[path]), "libass can still be given the readable file");
                Assert.That(snapshot.ResolveFace("Arial", 400, FontStyle.Normal), Is.Null, "the unreadable metadata adds no external faces");
            }
        }
        finally
        {
            DeleteTemporaryFolder(folder);
        }
    }

    [Test]
    public void SelectsTheFaceMatchingStyleAndWeight()
    {
        string fontFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
        string regularSource = Path.Combine(fontFolder, "arial.ttf");
        string boldSource = Path.Combine(fontFolder, "arialbd.ttf");
        string italicSource = Path.Combine(fontFolder, "ariali.ttf");
        if (!File.Exists(regularSource) || !File.Exists(boldSource) || !File.Exists(italicSource))
        {
            Assert.Ignore("This machine has no Arial regular/bold/italic set to copy.");
            return;
        }

        string folder = CreateTemporaryFolder();
        try
        {
            string regular = Path.Combine(folder, "regular.ttf");
            string bold = Path.Combine(folder, "bold.ttf");
            string italic = Path.Combine(folder, "italic.ttf");
            File.Copy(regularSource, regular);
            File.Copy(boldSource, bold);
            File.Copy(italicSource, italic);

            SubtitleFontSnapshot snapshot = Snapshot(regular, bold, italic);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(snapshot.ResolveFace("Arial", 400, FontStyle.Normal)?.FilePath, Is.EqualTo(regular).IgnoreCase, "regular weight");
                Assert.That(snapshot.ResolveFace("Arial", 700, FontStyle.Normal)?.FilePath, Is.EqualTo(bold).IgnoreCase, "bold weight");
                Assert.That(snapshot.ResolveFace("Arial", 400, FontStyle.Italic)?.FilePath, Is.EqualTo(italic).IgnoreCase, "exact style wins");
                Assert.That(snapshot.ResolveFace("Arial", 500, FontStyle.Normal)?.FilePath, Is.EqualTo(regular).IgnoreCase, "nearest weight wins");
            }
        }
        finally
        {
            DeleteTemporaryFolder(folder);
        }
    }

    [Test]
    public void KeepsFontPathPriorityWhenFacesTie()
    {
        if (!TryFindFont(out string sourcePath, out string family))
        {
            Assert.Ignore("This machine has no font to copy.");
            return;
        }

        string folder = CreateTemporaryFolder();
        try
        {
            string first = Path.Combine(folder, "first.ttf");
            string second = Path.Combine(folder, "second.ttf");
            File.Copy(sourcePath, first);
            File.Copy(sourcePath, second);

            SubtitleFontSnapshot snapshot = Snapshot(first, second);
            SubtitleFontSnapshot duplicate = Snapshot(first, first);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(snapshot.ResolveFace(family, 400, FontStyle.Normal)?.FilePath, Is.EqualTo(first).IgnoreCase, "the earlier path wins a tie");
                Assert.That(duplicate.ExternalFontPaths, Has.Count.EqualTo(1), "a repeated input path is listed once");
            }
        }
        finally
        {
            DeleteTemporaryFolder(folder);
        }
    }

    [Test]
    public void BuildsAnEscapedFileUriAndIgnoresDefaultAndUnknownFamilies()
    {
        if (!TryFindFont(out string sourcePath, out string family))
        {
            Assert.Ignore("This machine has no font to copy.");
            return;
        }

        string folder = CreateTemporaryFolder();
        try
        {
            string path = Path.Combine(folder, "font copy.ttf");
            File.Copy(sourcePath, path);

            SubtitleFontSnapshot snapshot = Snapshot(path);
            string? resolved = Win2DSubtitleLayer.ResolveExternalFontFamily(snapshot, new SubtitlePresentation { FontFamily = family }, 400);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(resolved, Is.Not.Null);
                Assert.That(resolved, Does.StartWith("file:///"));
                Assert.That(resolved, Does.Contain("%23"), "a '#' in the path is escaped before the family separator");
                Assert.That(resolved, Does.Contain("%20"), "a space in the path is escaped");
                Assert.That(resolved, Does.EndWith($"#{family}"));
                Assert.That(Win2DSubtitleLayer.ResolveExternalFontFamily(snapshot, SubtitlePresentation.Identity, 400), Is.Null, "empty default does not take an external font");
                Assert.That(Win2DSubtitleLayer.ResolveExternalFontFamily(snapshot, new SubtitlePresentation { FontFamily = "No Such Font" }, 400), Is.Null, "unknown family stays plain");
            }
        }
        finally
        {
            DeleteTemporaryFolder(folder);
        }
    }

    [Test]
    public void KeepsNonAsciiFontPathUnescapedForWin2D()
    {
        if (!TryFindFont(out string sourcePath, out string family))
        {
            Assert.Ignore("This machine has no font to copy.");
            return;
        }

        string folder = CreateTemporaryFolder();
        try
        {
            string path = Path.Combine(folder, "中文字体.ttf");
            File.Copy(sourcePath, path);

            SubtitleFontSnapshot snapshot = Snapshot(path);
            string? resolved = Win2DSubtitleLayer.ResolveExternalFontFamily(snapshot, new SubtitlePresentation { FontFamily = family }, 400);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(resolved, Is.Not.Null);
                Assert.That(resolved, Does.Contain("中文字体.ttf"), "Win2D cannot read percent-encoded non-ASCII path bytes");
                Assert.That(resolved, Does.Contain("%23"), "ASCII escapes such as '#' stay escaped");
            }
        }
        finally
        {
            DeleteTemporaryFolder(folder);
        }
    }

    [TearDown]
    public void ResetCatalog()
    {
        SubtitleFontCatalog.SetFontPaths([]);
    }

    private static SubtitleFontSnapshot Snapshot(params string[] fontPaths)
    {
        SubtitleFontCatalog.SetFontPaths(fontPaths);
        return SubtitleFontCatalog.GetSnapshot();
    }

    private static bool TryFindFont(out string path, out string family)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
        (string Name, string Family)[] candidates =
        [
            ("arial.ttf", "Arial"),
            ("segoeui.ttf", "Segoe UI"),
            ("tahoma.ttf", "Tahoma"),
        ];
        foreach ((string name, string candidateFamily) in candidates)
        {
            string candidatePath = Path.Combine(folder, name);
            if (File.Exists(candidatePath))
            {
                path = candidatePath;
                family = candidateFamily;
                return true;
            }
        }

        path = string.Empty;
        family = string.Empty;
        return false;
    }

    private static string CreateTemporaryFolder()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sineplayer fonts #{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteTemporaryFolder(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
