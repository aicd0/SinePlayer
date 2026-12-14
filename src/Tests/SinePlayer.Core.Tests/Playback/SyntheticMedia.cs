// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Diagnostics;
using System.Runtime.InteropServices;

using SinePlayer.Core.Common.ErrorHandling;
using SinePlayer.Core.Playback.Abstractions;
using SinePlayer.Core.Playback.Abstractions.Decode;
using SinePlayer.Core.Playback.Abstractions.Info;
using SinePlayer.Core.Playback.Abstractions.Registry;
using SinePlayer.Core.Playback.Abstractions.Source;

namespace SinePlayer.Core.Tests.Playback;

/// <summary>
/// Media the pipeline is driven with by hand: a source that serves packets from a script, and decoders that turn one
/// packet into one frame or one block of samples.
/// <para>
/// It exists for the shapes a real file cannot be cut into. Every finite file this project can mux reports the end
/// when it is read out, and the reader reaches that end long before playback needs it — so a stream that stops
/// arriving while the rest of the file flows cannot be told from one that has ended by anything but the reader's own
/// account of what it has read (§8). A live source is the shape where that account is all there is: it never
/// reports an end of file at all.
/// </para>
/// </summary>
internal sealed class SyntheticMediaScript
{
    /// <summary>How much media the file holds, in both streams.</summary>
    internal TimeSpan Duration { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Video packets are withheld from here on, as a source that has stopped carrying the stream is.</summary>
    internal TimeSpan VideoStopsAt { get; init; } = TimeSpan.MaxValue;

    /// <summary>
    /// Where the picture starts, which for a real file is where the first packet of it is: nothing before this instant
    /// is read from it, so a test that wants a moment with nothing to show can have one.
    /// </summary>
    internal TimeSpan VideoStartsAt { get; init; } = TimeSpan.Zero;

    /// <summary>The second picture stream's packets are withheld from here on, when the script has one.</summary>
    internal TimeSpan SecondVideoStopsAt { get; init; } = TimeSpan.MaxValue;

    /// <summary>Audio packets are withheld from here on.</summary>
    internal TimeSpan AudioStopsAt { get; init; } = TimeSpan.MaxValue;

    /// <summary>
    /// Whether reading past the last packet reports the end of the file. A live source does not: it waits for what
    /// comes next, which is the state in which no end of file can answer for a stream that has gone quiet.
    /// </summary>
    internal bool ReportsTheEndOfTheFile { get; init; } = true;

    /// <summary>
    /// How long the picture's stream declares itself to be, when it is shorter than the file it is in. Unset means
    /// the file's own length, which is the ordinary case of two streams of the same size.
    /// </summary>
    internal TimeSpan? VideoDuration { get; init; }

    /// <summary>
    /// How long the second picture stream declares itself to be, when the script has one and it is a different length from
    /// the first: two picture streams of one file are not always the same size. Unset means the first one's.
    /// </summary>
    internal TimeSpan? SecondVideoDuration { get; init; }

    /// <summary>How long the sound's stream declares itself to be. Unset means the file's own length.</summary>
    internal TimeSpan? AudioDuration { get; init; }

    /// <summary>
    /// Whether a seek lands on a keyframe rather than on the first packet at or after the request. With it, a backward
    /// landing is the keyframe at or before the request and a forward one the keyframe at or after it, which is what a
    /// demuxer does — and it lands by the picture's keyframes, since they are the only ones a container has. So a
    /// picture that ends before the request leaves the landing at its last keyframe, however far behind that is.
    /// </summary>
    internal bool LandsOnKeyframes { get; init; }

    /// <summary>
    /// Whether a seek is refused rather than carried out, which is what a live source does when it finds out only by
    /// trying: it can be asked to move, it just will not.
    /// </summary>
    internal bool RefusesToSeek { get; init; }

    /// <summary>
    /// How long a read takes, which is what a source that is not the local disk in front of the reader is: a test about
    /// what has been read by the time something else happens needs reads that take a measurable while.
    /// </summary>
    internal int ReadDelayMilliseconds { get; init; }

    internal int FrameRate { get; init; } = 30;

    /// <summary>
    /// How many video packets a keyframe covers: one means every packet is one, which is what every script that does not
    /// ask for a group of pictures gets. A real codec only decodes a packet from the keyframe its group starts at, which is
    /// what a seek that lands mid-group has to cope with.
    /// </summary>
    internal int KeyFrameInterval { get; init; } = 1;

    /// <summary>
    /// The packet of the second picture stream its group starts at, when the script has one: unset means the file has a
    /// single picture stream, which is every script that does not ask for two. Its keyframes are the shared grid shifted
    /// by this many packets, so two chains reading the file have their own keyframes at different moments — which is what
    /// makes the landing a seek has to agree on a choice rather than a fact.
    /// </summary>
    internal int SecondVideoKeyFrameOffset { get; init; } = -1;

    internal int SampleRate { get; init; } = 44100;

    /// <summary>How many channels the sound's stream declares, which is what a device with fewer speaks to.</summary>
    internal int AudioChannelCount { get; init; } = 2;

    internal ChannelLayout AudioChannelLayout { get; init; } = ChannelLayout.Stereo;

    internal int SamplesPerAudioPacket { get; init; } = 1024;

    /// <summary>
    /// Subtitle events, as a real container carries them: one packet per event, timed by the event itself. Empty means
    /// the file has no subtitle track at all, which is every script that does not ask for one.
    /// </summary>
    internal IReadOnlyList<ScriptedSubtitle> Subtitles { get; init; } = [];

    /// <summary>What the file carries besides its streams, which for a real one is the fonts its script names.</summary>
    internal IReadOnlyList<MediaAttachment> Attachments { get; init; } = [];
}

/// <summary>One subtitle event of a scripted file.</summary>
internal readonly record struct ScriptedSubtitle(TimeSpan Start, TimeSpan End)
{
    internal TimeSpan Length => End - Start;
}

internal sealed class SyntheticSourceProviderFactory : ISourceProviderFactory
{
    private readonly SyntheticMediaScript _script;
    private SyntheticMediaSource? _opened;

