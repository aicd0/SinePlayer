// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

namespace SinePlayer.Common.Constants;

internal static class RegistryNames
{
    //
    // Main Registry
    //

    public const string GLOBAL = "/Global";
    public const string SETTINGS = $"{GLOBAL}/Settings";
    public const string MEDIA_IMPORT_EXCLUSIONS = $"{SETTINGS}/MediaImportExclusions";
    public const string STATE = $"{GLOBAL}/State";
    public const string SEARCH_HISTORY = $"{STATE}/SearchHistory";
    public const string TAG_HISTORY = $"{STATE}/TagHistory";
    public const string PLUGINS = $"{GLOBAL}/Plugins";
    public const string RESOURCES = "/Resources";
    public const string RUNTIME_RESOURCES = $"{RESOURCES}/Runtime";
    public const string PLAYER_SESSIONS = $"{RESOURCES}/PlayerSessions";
    public const string TAB_RESOURCES = $"{RESOURCES}/Tabs";

    public static class StateKey
    {
        public const string COLLECTION_VIEW_TYPE = "CollectionViewType";
        public const string LOG_STARTED = "LogStarted";
        public const string PLAYER_OVERLAY_PINNED = "PlayerOverlayPinned";
        public const string PLAYER_POSITION_COUNTDOWN = "PlayerPositionCountdown";
        public const string PLAYER_SETTINGS_COLLAPSED_SECTIONS = "PlayerSettingsCollapsedSections";
        public const string SELECTED_PLAYER_SETTINGS_TAB = "SelectedPlayerSettingsTab";
        public const string SELECTION_INCLUDE_COLLECTION_MEDIA = "SelectionIncludeCollectionMedia";
        public const string SHOW_INSTALL_PLUGIN_WARNING = "ShowInstallPluginWarning";
        public const string SIDEBAR_OPEN = "SidebarOpen";
        public const string SIDEBAR_PINNED = "SidebarPinned";
        public const string SIDEBAR_SELECTED_ITEM = "SidebarSelectedItem";
        public const string SIDEBAR_WIDTH = "SidebarWidth";
        public const string SIDEBAR_LAST_FILTER_PRESET = "SidebarLastFilterPreset";
        public const string WINDOW_STATUS = "WindowStatus";
    }

    public static class PluginsKey
    {
        public const string DISABLED_PLUGINS = "DisabledPlugins";
    }
}
