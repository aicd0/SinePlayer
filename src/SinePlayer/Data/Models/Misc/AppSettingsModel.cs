// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

using SinePlayer.Common.HotKey;
using SinePlayer.Common.Utils;
using SinePlayer.Core.Common.AppEnvironment;
using SinePlayer.Core.Common.DebugTools;
using SinePlayer.Core.Common.Lifecycle;
using SinePlayer.Core.Database.JSON;
using SinePlayer.Data.Models.Media;
using SinePlayer.Data.Models.Playback;

using Windows.Globalization;
using Windows.System;

namespace SinePlayer.Data.Models.Misc;

internal static class AppSettingsModel
{
    private const string TAG = nameof(AppSettingsModel);
    private const long DEFAULT_IMAGE_MEMORY_CACHE_CAPACITY = 128L * 1024 * 1024;
    private const long DEFAULT_SUBTITLE_MEMORY_CACHE_CAPACITY = 32L * 1024 * 1024;
    private const int DEFAULT_FRAME_QUEUE_CAPACITY = 8;
    private const int DEFAULT_READ_AHEAD_MILLISECONDS = 8000;

    private static readonly JsonDatabase _db = new();

    //
    // Events
    //

    private static readonly MutableLiveData<bool> _enableSMTCChangedLiveData = new();
    public static ILiveData<bool> EnableSMTCChangedLiveData => _enableSMTCChangedLiveData;

    private static readonly MutableLiveData<bool> _keepScreenOnBehaviorChangeLiveData = new();
    public static ILiveData<bool> KeepScreenOnBehaviorChangedLiveData => _keepScreenOnBehaviorChangeLiveData;

    private static readonly MutableLiveData<bool> _keyboardShortcutsChangedLiveData = new();
    public static ILiveData<bool> KeyboardShortcutsChangedLiveData => _keyboardShortcutsChangedLiveData;

    //
    // Properties
    //

    public static AppBackgroundEnum AppBackground
    {
        get
        {
            return _db.Read(model => ConvertAppBackgroundFromJson(model.Background));
        }
        set
        {
            _db.Write(model => model.Background = ConvertAppBackgroundToJson(value));
            _db.Save();
        }
    }

    public static bool AutoDetectCollections
    {
        get
        {
            return _db.Read(model => model.AutoDetectCollections ?? false);
        }
        set
        {
            _db.Write(model => model.AutoDetectCollections = value);
            _db.Save();
        }
    }

    public static bool AutoSwitch
    {
        get
        {
            return _db.Read(model => model.AutoSwitch ?? true);
        }
        set
        {
            _db.Write(model => model.AutoSwitch = value);
            _db.Save();
        }
    }

    public static bool AutoToggleOverlaysOnCursor
    {
        get
        {
            return _db.Read(model => model.AutoToggleOverlaysOnCursor ?? true);
        }
        set
        {
            _db.Write(model => model.AutoToggleOverlaysOnCursor = value);
            _db.Save();
        }
    }

    public static bool AutoPlayNext
    {
        get
        {
            return _db.Read(model => model.AutoPlayNext ?? true);
        }
        set
        {
            _db.Write(model => model.AutoPlayNext = value);
            _db.Save();
        }
    }

    public static bool AutoPlayOnOpen
    {
        get
        {
            return _db.Read(model => model.AutoPlayOnOpen ?? true);
        }
        set
        {
            _db.Write(model => model.AutoPlayOnOpen = value);
            _db.Save();
        }
    }

    public static bool AutoPlayOnOpenExceptAppLaunch
    {
        get
        {
            return _db.Read(model => model.AutoPlayOnOpenExceptAppLaunch ?? true);
        }
        set
        {
            _db.Write(model => model.AutoPlayOnOpenExceptAppLaunch = value);
            _db.Save();
        }
    }

    public static bool PauseOnLeaveTab
    {
        get
        {
            return _db.Read(model => model.PauseOnLeaveTab ?? true);
        }
        set
        {
            _db.Write(model => model.PauseOnLeaveTab = value);
            _db.Save();
        }
    }

    public static bool PlayerMuted
    {
        get
        {
            return _db.Read(model => model.PlayerMuted ?? false);
        }
        set
        {
            _db.Write(model => model.PlayerMuted = value);
            _db.Save();
        }
    }

    public static double PlayerVolume
    {
        get
        {
            return _db.Read(model => model.PlayerVolume ?? 1.0);
        }
        set
        {
            _db.Write(model => model.PlayerVolume = value);
            _db.Save();
        }
    }

    public static bool PreciseSeeking
    {
        get
        {
            return _db.Read(model => model.PreciseSeeking ?? false);
        }
        set
        {
            _db.Write(model => model.PreciseSeeking = value);
            _db.Save();
        }
    }

    public static double SeekForwardSeconds
    {
        get
        {
            return _db.Read(model => model.SeekForwardSeconds ?? 5.0);
        }
        set
        {
            _db.Write(model => model.SeekForwardSeconds = value);
            _db.Save();
        }
    }

    public static double SeekBackwardSeconds
    {
        get
        {
            return _db.Read(model => model.SeekBackwardSeconds ?? 5.0);
        }
        set
        {
            _db.Write(model => model.SeekBackwardSeconds = value);
            _db.Save();
        }
    }