    internal SyntheticSourceProviderFactory(SyntheticMediaScript script)
    {
        _script = script;
    }

    public OperationResult TryOpen(MediaLocator locator, out IMediaSource? source)
    {
        _opened = new SyntheticMediaSource(_script);
        source = _opened;
        return OperationResult.Success();
    }

    /// <summary>The source this factory handed out, for a test that wants to see what the pipeline asked of it.</summary>
    internal SyntheticMediaSource? Source => _opened;

    /// <summary>
    /// Lets a source that is waiting for a live stream stop waiting. The reader's wait inside the file is the one
    /// wait the pipeline does not own — it ends when the file does — so a test that stops a live source before the
    /// pipeline must say so itself, or the teardown waits for a packet that is never coming.
    /// </summary>
    internal void Release()
    {
        _opened?.Release();
    }
}

/// <summary>
/// Sources for a test that gives the pipeline more than one file: each locator is scripted by the test, so a file added
/// later brings tracks of its own — which is what an external subtitle file is.
/// </summary>
internal sealed class SyntheticMultiSourceProviderFactory : ISourceProviderFactory
{
    private readonly Dictionary<string, SyntheticMediaScript> _scripts = new(StringComparer.Ordinal);
    private readonly List<SyntheticMediaSource> _opened = [];

    internal void Add(string path, SyntheticMediaScript script)
    {
        _scripts[path] = script;
    }

    public OperationResult TryOpen(MediaLocator locator, out IMediaSource? source)
    {
        if (!_scripts.TryGetValue(locator.Value, out SyntheticMediaScript? script))
        {
            source = null;
            return OperationResult.Failure($"No script was written for '{locator}'.");
        }

        SyntheticMediaSource opened = new(script);
        _opened.Add(opened);
        source = opened;
        return OperationResult.Success();
    }

    /// <summary>The sources handed out, in the order they were opened.</summary>
    internal IReadOnlyList<SyntheticMediaSource> Opened => _opened;

