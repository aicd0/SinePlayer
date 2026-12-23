// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.UI.Dispatching;

using SinePlayer.Common.Misc;
using SinePlayer.Common.Utils;
using SinePlayer.Core.Common.DebugTools;
using SinePlayer.Core.Common.ErrorHandling;
using SinePlayer.Core.Common.ServiceManagement;
using SinePlayer.Core.Common.ServiceManagement.Services;
using SinePlayer.Core.Common.Threading;
using SinePlayer.Core.Common.Utils;
using SinePlayer.Core.Helpers;
using SinePlayer.Core.Playback.Abstractions;
using SinePlayer.Core.Playback.Abstractions.Info;
using SinePlayer.Core.Playback.Abstractions.Render;
using SinePlayer.Core.Playback.Abstractions.Source;
using SinePlayer.Core.Playback.Backends.FFmpeg;
using SinePlayer.Core.Playback.Backends.Remix;
using SinePlayer.Core.Playback.Hosting;
using SinePlayer.Data.Models.Favorite;
using SinePlayer.Data.Models.Media;
using SinePlayer.Data.Models.Misc;
using SinePlayer.Data.Models.Playback;

namespace SinePlayer.Common.Playback.Core;

internal sealed partial class PlayerSession : IDisposable
{
    #region Constructor

    private const string TAG = nameof(PlayerSession);

    private const int PositionIntervalMilliseconds = 250;
    private const long AlmostEndedThresholdMilliseconds = 5000;
    private const long ProgressSaveIntervalMilliseconds = 5000;
    private const int VolumeSaveDelayMilliseconds = 500;

    private static readonly TimeSpan sPreviousMediaThreshold = TimeSpan.FromSeconds(3);

    private bool _disposed;
    private readonly AudioDeviceNotifier _audioDeviceNotifier = AudioDeviceNotifier.Shared;
    private readonly List<PlayerView> _views = [];
    private readonly List<AudioChainEntry> _audioChains = [];

    private bool _hasSource = false;
    private double _volume = 1.0;
    private bool _muted;
    private double _rate = 1.0;
    private SubtitleInsets _subtitleInsets = SubtitleInsets.None;

    private bool _pendingReconcile = false;
    private ReconcileResult? _lastReconcile;
    private RemixLevelSet? _mixLevelSet;

    private PlayQueueModel _playQueue = PlayQueueModel.CreateEmpty();
    private bool _loaded;
    private Task? _loadTask;
    private TrackSelectionModel? _loadedSelection;

    public PlayerSession(string id)
    {
        Id = id;
        _audioDeviceNotifier.Subscribe(AudioDevices_Changed);
        Playback.PlaybackStateChanged += Playback_PlaybackStateChanged;
        Playback.PlayQueueChanged += Playback_PlayQueueChanged;
    }

    private sealed record AudioChainEntry(IAudioChain Chain, RemixAudioFilter Remix);

    #endregion

    #region Public API

    public const double MinimumPlaybackRate = 0.1;
    public const double MaximumPlaybackRate = 8.0;
    public const double MaximumSyncSeconds = 3600.0;
    public const double MinimumSubtitleFontSize = 4.0;
    public const double MaximumSubtitleFontSize = 200.0;
    public const int DefaultSubtitleFontWeight = 400;

    public static string NewId()
    {
        return Guid.NewGuid().ToString();
    }

    public event Action<MediaEngineState, string?>? StateChanged;

    public event Action? LoadingChanged;

    public event Action<MediaModel?, OperationResult>? MediaChanged;

    public event Action? TrackSelectionChanged;

    public event Action? MixLevelSetChanged;

    public event Action? PositionChanged;

    public event Action? VolumeChanged;

    public event Action? PlaybackRateChanged;

    public string Id { get; }

    public PlayQueueModel PlayQueue => _playQueue;

    public PlaybackModel Playback { get; } = new();

    public MediaModel? CurrentMedia => Playback.CurrentItem?.Media;

    public MediaEngineState State => _pipeline?.State ?? MediaEngineState.None;

    public bool IsLoading => Volatile.Read(ref _loadingCount) > 0;

    public string? Error => _pipeline?.Error;

    public IReadOnlyList<MediaSource> Sources => _pipeline?.Sources ?? [];

    public IReadOnlyList<IAudioChain> AudioChains => (List<IAudioChain>)[.. _audioChains.Select(entry => entry.Chain)];

    public RemixLevelSet? ActiveMixLevelSet => _audioChains.Count == 0 ? null : _audioChains[0].Remix.ActiveLevelSet;

    public TimeSpan Position => _pipeline?.Position ?? TimeSpan.Zero;

    public TimeSpan Duration
    {
        get
        {
            TimeSpan video = _views.Count == 0
                ? TimeSpan.Zero
                : _views.Max(view => view.VideoChain?.SelectedStream?.Duration ?? TimeSpan.Zero);
            TimeSpan audio = _audioChains.Count == 0
                ? TimeSpan.Zero
                : _audioChains.Max(entry => entry.Chain.SelectedStream?.Duration ?? TimeSpan.Zero);
            TimeSpan longest = video > audio ? video : audio;
            if (longest > TimeSpan.Zero)
            {
                return longest;
            }

            IReadOnlyList<MediaSource> sources = Sources;
            return sources.Count == 0 ? TimeSpan.Zero : sources.Max(source => source.Info.Duration);
        }
    }

    public double Volume => _volume;

    public bool IsMuted => _muted;

    public double PlaybackRate => _rate;