    public static double VolumeUpPercent
    {
        get
        {
            return _db.Read(model => model.VolumeUpPercent ?? 5.0);
        }
        set
        {
            _db.Write(model => model.VolumeUpPercent = value);
            _db.Save();
        }
    }

    public static double VolumeDownPercent
    {
        get
        {
            return _db.Read(model => model.VolumeDownPercent ?? 5.0);
        }
        set
        {
            _db.Write(model => model.VolumeDownPercent = value);
            _db.Save();
        }
    }

    public static double ZoomInStep
    {
        get
        {
            return _db.Read(model => model.ZoomInStep ?? 0.1);
        }
        set
        {
            _db.Write(model => model.ZoomInStep = value);
            _db.Save();
        }
    }

    public static double ZoomOutStep
    {
        get
        {
            return _db.Read(model => model.ZoomOutStep ?? 0.1);
        }
        set
        {
            _db.Write(model => model.ZoomOutStep = value);
            _db.Save();
        }
    }

    public static double FastForwardSpeed
    {
        get
        {
            return _db.Read(model => model.FastForwardSpeed ?? 2.0);
        }
        set
        {
            _db.Write(model => model.FastForwardSpeed = value);
            _db.Save();
        }
    }

    public static double SyncVideoForwardStep
    {
        get
        {
            return _db.Read(model => model.SyncVideoForwardStep ?? 0.1);
        }
        set
        {
            _db.Write(model => model.SyncVideoForwardStep = value);
            _db.Save();
        }
    }

    public static double SyncVideoBackwardStep
    {
        get
        {
            return _db.Read(model => model.SyncVideoBackwardStep ?? 0.1);
        }
        set
        {
            _db.Write(model => model.SyncVideoBackwardStep = value);
            _db.Save();
        }
    }

    public static double SyncAudioForwardStep
    {
        get
        {
            return _db.Read(model => model.SyncAudioForwardStep ?? 0.1);
        }
        set
        {
            _db.Write(model => model.SyncAudioForwardStep = value);
            _db.Save();
        }
    }

    public static double SyncAudioBackwardStep
    {
        get
        {
            return _db.Read(model => model.SyncAudioBackwardStep ?? 0.1);
        }
        set
        {
            _db.Write(model => model.SyncAudioBackwardStep = value);
            _db.Save();
        }
    }

    public static double SyncSubtitleForwardStep
    {
        get
        {
            return _db.Read(model => model.SyncSubtitleForwardStep ?? 0.1);
        }
        set
        {
            _db.Write(model => model.SyncSubtitleForwardStep = value);
            _db.Save();
        }
    }

    public static double SyncSubtitleBackwardStep
    {
        get
        {
            return _db.Read(model => model.SyncSubtitleBackwardStep ?? 0.1);
        }
        set
        {
            _db.Write(model => model.SyncSubtitleBackwardStep = value);
            _db.Save();
        }
    }

    public static double IncreaseSubtitleFontSizeStep
    {
        get
        {
            return _db.Read(model => model.IncreaseSubtitleFontSizeStep ?? 2.0);
        }
        set
        {
            _db.Write(model => model.IncreaseSubtitleFontSizeStep = value);
            _db.Save();
        }
    }

    public static double DecreaseSubtitleFontSizeStep
    {
        get
        {
            return _db.Read(model => model.DecreaseSubtitleFontSizeStep ?? 2.0);
        }
        set
        {
            _db.Write(model => model.DecreaseSubtitleFontSizeStep = value);
            _db.Save();
        }
    }

    public static double VideoPanStep
    {
        get
        {
            return _db.Read(model => model.VideoPanStep ?? 5.0);
        }
        set
        {
            _db.Write(model => model.VideoPanStep = value);
            _db.Save();
        }
    }

    public static double SubtitlePanStep
    {
        get
        {
            return _db.Read(model => model.SubtitlePanStep ?? 5.0);
        }
        set
        {
            _db.Write(model => model.SubtitlePanStep = value);
            _db.Save();
        }
    }

    public static int ReadAhead
    {
        get
        {
            return _db.Read(model => model.ReadAhead ?? DEFAULT_READ_AHEAD_MILLISECONDS);
        }
        set
        {
            _db.Write(model => model.ReadAhead = value);
            _db.Save();
        }
    }

    public static int FrameQueueCapacity
    {
        get
        {
            return _db.Read(model => model.FrameQueueCapacity ?? DEFAULT_FRAME_QUEUE_CAPACITY);
        }
        set
        {
            _db.Write(model => model.FrameQueueCapacity = value);
            _db.Save();
        }
    }

    public static long SubtitleMemoryCacheCapacity
    {
        get
        {
            return _db.Read(model => model.SubtitleMemoryCacheCapacity ?? DEFAULT_SUBTITLE_MEMORY_CACHE_CAPACITY);
        }
        set
        {
            _db.Write(model => model.SubtitleMemoryCacheCapacity = value);
            _db.Save();
        }
    }