    internal void Release()
    {
        foreach (SyntheticMediaSource opened in _opened)
        {
            opened.Release();
        }
    }
}

internal sealed class SyntheticMediaSource : IMediaSource
{
    private readonly SyntheticMediaScript _script;
    private readonly ManualResetEventSlim _closed = new(false);
    private readonly List<ScriptedPacket> _timeline = [];

    /// <summary>The subtitle stream's index, when the script has one. The picture and the sound keep 0 and 1.</summary>
    internal const int SubtitleStreamIndex = 2;

    /// <summary>The second picture stream's index, when the script has one.</summary>
    internal const int SecondVideoStreamIndex = 3;

    private int _next;
    private int _reads;
    private readonly Stopwatch _since = Stopwatch.StartNew();

    private static readonly TimeSpan LivePollMilliseconds = TimeSpan.FromMilliseconds(5);

    internal SyntheticMediaSource(SyntheticMediaScript script)
    {
        _script = script;

        VideoStreamInfo video = new()
        {
            Index = 0,
            CodecId = "synthetic-video",
            Width = 320,
            Height = 180,
            FrameRate = script.FrameRate,
            PixelFormat = PixelFormat.Yuv420P,
            Duration = script.VideoDuration ?? script.Duration,
        };

        AudioStreamInfo audio = new()
        {
            Index = 1,
            CodecId = "synthetic-audio",
            SampleRate = script.SampleRate,
            ChannelCount = script.AudioChannelCount,
            ChannelLayout = script.AudioChannelLayout,
            SampleFormat = AudioSampleFormat.Int16,
            Duration = script.AudioDuration ?? script.Duration,
        };

        Info = new MediaInfo
        {
            ContainerId = "synthetic",
            Duration = script.Duration,
            Streams = BuildStreams(script, video, audio),
            Attachments = script.Attachments,
        };

        int frameCount = (int)(script.Duration.TotalSeconds * script.FrameRate);
        int firstFrame = (int)Math.Ceiling(script.VideoStartsAt.TotalSeconds * script.FrameRate);
        for (int index = firstFrame; index < frameCount; index++)
        {
            bool keyFrame = index % Math.Max(script.KeyFrameInterval, 1) == 0;
            _timeline.Add(new ScriptedPacket(true, false, keyFrame, TimeSpan.FromSeconds((double)index / script.FrameRate), TimeSpan.FromSeconds(1.0 / script.FrameRate)));
        }

        if (script.SecondVideoKeyFrameOffset >= 0)
        {
            int interval = Math.Max(script.KeyFrameInterval, 1);
            for (int index = 0; index < frameCount; index++)
            {
                int sinceKeyFrame = index - script.SecondVideoKeyFrameOffset;
                bool keyFrame = sinceKeyFrame >= 0 && sinceKeyFrame % interval == 0;
                _timeline.Add(new ScriptedPacket(true, false, keyFrame, TimeSpan.FromSeconds((double)index / script.FrameRate), TimeSpan.FromSeconds(1.0 / script.FrameRate))
                {
                    Stream = SecondVideoStreamIndex,
                });
            }
        }

        int packetCount = (int)(script.Duration.TotalSeconds * script.SampleRate / script.SamplesPerAudioPacket);
        for (int index = 0; index < packetCount; index++)
        {
            var start = TimeSpan.FromSeconds((double)(index * script.SamplesPerAudioPacket) / script.SampleRate);
            var length = TimeSpan.FromSeconds((double)script.SamplesPerAudioPacket / script.SampleRate);
            _timeline.Add(new ScriptedPacket(false, false, true, start, length));
        }

        foreach (ScriptedSubtitle subtitle in script.Subtitles)
        {
            _timeline.Add(new ScriptedPacket(false, true, true, subtitle.Start, subtitle.Length));
        }

        // Interleaved the way a real file is, so the reader meets the two streams together. Packets of the same instant
        // are ordered by stream, which is how a container writes them and what decides whether a seek that starts at one
        // stream's block still delivers the other's.
        _timeline.Sort((left, right) =>
        {
            int byTime = left.Timestamp.CompareTo(right.Timestamp);
            return byTime != 0 ? byTime : StreamOf(left).CompareTo(StreamOf(right));
        });
    }