    public Task EnsureLoaded()
    {
        return _loadTask ??= LoadRecordAsync();

        async Task LoadRecordAsync()
        {
            var record = PlayerSessionRecord.Load(Id);
            PlayQueueModel playQueue = record?.PlayQueue is { } items
                ? await PlayQueueModel.CreateFromJsonModel(items)
                : PlayQueueModel.CreateEmpty();

            _loaded = true;
            _loadedSelection = record?.TrackSelection;
            _playQueue = playQueue;
            Playback.LoadState(playQueue, record?.Playback, -1);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        Playback.PlaybackStateChanged -= Playback_PlaybackStateChanged;
        _audioDeviceNotifier.Unsubscribe(AudioDevices_Changed);

        StopPositionTimer();

        foreach (PlayerView view in _views)
        {
            view.DetachChains();
        }

        PlaybackPipeline? pipeline = _pipeline;
        _pipeline = null;
        if (pipeline is not null)
        {
            pipeline.StateChanged -= Pipeline_StateChanged;
            pipeline.WarningRaised -= Pipeline_WarningRaised;
            pipeline.Dispose();
        }

        foreach (AudioChainEntry entry in _audioChains)
        {
            entry.Remix.Dispose();
        }

        _audioChains.Clear();

        foreach (PlayerView view in _views)
        {
            view.Dispose();
        }

        _views.Clear();
    }

    public async Task<OperationResult> Reset()
    {
        PlaybackPipeline pipeline = EnsurePipeline();

        OperationResult reset = await pipeline.Reset();
        if (!reset.IsSuccessful)
        {
            return OperationResultExt.Failure(TAG, "The player could not be reset.", reset);
        }

        _hasSource = false;
        _pendingReconcile = true;
        return OperationResultExt.Success();
    }

    public void ReloadSettings()
    {
        ApplyPlayerSettings();

        PlaybackPipeline? pipeline = _pipeline;
        if (pipeline is not null)
        {
            foreach (IVideoChain chain in pipeline.VideoChains)
            {
                ApplySettings(chain);
            }

            foreach (IAudioChain chain in pipeline.AudioChains)
            {
                ApplySettings(chain);
            }

            foreach (ISubtitleChain chain in pipeline.SubtitleChains)
            {
                ApplySettings(chain);
            }

            _pendingReconcile = true;
        }
    }

    public IReadOnlyList<(MediaSource Source, MediaStreamInfo Stream)> SelectedTracks(MediaStreamKind kind)
    {
        HashSet<TrackIdentityModel> seen = [];
        List<(MediaSource Source, MediaStreamInfo Stream)> tracks = [];

        void Add(MediaStreamInfo? stream)
        {
            if (stream is null || SourceOf(stream) is not { } source)
            {
                return;
            }

            if (!seen.Add(TrackIdentityModel.From(stream, source.Locator.Value)))
            {
                return;
            }

            tracks.Add((source, stream));
        }

        switch (kind)
        {
            case MediaStreamKind.Video:
                foreach (PlayerView view in _views)
                {
                    Add(view.VideoChain?.SelectedStream);
                }

                break;
            case MediaStreamKind.Audio:
                foreach (AudioChainEntry entry in _audioChains)
                {
                    Add(entry.Chain.SelectedStream);
                }

                break;
            case MediaStreamKind.Subtitle:
                foreach (PlayerView view in _views)
                {
                    foreach (ISubtitleChain chain in view.SubtitleChains)
                    {
                        Add(chain.SelectedStream);
                    }
                }

                break;
        }

        return tracks;
    }

    public async Task<OperationResult<MediaSource>> AddSource(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return OperationResultExt<MediaSource>.Failure(TAG, $"Media file not found: '{filePath}'.");
        }

        PlaybackPipeline pipeline = EnsurePipeline();

        var locator = MediaLocator.Parse(filePath);
        MediaSource? existing = pipeline.Sources.FirstOrDefault(source => string.Equals(source.Locator.Value, locator.Value, StringComparison.Ordinal));
        if (existing is not null)
        {
            return OperationResultExt<MediaSource>.Success(existing);
        }

        OperationResult<MediaSource> added = await pipeline.AddSource(locator);
        if (!added.IsSuccessful)
        {
            return OperationResultExt<MediaSource>.Failure(
                TAG,
                $"Unable to open media file '{filePath}': {added.Message}",
                added.Exception,
                added.IsFatal);
        }

        if (!_hasSource)
        {
            _hasSource = true;
            StartPositionTimer();
        }

        _pendingReconcile = true;
        return added;
    }

    public async Task<PlayerView> CreateView()
    {
        PlayerView view = new(this);
        _views.Add(view);
        SaveRecord();

        if (_openedMedia is not null)
        {
            using IDisposable loading = BeginLoading();
            await ApplyViewTracksAsync(view);
            await Reconcile();
        }

        return view;
    }

    public async Task RemoveView(PlayerView view)
    {
        if (!_views.Remove(view))
        {
            return;
        }

        SaveRecord();

        if (_pipeline is not { } pipeline)
        {
            view.Dispose();
            return;
        }

        view.DetachSurfaces();

        foreach (IPlaybackChain chain in ChainsOf(view))
        {
            await pipeline.RemoveChain(chain);
            _pendingReconcile = true;
        }

        await Reconcile();
        TrackSelectionChanged?.Invoke();
        view.Dispose();
    }

    public async Task<OperationResult> SelectVideoStream(PlayerView view, MediaStreamInfo? stream)
    {
        PlaybackPipeline? pipeline = _pipeline;
        if (pipeline is null)
        {
            return OperationResultExt.Failure(TAG, "There is no playback to change a track of.");
        }

        IVideoChain chain = await EnsureVideoChain(pipeline, view);
        OperationResult selected = await chain.SelectStream(stream);
        if (!selected.IsSuccessful)
        {
            string wanted = stream is null ? "no track" : $"track #{stream.Index}";
            return OperationResultExt.Failure(TAG, $"The picture could not be changed to {wanted}. {selected.Message}");
        }

        ApplySettings(chain);
        _pendingReconcile = true;
        SaveRecord();
        TrackSelectionChanged?.Invoke();
        return OperationResultExt.Success();
    }

