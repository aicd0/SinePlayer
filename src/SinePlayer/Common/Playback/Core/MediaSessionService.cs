// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading.Tasks;

using SinePlayer.Common.Localization;
using SinePlayer.Core.Common.DebugTools;
using SinePlayer.Core.Common.ErrorHandling;
using SinePlayer.Core.Common.Lifecycle.Utils;
using SinePlayer.Core.Common.Utils;
using SinePlayer.Core.Imaging;
using SinePlayer.Core.Playback.Hosting;
using SinePlayer.Data.Models.Media;
using SinePlayer.Data.Models.Misc;
using SinePlayer.Data.Models.Playback;
using SinePlayer.Data.Tables;
using SinePlayer.Helpers.Imaging;
using SinePlayer.Views.AppWindows.Main;

using Windows.Media;
using Windows.Storage.Streams;
using Windows.Win32;

namespace SinePlayer.Common.Playback.Core;

internal static partial class MediaSessionService
{
    #region Fields

    private const string TAG = nameof(MediaSessionService);
    private const string SMTC_CLASS_ID = "Windows.Media.SystemMediaTransportControls";

    private static readonly Guid sSystemMediaTransportControlsIid = new("99fa3ff4-1742-42a6-902e-087d41f965ec");

    #endregion

    #region Lifecycle

    private static bool sInitialized;
    private static bool sEnabled;

    public static void Initialize()
    {
        if (sInitialized)
        {
            return;
        }

        sInitialized = true;
        sEnabled = AppSettingsModel.EnableSMTC;

        PlayerSessionManager.SessionCreated += PlayerSessionManager_SessionCreated;
        PlayerSessionManager.SessionReleased += PlayerSessionManager_SessionReleased;
        AppSettingsModel.EnableSMTCChangedLiveData.Observe(AlwaysActiveLifecycleOwner.Instance, OnSettingChanged);
    }

    public static void Dispose()
    {
        if (!sInitialized)
        {
            return;
        }

        sInitialized = false;
        PlayerSessionManager.SessionCreated -= PlayerSessionManager_SessionCreated;
        PlayerSessionManager.SessionReleased -= PlayerSessionManager_SessionReleased;

        foreach (SessionEntry entry in sSessions)
        {
            Detach(entry);
        }

        sSessions.Clear();
        sOwner = null;

        if (sControls is { } controls)
        {
            controls.ButtonPressed -= Controls_ButtonPressed;
            ClearControls(controls);
        }
    }

    private static void OnSettingChanged(bool _)
    {
        if (!sInitialized)
        {
            return;
        }

        sEnabled = AppSettingsModel.EnableSMTC;
        RefreshControls();
    }

    #endregion

    #region Sessions

    private static readonly List<SessionEntry> sSessions = [];

    private static long sPlayOrder;
    private static SessionEntry? sOwner;

    private static void PlayerSessionManager_SessionCreated(PlayerSession session)
    {
        SessionEntry entry = new(session);
        sSessions.Add(entry);
        Attach(entry);
        UpdateOwner();
    }

    private static void PlayerSessionManager_SessionReleased(PlayerSession session)
    {
        for (int i = sSessions.Count - 1; i >= 0; i--)
        {
            SessionEntry entry = sSessions[i];
            if (!ReferenceEquals(entry.Session, session))
            {
                continue;
            }

            Detach(entry);
            sSessions.RemoveAt(i);
            break;
        }

        UpdateOwner();
    }

    private static void Attach(SessionEntry entry)
    {
        PlayerSession session = entry.Session;
        session.StateChanged += entry.StateChangedHandler;
        session.MediaChanged += entry.MediaChangedHandler;
        session.LoadingChanged += entry.LoadingChangedHandler;
        session.Playback.PlaybackStateChanged += entry.PlaybackStateChangedHandler;
        session.Playback.PlayQueueChanged += entry.PlayQueueChangedHandler;
    }

    private static void Detach(SessionEntry entry)
    {
        PlayerSession session = entry.Session;
        session.StateChanged -= entry.StateChangedHandler;
        session.MediaChanged -= entry.MediaChangedHandler;
        session.LoadingChanged -= entry.LoadingChangedHandler;
        session.Playback.PlaybackStateChanged -= entry.PlaybackStateChangedHandler;
        session.Playback.PlayQueueChanged -= entry.PlayQueueChangedHandler;
    }

    private static void OnStateChanged(SessionEntry entry, MediaEngineState state)
    {
        bool ownerChanged = false;
        if (state == MediaEngineState.Playing)
        {
            if (!entry.IsPlaying)
            {
                entry.IsPlaying = true;
                entry.LastPlayedOrder = ++sPlayOrder;
                SessionEntry? owner = sOwner;
                UpdateOwner();
                ownerChanged = !ReferenceEquals(owner, sOwner);
            }
        }
        else
        {
            entry.IsPlaying = false;
        }

        if (!ownerChanged)
        {
            RefreshIfOwner(entry);
        }
    }

    private static void OnMediaChanged(SessionEntry entry)
    {
        RefreshIfOwner(entry, reloadMetadata: true);
    }