    private static MediaStreamInfo[] BuildStreams(SyntheticMediaScript script, VideoStreamInfo video, AudioStreamInfo audio)
    {
        List<MediaStreamInfo> streams = [video, audio];
        if (script.SecondVideoKeyFrameOffset >= 0)
        {
            streams.Add(new VideoStreamInfo
            {
                Index = SecondVideoStreamIndex,
                CodecId = video.CodecId,
                Width = video.Width,
                Height = video.Height,
                FrameRate = video.FrameRate,
                PixelFormat = video.PixelFormat,
                Duration = script.SecondVideoDuration ?? video.Duration,
            });
        }

        if (script.Subtitles.Count > 0)
        {
            streams.Add(new SubtitleStreamInfo { Index = SubtitleStreamIndex, CodecId = "synthetic-subtitle", Duration = script.Duration });
        }

        return [.. streams];
    }

    public MediaInfo Info { get; }

    /// <summary>
    /// Readable again from the beginning, because a track chosen after the file is open restarts the read: the reader
    /// re-reads a position whenever the epoch moves, and a source that could not be re-read would lose everything the
    /// read-ahead had already taken (§2.5). The timeline is fixed, so a position is realised by starting over rather
    /// than by skipping — no test here seeks anywhere but the beginning.
    /// </summary>
    public bool CanSeek => true;

    public OperationResult Seek(TimeSpan position, int streamIndex, SeekMode mode)
    {
        SeekCount++;
        LastSeekPosition = position;
        LastSeekStreamIndex = streamIndex;
        LastSeekMode = mode;

        if (_script.RefusesToSeek)
        {
            return OperationResult.Failure("This source refuses to be moved.");
        }

        // The timeline is fixed and ordered, so a position is realised by starting at a packet rather than by
        // decoding and skipping.
        int next;
        if (!_script.LandsOnKeyframes)
        {
            next = FirstPacketAtOrAfter(position);
        }
        else if (mode == SeekMode.NextKeyframe)
        {
            next = LandOnTheKeyframeAfter(position, streamIndex);
        }
        else
        {
            next = LandOnTheKeyframeBefore(position, streamIndex);
        }

        _next = next < 0 ? _timeline.Count : next;
        return OperationResult.Success();
    }

    /// <summary>How many times the pipeline has asked this source to move, whatever the answer was.</summary>
    internal int SeekCount { get; private set; }

    /// <summary>Where the pipeline last asked the cursor to go, and what it asked the landing to be measured by.</summary>
    internal TimeSpan? LastSeekPosition { get; private set; }

    /// <summary>The stream index the last seek was asked to land by, or -1 when the pipeline left it to this source.</summary>
    internal int LastSeekStreamIndex { get; private set; } = -1;

    /// <summary>The direction the last seek asked for, which decides which way the landing was looked for.</summary>
    internal SeekMode LastSeekMode { get; private set; } = SeekMode.Precise;

    private int FirstPacketAtOrAfter(TimeSpan position)
    {
        return _timeline.FindIndex(packet => packet.Timestamp >= position);
    }

    /// <summary>Which stream a scripted packet belongs to: the one it names, or the one its kind always has.</summary>
    private static int StreamOf(ScriptedPacket packet)
    {
        return packet.Stream >= 0 ? packet.Stream : packet.Video ? 0 : packet.Subtitle ? SubtitleStreamIndex : 1;
    }

    /// <summary>Where a stream stops carrying media, which two picture streams need not agree on.</summary>
    private TimeSpan StopsAtOf(int streamIndex)
    {
        return streamIndex == SecondVideoStreamIndex ? _script.SecondVideoStopsAt : _script.VideoStopsAt;
    }