    public async Task<OperationResult> AddAudioStream(MediaStreamInfo stream)
    {
        PlaybackPipeline? pipeline = _pipeline;
        if (pipeline is null)
        {
            return OperationResultExt.Failure(TAG, "There is nothing open to change a track of.");
        }

        if (_audioChains.Any(entry => entry.Chain.SelectedStream?.Equals(stream) == true))
        {
            return OperationResultExt.Success();
        }

        IAudioChain? chain = _audioChains.FirstOrDefault(entry => entry.Chain.SelectedStream is null)?.Chain;
        chain ??= await CreateAudioChain(pipeline);

        OperationResult selected = await chain.SelectStream(stream);
        if (!selected.IsSuccessful)
        {
            return OperationResultExt.Failure(TAG, $"The sound of track #{stream.Index} could not be added. {selected.Message}");
        }

        ApplySettings(chain);
        _pendingReconcile = true;
        SaveRecord();
        TrackSelectionChanged?.Invoke();
        return OperationResultExt.Success();
    }

    public async Task<OperationResult> RemoveAudioStream(MediaStreamInfo stream)
    {
        PlaybackPipeline? pipeline = _pipeline;
        if (pipeline is null)
        {
            return OperationResultExt.Failure(TAG, "There is nothing open to change a track of.");
        }

        AudioChainEntry? entry = _audioChains.FirstOrDefault(candidate => candidate.Chain.SelectedStream?.Equals(stream) == true);
        if (entry is null)
        {
            return OperationResultExt.Success();
        }

        OperationResult cleared = await entry.Chain.SelectStream(null);
        if (!cleared.IsSuccessful)
        {
            return OperationResultExt.Failure(TAG, $"The sound of track #{stream.Index} could not be taken away. {cleared.Message}");
        }

        _pendingReconcile = true;
        SaveRecord();
        TrackSelectionChanged?.Invoke();
        return OperationResultExt.Success();
    }

    public async Task<OperationResult> AddSubtitleStream(PlayerView view, MediaStreamInfo stream)
    {
        PlaybackPipeline? pipeline = _pipeline;
        if (pipeline is null)
        {
            return OperationResultExt.Failure(TAG, "There is no playback to change a track of.");
        }

        if (view.SubtitleChains.Any(chain => chain.SelectedStream?.Equals(stream) == true))
        {
            return OperationResultExt.Success();
        }

        ISubtitleChain? chain = view.SubtitleChains.FirstOrDefault(candidate => candidate.SelectedStream is null);
        chain ??= await CreateSubtitleChain(pipeline, view);

        OperationResult selected = await chain.SelectStream(stream);
        if (!selected.IsSuccessful)
        {
            return OperationResultExt.Failure(TAG, $"The subtitles of track #{stream.Index} could not be added. {selected.Message}");
        }

        ApplySettings(chain);
        _pendingReconcile = true;
        SaveRecord();
        TrackSelectionChanged?.Invoke();
        return OperationResultExt.Success();
    }

    public async Task<OperationResult> RemoveSubtitleStream(PlayerView view, MediaStreamInfo stream)
    {
        PlaybackPipeline? pipeline = _pipeline;
        if (pipeline is null)
        {
            return OperationResultExt.Failure(TAG, "There is no playback to change a track of.");
        }

        ISubtitleChain? chain = view.SubtitleChains.FirstOrDefault(candidate => candidate.SelectedStream?.Equals(stream) == true);
        if (chain is null)
        {
            return OperationResultExt.Success();
        }

        OperationResult cleared = await chain.SelectStream(null);
        if (!cleared.IsSuccessful)
        {
            return OperationResultExt.Failure(TAG, $"The subtitles of track #{stream.Index} could not be taken away. {cleared.Message}");
        }

        _pendingReconcile = true;
        SaveRecord();
        TrackSelectionChanged?.Invoke();
        return OperationResultExt.Success();
    }

    public async Task<OperationResult<ReconcileResult>> Reconcile()
    {
        PlaybackPipeline? pipeline = _pipeline;
        if (pipeline is null)
        {
            return OperationResultExt<ReconcileResult>.Failure(TAG, "There is nothing open to build.");
        }

        if (!_pendingReconcile && _lastReconcile is not null)
        {
            return OperationResultExt<ReconcileResult>.Success(_lastReconcile);
        }

        OperationResult<ReconcileResult> reconciled;
        using (BeginLoading())
        {
            reconciled = await pipeline.Reconcile();
        }

        if (!reconciled.IsSuccessful)
        {
            return OperationResultExt<ReconcileResult>.Failure(TAG, $"What was chosen could not be built. {reconciled.Message}");
        }

        _pendingReconcile = false;
        _lastReconcile = reconciled.Result;
        NotifyMixLevelSet();
        RaisePositionChanged();
        return reconciled;
    }

    public void Play()
    {
        PlaybackPipeline? pipeline = _pipeline;
        if (pipeline is null)
        {
            return;
        }

        if (pipeline.State == MediaEngineState.Ended)
        {
            pipeline.Seek(TimeSpan.Zero);
        }

        pipeline.Play();
    }

    public void PauseWhenNoViewIsShown()
    {
        if (_disposed)
        {
            return;
        }

        foreach (PlayerView view in _views)
        {
            if (view.IsForeground)
            {
                return;
            }
        }

        if (_pipeline?.State == MediaEngineState.Paused)
        {
            return;
        }

        Pause();
    }