    public static CloseLastTabBehaviorEnum CloseLastTabBehavior
    {
        get
        {
            return _db.Read(model => ConvertCloseLastTabBehaviorFromJson(model.CloseLastTabBehavior));
        }
        set
        {
            _db.Write(model => model.CloseLastTabBehavior = ConvertCloseLastTabBehaviorToJson(value));
            _db.Save();
        }
    }

    public static LinksModel DefaultLinks
    {
        get
        {
            return _db.Read(model => LinksModel.FromJsonModel(model.DefaultLinks));
        }
        set
        {
            _db.Write(model => model.DefaultLinks = value.ToJsonModel());
            _db.Save();
        }
    }

    public static ReleaseDateFormatEnum DefaultReleaseDateFormat
    {
        get
        {
            return _db.Read(model => ConvertReleaseDateFormatFromJson(model.DefaultReleaseDateFormat));
        }
        set
        {
            _db.Write(model => model.DefaultReleaseDateFormat = ConvertReleaseDateFormatToJson(value));
            _db.Save();
        }
    }

    public static KeepScreenOnBehaviorEnum KeepScreenOnBehavior
    {
        get
        {
            return _db.Read(model => ConvertKeepScreenOnBehaviorFromJson(model.KeepScreenOnBehavior));
        }
        set
        {
            _db.Write(model => model.KeepScreenOnBehavior = ConvertKeepScreenOnBehaviorToJson(value));
            _db.Save();
            _keepScreenOnBehaviorChangeLiveData.Emit(true);
        }
    }

    public static List<KeyboardShortcutModel> KeyboardShortcuts
    {
        get
        {
            return _db.Read(model =>
            {
                List<KeyboardShortcutModel> shortcuts = [];
                if (model.KeyboardShortcuts is null)
                {
                    shortcuts.AddRange(KeyboardShortcutActions.DefaultShortcuts);
                }
                else
                {
                    foreach (KeyboardShortcutJsonModel? jsonModel in model.KeyboardShortcuts)
                    {
                        if (jsonModel is null)
                        {
                            continue;
                        }

                        string action = jsonModel.Action ?? string.Empty;
                        if (string.IsNullOrEmpty(action))
                        {
                            continue;
                        }

                        if (!Enum.TryParse(jsonModel.Key, out VirtualKey key) || key == VirtualKey.None)
                        {
                            continue;
                        }

                        VirtualKeyModifiers modifiers = VirtualKeyModifiers.None;
                        if (!string.IsNullOrEmpty(jsonModel.Modifiers) && !Enum.TryParse(jsonModel.Modifiers, out modifiers))
                        {
                            continue;
                        }

                        shortcuts.Add(new KeyboardShortcutModel
                        {
                            Action = action,
                            Key = key,
                            Modifiers = modifiers,
                        });
                    }
                }

                return shortcuts;
            });
        }
        set
        {
            _db.Write(model =>
            {
                List<KeyboardShortcutJsonModel?> jsonModels = [];
                foreach (KeyboardShortcutModel shortcut in value)
                {
                    if (shortcut.Key == VirtualKey.None)
                    {
                        continue;
                    }

                    jsonModels.Add(new KeyboardShortcutJsonModel
                    {
                        Action = shortcut.Action,
                        Key = shortcut.Key.ToString(),
                        Modifiers = shortcut.Modifiers.ToString(),
                    });
                }

                model.KeyboardShortcuts = jsonModels;
            });
            _db.Save();
            _keyboardShortcutsChangedLiveData.Emit(true);
        }
    }

    public static string Language
    {
        get
        {
            return _db.Read(model => model.Language ?? string.Empty);
        }
        set
        {
            if (!EnvironmentProvider.IsPortable())
            {
                try
                {
                    ApplicationLanguages.PrimaryLanguageOverride = value;
                }
                catch (Exception ex)
                {
                    Logger.F(TAG, ex);
                }
            }

            _db.Write(model => model.Language = value);
            _db.Save();
        }
    }

    public static OpenItemBehaviorEnum OpenMediaDefaultBehavior
    {
        get
        {
            return _db.Read(model => ConvertOpenItemBehaviorFromJson(model.OpenMediaDefaultBehavior, OpenItemBehaviorEnum.OpenInLastActiveTab));
        }
        set
        {
            _db.Write(model => model.OpenMediaDefaultBehavior = ConvertOpenItemBehaviorToJson(value));
            _db.Save();
        }
    }

    public static OpenItemBehaviorEnum OpenCollectionDefaultBehavior
    {
        get
        {
            return _db.Read(model => ConvertOpenItemBehaviorFromJson(model.OpenCollectionDefaultBehavior, OpenItemBehaviorEnum.OpenInNewTab));
        }
        set
        {
            _db.Write(model => model.OpenCollectionDefaultBehavior = ConvertOpenItemBehaviorToJson(value));
            _db.Save();
        }
    }

    public static RepeatMode PlaybackDefaultRepeatMode
    {
        get
        {
            return _db.Read(model => ConvertRepeatModeFromJson(model.PlaybackDefaultRepeatMode));
        }
        set
        {
            _db.Write(model => model.PlaybackDefaultRepeatMode = ConvertRepeatModeToJson(value));
            _db.Save();
        }
    }