    /// <summary>
    /// The last keyframe at or before the position of the stream the landing was asked to be measured by, which is what
    /// a demuxer falls back to. A position past the end of that stream lands on its last keyframe, however far behind that
    /// is: which stream it is decides everything the landing can be wrong by. Without a stream the picture is used, because
    /// a container's keyframes are the picture's. A stream whose packets are not keyframes — the sound — has no keyframe to
    /// land on, so its last packet is the landing.
    /// </summary>
    private int LandOnTheKeyframeBefore(TimeSpan position, int streamIndex)
    {
        int wanted = streamIndex >= 0 ? streamIndex : 0;

        int landing = -1;
        for (int index = 0; index < _timeline.Count; index++)
        {
            ScriptedPacket packet = _timeline[index];
            if (packet.Timestamp > position)
            {
                break;
            }

            // A packet this source withholds is not part of the file it declares: the landing cannot be on one.
            if (packet.Video && packet.Timestamp >= StopsAtOf(StreamOf(packet)))
            {
                continue;
            }

            // A subtitle event is not a keyframe and cannot be what a landing is measured by.
            if (packet.Subtitle)
            {
                continue;
            }

            if (StreamOf(packet) == wanted)
            {
                // A keyframe is what a landing aims for; anything else is taken only when the stream has none, so the
                // sound still lands somewhere.
                if (landing < 0 || packet.IsKeyFrame)
                {
                    landing = index;
                }
            }
        }

        return landing >= 0 ? landing : FirstPacketAtOrAfter(position);
    }

    /// <summary>
    /// The first keyframe at or after the position of the stream the landing was asked to be measured by, which is what a
    /// demuxer gives when it is asked to look forward: a seek that overshoots the target by up to one group of pictures,
    /// and one that can always start a decoder because its landing is a keyframe. A stream whose packets are not keyframes
    /// — the sound — has no keyframe to land on, so its first packet at or after the position is the landing.
    /// </summary>
    private int LandOnTheKeyframeAfter(TimeSpan position, int streamIndex)
    {
        int wanted = streamIndex >= 0 ? streamIndex : 0;

        int landing = -1;
        for (int index = 0; index < _timeline.Count; index++)
        {
            ScriptedPacket packet = _timeline[index];
            if (packet.Timestamp < position)
            {
                continue;
            }

            if (packet.Video && packet.Timestamp >= StopsAtOf(StreamOf(packet)))
            {
                continue;
            }

            if (packet.Subtitle)
            {
                continue;
            }

            if (StreamOf(packet) == wanted)
            {
                if (packet.IsKeyFrame)
                {
                    landing = index;
                    break;
                }

                // Kept only in case the stream turns out to have no keyframe left at all, so that it still lands
                // somewhere rather than nowhere.
                if (landing < 0)
                {
                    landing = index;
                }
            }
        }

        return landing >= 0 ? landing : FirstPacketAtOrAfter(position);
    }

    /// <summary>
    /// Which stream a seek should be measured by, read off the fixed timeline: the earliest landing among the candidates,
    /// and among those that land together the one after which every candidate's next packet is still a keyframe — the
    /// packets the container wrote before the landing block are the ones a seek never delivers.
    /// </summary>
    public bool TryChooseSeekStream(IReadOnlyList<int> streamIndexes, TimeSpan position, SeekMode mode, out int streamIndex)
    {
        streamIndex = -1;
        List<int> candidates = [];
        List<int> landings = [];
        List<TimeSpan> instants = [];
        TimeSpan earliest = TimeSpan.MaxValue;
        foreach (int candidate in streamIndexes)
        {
            int landing = LandingIndex(candidate, position, mode);
            if (landing < 0)
            {
                continue;
            }

            TimeSpan instant = _timeline[landing].Timestamp;
            candidates.Add(candidate);
            landings.Add(landing);
            instants.Add(instant);
            earliest = instant < earliest ? instant : earliest;
        }

        if (candidates.Count == 0)
        {
            return false;
        }

        // Equal instants are the ordinary case — streams encoded together keyframe together — and then only the order the
        // container wrote them in decides which of them a read still finds a keyframe for.
        for (int index = 0; index < candidates.Count; index++)
        {
            if (instants[index] == earliest && EveryStreamStartsAtAKeyFrame(landings[index], streamIndexes))
            {
                streamIndex = candidates[index];
                return true;
            }
        }

        streamIndex = candidates[instants.IndexOf(earliest)];
        return true;
    }