    public void Pause()
    {
        _pipeline?.Pause();
    }

    public void Previous()
    {
        if (CurrentMedia is null)
        {
            return;
        }

        if (Playback.CanGoPrevious && Position < sPreviousMediaThreshold)
        {
            Playback.Previous();
            return;
        }

        Seek(TimeSpan.Zero, SeekMode.Precise);
    }

    public void Next()
    {
        Playback.Next();
    }

    public void Seek(TimeSpan position, SeekMode mode)
    {
        PlaybackPipeline? pipeline = _pipeline;
        if (pipeline is null)
        {
            return;
        }

        TimeSpan duration = Duration;
        if (position < TimeSpan.Zero)
        {
            position = TimeSpan.Zero;
        }
        else if (duration > TimeSpan.Zero && position > duration)
        {
            position = duration;
        }

        CoroutineUtils.Run(async () =>
        {
            OperationResult seeked = await pipeline.Seek(position, mode);
            if (!seeked.IsSuccessful)
            {
                Logger.W(TAG, $"Seek to {position:g} ({mode}) was refused: {seeked.Message}");
            }

            if (ReferenceEquals(_pipeline, pipeline))
            {
                RaisePositionChanged();
            }
        });
    }

    public void SetVolume(double volume)
    {
        double clamped = Math.Clamp(volume, 0.0, 1.0);
        if (_volume == clamped)
        {
            return;
        }

        _volume = clamped;
        ApplyVolume();
        SaveVolumeAndMute();
        VolumeChanged?.Invoke();
    }

    public void SetMuted(bool muted)
    {
        if (_muted == muted)
        {
            return;
        }

        _muted = muted;
        ApplyVolume();
        SaveVolumeAndMute();
        VolumeChanged?.Invoke();
    }

    public void SetPlaybackRate(double rate)
    {
        double clamped = double.IsFinite(rate) ? Math.Clamp(rate, MinimumPlaybackRate, MaximumPlaybackRate) : 1.0;
        if (_rate == clamped)
        {
            return;
        }

        _rate = clamped;
        _pipeline?.Rate = clamped;
        PlaybackRateChanged?.Invoke();
    }

    public void SetSubtitleInsets(SubtitleInsets insets)
    {
        if (_subtitleInsets == insets)
        {
            return;
        }

        _subtitleInsets = insets;

        PlaybackPipeline? pipeline = _pipeline;
        if (pipeline is null)
        {
            return;
        }

        foreach (ISubtitleChain chain in pipeline.SubtitleChains)
        {
            chain.Presentation = chain.Presentation with { Insets = insets };
        }
    }

    private void ApplyVolume()
    {
        foreach (AudioChainEntry entry in _audioChains)
        {
            entry.Chain.Volume = _volume;
            entry.Chain.IsMuted = _muted;
        }
    }

    private static IEnumerable<IPlaybackChain> ChainsOf(PlayerView view)
    {
        if (view.VideoChain is { } video)
        {
            yield return video;
        }

        foreach (ISubtitleChain subtitle in view.SubtitleChains)
        {
            yield return subtitle;
        }
    }

    #endregion

    #region Pipeline

    private PlaybackPipeline? _pipeline;

    private PlaybackPipeline EnsurePipeline()
    {
        PlaybackPipeline? existing = _pipeline;
        if (existing is not null)
        {
            return existing;
        }

        PlaybackPipeline pipeline = new()
        {
            SourceFactory = new FFmpegSourceProviderFactory(),
            ReadAhead = TimeSpan.FromMilliseconds(AppSettingsModel.ReadAhead),
        };

        pipeline.StateChanged += Pipeline_StateChanged;
        pipeline.WarningRaised += Pipeline_WarningRaised;
        pipeline.Rate = _rate;

        _pipeline = pipeline;
        _pendingReconcile = true;
        return pipeline;
    }

    private async Task<IVideoChain> EnsureVideoChain(PlaybackPipeline pipeline, PlayerView view)
    {
        if (view.VideoChain is { } existing)
        {
            return existing;
        }

        IVideoChain chain = await pipeline.AddVideoChain(view.EnsureVideoRenderTarget());
        view.AttachVideo(chain);
        _pendingReconcile = true;
        return chain;
    }

    private async Task<IAudioChain> CreateAudioChain(PlaybackPipeline pipeline)
    {
        IAudioChain chain = await pipeline.AddAudioChain();

        RemixAudioFilter remixFilter = new();
        chain.Filters.Add(remixFilter);

        chain.Volume = _volume;
        chain.IsMuted = _muted;

        _audioChains.Add(new AudioChainEntry(chain, remixFilter));
        return chain;
    }

    private async Task<ISubtitleChain> CreateSubtitleChain(PlaybackPipeline pipeline, PlayerView view)
    {
        ISubtitleChain chain = await pipeline.AddSubtitleChain(view.EnsureSubtitleRenderTarget());
        view.AttachSubtitle(chain);
        _pendingReconcile = true;
        return chain;
    }

    private void Pipeline_WarningRaised(IPlaybackChain? chain, string warning)
    {
        string source = chain is null ? string.Empty : $" ({chain.Kind})";
        Logger.W(TAG, $"Playback warning{source}: {warning}");
    }

    private void Pipeline_StateChanged(MediaEngineState state, string? error)
    {
        string? message = null;
        if (state == MediaEngineState.Error)
        {
            message = error ?? "Playback failed.";
            Logger.E(TAG, $"Media playback failed: {message}", null);
        }

        CoroutineUtils.RunInMainThread(() =>
        {
            StateChanged?.Invoke(state, message);

            if (state == MediaEngineState.Ended)
            {
                CompleteProgress();
                HandleEnded();
            }
        });
    }

