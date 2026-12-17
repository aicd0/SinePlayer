// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using SinePlayer.Core.Common.ErrorHandling;
using SinePlayer.Core.Helpers;
using SinePlayer.Core.Playback.Abstractions;
using SinePlayer.Core.Playback.Abstractions.Info;
using SinePlayer.Core.Playback.Abstractions.Registry;
using SinePlayer.Core.Playback.Abstractions.Source;
using SinePlayer.Core.Playback.Backends.FFmpeg;
using SinePlayer.Core.Tests.Playback;

namespace SinePlayer.Core.Tests.Helpers;

[TestFixture]
public class MediaDurationHelperTests
{
    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        FFmpegRuntime.EnsureInitialized();
    }

    [Test]
    public void ProbesDurationOfARealFile()
    {
        string path = RawAudioVideoFixtureFile.Create(frameCount: 30);
        try
        {
            OperationResult<TimeSpan> probed = MediaDurationHelper.TryProbe(
                new FFmpegSourceProviderFactory(),
                MediaLocator.Parse(path));

            Assert.That(probed.IsSuccessful, Is.True, probed.ErrorMessage);
            Assert.That(probed.Result.TotalSeconds, Is.EqualTo(1.0).Within(0.25));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void PrefersTheLongestAudioOrVideoStream()
    {
        MediaInfo info = CreateInfo(
            TimeSpan.FromSeconds(10),
            CreateVideo(TimeSpan.FromSeconds(20)),
            CreateAudio(TimeSpan.FromSeconds(15)),
            new SubtitleStreamInfo { Index = 2, CodecId = "subrip", Duration = TimeSpan.FromSeconds(30) });

        OperationResult<TimeSpan> probed = MediaDurationHelper.TryProbe(new StubSourceProviderFactory(info), MediaLocator.Parse("stub"));

        Assert.That(probed.IsSuccessful, Is.True, probed.ErrorMessage);
        Assert.That(probed.Result, Is.EqualTo(TimeSpan.FromSeconds(20)));
    }

    [Test]
    public void FallsBackToContainerDurationWithoutStreamDurations()
    {
        MediaInfo info = CreateInfo(
            TimeSpan.FromSeconds(12),
            CreateVideo(TimeSpan.Zero),
            CreateAudio(TimeSpan.Zero));

        OperationResult<TimeSpan> probed = MediaDurationHelper.TryProbe(new StubSourceProviderFactory(info), MediaLocator.Parse("stub"));

        Assert.That(probed.IsSuccessful, Is.True, probed.ErrorMessage);
        Assert.That(probed.Result, Is.EqualTo(TimeSpan.FromSeconds(12)));
    }

    [Test]
    public void ReportsAFileWithNoDuration()
    {
        MediaInfo info = CreateInfo(
            TimeSpan.Zero,
            CreateVideo(TimeSpan.Zero),
            CreateAudio(TimeSpan.Zero));

        OperationResult<TimeSpan> probed = MediaDurationHelper.TryProbe(new StubSourceProviderFactory(info), MediaLocator.Parse("stub"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(probed.IsSuccessful, Is.False);
            Assert.That(probed.ErrorMessage, Does.Contain("no duration"));
        }
    }

    [Test]
    public void ReportsAFileThatDoesNotOpen()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sineplayer-missing-{Guid.NewGuid():N}.mkv");

        OperationResult<TimeSpan> probed = MediaDurationHelper.TryProbe(new FFmpegSourceProviderFactory(), MediaLocator.Parse(path));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(probed.IsSuccessful, Is.False);
            Assert.That(probed.ErrorMessage, Is.Not.Empty);
        }
    }

    private static MediaInfo CreateInfo(TimeSpan duration, params MediaStreamInfo[] streams)
    {
        return new MediaInfo
        {
            ContainerId = "test",
            Duration = duration,
            Streams = streams,
        };
    }

    private static VideoStreamInfo CreateVideo(TimeSpan duration)
    {
        return new VideoStreamInfo
        {
            Index = 0,
            CodecId = "rawvideo",
            Width = 320,
            Height = 180,
            FrameRate = 30,
            PixelFormat = PixelFormat.Yuv420P,
            Duration = duration,
        };
    }

    private static AudioStreamInfo CreateAudio(TimeSpan duration)
    {
        return new AudioStreamInfo
        {
            Index = 1,
            CodecId = "pcm_s16le",
            SampleRate = 44100,
            ChannelCount = 2,
            ChannelLayout = ChannelLayout.Stereo,
            SampleFormat = AudioSampleFormat.Int16,
            Duration = duration,
        };
    }

    private sealed class StubSourceProviderFactory(MediaInfo info) : ISourceProviderFactory
    {
        public OperationResult TryOpen(MediaLocator locator, out IMediaSource? source)
        {
            source = new StubSource(info);
            return OperationResult.Success();
        }
    }

    private sealed class StubSource(MediaInfo info) : IMediaSource
    {
        public MediaInfo Info => info;

        public bool CanSeek => false;

        public bool TryChooseSeekStream(IReadOnlyList<int> streamIndexes, TimeSpan position, SeekMode mode, out int streamIndex)
        {
            streamIndex = -1;
            return false;
        }

        public OperationResult Seek(TimeSpan position, int streamIndex, SeekMode mode)
        {
            return OperationResult.Failure("Not supported.");
        }

        public OperationResult TryReadPacket(out MediaPacket? packet)
        {
            packet = null;
            return OperationResult.Failure("Not supported.");
        }

        public void Dispose() { }
    }
}
