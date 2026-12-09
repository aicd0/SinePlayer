// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;

using SinePlayer.Common.Actions;
using SinePlayer.Common.Actions.Providers;
using SinePlayer.Common.Misc;
using SinePlayer.Common.Playback.Core;
using SinePlayer.Core.Common.DebugTools;
using SinePlayer.Data.Models.Media;
using SinePlayer.Data.Models.Misc;
using SinePlayer.Data.Models.Playback;
using SinePlayer.Helpers.Navigation;
using SinePlayer.Views.AppWindows.Main;

namespace SinePlayer.Helpers.Misc;

internal static class OpenMediaHelper
{
    private const string TAG = nameof(OpenMediaHelper);

    public static Route GetMediaRoute(
        MediaModel media,
        PlayQueueModel.Builder? playQueue = null,
        PlaybackModel.Builder? playback = null)
    {
        if (media.IsCollection)
        {
            return Route.Create(RouterConstants.SCHEME_APP + RouterConstants.HOST_COLLECTION)
                .WithParam(RouterConstants.ARG_ID, media.Id.ToString());
        }

        playQueue ??= new PlayQueueModel.Builder();
        string itemId = playQueue.EnsureMedia(media);

        playback ??= new PlaybackModel.Builder();
        playback.CurrentId = itemId;

        string sessionId = PlayerSession.NewId();
        PlayerSessionRecord.Save(sessionId, new PlayerSessionRecord()
        {
            PlayQueue = playQueue.ToJsonModel(),
            Playback = playback.ToJsonModel(),
        });

        return Route.Create(RouterConstants.SCHEME_APP + RouterConstants.HOST_PLAYER)
            .WithParam(RouterConstants.ARG_SESSION_ID, sessionId);
    }

    public static void OpenMedia(ActionHandler actionHandler, Route route)
    {
        OpenTarget target = ResolveTarget(route);

        ActionModel.Builder builder = ActionModel.Builder.Create(OpenTabProvider.NAME)
            .AddParameter(OpenTabProvider.PARAM_URL, route.Url);

        if (target.WindowId is int windowId)
        {
            builder = builder.AddParameter(OpenTabProvider.PARAM_WINDOW_ID, windowId);
        }

        if (target.TabId is string tabId)
        {
            builder = builder.AddParameter(OpenTabProvider.PARAM_TAB_ID, tabId);
        }

        actionHandler.HandleNoResult(builder.Build());
    }

    public static MainWindow OpenMedia(MainWindow window, Route route)
    {
        OpenTarget target = ResolveTarget(route);
        MainWindow targetWindow = target.WindowId is int windowId && App.Instance.WindowManager.GetWindow(windowId) is MainWindow other ? other : window;
        targetWindow.OpenTab(route.Url, OpenTabProvider.ResolveTabId(targetWindow, target.TabId), string.Empty);
        return targetWindow;
    }

    private static OpenTarget ResolveTarget(Route route)
    {
        bool isCollection = route.Host == RouterConstants.HOST_COLLECTION;
        AppSettingsModel.OpenItemBehaviorEnum behavior = isCollection
            ? AppSettingsModel.OpenCollectionDefaultBehavior
            : AppSettingsModel.OpenMediaDefaultBehavior;
        switch (behavior)
        {
            case AppSettingsModel.OpenItemBehaviorEnum.OpenInCurrentTab:
                return new(null, null);
            case AppSettingsModel.OpenItemBehaviorEnum.OpenInNewTab:
                return new(null, OpenTabProvider.TAB_ID_NEW);
            case AppSettingsModel.OpenItemBehaviorEnum.OpenInLastActiveTab:
                {
                    Tuple<int, string>? lastActiveTab = isCollection
                        ? ActiveTabTrackers.Collection.Last
                        : ActiveTabTrackers.Player.Last;
                    return lastActiveTab is null
                        ? new(null, OpenTabProvider.TAB_ID_NEW)
                        : new(lastActiveTab.Item1, lastActiveTab.Item2);
                }
            default:
                Logger.F(TAG, $"Unknown enum value {behavior}");
                return new(null, null);
        }
    }

    private readonly record struct OpenTarget(int? WindowId, string? TabId);
}