    #endregion

    #region Settings

    private const int MinimumPictureAdjustment = -100;
    private const int MaximumPictureAdjustment = 100;
    private const int MaximumHue = 180;
    private const int MinimumMixLevel = 0;
    private const int MaximumMixLevel = 200;
    private const int MinimumMixGain = 0;
    private const int MaximumMixGain = 200;
    private const int MinimumPan = -100;
    private const int MaximumPan = 100;

    private PlayerSettingsModel SettingsOf(MediaStreamKind kind, MediaStreamInfo stream)
    {
        PlayerSettingsModel settings = new();
        if (_openedMedia is not { } media)
        {
            return settings;
        }

        var track = TrackIdentityModel.From(stream, PathOf(stream));
        string? record = PlayerSettingsStore.GetStreamRecord(media, kind, track);

        switch (kind)
        {
            case MediaStreamKind.Video:
                settings.Video = VideoSettingsModel.FromRecordJson(record);
                break;
            case MediaStreamKind.Audio:
                settings.Audio = AudioSettingsModel.FromRecordJson(record);
                break;
            case MediaStreamKind.Subtitle:
                settings.Subtitle = SubtitleSettingsModel.FromRecordJson(record);
                break;
        }

        return settings;
    }

    private void ApplyPlayerSettings()
    {
        if (_openedMedia is not { } media)
        {
            return;
        }

        var settings = PlayerPresetSettingsModel.FromRecordJson(PlayerSettingsStore.GetPlayerRecord(media));
        SetPlaybackRate(settings.Speed);
    }

    private void ApplySettings(IVideoChain chain)
    {
        if (chain.SelectedStream is not { } stream)
        {
            return;
        }

        PlayerSettingsModel settings = SettingsOf(MediaStreamKind.Video, stream);
        settings.ToComponents().ApplyVideo(chain);
        chain.FrameQueueCapacity = AppSettingsModel.FrameQueueCapacity;
        chain.Transform = settings.Video.ToTransform();
        chain.Adjustments = new VideoAdjustments
        {
            Brightness = Math.Clamp(settings.Video.Brightness, MinimumPictureAdjustment, MaximumPictureAdjustment) / 100.0f,
            Contrast = Math.Clamp(settings.Video.Contrast, MinimumPictureAdjustment, MaximumPictureAdjustment) / 100.0f,
            Saturation = Math.Clamp(settings.Video.Saturation, MinimumPictureAdjustment, MaximumPictureAdjustment) / 100.0f,
            Hue = Math.Clamp(settings.Video.Hue, -MaximumHue, MaximumHue),
        };
        chain.Offset = OffsetOf(settings.Video.Sync);
    }

    private void ApplySettings(IAudioChain chain)
    {
        if (chain.SelectedStream is not { } stream)
        {
            return;
        }

        PlayerSettingsModel settings = SettingsOf(MediaStreamKind.Audio, stream);
        settings.ToComponents().ApplyAudio(chain);
        chain.SpeedAlgorithm = settings.Audio.StretchMethod;
        chain.Offset = OffsetOf(settings.Audio.Sync);
        ApplyMixLevels(chain, stream.ChannelLayout, settings.Audio.RemixLevels, RemixLevelSet.Remix);
        ApplyMixLevels(chain, stream.ChannelLayout, settings.Audio.DownmixLevels, RemixLevelSet.Downmix);
        ApplyMixGainAndBalance(chain, settings.Audio.Gain, settings.Audio.Pan, settings.Audio.InvertLeftAndRight);
    }

    private void ApplyMixLevels(IAudioChain chain, ChannelLayout layout, Dictionary<ChannelLayout, Dictionary<string, int>> levels, RemixLevelSet set)
    {
        AudioChainEntry? target = _audioChains.FirstOrDefault(entry => ReferenceEquals(entry.Chain, chain));
        if (target is null)
        {
            return;
        }

        Dictionary<string, float> clamped = [];
        if (levels.TryGetValue(layout, out Dictionary<string, int>? saved))
        {
            foreach (KeyValuePair<string, int> level in saved)
            {
                clamped[level.Key] = Math.Clamp(level.Value, MinimumMixLevel, MaximumMixLevel) / 100.0f;
            }
        }

        target.Remix.SetLevels(set, clamped);
    }

    private void ApplyMixGainAndBalance(IAudioChain chain, int gain, int pan, bool invertLeftAndRight)
    {
        AudioChainEntry? target = _audioChains.FirstOrDefault(entry => ReferenceEquals(entry.Chain, chain));
        if (target is null)
        {
            return;
        }

        target.Remix.Gain = Math.Clamp(gain, MinimumMixGain, MaximumMixGain) / 100.0f;
        target.Remix.Pan = Math.Clamp(pan, MinimumPan, MaximumPan) / 100.0f;
        target.Remix.InvertLeftAndRight = invertLeftAndRight;
    }

    private void ApplySettings(ISubtitleChain chain)
    {
        if (chain.SelectedStream is { } stream)
        {
            PlayerSettingsModel settings = SettingsOf(MediaStreamKind.Subtitle, stream);
            settings.ToComponents().ApplySubtitle(chain);
            chain.MemoryCacheCapacity = AppSettingsModel.SubtitleMemoryCacheCapacity;
            chain.Presentation = settings.Subtitle.ToPresentation() with { Insets = _subtitleInsets };
            chain.Offset = OffsetOf(settings.Subtitle.Sync);
        }
    }

    private static TimeSpan OffsetOf(double seconds)
    {
        return double.IsFinite(seconds) ? TimeSpan.FromSeconds(Math.Clamp(seconds, -MaximumSyncSeconds, MaximumSyncSeconds)) : TimeSpan.Zero;
    }