    public static bool PlaybackDefaultShuffle
    {
        get
        {
            return _db.Read(model => model.PlaybackDefaultShuffle ?? false);
        }
        set
        {
            _db.Write(model => model.PlaybackDefaultShuffle = value);
            _db.Save();
        }
    }

    public static string DefaultPlayerSettingPresetKey
    {
        get
        {
            return _db.Read(model => model.DefaultPlayerSettingPresetKey ?? string.Empty);
        }
        set
        {
            _db.Write(model => model.DefaultPlayerSettingPresetKey = value);
            _db.Save();
        }
    }

    public static Dictionary<string, PlayerPresetSettingsModel> PlayerSettingPresets
    {
        get
        {
            return _db.Read(model =>
            {
                Dictionary<string, PlayerPresetSettingsModel> presets = [];
                if (model.PlayerSettingPresets is not null)
                {
                    foreach (KeyValuePair<string, PresetJsonModel<PlayerPresetSettingsModel.JsonModel>?> kvp in model.PlayerSettingPresets)
                    {
                        if (kvp.Value is not null)
                        {
                            presets[kvp.Key] = PlayerPresetSettingsModel.FromPresetJsonModel(kvp.Key, kvp.Value);
                        }
                    }
                }

                return presets;
            });
        }
        set
        {
            _db.Write(model =>
            {
                model.PlayerSettingPresets = [];
                foreach (KeyValuePair<string, PlayerPresetSettingsModel> kvp in value)
                {
                    model.PlayerSettingPresets[kvp.Key] = kvp.Value.ToPresetJsonModel();
                }
            });
            _db.Save();
        }
    }

    public static string DefaultVideoSettingPresetKey
    {
        get
        {
            return _db.Read(model => model.DefaultVideoSettingPresetKey ?? string.Empty);
        }
        set
        {
            _db.Write(model => model.DefaultVideoSettingPresetKey = value);
            _db.Save();
        }
    }

    public static Dictionary<string, VideoSettingsModel> VideoSettingPresets
    {
        get
        {
            return _db.Read(model =>
            {
                Dictionary<string, VideoSettingsModel> presets = [];
                if (model.VideoSettingPresets is not null)
                {
                    foreach (KeyValuePair<string, PresetJsonModel<VideoSettingsModel.JsonModel>?> kvp in model.VideoSettingPresets)
                    {
                        if (kvp.Value is not null)
                        {
                            presets[kvp.Key] = VideoSettingsModel.FromPresetJsonModel(kvp.Key, kvp.Value);
                        }
                    }
                }

                return presets;
            });
        }
        set
        {
            _db.Write(model =>
            {
                model.VideoSettingPresets = [];
                foreach (KeyValuePair<string, VideoSettingsModel> kvp in value)
                {
                    model.VideoSettingPresets[kvp.Key] = kvp.Value.ToPresetJsonModel();
                }
            });
            _db.Save();
        }
    }

    public static string DefaultAudioSettingPresetKey
    {
        get
        {
            return _db.Read(model => model.DefaultAudioSettingPresetKey ?? string.Empty);
        }
        set
        {
            _db.Write(model => model.DefaultAudioSettingPresetKey = value);
            _db.Save();
        }
    }

    public static Dictionary<string, AudioSettingsModel> AudioSettingPresets
    {
        get
        {
            return _db.Read(model =>
            {
                Dictionary<string, AudioSettingsModel> presets = [];
                if (model.AudioSettingPresets is not null)
                {
                    foreach (KeyValuePair<string, PresetJsonModel<AudioSettingsModel.JsonModel>?> kvp in model.AudioSettingPresets)
                    {
                        if (kvp.Value is not null)
                        {
                            presets[kvp.Key] = AudioSettingsModel.FromPresetJsonModel(kvp.Key, kvp.Value);
                        }
                    }
                }

                return presets;
            });
        }
        set
        {
            _db.Write(model =>
            {
                model.AudioSettingPresets = [];
                foreach (KeyValuePair<string, AudioSettingsModel> kvp in value)
                {
                    model.AudioSettingPresets[kvp.Key] = kvp.Value.ToPresetJsonModel();
                }
            });
            _db.Save();
        }
    }

    public static string DefaultSubtitleSettingPresetKey
    {
        get
        {
            return _db.Read(model => model.DefaultSubtitleSettingPresetKey ?? string.Empty);
        }
        set
        {
            _db.Write(model => model.DefaultSubtitleSettingPresetKey = value);
            _db.Save();
        }
    }

    public static Dictionary<string, SubtitleSettingsModel> SubtitleSettingPresets
    {
        get
        {
            return _db.Read(model =>
            {
                Dictionary<string, SubtitleSettingsModel> presets = [];
                if (model.SubtitleSettingPresets is not null)
                {
                    foreach (KeyValuePair<string, PresetJsonModel<SubtitleSettingsModel.JsonModel>?> kvp in model.SubtitleSettingPresets)
                    {
                        if (kvp.Value is not null)
                        {
                            presets[kvp.Key] = SubtitleSettingsModel.FromPresetJsonModel(kvp.Key, kvp.Value);
                        }
                    }
                }

                return presets;
            });
        }
        set
        {
            _db.Write(model =>
            {
                model.SubtitleSettingPresets = [];
                foreach (KeyValuePair<string, SubtitleSettingsModel> kvp in value)
                {
                    model.SubtitleSettingPresets[kvp.Key] = kvp.Value.ToPresetJsonModel();
                }
            });
            _db.Save();
        }
    }

