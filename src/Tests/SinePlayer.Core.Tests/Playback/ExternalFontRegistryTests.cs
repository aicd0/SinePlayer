// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using SinePlayer.Core.Playback.Subtitle;

namespace SinePlayer.Core.Tests.Playback;

[TestFixture]
public class ExternalFontRegistryTests
{
    [Test]
    public void SharesRegistrationUntilTheLastLeaseIsDisposed()
    {
        if (!TryFindFont(out string sourcePath))
        {
            Assert.Ignore("This machine has no font to copy.");
            return;
        }

        string folder = CreateTemporaryFolder();
        string path = Path.Combine(folder, "shared.ttf");
        ExternalFontRegistry.Lease? first = null;
        ExternalFontRegistry.Lease? second = null;
        try
        {
            File.Copy(sourcePath, path);
            first = ExternalFontRegistry.Acquire((string[])[path]);
            second = ExternalFontRegistry.Acquire((string[])[path]);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(first.Count, Is.EqualTo(1));
                Assert.That(second.Count, Is.EqualTo(1));
                Assert.That(ExternalFontRegistry.GetRegistrationCount(path), Is.EqualTo(2), "both leases hold the same registration");
            }

            first.Dispose();
            first.Dispose();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(ExternalFontRegistry.GetRegistrationCount(path), Is.EqualTo(1), "the other lease keeps the font loaded");
            }

            second.Dispose();
            second.Dispose();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(ExternalFontRegistry.GetRegistrationCount(path), Is.Zero, "the last lease unloads the font");
            }
        }
        finally
        {
            first?.Dispose();
            second?.Dispose();
            DeleteTemporaryFolder(folder);
        }
    }

    [Test]
    public void CountsADuplicatePathOnlyOnceInOneLease()
    {
        if (!TryFindFont(out string sourcePath))
        {
            Assert.Ignore("This machine has no font to copy.");
            return;
        }

        string folder = CreateTemporaryFolder();
        string path = Path.Combine(folder, "duplicate.ttf");
        try
        {
            File.Copy(sourcePath, path);
            using (ExternalFontRegistry.Lease lease = ExternalFontRegistry.Acquire((string[])[path, path, path.ToUpperInvariant()]))
            {
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(lease.Count, Is.EqualTo(1));
                    Assert.That(ExternalFontRegistry.GetRegistrationCount(path), Is.EqualTo(1));
                }
            }

            Assert.That(ExternalFontRegistry.GetRegistrationCount(path), Is.Zero);
        }
        finally
        {
            DeleteTemporaryFolder(folder);
        }
    }

    [Test]
    public void SkipsAMissingFontAndKeepsTheReadableOne()
    {
        if (!TryFindFont(out string sourcePath))
        {
            Assert.Ignore("This machine has no font to copy.");
            return;
        }

        string folder = CreateTemporaryFolder();
        string present = Path.Combine(folder, "present.ttf");
        string missing = Path.Combine(folder, "missing.ttf");
        try
        {
            File.Copy(sourcePath, present);
            using (ExternalFontRegistry.Lease lease = ExternalFontRegistry.Acquire((string[])[present, missing]))
            {
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(lease.Count, Is.EqualTo(1));
                    Assert.That(ExternalFontRegistry.GetRegistrationCount(present), Is.EqualTo(1));
                    Assert.That(ExternalFontRegistry.GetRegistrationCount(missing), Is.Zero);
                }
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(ExternalFontRegistry.GetRegistrationCount(present), Is.Zero);
                Assert.That(ExternalFontRegistry.GetRegistrationCount(missing), Is.Zero);
            }
        }
        finally
        {
            DeleteTemporaryFolder(folder);
        }
    }

    private static bool TryFindFont(out string path)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
        string candidate = Path.Combine(folder, "arial.ttf");
        if (File.Exists(candidate))
        {
            path = candidate;
            return true;
        }

        path = string.Empty;
        return false;
    }

    private static string CreateTemporaryFolder()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sineplayer private fonts #{Guid.NewGuid():N}");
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