    private int LandingIndex(int streamIndex, TimeSpan position, SeekMode mode)
    {
        return !_script.LandsOnKeyframes
            ? FirstPacketAtOrAfter(position)
            : mode == SeekMode.NextKeyframe ? LandOnTheKeyframeAfter(position, streamIndex) : LandOnTheKeyframeBefore(position, streamIndex);
    }

    /// <summary>
    /// Whether a read that starts at <paramref name="landing"/> still meets a keyframe first for every candidate: a
    /// stream whose keyframe was written before that point is behind the read and waits for its next group instead.
    /// </summary>
    private bool EveryStreamStartsAtAKeyFrame(int landing, IReadOnlyList<int> streamIndexes)
    {
        foreach (int stream in streamIndexes)
        {
            int next = -1;
            for (int index = landing; index < _timeline.Count; index++)
            {
                if (StreamOf(_timeline[index]) == stream)
                {
                    next = index;
                    break;
                }
            }

            // A stream with nothing left cannot be started by any landing, so it is not a reason to reject one.
            if (next >= 0 && !_timeline[next].IsKeyFrame)
            {
                return false;
            }
        }

        return true;
    }

    public OperationResult TryReadPacket(out MediaPacket? packet)
    {
        while (true)
        {
            if (_closed.IsSet)
            {
                packet = null;
                return OperationResult.Success();
            }

            if (_next >= _timeline.Count)
            {
                if (_script.ReportsTheEndOfTheFile)
                {
                    packet = null;
                    return OperationResult.Success();
                }

                // A live source has no end to report: it waits for what comes next.
                _closed.Wait(20);
                continue;
            }

            // A live source hands over a packet when its moment comes rather than all at once, which is what makes it
            // live: the reader can be given media for as long as the test runs, and — because every wait here is short
            // and returns — a selection published in the meantime is taken up on the next packet rather than being
            // stuck behind a read that never returns. The clock is read once: a second reading can already be past the
            // packet's moment, which would ask for a negative wait and throw where the reader cannot tell the source
            // from one that failed.
            if (!_script.ReportsTheEndOfTheFile)
            {
                TimeSpan elapsed = _since.Elapsed;
                if (_timeline[_next].Timestamp > elapsed)
                {
                    TimeSpan due = _timeline[_next].Timestamp - elapsed;
                    _closed.Wait(due < LivePollMilliseconds ? due : LivePollMilliseconds);
                    continue;
                }
            }

            ScriptedPacket scripted = _timeline[_next++];
            if (scripted.Video ? scripted.Timestamp >= StopsAtOf(StreamOf(scripted))
                : scripted.Subtitle ? false
                : scripted.Timestamp >= _script.AudioStopsAt)
            {
                continue;
            }

            // A source that takes a moment over each packet, which is what a file on a share in front of the reader is:
            // how much it has read by the time something else happens is then a fact rather than a race.
            if (_script.ReadDelayMilliseconds > 0)
            {
                _closed.Wait(_script.ReadDelayMilliseconds);
            }

            packet = new MediaPacket
            {
                StreamIndex = StreamOf(scripted),
                Timestamp = scripted.Timestamp,
                Duration = scripted.Length,
                IsKeyFrame = scripted.IsKeyFrame,
                Buffer = new SyntheticMediaBuffer(),
            };

            Interlocked.Increment(ref _reads);
            return OperationResult.Success();
        }
    }

    /// <summary>Lets the wait for a packet that is never coming end, so the reader can be joined.</summary>
    internal void Release()
    {
        _closed.Set();
    }

    /// <summary>How many packets have been handed over, which is what a test can see of the reader's progress.</summary>
    internal int Reads => Volatile.Read(ref _reads);

    public void Dispose()
    {
        _closed.Set();
        _closed.Dispose();
    }