    public static long ImageMemoryCacheCapacity
    {
        get
        {
            return _db.Read(model => model.ImageMemoryCacheCapacity ?? DEFAULT_IMAGE_MEMORY_CACHE_CAPACITY);
        }
        set
        {
            _db.Write(model => model.ImageMemoryCacheCapacity = value);
            _db.Save();
        }
    }

    public static bool RatingPercentageEnabled
    {
        get
        {
            return _db.Read(model => model.RatingPercentageEnabled ?? false);
        }
        set
        {
            _db.Write(model => model.RatingPercentageEnabled = value);
            _db.Save();
        }
    }

    public static bool RestoreLastPlaybackPosition
    {
        get
        {
            return _db.Read(model => model.RestoreLastPlaybackPosition ?? true);
        }
        set
        {
            _db.Write(model => model.RestoreLastPlaybackPosition = value);
            _db.Save();
        }
    }

    public static bool RestoreWindowState
    {
        get
        {
            return _db.Read(model => model.RestoreWindowState ?? false);
        }
        set
        {
            _db.Write(model => model.RestoreWindowState = value);
            _db.Save();
        }
    }

    public static bool EnableSMTC
    {
        get
        {
            return _db.Read(model => model.EnableSMTC ?? true);
        }
        set
        {
            _db.Write(model => model.EnableSMTC = value);
            _db.Save();
            _enableSMTCChangedLiveData.Emit(true);
        }
    }

    public static bool SendUsageData
    {
        get
        {
            return _db.Read(model => model.SendUsageData ?? true);
        }
        set
        {
            _db.Write(model => model.SendUsageData = value);
            _db.Save();
        }
    }

    public static bool SaveBrowsingHistory
    {
        get
        {
            return _db.Read(model => model.SaveBrowsingHistory ?? true);
        }
        set
        {
            _db.Write(model => model.SaveBrowsingHistory = value);
            _db.Save();
        }
    }

    public static bool PromptBeforeRemovingMedia
    {
        get
        {
            return _db.Read(model => model.PromptBeforeRemovingMedia ?? true);
        }
        set
        {
            _db.Write(model => model.PromptBeforeRemovingMedia = value);
            _db.Save();
        }
    }

    public static bool RemoveUnreachableMedia
    {
        get
        {
            return _db.Read(model => model.RemoveUnreachableMedia ?? true);
        }
        set
        {
            _db.Write(model => model.RemoveUnreachableMedia = value);
            _db.Save();
        }
    }

    public static bool ScanOnLaunch
    {
        get
        {
            return _db.Read(model => model.ScanOnLaunch ?? true);
        }
        set
        {
            _db.Write(model => model.ScanOnLaunch = value);
            _db.Save();
        }
    }

    public static bool UseFolderNameAsTitle
    {
        get
        {
            return _db.Read(model => model.UseFolderNameAsTitle ?? false);
        }
        set
        {
            _db.Write(model => model.UseFolderNameAsTitle = value);
            _db.Save();
        }
    }

    public static List<string> EnabledFonts
    {
        get
        {
            return _db.Read(model =>
            {
                List<string> fonts = [];
                if (model.EnabledFonts is not null)
                {
                    foreach (string? font in model.EnabledFonts)
                    {
                        if (!string.IsNullOrEmpty(font))
                        {
                            fonts.Add(font);
                        }
                    }
                }
                return fonts;
            });
        }
        set
        {
            _db.Write(model => model.EnabledFonts = [.. value]);
            _db.Save();
        }
    }

    public static List<string> MediaFolders
    {
        get
        {
            return _db.Read(model =>
            {
                List<string> folders = [];
                if (model.MediaFolders is not null)
                {
                    foreach (string? folder in model.MediaFolders)
                    {
                        if (!string.IsNullOrEmpty(folder))
                        {
                            folders.Add(folder);
                        }
                    }
                }
                return folders;
            });
        }
    }

    public static int MediaShuffleRandomSeed
    {
        get
        {
            return _db.Read(model => model.MediaShuffleRandomSeed ?? 0);
        }
        set
        {
            _db.Write(model => model.MediaShuffleRandomSeed = value);
            _db.Save();
        }
    }

    public static AppearanceSetting Theme
    {
        get
        {
            return _db.Read(model =>
            {
                int? theme = model.Theme;
                if (theme is not null && Enum.IsDefined(typeof(AppearanceSetting), theme))
                {
                    return (AppearanceSetting)theme;
                }
                return AppearanceSetting.UseSystemSetting;
            });
        }
        set
        {
            _db.Write(model => model.Theme = (int)value);
            _db.Save();
        }
    }

    //
    // Setters
    //

    public static void Reset()
    {
        JsonModel newModel = new();
        _db.Read(model =>
        {
            newModel.MediaFolders = model.MediaFolders;
        });

        _db.Write(newModel);

        _enableSMTCChangedLiveData.Emit(true);
        _keepScreenOnBehaviorChangeLiveData.Emit(true);
        _keyboardShortcutsChangedLiveData.Emit(true);
        Language = Language; // Language config needs to be applied immediately to take effect on next launch
    }