    #endregion

    #region Opening

    private PlaybackStateChangedEventArgs? _pendingOpen;
    private bool _isOpening;
    private MediaModel? _openedMedia;
    private string? _openedItemId;
    private long _startPositionMs;
    private long _lastProgressSaveTicks;
    private bool _volumeSaveScheduled;

    private void Playback_PlaybackStateChanged(PlaybackStateChangedEventArgs args)
    {
        if (_isOpening)
        {
            _pendingOpen = args;
            return;
        }

        CoroutineUtils.Run(async () =>
        {
            _isOpening = true;
            try
            {
                PlaybackStateChangedEventArgs? opening = args;
                while (opening is not null)
                {
                    await OpenCurrentAsync(opening);
                    opening = _pendingOpen;
                    _pendingOpen = null;
                }
            }
            finally
            {
                _isOpening = false;
            }

            SaveRecord();
        });
    }

    private async Task OpenCurrentAsync(PlaybackStateChangedEventArgs args)
    {
        SaveProgress();

        MediaModel? media = CurrentMedia;
        if (args.Reason != PlaybackStateChangeReason.Refresh &&
            media is not null &&
            _openedItemId == Playback.CurrentItem?.Id &&
            Sources.Any(source => source.Locator.Value == media.Location))
        {
            return;
        }

        if (media is null)
        {
            _openedMedia = null;
            _startPositionMs = 0;
            RaiseMediaChanged(null, OperationResultExt.Success());
            return;
        }

        _startPositionMs = ResolveStartPositionMs(media, args);

        using IDisposable loading = BeginLoading();
        RaiseMediaChanged(media, await OpenAsync(media));
    }

    private async Task<OperationResult> OpenAsync(MediaModel media)
    {
        PlaybackPipeline pipeline = EnsurePipeline();

        OperationResult reset = await pipeline.Reset();
        if (!reset.IsSuccessful)
        {
            return reset;
        }

        _openedMedia = null;
        _openedItemId = null;

        OperationResult<MediaSource> loaded = await AddSource(media.Location);
        if (!loaded.IsSuccessful)
        {
            return OperationResultExt.Failure(loaded);
        }

        RecordOpen(media);

        await AddRememberedSourcesAsync(media);
        await AddSameNameSubtitlesAsync(media.Location);
        await ApplyTrackSelectionsAsync();

        if (_startPositionMs > 0)
        {
            SeekMode mode = AppSettingsModel.PreciseSeeking ? SeekMode.Precise : SeekMode.PreviousKeyframe;
            OperationResult sought = await pipeline.Seek(TimeSpan.FromMilliseconds(_startPositionMs), mode);
            if (!sought.IsSuccessful)
            {
                Logger.W(TAG, $"The position {_startPositionMs} ms could not be restored: {sought.Message}");
            }

            RaisePositionChanged();
        }

        return OperationResultExt.Success();
    }

    private async Task AddRememberedSourcesAsync(MediaModel media)
    {
        List<string> paths = [.. TrackSelection.PathsOf(_loadedSelection), .. TrackSelection.PathsOf(TrackSelection.Load(media))];
        foreach (string path in paths.Distinct())
        {
            if (Sources.Any(source => source.Locator.Value == path))
            {
                continue;
            }

            OperationResult<MediaSource> added = await AddSource(path);
            if (!added.IsSuccessful)
            {
                Logger.W(TAG, $"A remembered track could not be restored from '{path}'. {added.Message}");
            }
        }
    }

    private async Task AddSameNameSubtitlesAsync(string mediaPath)
    {
        foreach (string path in await FindSameNameSubtitlesAsync(mediaPath))
        {
            if (Sources.Any(source => source.Locator.Value == path))
            {
                continue;
            }

            OperationResult<MediaSource> added = await AddSource(path);
            if (!added.IsSuccessful)
            {
                Logger.W(TAG, $"'{path}' could not be imported: {added.Message}");
            }
        }
    }

    private static async Task<IReadOnlyList<string>> FindSameNameSubtitlesAsync(string mediaPath)
    {
        if (string.IsNullOrEmpty(mediaPath))
        {
            return [];
        }

        string? folder = Path.GetDirectoryName(mediaPath);
        if (string.IsNullOrEmpty(folder))
        {
            return [];
        }

        List<string> candidates = await TaskDispatcher.DefaultThreadPool.Submit(() =>
        {
            List<string> found = [];
            try
            {
                foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly))
                {
                    if (!AppInfoProvider.IsSupportedSubtitleExtension(Path.GetExtension(path)))
                    {
                        continue;
                    }

                    if (SubtitleFileNameHelper.HasSameSubtitleBaseName(path, mediaPath))
                    {
                        found.Add(path);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.W(TAG, $"The folder '{folder}' could not be listed for subtitles: {ex.Message}");
            }

            return found;
        });

        return (List<string>)[.. candidates.OrderBy(path => StringUtils.SmartFileNameKeySelector(Path.GetFileName(path)), StringUtils.SmartFileNameComparer)];
    }

    private void RaiseMediaChanged(MediaModel? media, OperationResult result)
    {
        MediaChanged?.Invoke(media, result);
    }

    private void HandleEnded()
    {
        if (Playback.RepeatMode == RepeatMode.One)
        {
            Play();
            return;
        }

        if (AppSettingsModel.AutoPlayNext)
        {
            Playback.Next();
        }
    }