    private readonly record struct ScriptedPacket(bool Video, bool Subtitle, bool IsKeyFrame, TimeSpan Timestamp, TimeSpan Length)
    {
        /// <summary>
        /// The stream the packet belongs to, when it is not the one its kind always has: a second picture stream is what
        /// a container with two of them carries, and what two chains reading one file are each given.
        /// </summary>
        internal int Stream { get; init; } = -1;
    }
}

/// <summary>
/// A packet's worth of silence. It is planar like a decoder's own block, because what a renderer or a filter is
/// handed is described by its planes — a stand-in without them cannot be converted, so a test about a conversion
/// would say nothing.
/// </summary>
internal sealed class SyntheticMediaBuffer : IPlanarAudioBuffer
{
    private readonly byte[] _bytes;
    private readonly GCHandle _handle;

    internal SyntheticMediaBuffer(int byteCount = 0)
    {
        _bytes = new byte[Math.Max(byteCount, 0)];
        _handle = GCHandle.Alloc(_bytes, GCHandleType.Pinned);
    }

    public int PlaneCount => 1;

    public long Length => _bytes.Length;

    public nint GetPlanePointer(int plane)
    {
        return plane == 0 ? _handle.AddrOfPinnedObject() : throw new ArgumentOutOfRangeException(nameof(plane), plane, "A synthetic block has one plane.");
    }

    public int GetPlaneByteCount(int plane)
    {
        return plane == 0 ? _bytes.Length : throw new ArgumentOutOfRangeException(nameof(plane), plane, "A synthetic block has one plane.");
    }

    public void Dispose()
    {
        _handle.Free();
    }
}

internal sealed class SyntheticVideoDecoderFactory(int packetsBeforeFailure = 0) : IVideoDecoderFactory
{
    public OperationResult<IComponentCreator<IVideoDecoder>> Create(IMediaSource source, VideoStreamInfo stream, DecoderOptions options)
    {
        IComponentCreator<IVideoDecoder> creator = new FixedCreator<IVideoDecoder>(Signature, () => new Decoder(stream, packetsBeforeFailure));
        return OperationResult<IComponentCreator<IVideoDecoder>>.Success(creator);
    }

    /// <summary>One backend, one kind of decoder, so the signature says which one this is and no more.</summary>
    internal string Signature => "synthetic:video";

    private sealed class Decoder(VideoStreamInfo stream, int packetsBeforeFailure) : IVideoDecoder
    {
        private int _packets;

        /// <summary>
        /// Whether this decoder has the picture a packet after a keyframe needs. A real one builds it from the keyframe and
        /// forgets it when flushed, which is why a packet without one cannot be decoded at all — the failure this harness
        /// reproduces instead of accepting every packet and hiding the ordering it cannot see.
        /// </summary>
        private bool _hasReference;

        public string Name => "synthetic";
        public MediaStreamInfo Stream => stream;

        public string Signature => "synthetic:video";

        public bool IsHardwareAccelerated => false;

        public PixelFormat OutputFormat => PixelFormat.Yuv420P;

        public OperationResult TryDecode(MediaPacket packet, out IReadOnlyList<RawVideoFrame> frames)
        {
            if (packetsBeforeFailure > 0 && Interlocked.Increment(ref _packets) > packetsBeforeFailure)
            {
                frames = [];
                return OperationResult.Failure("The synthetic decoder was asked to fail.");
            }

            if (!_hasReference && !packet.IsKeyFrame)
            {
                frames = [];
                return OperationResult.Failure("Invalid data found when processing input");
            }

            _hasReference = packet.IsKeyFrame || _hasReference;

            frames = (List<RawVideoFrame>)
            [
                new RawVideoFrame
                {
                    Timestamp = packet.Timestamp,
                    Duration = packet.Duration,
                    Width = stream.Width,
                    Height = stream.Height,
                    Format = PixelFormat.Yuv420P,
                    Buffer = new SyntheticMediaBuffer(),
                },
            ];

            return OperationResult.Success();
        }

        public OperationResult Drain(out IReadOnlyList<RawVideoFrame> frames)
        {
            frames = [];
            return OperationResult.Success();
        }

        public OperationResult Flush()
        {
            _hasReference = false;
            return OperationResult.Success();
        }