    public static void AddMediaFolder(string folderPath)
    {
        bool updated = _db.Write(m =>
        {
            m.MediaFolders ??= [];
            for (int i = m.MediaFolders.Count - 1; i >= 0; i--)
            {
                string? oldPath = m.MediaFolders[i];
                if (string.IsNullOrEmpty(oldPath))
                {
                    m.MediaFolders.RemoveAt(i);
                    continue;
                }
                if (StringUtils.FolderContain(oldPath, folderPath))
                {
                    return false;
                }
                if (StringUtils.FolderContain(folderPath, oldPath))
                {
                    m.MediaFolders.RemoveAt(i);
                }
            }
            m.MediaFolders.Add(folderPath);
            return true;
        });

        if (updated)
        {
            _db.Save();
        }
    }

    public static void RemoveMediaFolder(string folderPath)
    {
        bool updated = _db.Write(m =>
        {
            m.MediaFolders ??= [];
            return m.MediaFolders.Remove(folderPath);
        });

        if (updated)
        {
            _db.Save();
        }
    }

    //
    // Helpers
    //

    private static string ConvertCloseLastTabBehaviorToJson(CloseLastTabBehaviorEnum behavior)
    {
        return behavior switch
        {
            CloseLastTabBehaviorEnum.CloseWindow => "CloseWindow",
            CloseLastTabBehaviorEnum.OpenHomePage => "OpenHomePage",
            _ => "CloseWindow",
        };
    }

    private static CloseLastTabBehaviorEnum ConvertCloseLastTabBehaviorFromJson(string? behavior)
    {
        return behavior switch
        {
            "CloseWindow" => CloseLastTabBehaviorEnum.CloseWindow,
            "OpenHomePage" => CloseLastTabBehaviorEnum.OpenHomePage,
            _ => CloseLastTabBehaviorEnum.CloseWindow,
        };
    }

    private static string ConvertReleaseDateFormatToJson(ReleaseDateFormatEnum format)
    {
        return format switch
        {
            ReleaseDateFormatEnum.Long => ReleaseDateFormatEnumExt.RELEASE_DATE_FORMAT_LONG,
            ReleaseDateFormatEnum.Year => ReleaseDateFormatEnumExt.RELEASE_DATE_FORMAT_YEAR,
            _ => ReleaseDateFormatEnumExt.RELEASE_DATE_FORMAT_SHORT,
        };
    }

    private static ReleaseDateFormatEnum ConvertReleaseDateFormatFromJson(string? format)
    {
        return format switch
        {
            ReleaseDateFormatEnumExt.RELEASE_DATE_FORMAT_LONG => ReleaseDateFormatEnum.Long,
            ReleaseDateFormatEnumExt.RELEASE_DATE_FORMAT_YEAR => ReleaseDateFormatEnum.Year,
            _ => ReleaseDateFormatEnum.Short,
        };
    }

    private static string ConvertOpenItemBehaviorToJson(OpenItemBehaviorEnum behavior)
    {
        return behavior switch
        {
            OpenItemBehaviorEnum.OpenInCurrentTab => "OpenInCurrentTab",
            OpenItemBehaviorEnum.OpenInNewTab => "OpenInNewTab",
            OpenItemBehaviorEnum.OpenInLastActiveTab => "OpenInLastActiveTab",
            _ => "OpenInLastActiveTab",
        };
    }

    private static OpenItemBehaviorEnum ConvertOpenItemBehaviorFromJson(string? behavior, OpenItemBehaviorEnum defaultValue)
    {
        return behavior switch
        {
            "OpenInCurrentTab" => OpenItemBehaviorEnum.OpenInCurrentTab,
            "OpenInNewTab" => OpenItemBehaviorEnum.OpenInNewTab,
            "OpenInLastActiveTab" => OpenItemBehaviorEnum.OpenInLastActiveTab,
            _ => defaultValue,
        };
    }

    private static string ConvertKeepScreenOnBehaviorToJson(KeepScreenOnBehaviorEnum behavior)
    {
        return behavior switch
        {
            KeepScreenOnBehaviorEnum.Never => "Never",
            KeepScreenOnBehaviorEnum.Always => "Always",
            KeepScreenOnBehaviorEnum.WhilePlaying => "WhilePlaying",
            KeepScreenOnBehaviorEnum.WhilePlayingVideos => "WhilePlayingVideos",
            _ => "WhilePlayingVideos",
        };
    }

    private static KeepScreenOnBehaviorEnum ConvertKeepScreenOnBehaviorFromJson(string? behavior)
    {
        return behavior switch
        {
            "Never" => KeepScreenOnBehaviorEnum.Never,
            "Always" => KeepScreenOnBehaviorEnum.Always,
            "WhilePlaying" => KeepScreenOnBehaviorEnum.WhilePlaying,
            "WhilePlayingVideos" => KeepScreenOnBehaviorEnum.WhilePlayingVideos,
            _ => KeepScreenOnBehaviorEnum.WhilePlayingVideos,
        };
    }

    private static string ConvertRepeatModeToJson(RepeatMode repeatMode)
    {
        return repeatMode switch
        {
            RepeatMode.All => "All",
            RepeatMode.One => "One",
            _ => "Off",
        };
    }