    private static long ResolveStartPositionMs(MediaModel media, PlaybackStateChangedEventArgs args)
    {
        if (args.InitialPositionMs >= 0)
        {
            return args.InitialPositionMs;
        }

        switch (args.Reason)
        {
            case PlaybackStateChangeReason.Next:
            case PlaybackStateChangeReason.Previous:
                return 0;

            default:
                {
                    if (!AppSettingsModel.RestoreLastPlaybackPosition)
                    {
                        return 0;
                    }

                    long positionMs = media.LastPositionMs;
                    long remainingMs = media.DurationMs - positionMs;
                    return remainingMs >= 0 && remainingMs < AlmostEndedThresholdMilliseconds ? 0 : positionMs;
                }
        }
    }

    #endregion

    #region Media record

    private void RecordOpen(MediaModel media)
    {
        _openedMedia = media;
        _openedItemId = Playback.CurrentItem?.Id;

        CoroutineUtils.Run(async () =>
        {
            await media.SetAsVisited();
            if (AppSettingsModel.SaveBrowsingHistory)
            {
                await MediaHistoryItemModel.AddAsync(media.Id, media.Title1);
            }
        });
    }

    public void SaveProgress()
    {
        MediaModel? media = _openedMedia;
        if (media is null || _pipeline is null)
        {
            return;
        }

        _lastProgressSaveTicks = Environment.TickCount64;

        long durationMs = Duration.Ticks / TimeSpan.TicksPerMillisecond;
        long positionMs = Position.Ticks / TimeSpan.TicksPerMillisecond;

        if (durationMs > 0 && media.DurationMs <= 0)
        {
            CoroutineUtils.Run(async () => await media.SetDuration(durationMs));
        }

        int progress = durationMs > 0 ? (int)Math.Clamp(positionMs * 100 / durationMs, 0, 100) : -1;
        CoroutineUtils.Run(async () => await media.SetProgress(progress, positionMs));
    }

    public void CompleteProgress()
    {
        MediaModel? media = _openedMedia;
        if (media is not null)
        {
            CoroutineUtils.Run(async () => await media.SetProgress(100, 0));
        }
    }

    public void SetFavorite(bool isFavorite)
    {
        MediaModel? media = _openedMedia;
        if (media is null)
        {
            return;
        }

        if (isFavorite)
        {
            FavoriteModel.Instance.Add(media.Id, media.Title1, true);
        }
        else
        {
            FavoriteModel.Instance.RemoveWithMediaId(media.Id, true);
        }
    }

    private void SaveVolumeAndMute()
    {
        if (_volumeSaveScheduled)
        {
            return;
        }

        _volumeSaveScheduled = true;
        CoroutineUtils.Run(async () =>
        {
            await Task.Delay(VolumeSaveDelayMilliseconds);
            _volumeSaveScheduled = false;

            AppSettingsModel.PlayerVolume = _volume;
            AppSettingsModel.PlayerMuted = _muted;
        });
    }

    #endregion

    #region Audio device change

    private void AudioDevices_Changed()
    {
        CoroutineUtils.Run(RefreshAudioOutputAsync);
    }

    private async Task RefreshAudioOutputAsync()
    {
        if (_disposed)
        {
            return;
        }

        PlaybackPipeline? pipeline = _pipeline;
        if (pipeline is null || _audioChains.Count == 0 || _audioChains[0].Chain.SelectedStream is null)
        {
            return;
        }

        if (pipeline.State is not (MediaEngineState.Playing or MediaEngineState.Paused or MediaEngineState.Ended))
        {
            return;
        }

        foreach (IAudioChain chain in pipeline.AudioChains)
        {
            ApplySettings(chain);
        }

        OperationResult<ReconcileResult> reconciled = await pipeline.Reconcile();
        if (!reconciled.IsSuccessful)
        {
            _pendingReconcile = true;
            Logger.W(TAG, $"The audio output could not be re-resolved: {reconciled.Message}");
        }
        else if (reconciled.Result.Audio() is { IsSuccessful: false } audioFailure)
        {
            Logger.W(TAG, $"The audio output could not be re-resolved: {audioFailure.Message}");
        }
        else
        {
            _pendingReconcile = false;
            _lastReconcile = reconciled.Result;
            NotifyMixLevelSet();
        }
    }

    #endregion

    #region Position timer

    private DispatcherQueueTimer? _positionTimer;

    private void StartPositionTimer()
    {
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        if (dispatcher is null || _positionTimer is not null)
        {
            return;
        }

        _positionTimer = dispatcher.CreateTimer();
        _positionTimer.Interval = TimeSpan.FromMilliseconds(PositionIntervalMilliseconds);
        _positionTimer.Tick += PositionTimer_Tick;
        _positionTimer.Start();
    }

    private void StopPositionTimer()
    {
        DispatcherQueueTimer? timer = _positionTimer;
        _positionTimer = null;
        if (timer is null)
        {
            return;
        }

        timer.Stop();
        timer.Tick -= PositionTimer_Tick;
    }

    private void PositionTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        if (State != MediaEngineState.Playing)
        {
            return;
        }

        if (Environment.TickCount64 - _lastProgressSaveTicks >= ProgressSaveIntervalMilliseconds)
        {
            SaveProgress();
        }