        public void Dispose()
        {
        }
    }
}

internal sealed class SyntheticAudioDecoderFactory : IAudioDecoderFactory
{
    public OperationResult<IComponentCreator<IAudioDecoder>> Create(IMediaSource source, AudioStreamInfo stream, DecoderOptions options)
    {
        IComponentCreator<IAudioDecoder> creator = new FixedCreator<IAudioDecoder>(Signature, () => new Decoder(stream));
        return OperationResult<IComponentCreator<IAudioDecoder>>.Success(creator);
    }

    /// <summary>One backend, one kind of decoder, so the signature says which one this is and no more.</summary>
    internal string Signature => "synthetic:audio";

    private sealed class Decoder(AudioStreamInfo stream) : IAudioDecoder
    {
        public string Name => "synthetic";
        public MediaStreamInfo Stream => stream;

        public string Signature => "synthetic:audio";

        public bool IsHardwareAccelerated => false;

        public AudioSampleFormat OutputFormat => AudioSampleFormat.Int16;

        public OperationResult TryDecode(MediaPacket packet, out IReadOnlyList<RawAudioBuffer> buffers)
        {
            buffers = (List<RawAudioBuffer>)
            [
                new RawAudioBuffer
                {
                    Timestamp = packet.Timestamp,
                    SampleRate = stream.SampleRate,
                    ChannelCount = stream.ChannelCount,
                    ChannelLayout = stream.ChannelLayout,
                    SampleFormat = AudioSampleFormat.Int16,
                    SampleCount = (int)(packet.Duration.TotalSeconds * stream.SampleRate),
                    Buffer = new SyntheticMediaBuffer((int)(packet.Duration.TotalSeconds * stream.SampleRate) * stream.ChannelCount * sizeof(short)),
                },
            ];

            return OperationResult.Success();
        }

        public OperationResult Drain(out IReadOnlyList<RawAudioBuffer> buffers)
        {
            buffers = [];
            return OperationResult.Success();
        }

        public OperationResult Flush()
        {

            return OperationResult.Success();
        }

        public void Dispose()
        {
        }
    }
}

/// <summary>
/// Turns a scripted subtitle packet into one cue. The text is derived from the event's own time, so the same event read
/// twice produces the same text — which is what makes a duplicate recognizable, and what a re-read after a seek
/// produces.
/// </summary>
internal sealed class SyntheticSubtitleDecoderFactory : ISubtitleDecoderFactory
{
    public OperationResult<IComponentCreator<ISubtitleDecoder>> Create(IMediaSource source, SubtitleStreamInfo stream)
    {
        IComponentCreator<ISubtitleDecoder> creator = new FixedCreator<ISubtitleDecoder>(Signature, () => new Decoder(stream));
        return OperationResult<IComponentCreator<ISubtitleDecoder>>.Success(creator);
    }

    /// <summary>One backend, one kind of decoder, so the signature says which one this is and no more.</summary>
    internal string Signature => "synthetic:subtitle";

    private sealed class Decoder(SubtitleStreamInfo stream) : ISubtitleDecoder
    {
        public string Name => "synthetic";

        public MediaStreamInfo Stream => stream;

        public bool IsHardwareAccelerated => false;

        public SubtitleCueFormat CueFormat => SubtitleCueFormat.Ass;

        public OperationResult TryDecode(MediaPacket packet, out IReadOnlyList<SubtitleCue> cues)
        {
            cues = (List<SubtitleCue>)
            [
                new SubtitleCue
                {
                    Start = packet.Timestamp,
                    End = packet.Timestamp + packet.Duration,
                    Text = SyntheticSubtitleDecoderFactory.TextAt(packet.Timestamp),
                },
            ];

            return OperationResult.Success();
        }

        public OperationResult Drain(out IReadOnlyList<SubtitleCue> cues)
        {
            cues = [];
            return OperationResult.Success();
        }

        public OperationResult Flush()
        {

            return OperationResult.Success();
        }

        public void Dispose()
        {
        }
    }

    /// <summary>What the cue of an event starting at that moment says, so a test can recognise it.</summary>
    internal static string TextAt(TimeSpan start)
    {
        return $"cue@{start.TotalSeconds:0.###}";
    }
}