    private static RepeatMode ConvertRepeatModeFromJson(string? repeatMode)
    {
        return repeatMode switch
        {
            "All" => RepeatMode.All,
            "One" => RepeatMode.One,
            _ => RepeatMode.Off,
        };
    }

    private static string ConvertAppBackgroundToJson(AppBackgroundEnum background)
    {
        return background switch
        {
            AppBackgroundEnum.None => "None",
            AppBackgroundEnum.Acrylic => "Acrylic",
            AppBackgroundEnum.Mica => "Mica",
            AppBackgroundEnum.MicaAlt => "MicaAlt",
            _ => "None",
        };
    }

    private static AppBackgroundEnum ConvertAppBackgroundFromJson(string? background)
    {
        return background switch
        {
            "None" => AppBackgroundEnum.None,
            "Acrylic" => AppBackgroundEnum.Acrylic,
            "Mica" => AppBackgroundEnum.Mica,
            "MicaAlt" => AppBackgroundEnum.MicaAlt,
            _ => AppBackgroundEnum.None,
        };
    }

    //
    // Types
    //

    private class JsonDatabase : JsonDatabase<JsonModel>
    {
        public JsonDatabase() : base(new SimpleConfigDatabaseLayer("Settings.json")) { }

        protected override JsonModel InitializeModel(JsonModel? model)
        {
            model ??= new();
            return model;
        }
    }

    public enum CloseLastTabBehaviorEnum
    {
        CloseWindow,
        OpenHomePage,
    }

    public enum OpenItemBehaviorEnum
    {
        OpenInCurrentTab,
        OpenInNewTab,
        OpenInLastActiveTab,
    }

    public enum KeepScreenOnBehaviorEnum
    {
        Never,
        Always,
        WhilePlaying,
        WhilePlayingVideos,
    }

    public enum AppearanceSetting
    {
        Light,
        Dark,
        UseSystemSetting,
        None
    }

    public enum AppBackgroundEnum
    {
        None,
        Acrylic,
        Mica,
        MicaAlt,
    }

    public class KeyboardShortcutJsonModel
    {
        [JsonPropertyName("Action")]
        public string? Action { get; set; }

        [JsonPropertyName("Key")]
        public string? Key { get; set; }

        [JsonPropertyName("Modifiers")]
        public string? Modifiers { get; set; }
    }

    public class JsonModel
    {
        [JsonPropertyName("AutoDetectCollections")]
        public bool? AutoDetectCollections { get; set; }

        [JsonPropertyName("AutoPlayNext")]
        public bool? AutoPlayNext { get; set; }

        [JsonPropertyName("AutoPlayOnOpen")]
        public bool? AutoPlayOnOpen { get; set; }

        [JsonPropertyName("AutoPlayOnOpenExceptAppLaunch")]
        public bool? AutoPlayOnOpenExceptAppLaunch { get; set; }

        [JsonPropertyName("PauseOnLeaveTab")]
        public bool? PauseOnLeaveTab { get; set; }

        [JsonPropertyName("AutoSwitch")]
        public bool? AutoSwitch { get; set; }

        [JsonPropertyName("AutoToggleOverlaysOnCursor")]
        public bool? AutoToggleOverlaysOnCursor { get; set; }

        [JsonPropertyName("Background")]
        public string? Background { get; set; }

        [JsonPropertyName("CloseLastTabBehavior")]
        public string? CloseLastTabBehavior { get; set; }

        [JsonPropertyName("DefaultLinks")]
        public LinksModel.JsonModel? DefaultLinks { get; set; }

        [JsonPropertyName("DefaultReleaseDateFormat")]
        public string? DefaultReleaseDateFormat { get; set; }

        [JsonPropertyName("EnabledFonts")]
        public List<string?>? EnabledFonts { get; set; }

        [JsonPropertyName("MediaFolders")]
        public List<string?>? MediaFolders { get; set; }

        [JsonPropertyName("MediaShuffleRandomSeed")]
        public int? MediaShuffleRandomSeed { get; set; }

        [JsonPropertyName("KeepScreenOnBehavior")]
        public string? KeepScreenOnBehavior { get; set; }

        [JsonPropertyName("KeyboardShortcuts")]
        public List<KeyboardShortcutJsonModel?>? KeyboardShortcuts { get; set; }

        [JsonPropertyName("ImageMemoryCacheCapacity")]
        public long? ImageMemoryCacheCapacity { get; set; }

        [JsonPropertyName("OpenMediaDefaultBehavior")]
        public string? OpenMediaDefaultBehavior { get; set; }

        [JsonPropertyName("OpenCollectionDefaultBehavior")]
        public string? OpenCollectionDefaultBehavior { get; set; }

        [JsonPropertyName("Language")]
        public string? Language { get; set; }

        [JsonPropertyName("PlaybackDefaultRepeatMode")]
        public string? PlaybackDefaultRepeatMode { get; set; }

        [JsonPropertyName("PlaybackDefaultShuffle")]
        public bool? PlaybackDefaultShuffle { get; set; }

        [JsonPropertyName("DefaultPlayerSettingPresetKey")]
        public string? DefaultPlayerSettingPresetKey { get; set; }