    private static void OnLoadingChanged(SessionEntry entry)
    {
        RefreshIfOwner(entry);
    }

    private static void OnPlaybackStateChanged(SessionEntry entry)
    {
        RefreshIfOwner(entry);
    }

    private static void OnPlayQueueChanged(SessionEntry entry)
    {
        RefreshIfOwner(entry);
    }

    private static void RefreshIfOwner(SessionEntry entry, bool reloadMetadata = false)
    {
        if (ReferenceEquals(entry, sOwner))
        {
            RefreshControls(reloadMetadata);
        }
    }

    private static void UpdateOwner()
    {
        SessionEntry? best = null;
        foreach (SessionEntry entry in sSessions)
        {
            if (entry.LastPlayedOrder > 0 && (best is null || entry.LastPlayedOrder > best.LastPlayedOrder))
            {
                best = entry;
            }
        }

        if (best is null && sSessions.Count > 0)
        {
            best = sSessions[^1];
        }

        if (ReferenceEquals(sOwner, best))
        {
            return;
        }

        sOwner = best;
        RefreshControls();
    }

    #endregion

    #region Controls

    private static SystemMediaTransportControls? sControls;
    private static bool sControlsResolved;

    private static void RefreshControls(bool reloadMetadata = false)
    {
        SystemMediaTransportControls? controls = EnsureControls();
        if (controls is null)
        {
            return;
        }

        SessionEntry? owner = sOwner;
        MediaModel? media = owner?.Session.CurrentMedia;
        if (!sEnabled || owner is null || media is null)
        {
            ClearControls(controls);
            return;
        }

        PlayerSession session = owner.Session;
        PlaybackModel playback = session.Playback;
        bool hasItems = playback.Items.Count > 0;

        controls.IsEnabled = true;
        controls.IsPlayEnabled = true;
        controls.IsPauseEnabled = true;
        controls.IsNextEnabled = hasItems && playback.CanGoNext;
        controls.IsPreviousEnabled = hasItems && playback.CanGoPrevious;
        controls.PlaybackStatus = ResolvePlaybackStatus(session);

        if (reloadMetadata || media.Id != sDisplayedMediaId)
        {
            UpdateDisplay(controls, media);
        }
    }

    private static MediaPlaybackStatus ResolvePlaybackStatus(PlayerSession session)
    {
        if (session.IsLoading)
        {
            return MediaPlaybackStatus.Changing;
        }

        return session.State switch
        {
            MediaEngineState.Playing => MediaPlaybackStatus.Playing,
            MediaEngineState.Paused => MediaPlaybackStatus.Paused,
            MediaEngineState.Ended => MediaPlaybackStatus.Paused,
            _ => MediaPlaybackStatus.Stopped,
        };
    }

    private static SystemMediaTransportControls? EnsureControls()
    {
        if (sControlsResolved)
        {
            return sControls;
        }

        sControlsResolved = true;
        try
        {
            SystemMediaTransportControls? controls = GetControlsForWindow();
            if (controls is null)
            {
                sControlsResolved = false;
                return null;
            }

            controls.ButtonPressed += Controls_ButtonPressed;
            sControls = controls;
        }
        catch (Exception ex)
        {
            Logger.E(TAG, "Unable to get the system media transport controls.", ex);
        }

        return sControls;
    }

    private static SystemMediaTransportControls? GetControlsForWindow()
    {
        MainWindow? window = App.Instance.WindowManager.GetActiveWindow() ?? App.Instance.WindowManager.GetAnyWindow();
        if (window is null)
        {
            return null;
        }

        PInvoke.WindowsCreateString(SMTC_CLASS_ID, (uint)SMTC_CLASS_ID.Length, out WindowsDeleteStringSafeHandle classId).ThrowOnFailure();
        using (classId)
        {
            PInvoke.RoGetActivationFactory(classId, out ISystemMediaTransportControlsInterop interop).ThrowOnFailure();
            int result = interop.GetForWindow(window.WindowHandle, sSystemMediaTransportControlsIid, out nint controls);
            Marshal.ThrowExceptionForHR(result);
            return WinRT.MarshalInspectable<SystemMediaTransportControls>.FromAbi(controls);
        }
    }