        RaisePositionChanged();
    }

    #endregion

    #region Record

    private async Task ApplyTrackSelectionsAsync()
    {
        if (_openedMedia is not { } media)
        {
            return;
        }

        TrackSelectionModel? mediaSelection = TrackSelection.Load(media);
        foreach (MediaStreamInfo stream in TrackSelection.Resolve(_loadedSelection, mediaSelection, 0, true, MediaStreamKind.Audio, Sources))
        {
            OperationResult added = await AddAudioStream(stream);
            if (!added.IsSuccessful)
            {
                Logger.W(TAG, $"The sound of track #{stream.Index} could not be chosen: {added.Message}");
            }
        }

        foreach (PlayerView view in (PlayerView[])[.. _views])
        {
            await ApplyViewTracksAsync(view);
        }

        _loadedSelection = null;
    }

    private async Task ApplyViewTracksAsync(PlayerView view)
    {
        int index = _views.IndexOf(view);
        if (index < 0 || _openedMedia is not { } media)
        {
            return;
        }

        TrackSelectionModel? mediaSelection = TrackSelection.Load(media);
        bool opening = index == 0;

        foreach (MediaStreamInfo stream in TrackSelection.Resolve(_loadedSelection, mediaSelection, index, opening, MediaStreamKind.Video, Sources))
        {
            OperationResult chosen = await SelectVideoStream(view, stream);
            if (!chosen.IsSuccessful)
            {
                Logger.W(TAG, $"The picture of track #{stream.Index} could not be chosen for view {index}: {chosen.Message}");
            }
        }

        foreach (MediaStreamInfo stream in TrackSelection.Resolve(_loadedSelection, mediaSelection, index, opening, MediaStreamKind.Subtitle, Sources))
        {
            OperationResult chosen = await AddSubtitleStream(view, stream);
            if (!chosen.IsSuccessful)
            {
                Logger.W(TAG, $"The subtitles of track #{stream.Index} could not be chosen for view {index}: {chosen.Message}");
            }
        }
    }

    private void SaveRecord()
    {
        if (!_loaded || _isOpening || _views.Count == 0 ||
            ServiceManager.GetService<IApplicationService>().Exiting)
        {
            return;
        }

        TrackSelectionModel selection = DescribeSelection();
        PlayerSessionRecord.Save(Id, new PlayerSessionRecord()
        {
            PlayQueue = _playQueue.ToJsonModel(),
            Playback = Playback.ToJsonModel(),
            TrackSelection = selection,
        });

        // Only a session showing something may rewrite the media's default: saving "nothing chosen yet" over it would
        // erase the tracks the next open is supposed to start from.
        if (_openedMedia is { } media && HasOpinion(selection))
        {
            TrackSelection.Save(media, selection);
        }
    }

    private TrackSelectionModel DescribeSelection()
    {
        TrackSelectionModel model = _openedMedia is { } media
            ? TrackSelection.Load(media) ?? new TrackSelectionModel()
            : new TrackSelectionModel();

        // The menu preference is still the media's, so every view entry mirrors it until views own one of their own.
        bool allowMultiSubtitleTracks = model.Views is { Count: > 0 } existing ? existing[0].AllowMultiSubtitleTracks : false;

        List<ViewTrackSelectionModel> views = [];
        foreach (PlayerView view in _views)
        {
            ViewTrackSelectionModel entry = new()
            {
                AllowMultiSubtitleTracks = allowMultiSubtitleTracks,
            };

            if (view.VideoChain is not null)
            {
                entry.VideoSelection = view.VideoChain.SelectedStream is { } video
                    ? new SelectedTrackModel { Enabled = true, Track = TrackIdentityModel.From(video, PathOf(video)) }
                    : new SelectedTrackModel { Enabled = false };
            }

            if (view.SubtitleChains.Count > 0)
            {
                entry.SubtitleSelections = [.. view.SubtitleChains
                    .Select(chain => chain.SelectedStream)
                    .OfType<SubtitleStreamInfo>()
                    .Select(stream => TrackIdentityModel.From(stream, PathOf(stream)))];
            }

            views.Add(entry);
        }

        model.Views = views;

        model.AudioSelections = _audioChains.Count == 0
            ? null
            : [.. _audioChains
                .Select(entry => entry.Chain.SelectedStream)
                .OfType<AudioStreamInfo>()
                .Select(stream => TrackIdentityModel.From(stream, PathOf(stream)))];

        return model;
    }

    private static bool HasOpinion(TrackSelectionModel selection)
    {
        if (selection.AudioSelections is not null || selection.Views is not { } views)
        {
            return true;
        }

        return views.Any(view => view.VideoSelection is not null || view.SubtitleSelections is not null);
    }

    private string PathOf(MediaStreamInfo stream)
    {
        return SourceOf(stream)?.Locator.Value ?? string.Empty;
    }

    private MediaSource? SourceOf(MediaStreamInfo stream)
    {
        foreach (MediaSource source in Sources)
        {
            if (source.Info.Streams.Any(candidate => candidate.Equals(stream)))
            {
                return source;
            }
        }

        return null;
    }

    private void Playback_PlayQueueChanged()
    {
        SaveRecord();
    }

    #endregion

    #region Loading state

    private int _loadingCount;

    internal IDisposable BeginLoading()
    {
        if (Interlocked.Increment(ref _loadingCount) == 1)
        {
            RaiseLoadingChanged();
        }

        return new LoadingSession(this);
    }

    private void RaiseLoadingChanged()
    {
        CoroutineUtils.RunInMainThread(() => LoadingChanged?.Invoke());
    }

    private sealed partial class LoadingSession(PlayerSession session) : IDisposable
    {
        private bool _ended;

        public void Dispose()
        {
            if (_ended)
            {
                return;
            }

            _ended = true;

            if (Interlocked.Decrement(ref session._loadingCount) == 0)
            {
                session.RaiseLoadingChanged();
            }
        }
    }

    #endregion

    #region Misc

    private void NotifyMixLevelSet()
    {
        RemixLevelSet? current = ActiveMixLevelSet;
        if (current == _mixLevelSet)
        {
            return;
        }

        _mixLevelSet = current;
        MixLevelSetChanged?.Invoke();
    }

    private void RaisePositionChanged()
    {
        CoroutineUtils.RunInMainThread(() => PositionChanged?.Invoke());
    }

    #endregion
}