        [JsonPropertyName("PlayerSettingPresets")]
        public Dictionary<string, PresetJsonModel<PlayerPresetSettingsModel.JsonModel>?>? PlayerSettingPresets { get; set; }

        [JsonPropertyName("DefaultVideoSettingPresetKey")]
        public string? DefaultVideoSettingPresetKey { get; set; }

        [JsonPropertyName("VideoSettingPresets")]
        public Dictionary<string, PresetJsonModel<VideoSettingsModel.JsonModel>?>? VideoSettingPresets { get; set; }

        [JsonPropertyName("DefaultAudioSettingPresetKey")]
        public string? DefaultAudioSettingPresetKey { get; set; }

        [JsonPropertyName("AudioSettingPresets")]
        public Dictionary<string, PresetJsonModel<AudioSettingsModel.JsonModel>?>? AudioSettingPresets { get; set; }

        [JsonPropertyName("DefaultSubtitleSettingPresetKey")]
        public string? DefaultSubtitleSettingPresetKey { get; set; }

        [JsonPropertyName("SubtitleSettingPresets")]
        public Dictionary<string, PresetJsonModel<SubtitleSettingsModel.JsonModel>?>? SubtitleSettingPresets { get; set; }

        [JsonPropertyName("PlayerMuted")]
        public bool? PlayerMuted { get; set; }

        [JsonPropertyName("PlayerVolume")]
        public double? PlayerVolume { get; set; }

        [JsonPropertyName("PreciseSeeking")]
        public bool? PreciseSeeking { get; set; }

        [JsonPropertyName("SeekForwardSeconds")]
        public double? SeekForwardSeconds { get; set; }

        [JsonPropertyName("SeekBackwardSeconds")]
        public double? SeekBackwardSeconds { get; set; }

        [JsonPropertyName("VolumeUpPercent")]
        public double? VolumeUpPercent { get; set; }

        [JsonPropertyName("VolumeDownPercent")]
        public double? VolumeDownPercent { get; set; }

        [JsonPropertyName("ZoomInStep")]
        public double? ZoomInStep { get; set; }

        [JsonPropertyName("ZoomOutStep")]
        public double? ZoomOutStep { get; set; }

        [JsonPropertyName("FastForwardSpeed")]
        public double? FastForwardSpeed { get; set; }

        [JsonPropertyName("SyncVideoForwardStep")]
        public double? SyncVideoForwardStep { get; set; }

        [JsonPropertyName("SyncVideoBackwardStep")]
        public double? SyncVideoBackwardStep { get; set; }

        [JsonPropertyName("SyncAudioForwardStep")]
        public double? SyncAudioForwardStep { get; set; }

        [JsonPropertyName("SyncAudioBackwardStep")]
        public double? SyncAudioBackwardStep { get; set; }

        [JsonPropertyName("SyncSubtitleForwardStep")]
        public double? SyncSubtitleForwardStep { get; set; }

        [JsonPropertyName("SyncSubtitleBackwardStep")]
        public double? SyncSubtitleBackwardStep { get; set; }

        [JsonPropertyName("IncreaseSubtitleFontSizeStep")]
        public double? IncreaseSubtitleFontSizeStep { get; set; }

        [JsonPropertyName("DecreaseSubtitleFontSizeStep")]
        public double? DecreaseSubtitleFontSizeStep { get; set; }

        [JsonPropertyName("VideoPanStep")]
        public double? VideoPanStep { get; set; }

        [JsonPropertyName("SubtitlePanStep")]
        public double? SubtitlePanStep { get; set; }

        [JsonPropertyName("ReadAhead")]
        public int? ReadAhead { get; set; }

        [JsonPropertyName("FrameQueueCapacity")]
        public int? FrameQueueCapacity { get; set; }

        [JsonPropertyName("SubtitleMemoryCacheCapacity")]
        public long? SubtitleMemoryCacheCapacity { get; set; }

        [JsonPropertyName("PromptBeforeRemovingMedia")]
        public bool? PromptBeforeRemovingMedia { get; set; }

        [JsonPropertyName("RatingPercentageEnabled")]
        public bool? RatingPercentageEnabled { get; set; }

        [JsonPropertyName("RemoveUnreachableMedia")]
        public bool? RemoveUnreachableMedia { get; set; }

        [JsonPropertyName("RestoreLastPlaybackPosition")]
        public bool? RestoreLastPlaybackPosition { get; set; }

        [JsonPropertyName("EnableSMTC")]
        public bool? EnableSMTC { get; set; }

        [JsonPropertyName("RestoreWindowState")]
        public bool? RestoreWindowState { get; set; }

        [JsonPropertyName("SendUsageData")]
        public bool? SendUsageData { get; set; }

        [JsonPropertyName("SaveBrowsingHistory")]
        public bool? SaveBrowsingHistory { get; set; }

        [JsonPropertyName("ScanOnLaunch")]
        public bool? ScanOnLaunch { get; set; }

        [JsonPropertyName("Theme")]
        public int? Theme { get; set; }

        [JsonPropertyName("UseFolderNameAsTitle")]
        public bool? UseFolderNameAsTitle { get; set; }
    }
}