    private static void Controls_ButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        SystemMediaTransportControlsButton button = args.Button;
        CoroutineUtils.PostInMainThread(() => OnButtonPressed(button));
    }

    private static void OnButtonPressed(SystemMediaTransportControlsButton button)
    {
        SessionEntry? owner = sOwner;
        if (!sEnabled || owner is null || owner.Session.CurrentMedia is null)
        {
            return;
        }

        PlayerSession session = owner.Session;
        switch (button)
        {
            case SystemMediaTransportControlsButton.Play:
                session.Play();
                break;
            case SystemMediaTransportControlsButton.Pause:
                session.Pause();
                break;
            case SystemMediaTransportControlsButton.Next:
                session.Playback.Next();
                break;
            case SystemMediaTransportControlsButton.Previous:
                session.Playback.Previous();
                break;
        }
    }

    private static void ClearControls(SystemMediaTransportControls controls)
    {
        sThumbnailGeneration++;
        controls.IsEnabled = false;
        controls.IsPlayEnabled = false;
        controls.IsPauseEnabled = false;
        controls.IsNextEnabled = false;
        controls.IsPreviousEnabled = false;
        controls.PlaybackStatus = MediaPlaybackStatus.Closed;
        sDisplayedMediaId = null;
        controls.DisplayUpdater.ClearAll();
        DisposeThumbnail();
    }

    #endregion

    #region Display

    private static long? sDisplayedMediaId;
    private static long sThumbnailGeneration;
    private static InMemoryRandomAccessStream? sThumbnailStream;

    private static void UpdateDisplay(SystemMediaTransportControls controls, MediaModel media)
    {
        long generation = ++sThumbnailGeneration;
        try
        {
            SystemMediaTransportControlsDisplayUpdater updater = controls.DisplayUpdater;
            updater.ClearAll();
            DisposeThumbnail();
            updater.AppMediaId = StringResourceProvider.Instance.AppDisplayName;
            if (media.Type == MediaType.Audio)
            {
                updater.Type = MediaPlaybackType.Music;
                updater.MusicProperties.Title = media.Title;
            }
            else
            {
                updater.Type = MediaPlaybackType.Video;
                updater.VideoProperties.Title = media.Title;
            }

            updater.Update();
            sDisplayedMediaId = media.Id;
        }
        catch (Exception ex)
        {
            Logger.E(TAG, $"Unable to update the display metadata for '{media.Location}': {ex.Message}", ex);
            sDisplayedMediaId = null;
            return;
        }

        CoroutineUtils.Run(() => LoadThumbnailAsync(controls, media, generation));
    }

    private static async Task LoadThumbnailAsync(SystemMediaTransportControls controls, MediaModel media, long generation)
    {
        string? uri = MediaExt.GetCoverImageUri(media);
        if (string.IsNullOrEmpty(uri))
        {
            return;
        }

        try
        {
            IImageSource? source = await ImageSourceResolver.Resolve(uri);
            if (source is null || generation != sThumbnailGeneration)
            {
                return;
            }

            OperationResult<ImageContent> contentResult = await ImageLoader.LoadImageContent(source, new());
            if (!contentResult.IsSuccessful)
            {
                Logger.W(TAG, $"Unable to read the cover image for '{media.Location}': {contentResult.Message}");
                return;
            }

            using ImageContent content = contentResult.Result;
            if (generation != sThumbnailGeneration)
            {
                return;
            }

            InMemoryRandomAccessStream buffer = new();
            try
            {
                Stream stream = content.Stream;
                if (stream.CanSeek)
                {
                    stream.Position = 0;
                }

                IRandomAccessStream input = stream.AsRandomAccessStream();
                await RandomAccessStream.CopyAsync(input, buffer);
                buffer.Seek(0);
                if (generation != sThumbnailGeneration)
                {
                    return;
                }

                sThumbnailStream = buffer;
                SystemMediaTransportControlsDisplayUpdater updater = controls.DisplayUpdater;
                updater.Thumbnail = RandomAccessStreamReference.CreateFromStream(buffer);
                updater.Update();
            }
            finally
            {
                if (!ReferenceEquals(sThumbnailStream, buffer))
                {
                    buffer.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            Logger.E(TAG, $"Unable to load the cover image for '{media.Location}': {ex.Message}", ex);
        }
    }

    private static void DisposeThumbnail()
    {
        InMemoryRandomAccessStream? stream = sThumbnailStream;
        sThumbnailStream = null;
        stream?.Dispose();
    }

    #endregion

    #region Types

    [GeneratedComInterface, Guid("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal partial interface ISystemMediaTransportControlsInterop
    {
        void GetIids();

        void GetRuntimeClassName();

        void GetTrustLevel();

        [PreserveSig]
        int GetForWindow(nint appWindow, in Guid riid, out nint mediaTransportControl);
    }

    private sealed class SessionEntry
    {
        public SessionEntry(PlayerSession session)
        {
            Session = session;
            StateChangedHandler = (state, _) => OnStateChanged(this, state);
            MediaChangedHandler = (_, _) => OnMediaChanged(this);
            LoadingChangedHandler = () => OnLoadingChanged(this);
            PlaybackStateChangedHandler = _ => OnPlaybackStateChanged(this);
            PlayQueueChangedHandler = () => OnPlayQueueChanged(this);
        }

        public PlayerSession Session { get; }
        public Action<MediaEngineState, string?> StateChangedHandler { get; }
        public Action<MediaModel?, OperationResult> MediaChangedHandler { get; }
        public Action LoadingChangedHandler { get; }
        public PlaybackModel.PlaybackStateChangedEventHandler PlaybackStateChangedHandler { get; }
        public PlaybackModel.PlayQueueChangedEventHandler PlayQueueChangedHandler { get; }
        public long LastPlayedOrder { get; set; }
        public bool IsPlaying { get; set; }
    }

    #endregion
}