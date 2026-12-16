// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

using SinePlayer.Common.BaseUI;
using SinePlayer.Common.BaseUI.PageAbilities;
using SinePlayer.Common.Constants;
using SinePlayer.Common.Localization;
using SinePlayer.Common.Playback.Core;
using SinePlayer.Common.Storage;
using SinePlayer.Core.Common.Lifecycle;
using SinePlayer.Core.Common.Utils;
using SinePlayer.Core.Playback.Abstractions;
using SinePlayer.Core.Playback.Abstractions.Info;
using SinePlayer.Core.Playback.Abstractions.Render;
using SinePlayer.Core.Playback.Abstractions.Source;
using SinePlayer.Core.Playback.Backends.Remix;
using SinePlayer.Core.Playback.Hosting;
using SinePlayer.Core.Playback.Subtitle;
using SinePlayer.Data.Database;
using SinePlayer.Data.Models.Media;
using SinePlayer.Data.Models.Misc;
using SinePlayer.Helpers.MenuFlyoutHelpers;
using SinePlayer.Helpers.Misc;
using SinePlayer.Views.Dialogs.EditPlayerSettingPreset;

using Windows.UI;
using Windows.UI.Text;

namespace SinePlayer.UserControls.PlayerSettings;

internal sealed partial class PlayerSettingsPanel : BaseUserControl
{
    #region Constructor

    private const char SectionPathSeparator = '/';
    private const char CollapsedSectionsSeparator = ';';

    private const string EmptyValues = "{}";

    private const int MaximumMixLevel = 200;

    private static readonly double[] SubtitleFontSizePresets = [16.0, 20.0, 24.0, 28.0, 32.0, 36.0, 40.0, 48.0, 56.0, 64.0, 72.0];

    public delegate void DataChangedEventHandler();
    public event DataChangedEventHandler? DataChanged;

    public PlayerSettingsPanelViewModel ViewModel { get; } = new();
    public bool ActionInProgress { get; private set; } = false;

    private IMainWindowAbility? _windowAbility;
    private MediaModel? _media;
    private PlayerSession? _session;
    private readonly PlayerSettingsModel _mediaSettings = new();
    private readonly PlayerSettingsModel _defaultSettings = new();
    private PlayerSettingsModel? _presetSettings;

    public PlayerSettingsPanel()
    {
        InitializeComponent();

        _categories.Add(_playerCategory = new()
        {
            Get = settings => settings.Player,
            Set = (settings, value) =>
            {
                if (value is PlayerPresetSettingsModel playerSettings)
                {
                    settings.Player = playerSettings;
                }
            },
        });
        _categories.Add(_videoCategory = new()
        {
            Get = settings => settings.Video,
            Set = (settings, value) =>
            {
                if (value is VideoSettingsModel videoSettings)
                {
                    settings.Video = videoSettings;
                }
            },
        });
        _categories.Add(_audioCategory = new()
        {
            Get = settings => settings.Audio,
            Set = (settings, value) =>
            {
                if (value is AudioSettingsModel audioSettings)
                {
                    settings.Audio = audioSettings;
                }
            },
        });
        _categories.Add(_subtitleCategory = new()
        {
            Get = settings => settings.Subtitle,
            Set = (settings, value) =>
            {
                if (value is SubtitleSettingsModel subtitleSettings)
                {
                    settings.Subtitle = subtitleSettings;
                }
            },
        });

        _tabs.Add(_generalTab = new() { Key = "General", Item = SelectorBarItemGeneral, Content = GeneralSettingsGrid, Category = _playerCategory });
        _tabs.Add(_videoTab = new() { Key = "Video", Item = SelectorBarItemVideo, Content = VideoSettingsGrid, Category = _videoCategory });
        _tabs.Add(_audioTab = new() { Key = "Audio", Item = SelectorBarItemAudio, Content = AudioSettingsGrid, Category = _audioCategory });
        _tabs.Add(_subtitleTab = new() { Key = "Subtitle", Item = SelectorBarItemSubtitle, Content = SubtitleSettingsGrid, Category = _subtitleCategory });
        _activeTab = _videoTab;

        Loaded += PlayerSettingsPanel_LoadedOrUnloaded;
        Unloaded += PlayerSettingsPanel_LoadedOrUnloaded;

        string selectedTab = AppDB.MainRegistry.CreateKey(RegistryNames.STATE).GetValueOrDefault(RegistryNames.StateKey.SELECTED_PLAYER_SETTINGS_TAB, string.Empty);
        SettingsTab? tab = _tabs.Find(candidate => string.Equals(candidate.Key, selectedTab, StringComparison.Ordinal));
        SettingsTabSelectorBar.SelectedItem = (tab ?? _videoTab).Item;

        RestoreSectionStates();
    }

    #endregion

    #region Public API

    public PlayerSettingsModel Settings => _mediaSettings;

    public void Initialize(IMainWindowAbility windowAbility)
    {
        _windowAbility = windowAbility;
    }

    public void SetMedia(MediaModel media, PlayerSession? session)
    {
        AttachSession(session);

        if (_media != media)
        {
            _media = media;
            LoadTrackScopes();
            RefreshScopeComboBox();
            LoadSettings();
            UpdateUI();
            DispatchDataChangeEvent();
        }
    }

    public void ApplyPlayer(Action<PlayerPresetSettingsModel> change)
    {
        if (_updatingUI || _media is not { } media)
        {
            return;
        }

        change(_mediaSettings.Player);
        PlayerSettingsStore.SetPlayerRecord(media, _mediaSettings.Player.ToRecordJson());
        _presetSettings = LoadPresetSettings(_mediaSettings);
        DispatchDataChangeEvent();
        UpdateUI();
    }

    public void ApplyVideo(Action<VideoSettingsModel> change)
    {
        ApplyStream(_videoCategory, change);
    }

    public void ApplyAudio(Action<AudioSettingsModel> change)
    {
        ApplyStream(_audioCategory, change);
    }

    public void ApplySubtitle(Action<SubtitleSettingsModel> change)
    {
        ApplyStream(_subtitleCategory, change);
    }

    public bool NavigateTo(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string[] segments = path.Split(SectionPathSeparator);
        SettingsTab? tab = _tabs.Find(candidate => string.Equals(candidate.Key, segments[0], StringComparison.Ordinal));
        if (tab is null)
        {
            return false;
        }

        StackPanel tabPanel = tab.Content;
        List<PlayerSettingsSection> chain = [];
        IEnumerable<object> container = tabPanel.Children;
        for (int i = 1; i < segments.Length; i++)
        {
            PlayerSettingsSection? found = null;
            foreach (object child in container)
            {
                if (child is PlayerSettingsSection section && string.Equals(section.SectionKey, segments[i], StringComparison.Ordinal))
                {
                    found = section;
                    break;
                }
            }

            if (found is null)
            {
                return false;
            }

            chain.Add(found);
            container = found.SectionChildren;
        }

        SettingsTabSelectorBar.SelectedItem = tab.Item;

        if (chain.Count == 0)
        {
            return true;
        }

        foreach (PlayerSettingsSection section in chain)
        {
            section.IsExpanded = true;
        }

        PlayerSettingsSection target = chain[^1];
        DispatcherQueue.TryEnqueue(() => target.StartBringIntoView(new BringIntoViewOptions
        {
            VerticalAlignmentRatio = 0.0,
        }));

        return true;
    }

    #endregion

    #region Lifecycle

    protected override void OnResume()
    {
        base.OnResume();
        ObserveData();
    }

    private void PlayerSettingsPanel_LoadedOrUnloaded(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            AttachSession(_session);
            RefreshTracks();
        }
        else
        {
            DetachSessionEvents();
        }
    }

    private void ObserveData()
    {
        ObserveOptions options = new()
        {
            PublishBehavior = LiveDataPublishBehavior.ResumeOnly,
        };
        ObserveOptions stickyOptions = new()
        {
            Sticky = true,
            PublishBehavior = LiveDataPublishBehavior.ResumeOnly,
        };

        ViewModel.SettingsChangedLiveData.Observe(this, _ =>
        {
            UpdateUI();
            DispatchDataChangeEvent();
        }, options);

        SubtitleFontFolder.RequestFontSnapshot();
        SubtitleFontFolder.FontsChangedLiveData.Observe(this, _ =>
        {
            if (_media is not null)
            {
                UpdateUI();
            }
        }, stickyOptions);
    }

    #endregion

    #region Tab UI

    private readonly List<SettingsCategory> _categories = [];
    private readonly SettingsCategory _playerCategory;
    private readonly SettingsCategory _videoCategory;
    private readonly SettingsCategory _audioCategory;
    private readonly SettingsCategory _subtitleCategory;

    private readonly List<SettingsTab> _tabs = [];
    private readonly SettingsTab _generalTab;
    private readonly SettingsTab _videoTab;
    private readonly SettingsTab _audioTab;
    private readonly SettingsTab _subtitleTab;
    private SettingsTab _activeTab;

    private void SelectorBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        SettingsTab? selectedTab = _tabs.Find(candidate => candidate.Item == sender.SelectedItem);
        if (selectedTab is null)
        {
            return;
        }

        _activeTab = selectedTab;

        foreach (SettingsTab tab in _tabs)
        {
            tab.Content.Visibility = tab == selectedTab ? Visibility.Visible : Visibility.Collapsed;
        }

        TrackScopeRow.Visibility = KindOf(selectedTab.Category) is null ? Visibility.Collapsed : Visibility.Visible;

        AppDB.MainRegistry.CreateKey(RegistryNames.STATE).Set(RegistryNames.StateKey.SELECTED_PLAYER_SETTINGS_TAB, selectedTab.Key);

        if (_media is not null)
        {
            RefreshScopeComboBox();
            UpdateUI();
        }
    }

    #endregion

    #region Preset UI

    private async void EditPresetButton_Click(object sender, RoutedEventArgs e)
    {
        IMainWindowAbility? windowAbility = _windowAbility;
        if (_media is null || windowAbility is null)
        {
            return;
        }

        PresetSettingsModel settings = ActiveSettings();
        string presetKey = settings.PresetKey;

        ActionInProgress = true;
        try
        {
            var dialog = new EditPlayerSettingPresetDialog(settings);
            await dialog.ShowAsync(windowAbility.WindowId);
        }
        finally
        {
            ActionInProgress = false;
        }

        if (settings.PresetKey != presetKey)
        {
            // The dialog moved these settings onto a preset it created, so this scope follows it from now on.
            SaveCategory(_activeTab.Category);
        }

        LoadSettings();
        UpdateUI();
        DispatchDataChangeEvent();
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        SettingsCategory category = _activeTab.Category;
        PresetSettingsModel current = category.Get(_mediaSettings);
        category.Set(_mediaSettings, KeepPreset(current, current.CreateDefault()));

        SaveCategory(_activeTab.Category);
        NotifySettingsChanged();
    }

    private MenuFlyout CreatePresetContextMenu()
    {
        List<Tuple<string, string>> presets = [];
        foreach ((string key, string name) in ActiveSettings().ListPresets())
        {
            presets.Add(new Tuple<string, string>(name, key));
        }

        if (presets.Count == 0)
        {
            presets.Add(new Tuple<string, string>(StringResource.Default, PresetSettingsModel.PRESET_KEY_DEFAULT));
        }

        presets.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Item1, b.Item1));
        presets.Add(new Tuple<string, string>(StringResource.Custom, PresetSettingsModel.PRESET_KEY_CUSTOM));

        List<BaseMenuFlyoutItemModel> items = [];
        foreach (Tuple<string, string> preset in presets)
        {
            string presetKey = preset.Item2;
            items.Add(new ToggleMenuFlyoutItemModel()
            {
                Text = preset.Item1,
                IsChecked = ActiveSettings().PresetKey == presetKey,
                Click = () => ApplyPreset(presetKey),
            });
        }

        var flyout = new MenuFlyout();
        foreach (BaseMenuFlyoutItemModel item in items)
        {
            flyout.Items.Add(item.CreateMenuFlyoutItem());
        }

        return flyout;
    }

    private void ApplyPreset(string presetKey)
    {
        SettingsCategory category = _activeTab.Category;
        PresetSettingsModel current = category.Get(_mediaSettings);

        PresetSettingsModel settings;
        if (presetKey == PresetSettingsModel.PRESET_KEY_CUSTOM)
        {
            current.PresetKey = presetKey;
            current.PresetName = StringResourceProvider.Instance.Custom;
            settings = current;
        }
        else
        {
            settings = current.FindPreset(presetKey) ?? WithPresetKey(current.CreateDefault(), presetKey);
        }

        category.Set(_mediaSettings, settings);
        SaveCategory(_activeTab.Category);
        DispatchDataChangeEvent();
        UpdateUI();
    }

    #endregion

    #region Section UI

    private void RestoreSectionStates()
    {
        string collapsed = AppDB.MainRegistry.CreateKey(RegistryNames.STATE).GetValueOrDefault(RegistryNames.StateKey.PLAYER_SETTINGS_COLLAPSED_SECTIONS, string.Empty);
        HashSet<string> collapsedPaths = [.. collapsed.Split(CollapsedSectionsSeparator, StringSplitOptions.RemoveEmptyEntries)];

        foreach ((string sectionPath, PlayerSettingsSection section) in EnumerateSections())
        {
            section.IsExpanded = !collapsedPaths.Contains(sectionPath);
            section.ExpandedChanged += Section_ExpandedChanged;
        }
    }

    private void Section_ExpandedChanged(PlayerSettingsSection section, bool isExpanded)
    {
        List<string> collapsed = [];
        foreach ((string sectionPath, PlayerSettingsSection candidate) in EnumerateSections())
        {
            if (!candidate.IsExpanded)
            {
                collapsed.Add(sectionPath);
            }
        }

        AppDB.MainRegistry.CreateKey(RegistryNames.STATE).Set(RegistryNames.StateKey.PLAYER_SETTINGS_COLLAPSED_SECTIONS, string.Join(CollapsedSectionsSeparator, collapsed));
    }

    private IEnumerable<(string Path, PlayerSettingsSection Section)> EnumerateSections()
    {
        foreach ((string Tab, StackPanel Panel) tab in (ValueTuple<string, StackPanel>[])[
            ("Video", VideoSettingsGrid),
            ("Audio", AudioSettingsGrid),
            ("Subtitle", SubtitleSettingsGrid)])
        {
            foreach ((string Path, PlayerSettingsSection Section) item in EnumerateSections(tab.Panel.Children))
            {
                yield return ($"{tab.Tab}{SectionPathSeparator}{item.Path}", item.Section);
            }
        }
    }

    private static IEnumerable<(string Path, PlayerSettingsSection Section)> EnumerateSections(IEnumerable<object> children)
    {
        foreach (object child in children)
        {
            if (child is not PlayerSettingsSection section || string.IsNullOrEmpty(section.SectionKey))
            {
                continue;
            }

            yield return (section.SectionKey, section);

            foreach ((string Path, PlayerSettingsSection Section) nested in EnumerateSections(section.SectionChildren))
            {
                yield return ($"{section.SectionKey}{SectionPathSeparator}{nested.Path}", nested.Section);
            }
        }
    }

    #endregion

    #region Track selection UI

    private readonly Dictionary<MediaStreamKind, TrackIdentityModel> _trackScopes = [];

    private MediaStreamKind? KindOf(SettingsCategory category)
    {
        if (category == _videoCategory)
        {
            return MediaStreamKind.Video;
        }

        if (category == _audioCategory)
        {
            return MediaStreamKind.Audio;
        }

        if (category == _subtitleCategory)
        {
            return MediaStreamKind.Subtitle;
        }

        // Other settings are not configured per media stream.
        return null;
    }

    private TrackIdentityModel? TrackOf(MediaStreamKind kind)
    {
        return _trackScopes.TryGetValue(kind, out TrackIdentityModel? track) ? track : null;
    }

    private void LoadTrackScopes()
    {
        _trackScopes.Clear();
        if (_media is not { } media)
        {
            return;
        }

        foreach (SettingsCategory category in _categories)
        {
            if (KindOf(category) is { } kind && PlayerSettingsStore.GetStreamTrackScope(media, kind) is { } track)
            {
                _trackScopes[kind] = track;
            }
        }
    }

    private void SetTrack(MediaStreamKind kind, TrackIdentityModel? track)
    {
        if (track is null)
        {
            _trackScopes.Remove(kind);
        }
        else
        {
            _trackScopes[kind] = track;
        }

        if (_media is { } media)
        {
            PlayerSettingsStore.SetStreamTrackScope(media, kind, track);
        }
    }

    private void RefreshScopeComboBox()
    {
        _updatingUI = true;
        try
        {
            TrackScopeComboBox.Items.Clear();
            if (KindOf(_activeTab.Category) is not { } kind)
            {
                return;
            }

            TrackIdentityModel? selected = TrackOf(kind);
            bool exists = selected is null;

            TrackScopeComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.Global, Tag = null });

            IReadOnlyList<(MediaSource Source, MediaStreamInfo Stream)> tracks = _session?.SelectedTracks(kind) ?? [];
            foreach ((MediaSource source, MediaStreamInfo stream) in tracks)
            {
                var track = TrackIdentityModel.From(stream, source.Locator.Value);
                TrackScopeComboBox.Items.Add(new ComboBoxItem { Content = MediaStreamLabel.Describe(stream, source), Tag = track });
                exists = exists || track.Equals(selected);
            }

            if (!exists && tracks.Count > 0)
            {
                SetTrack(kind, null);
                selected = null;
            }

            TrackScopeComboBox.SelectedIndex = IndexOfScope(selected);
        }
        finally
        {
            _updatingUI = false;
        }
    }

    private int IndexOfScope(TrackIdentityModel? track)
    {
        for (int i = 0; i < TrackScopeComboBox.Items.Count; i++)
        {
            if (TrackScopeComboBox.Items[i] is ComboBoxItem item && Equals(item.Tag, track))
            {
                return i;
            }
        }

        return 0;
    }

    private void ScopeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        if (sender is not ComboBox comboBox || KindOf(_activeTab.Category) is not { } kind)
        {
            return;
        }

        SetTrack(kind, (comboBox.SelectedItem as ComboBoxItem)?.Tag as TrackIdentityModel);
        LoadSettings();
        UpdateUI();
    }

    #endregion

    #region Settings UI

    private bool _updatingUI = false;
    private readonly List<MixSliderEntry> _mixSliders = [];
    private ChannelLayout? _mixLayout;
    private RemixLevelSet? _mixSet;
    private SubtitleFontSnapshot? _fontSnapshot;

    private void UpdateUI()
    {
        if (_updatingUI)
        {
            return;
        }

        _updatingUI = true;
        try
        {
            UpdateUIInternal();
        }
        finally
        {
            _updatingUI = false;
        }
    }

    private void UpdateUIInternal()
    {
        string GetLabel(string name, bool modified)
        {
            return modified ? name + " *" : name;
        }

        PlayerSettingsModel settings = _mediaSettings;
        PlayerSettingsModel presetSettings = _presetSettings ?? settings;

        {
            bool tabModified = false;

            {
                bool modified = settings.Player.Speed != presetSettings.Player.Speed;
                tabModified = tabModified || modified;
                UpdateGeneralSpeed(settings, presetSettings);
            }

            _playerCategory.IsModified = tabModified;
            ViewModel.GeneralTabTitle = GetLabel(StringResource.General, tabModified);
        }

        {
            bool tabModified = false;

            {
                bool modified = settings.Video.Sync != presetSettings.Video.Sync;
                tabModified = tabModified || modified;
                UpdateVideoSync(settings, presetSettings);
            }

            {
                bool modified = settings.Video.Decoder != presetSettings.Video.Decoder;
                tabModified = tabModified || modified;
                UpdateVideoDecoder(settings);
                ViewModel.VideoDecoderLabel = GetLabel(StringResource.Decoder, modified);
            }

            {
                bool modified = settings.Video.Renderer != presetSettings.Video.Renderer;
                tabModified = tabModified || modified;
                UpdateVideoRenderer(settings);
                ViewModel.VideoRendererLabel = GetLabel(StringResource.Renderer, modified);
            }

            {
                bool modified = settings.Video.PreferHardwareDecoding != presetSettings.Video.PreferHardwareDecoding;
                tabModified = tabModified || modified;
                UpdateVideoPreferHardwareDecoding(settings);
                ViewModel.VideoPreferHardwareDecodingLabel = GetLabel(StringResource.PreferHardwareDecoding, modified);
            }

            {
                bool modified = settings.Video.PreferHdr != presetSettings.Video.PreferHdr;
                tabModified = tabModified || modified;
                UpdateVideoPreferHdr(settings);
                ViewModel.VideoPreferHdrLabel = GetLabel(StringResource.PreferHdr, modified);
            }

            {
                bool modified = settings.Video.ResizeMode != presetSettings.Video.ResizeMode ||
                    settings.Video.AspectRatio != presetSettings.Video.AspectRatio;
                tabModified = tabModified || modified;
                UpdateVideoStretchMode(settings);
                ViewModel.VideoStretchModeLabel = GetLabel(StringResource.Scaling, modified);
            }

            {
                bool modified = settings.Video.RotationDegrees != presetSettings.Video.RotationDegrees;
                tabModified = tabModified || modified;
                UpdateVideoRotation(settings);
                ViewModel.VideoRotationLabel = GetLabel(StringResource.Rotation, modified);
            }

            {
                bool modified = settings.Video.Zoom != presetSettings.Video.Zoom;
                tabModified = tabModified || modified;
                UpdateVideoZoom(settings, presetSettings);
            }

            {
                bool modified = settings.Video.HorizontalStretch != presetSettings.Video.HorizontalStretch;
                tabModified = tabModified || modified;
                UpdateVideoHorizontalStretch(settings, presetSettings);
            }

            {
                bool modified = settings.Video.VerticalStretch != presetSettings.Video.VerticalStretch;
                tabModified = tabModified || modified;
                UpdateVideoVerticalStretch(settings, presetSettings);
            }

            {
                bool modified = settings.Video.PanX != presetSettings.Video.PanX;
                tabModified = tabModified || modified;
                UpdateVideoPanX(settings, presetSettings);
            }

            {
                bool modified = settings.Video.PanY != presetSettings.Video.PanY;
                tabModified = tabModified || modified;
                UpdateVideoPanY(settings, presetSettings);
            }

            {
                bool modified = settings.Video.FlipHorizontal != presetSettings.Video.FlipHorizontal;
                tabModified = tabModified || modified;
                UpdateVideoFlipHorizontal(settings);
                ViewModel.VideoFlipHorizontalLabel = GetLabel(StringResource.FlipHorizontally, modified);
            }

            {
                bool modified = settings.Video.FlipVertical != presetSettings.Video.FlipVertical;
                tabModified = tabModified || modified;
                UpdateVideoFlipVertical(settings);
                ViewModel.VideoFlipVerticalLabel = GetLabel(StringResource.FlipVertically, modified);
            }

            {
                bool modified = settings.Video.ScalingMode != presetSettings.Video.ScalingMode;
                tabModified = tabModified || modified;
                UpdateVideoInterpolation(settings);
                ViewModel.VideoInterpolationLabel = GetLabel(StringResource.ImageInterpolation, modified);
            }

            {
                bool modified = settings.Video.Brightness != presetSettings.Video.Brightness;
                tabModified = tabModified || modified;
                UpdateVideoBrightness(settings, presetSettings);
            }

            {
                bool modified = settings.Video.Contrast != presetSettings.Video.Contrast;
                tabModified = tabModified || modified;
                UpdateVideoContrast(settings, presetSettings);
            }

            {
                bool modified = settings.Video.Saturation != presetSettings.Video.Saturation;
                tabModified = tabModified || modified;
                UpdateVideoSaturation(settings, presetSettings);
            }

            {
                bool modified = settings.Video.Hue != presetSettings.Video.Hue;
                tabModified = tabModified || modified;
                UpdateVideoHue(settings, presetSettings);
            }

            _videoCategory.IsModified = tabModified;
            ViewModel.VideoTabTitle = GetLabel(StringResource.Video, tabModified);
        }

        {
            bool tabModified = false;

            {
                bool modified = settings.Audio.Sync != presetSettings.Audio.Sync;
                tabModified = tabModified || modified;
                UpdateAudioSync(settings, presetSettings);
            }

            {
                bool modified = settings.Audio.Decoder != presetSettings.Audio.Decoder;
                tabModified = tabModified || modified;
                UpdateAudioDecoder(settings);
                ViewModel.AudioDecoderLabel = GetLabel(StringResource.Decoder, modified);
            }

            {
                bool modified = settings.Audio.Renderer != presetSettings.Audio.Renderer;
                tabModified = tabModified || modified;
                UpdateAudioRenderer(settings);
                ViewModel.AudioRendererLabel = GetLabel(StringResource.Renderer, modified);
            }

            {
                UpdateMixSliders(settings.Audio, presetSettings.Audio);
                bool inverseModified = settings.Audio.InvertLeftAndRight != presetSettings.Audio.InvertLeftAndRight;
                UpdateMixInvertLeftAndRight(settings.Audio);
                ViewModel.MixInvertLeftAndRightLabel = GetLabel(StringResource.MixInvertLeftAndRight, inverseModified);

                bool modified = _mixSliders.Exists(entry => entry.Slider.Value != entry.Slider.RestoreValue)
                    || MixGainSlider.Value != MixGainSlider.RestoreValue
                    || MixPanSlider.Value != MixPanSlider.RestoreValue
                    || inverseModified;
                tabModified = tabModified || modified;
            }

            {
                bool modified = settings.Audio.StretchMethod != presetSettings.Audio.StretchMethod;
                tabModified = tabModified || modified;
                UpdateAudioStretchMethod(settings);
                ViewModel.AudioStretchMethodLabel = GetLabel(StringResource.StretchMethod, modified);
            }

            _audioCategory.IsModified = tabModified;
            ViewModel.AudioTabTitle = GetLabel(StringResource.Audio, tabModified);
        }

        {
            bool tabModified = false;

            {
                bool modified = settings.Subtitle.Sync != presetSettings.Subtitle.Sync;
                tabModified = tabModified || modified;
                UpdateSubtitleSync(settings, presetSettings);
            }

            {
                bool modified = settings.Subtitle.Decoder != presetSettings.Subtitle.Decoder;
                tabModified = tabModified || modified;
                UpdateSubtitleDecoder(settings);
                ViewModel.SubtitleDecoderLabel = GetLabel(StringResource.Decoder, modified);
            }

            {
                bool modified = settings.Subtitle.Renderer != presetSettings.Subtitle.Renderer;
                tabModified = tabModified || modified;
                UpdateSubtitleRenderer(settings);
                ViewModel.SubtitleRendererLabel = GetLabel(StringResource.Renderer, modified);
            }

            {
                bool modified = settings.Subtitle.Order != presetSettings.Subtitle.Order;
                tabModified = tabModified || modified;
                UpdateSubtitleOrder(settings, presetSettings);
            }

            {
                bool modified = settings.Subtitle.Zoom != presetSettings.Subtitle.Zoom;
                tabModified = tabModified || modified;
                UpdateSubtitleZoom(settings, presetSettings);
            }

            {
                bool modified = settings.Subtitle.PanX != presetSettings.Subtitle.PanX;
                tabModified = tabModified || modified;
                UpdateSubtitlePanX(settings, presetSettings);
            }

            {
                bool modified = settings.Subtitle.PanY != presetSettings.Subtitle.PanY;
                tabModified = tabModified || modified;
                UpdateSubtitlePanY(settings, presetSettings);
            }

            {
                bool modified = settings.Subtitle.Family != presetSettings.Subtitle.Family;
                tabModified = tabModified || modified;
                UpdateSubtitleFontFamily(settings);
                ViewModel.SubtitleFontFamilyLabel = GetLabel(StringResource.FontFamily, modified);
            }

            {
                bool modified = settings.Subtitle.Size != presetSettings.Subtitle.Size;
                tabModified = tabModified || modified;
                UpdateSubtitleFontSize(settings);
                ViewModel.SubtitleFontSizeLabel = GetLabel(StringResource.FontSize, modified);
            }

            {
                bool modified = settings.Subtitle.FixedSize != presetSettings.Subtitle.FixedSize;
                tabModified = tabModified || modified;
                UpdateSubtitleFixedSize(settings);
                ViewModel.SubtitleFixedSizeLabel = GetLabel(StringResource.FixedFontSize, modified);
            }

            {
                bool modified = settings.Subtitle.Style != presetSettings.Subtitle.Style;
                tabModified = tabModified || modified;
                UpdateSubtitleFontStyle(settings);
                ViewModel.SubtitleFontStyleLabel = GetLabel(StringResource.FontStyle, modified);
            }

            {
                bool modified = settings.Subtitle.Weight != presetSettings.Subtitle.Weight;
                tabModified = tabModified || modified;
                UpdateSubtitleFontWeight(settings);
                ViewModel.SubtitleFontWeightLabel = GetLabel(StringResource.FontWeight, modified);
            }

            {
                bool modified = !settings.Subtitle.FontColor.Equals(presetSettings.Subtitle.FontColor);
                tabModified = tabModified || modified;
                UpdateSubtitleFontColor(settings);
                ViewModel.SubtitleFontColorLabel = GetLabel(StringResource.FontColor, modified);
            }

            {
                bool modified = settings.Subtitle.TextAlignment != presetSettings.Subtitle.TextAlignment;
                tabModified = tabModified || modified;
                UpdateSubtitleTextAlignment(settings);
                ViewModel.SubtitleTextAlignmentLabel = GetLabel(StringResource.Alignment, modified);
            }

            {
                bool modified = settings.Subtitle.OutlineWidth != presetSettings.Subtitle.OutlineWidth;
                tabModified = tabModified || modified;
                UpdateSubtitleOutlineWidth(settings, presetSettings);
            }

            {
                bool modified = !settings.Subtitle.OutlineColor.Equals(presetSettings.Subtitle.OutlineColor);
                tabModified = tabModified || modified;
                UpdateSubtitleOutlineColor(settings);
                ViewModel.SubtitleOutlineColorLabel = GetLabel(StringResource.OutlineColor, modified);
            }

            {
                bool modified = settings.Subtitle.ShadowDistance != presetSettings.Subtitle.ShadowDistance;
                tabModified = tabModified || modified;
                UpdateSubtitleShadowDistance(settings, presetSettings);
            }

            {
                bool modified = !settings.Subtitle.ShadowColor.Equals(presetSettings.Subtitle.ShadowColor);
                tabModified = tabModified || modified;
                UpdateSubtitleShadowColor(settings);
                ViewModel.SubtitleShadowColorLabel = GetLabel(StringResource.ShadowColor, modified);
            }

            {
                bool modified = settings.Subtitle.ShadowEnabled != presetSettings.Subtitle.ShadowEnabled;
                tabModified = tabModified || modified;
                UpdateSubtitleShadowEnabled(settings);
                ViewModel.SubtitleShadowLabel = GetLabel(StringResource.Shadow, modified);
            }

            {
                bool modified = settings.Subtitle.Opacity != presetSettings.Subtitle.Opacity;
                tabModified = tabModified || modified;
                UpdateSubtitleOpacity(settings, presetSettings);
            }

            _subtitleCategory.IsModified = tabModified;
            ViewModel.SubtitleTabTitle = GetLabel(StringResource.Subtitle, tabModified);
        }

        SettingsCategory activeCategory = _activeTab.Category;
        PresetSettingsModel activeSettings = activeCategory.Get(_mediaSettings);

        PresetDropDownButton.Flyout = CreatePresetContextMenu();
        PresetDropDownButton.Content = GetLabel(
            activeSettings.PresetKey == PresetSettingsModel.PRESET_KEY_CUSTOM ?
                StringResourceProvider.Instance.Custom : activeSettings.PresetName,
            activeCategory.IsModified);
    }

    private void GeneralSpeedNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = GeneralSpeedNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = PlayerPresetSettingsModel.DefaultSpeed;
        }

        value = Math.Round(Math.Clamp(value, PlayerSession.MinimumPlaybackRate, PlayerSession.MaximumPlaybackRate), 2);
        if (value != GeneralSpeedNumberBox.Value)
        {
            GeneralSpeedNumberBox.Value = value;
        }

        if (Math.Abs(_mediaSettings.Player.Speed - value) > 0.001)
        {
            ApplyPlayer(settings => settings.Speed = value);
        }
    }

    private void UpdateGeneralSpeed(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        GeneralSpeedNumberBox.RestoreValue = presetSettings.Player.Speed;
        GeneralSpeedNumberBox.ResetValue = _defaultSettings.Player.Speed;

        double value = settings.Player.Speed;
        if (Math.Abs(GeneralSpeedNumberBox.Value - value) > 0.001)
        {
            GeneralSpeedNumberBox.Value = value;
        }
    }

    private void VideoSyncNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = VideoSyncNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = _mediaSettings.Video.Sync;
        }

        value = Math.Round(Math.Clamp(value, VideoSyncNumberBox.Minimum, VideoSyncNumberBox.Maximum), 1);
        if (value != VideoSyncNumberBox.Value)
        {
            VideoSyncNumberBox.Value = value;
        }

        if (Math.Abs(_mediaSettings.Video.Sync - value) > 0.001)
        {
            ApplyVideo(settings => settings.Sync = value);
        }
    }

    private void UpdateVideoSync(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        VideoSyncNumberBox.RestoreValue = presetSettings.Video.Sync;
        VideoSyncNumberBox.ResetValue = _defaultSettings.Video.Sync;

        double value = settings.Video.Sync;
        if (Math.Abs(VideoSyncNumberBox.Value - value) > 0.001)
        {
            VideoSyncNumberBox.Value = value;
        }
    }

    private void UpdateVideoDecoder(PlayerSettingsModel settings)
    {
        List<PlaybackComponentOption> options = [.. PlaybackComponents.GetVideoDecoderOptions()];
        PlaybackComponentOption choice = PlayerMenuCreator.EnsureChoice(options, settings.Video.Decoder);
        VideoDecoderDropDownButton.Flyout = CreateChoiceMenu(options, choice.Key, key =>
        {
            if (settings.Video.Decoder != key)
            {
                ApplyVideo(target => target.Decoder = key);
            }
        });
        VideoDecoderDropDownButton.Content = choice.Label;
    }

    private void UpdateVideoRenderer(PlayerSettingsModel settings)
    {
        List<PlaybackComponentOption> options = [.. PlaybackComponents.GetVideoRendererOptions()];
        PlaybackComponentOption choice = PlayerMenuCreator.EnsureChoice(options, settings.Video.Renderer);
        VideoRendererDropDownButton.Flyout = CreateChoiceMenu(options, choice.Key, key =>
        {
            if (settings.Video.Renderer != key)
            {
                ApplyVideo(target => target.Renderer = key);
            }
        });
        VideoRendererDropDownButton.Content = choice.Label;
    }

    private void VideoPreferHardwareDecodingToggleSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        bool value = ((ToggleSwitch)sender).IsOn;
        if (_mediaSettings.Video.PreferHardwareDecoding != value)
        {
            ApplyVideo(settings => settings.PreferHardwareDecoding = value);
        }
    }

    private void UpdateVideoPreferHardwareDecoding(PlayerSettingsModel settings)
    {
        VideoPreferHardwareDecodingToggleSwitch.IsOn = settings.Video.PreferHardwareDecoding;
    }

    private void VideoPreferHdrToggleSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        bool value = ((ToggleSwitch)sender).IsOn;
        if (_mediaSettings.Video.PreferHdr != value)
        {
            ApplyVideo(settings => settings.PreferHdr = value);
        }
    }

    private void UpdateVideoPreferHdr(PlayerSettingsModel settings)
    {
        VideoPreferHdrToggleSwitch.IsOn = settings.Video.PreferHdr;
    }

    private void UpdateVideoStretchMode(PlayerSettingsModel settings)
    {
        VideoStretchModeDropDownButton.Flyout = CreateMenu(PlayerMenuCreator.CreateStretchModeItems(settings.Video, ApplyVideo));
        VideoStretchModeDropDownButton.Content = PlayerMenuCreator.GetStretchModeLabel(settings.Video.ResizeMode, settings.Video.AspectRatio);
    }

    private void UpdateVideoRotation(PlayerSettingsModel settings)
    {
        List<PlaybackComponentOption> options = PlayerMenuCreator.GetRotationOptions();
        PlaybackComponentOption choice = PlayerMenuCreator.EnsureChoice(options, settings.Video.RotationDegrees.ToString(CultureInfo.InvariantCulture));
        VideoRotationDropDownButton.Flyout = CreateChoiceMenu(options, choice.Key, key =>
        {
            int degrees = int.Parse(key, CultureInfo.InvariantCulture);
            if (settings.Video.RotationDegrees != degrees)
            {
                ApplyVideo(target => target.RotationDegrees = degrees);
            }
        });
        VideoRotationDropDownButton.Content = choice.Label;
    }

    private void VideoZoomNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = VideoZoomNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = _mediaSettings.Video.Zoom;
        }

        value = Math.Round(Math.Clamp(value, VideoZoomNumberBox.Minimum, VideoZoomNumberBox.Maximum), 2);
        if (value != VideoZoomNumberBox.Value)
        {
            VideoZoomNumberBox.Value = value;
        }

        if (Math.Abs(_mediaSettings.Video.Zoom - value) > 0.001)
        {
            ApplyVideo(settings => settings.Zoom = value);
        }
    }

    private void UpdateVideoZoom(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        VideoZoomNumberBox.RestoreValue = presetSettings.Video.Zoom;
        VideoZoomNumberBox.ResetValue = _defaultSettings.Video.Zoom;

        double value = settings.Video.Zoom;
        if (Math.Abs(VideoZoomNumberBox.Value - value) > 0.001)
        {
            VideoZoomNumberBox.Value = value;
        }
    }

    private void VideoHorizontalStretchNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = VideoHorizontalStretchNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = 0.0;
        }

        value = Math.Round(Math.Clamp(value, VideoHorizontalStretchNumberBox.Minimum, VideoHorizontalStretchNumberBox.Maximum));
        if (value != VideoHorizontalStretchNumberBox.Value)
        {
            VideoHorizontalStretchNumberBox.Value = value;
        }

        if (Math.Abs(_mediaSettings.Video.HorizontalStretch - value) > 0.001)
        {
            ApplyVideo(settings => settings.HorizontalStretch = value);
        }
    }

    private void UpdateVideoHorizontalStretch(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        VideoHorizontalStretchNumberBox.RestoreValue = presetSettings.Video.HorizontalStretch;
        VideoHorizontalStretchNumberBox.ResetValue = _defaultSettings.Video.HorizontalStretch;

        double value = settings.Video.HorizontalStretch;
        if (Math.Abs(VideoHorizontalStretchNumberBox.Value - value) > 0.001)
        {
            VideoHorizontalStretchNumberBox.Value = value;
        }
    }

    private void VideoVerticalStretchNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = VideoVerticalStretchNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = 0.0;
        }

        value = Math.Round(Math.Clamp(value, VideoVerticalStretchNumberBox.Minimum, VideoVerticalStretchNumberBox.Maximum));
        if (value != VideoVerticalStretchNumberBox.Value)
        {
            VideoVerticalStretchNumberBox.Value = value;
        }

        if (Math.Abs(_mediaSettings.Video.VerticalStretch - value) > 0.001)
        {
            ApplyVideo(settings => settings.VerticalStretch = value);
        }
    }

    private void UpdateVideoVerticalStretch(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        VideoVerticalStretchNumberBox.RestoreValue = presetSettings.Video.VerticalStretch;
        VideoVerticalStretchNumberBox.ResetValue = _defaultSettings.Video.VerticalStretch;

        double value = settings.Video.VerticalStretch;
        if (Math.Abs(VideoVerticalStretchNumberBox.Value - value) > 0.001)
        {
            VideoVerticalStretchNumberBox.Value = value;
        }
    }

    private void VideoPanXNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = VideoPanXNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = 0.0;
        }

        value = Math.Round(Math.Clamp(value, VideoPanXNumberBox.Minimum, VideoPanXNumberBox.Maximum), 2);
        if (value != VideoPanXNumberBox.Value)
        {
            VideoPanXNumberBox.Value = value;
        }

        if (Math.Abs(_mediaSettings.Video.PanX - value) > 0.001)
        {
            ApplyVideo(settings => settings.PanX = value);
        }
    }

    private void UpdateVideoPanX(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        VideoPanXNumberBox.RestoreValue = presetSettings.Video.PanX;
        VideoPanXNumberBox.ResetValue = _defaultSettings.Video.PanX;

        double value = settings.Video.PanX;
        if (Math.Abs(VideoPanXNumberBox.Value - value) > 0.001)
        {
            VideoPanXNumberBox.Value = value;
        }
    }

    private void VideoPanYNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = VideoPanYNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = 0.0;
        }

        value = Math.Round(Math.Clamp(value, VideoPanYNumberBox.Minimum, VideoPanYNumberBox.Maximum), 2);
        if (value != VideoPanYNumberBox.Value)
        {
            VideoPanYNumberBox.Value = value;
        }

        if (Math.Abs(_mediaSettings.Video.PanY - value) > 0.001)
        {
            ApplyVideo(settings => settings.PanY = value);
        }
    }

    private void UpdateVideoPanY(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        VideoPanYNumberBox.RestoreValue = presetSettings.Video.PanY;
        VideoPanYNumberBox.ResetValue = _defaultSettings.Video.PanY;

        double value = settings.Video.PanY;
        if (Math.Abs(VideoPanYNumberBox.Value - value) > 0.001)
        {
            VideoPanYNumberBox.Value = value;
        }
    }

    private void VideoFlipHorizontalToggleSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        bool value = ((ToggleSwitch)sender).IsOn;
        if (_mediaSettings.Video.FlipHorizontal != value)
        {
            ApplyVideo(settings => settings.FlipHorizontal = value);
        }
    }

    private void UpdateVideoFlipHorizontal(PlayerSettingsModel settings)
    {
        VideoFlipHorizontalToggleSwitch.IsOn = settings.Video.FlipHorizontal;
    }

    private void VideoFlipVerticalToggleSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        bool value = ((ToggleSwitch)sender).IsOn;
        if (_mediaSettings.Video.FlipVertical != value)
        {
            ApplyVideo(settings => settings.FlipVertical = value);
        }
    }

    private void UpdateVideoFlipVertical(PlayerSettingsModel settings)
    {
        VideoFlipVerticalToggleSwitch.IsOn = settings.Video.FlipVertical;
    }

    private void UpdateVideoInterpolation(PlayerSettingsModel settings)
    {
        List<PlaybackComponentOption> options = PlayerMenuCreator.GetScalingModeOptions();
        PlaybackComponentOption choice = PlayerMenuCreator.EnsureChoice(options, settings.Video.ScalingMode.ToString());
        VideoInterpolationDropDownButton.Flyout = CreateChoiceMenu(options, choice.Key, key =>
        {
            VideoScalingMode mode = Enum.Parse<VideoScalingMode>(key);
            if (settings.Video.ScalingMode != mode)
            {
                ApplyVideo(target => target.ScalingMode = mode);
            }
        });
        VideoInterpolationDropDownButton.Content = choice.Label;
    }

    private void VideoBrightnessSlider_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        int value = (int)Math.Round(VideoBrightnessSlider.Value);
        if (_mediaSettings.Video.Brightness != value)
        {
            ApplyVideo(settings => settings.Brightness = value);
        }
    }

    private void UpdateVideoBrightness(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        VideoBrightnessSlider.RestoreValue = presetSettings.Video.Brightness;
        VideoBrightnessSlider.ResetValue = _defaultSettings.Video.Brightness;

        double value = settings.Video.Brightness;
        if (Math.Abs(VideoBrightnessSlider.Value - value) > 0.5)
        {
            VideoBrightnessSlider.Value = value;
        }
    }

    private void VideoContrastSlider_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        int value = (int)Math.Round(VideoContrastSlider.Value);
        if (_mediaSettings.Video.Contrast != value)
        {
            ApplyVideo(settings => settings.Contrast = value);
        }
    }

    private void UpdateVideoContrast(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        VideoContrastSlider.RestoreValue = presetSettings.Video.Contrast;
        VideoContrastSlider.ResetValue = _defaultSettings.Video.Contrast;

        double value = settings.Video.Contrast;
        if (Math.Abs(VideoContrastSlider.Value - value) > 0.5)
        {
            VideoContrastSlider.Value = value;
        }
    }

    private void VideoSaturationSlider_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        int value = (int)Math.Round(VideoSaturationSlider.Value);
        if (_mediaSettings.Video.Saturation != value)
        {
            ApplyVideo(settings => settings.Saturation = value);
        }
    }

    private void UpdateVideoSaturation(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        VideoSaturationSlider.RestoreValue = presetSettings.Video.Saturation;
        VideoSaturationSlider.ResetValue = _defaultSettings.Video.Saturation;

        double value = settings.Video.Saturation;
        if (Math.Abs(VideoSaturationSlider.Value - value) > 0.5)
        {
            VideoSaturationSlider.Value = value;
        }
    }

    private void VideoHueSlider_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        int value = (int)Math.Round(VideoHueSlider.Value);
        if (_mediaSettings.Video.Hue != value)
        {
            ApplyVideo(settings => settings.Hue = value);
        }
    }

    private void UpdateVideoHue(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        VideoHueSlider.RestoreValue = presetSettings.Video.Hue;
        VideoHueSlider.ResetValue = _defaultSettings.Video.Hue;

        double value = settings.Video.Hue;
        if (Math.Abs(VideoHueSlider.Value - value) > 0.5)
        {
            VideoHueSlider.Value = value;
        }
    }

    private void AudioSyncNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = AudioSyncNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = _mediaSettings.Audio.Sync;
        }

        value = Math.Round(Math.Clamp(value, AudioSyncNumberBox.Minimum, AudioSyncNumberBox.Maximum), 1);
        if (value != AudioSyncNumberBox.Value)
        {
            AudioSyncNumberBox.Value = value;
        }

        if (Math.Abs(_mediaSettings.Audio.Sync - value) > 0.001)
        {
            ApplyAudio(settings => settings.Sync = value);
        }
    }

    private void UpdateAudioSync(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        AudioSyncNumberBox.RestoreValue = presetSettings.Audio.Sync;
        AudioSyncNumberBox.ResetValue = _defaultSettings.Audio.Sync;

        double value = settings.Audio.Sync;
        if (Math.Abs(AudioSyncNumberBox.Value - value) > 0.001)
        {
            AudioSyncNumberBox.Value = value;
        }
    }

    private void UpdateAudioDecoder(PlayerSettingsModel settings)
    {
        List<PlaybackComponentOption> options = [.. PlaybackComponents.GetAudioDecoderOptions()];
        PlaybackComponentOption choice = PlayerMenuCreator.EnsureChoice(options, settings.Audio.Decoder);
        AudioDecoderDropDownButton.Flyout = CreateChoiceMenu(options, choice.Key, key =>
        {
            if (settings.Audio.Decoder != key)
            {
                ApplyAudio(target => target.Decoder = key);
            }
        });
        AudioDecoderDropDownButton.Content = choice.Label;
    }

    private void UpdateAudioRenderer(PlayerSettingsModel settings)
    {
        List<PlaybackComponentOption> options = [.. PlaybackComponents.GetAudioRendererOptions()];
        PlaybackComponentOption choice = PlayerMenuCreator.EnsureChoice(options, settings.Audio.Renderer);
        AudioRendererDropDownButton.Flyout = CreateChoiceMenu(options, choice.Key, key =>
        {
            if (settings.Audio.Renderer != key)
            {
                ApplyAudio(target => target.Renderer = key);
            }
        });
        AudioRendererDropDownButton.Content = choice.Label;
    }

    private void AudioStretchMethodComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        if (sender is not ComboBox comboBox || comboBox.SelectedItem is not ComboBoxItem item || item.Tag is not AudioSpeedAlgorithm method)
        {
            return;
        }

        if (_mediaSettings.Audio.StretchMethod != method)
        {
            ApplyAudio(settings => settings.StretchMethod = method);
        }
    }

    private void MixGainSlider_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        int value = (int)Math.Round(MixGainSlider.Value);
        if (_mediaSettings.Audio.Gain != value)
        {
            ApplyAudio(settings => settings.Gain = value);
        }
    }

    private void MixPanSlider_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        int value = (int)Math.Round(MixPanSlider.Value);
        if (_mediaSettings.Audio.Pan != value)
        {
            ApplyAudio(settings => settings.Pan = value);
        }
    }

    private void MixSlider_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        if (sender is not SliderSettingView slider || slider.Tag is not string key)
        {
            return;
        }

        int value = (int)Math.Round(slider.Value);
        ChannelLayout layout = _mixLayout ?? SelectedAudioLayout();
        RemixLevelSet set = _mixSet ?? RemixLevelSet.Remix;

        // The slider already shows what the media is set to, so a value that does not move it is not worth writing:
        // an entry that only repeats what is inherited would make the media look edited for nothing.
        MixSliderEntry? moved = _mixSliders.Find(candidate => ReferenceEquals(candidate.Slider, slider));
        if (moved is not null && moved.Level == value)
        {
            return;
        }

        ApplyAudio(settings => EditableLevels(settings, set, layout)[key] = value);
    }

    private void MixInvertLeftAndRightToggleSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        bool value = MixInvertLeftAndRightToggleSwitch.IsOn;
        if (_mediaSettings.Audio.InvertLeftAndRight != value)
        {
            ApplyAudio(settings => settings.InvertLeftAndRight = value);
        }
    }

    private void UpdateMixInvertLeftAndRight(AudioSettingsModel settings)
    {
        if (MixInvertLeftAndRightToggleSwitch.IsOn != settings.InvertLeftAndRight)
        {
            MixInvertLeftAndRightToggleSwitch.IsOn = settings.InvertLeftAndRight;
        }
    }

    private void UpdateMixSliders(AudioSettingsModel settings, AudioSettingsModel preset)
    {
        ChannelLayout layout = SelectedAudioLayout();
        RemixLevelSet set = _session?.ActiveMixLevelSet ?? RemixLevelSet.Remix;
        if (layout != _mixLayout || set != _mixSet)
        {
            BuildMixSliders(layout, set);
            _mixLayout = layout;
            _mixSet = set;
        }

        Dictionary<string, int>? levels = FindLevels(settings, set, layout);
        Dictionary<string, int>? presetLevels = FindLevels(preset, set, layout);
        Dictionary<string, int>? defaultLevels = FindLevels(_defaultSettings.Audio, set, layout);
        foreach (MixSliderEntry entry in _mixSliders)
        {
            int level = LevelOf(levels, presetLevels, entry.Group);

            // What the preset gives is what the slider compares against, so its own label says whether this media
            // differs from the preset — the same question the tab's mark asks.
            entry.Slider.RestoreValue = LevelOf(presetLevels, null, entry.Group);
            entry.Slider.ResetValue = LevelOf(defaultLevels, null, entry.Group);
            entry.Level = level;
            if (Math.Abs(entry.Slider.Value - level) > 0.5)
            {
                entry.Slider.Value = level;
            }
        }

        MixGainSlider.RestoreValue = preset.Gain;
        MixGainSlider.ResetValue = _defaultSettings.Audio.Gain;
        if (Math.Abs(MixGainSlider.Value - settings.Gain) > 0.5)
        {
            MixGainSlider.Value = settings.Gain;
        }

        MixPanSlider.RestoreValue = preset.Pan;
        MixPanSlider.ResetValue = _defaultSettings.Audio.Pan;
        if (Math.Abs(MixPanSlider.Value - settings.Pan) > 0.5)
        {
            MixPanSlider.Value = settings.Pan;
        }
    }

    private void BuildMixSliders(ChannelLayout layout, RemixLevelSet set)
    {
        MixSliderHost.Children.Clear();
        _mixSliders.Clear();

        foreach (RemixChannelGroup group in RemixMixer.Describe(layout, set))
        {
            SliderSettingView slider = new()
            {
                Label = group.Label,
                Minimum = 0,
                Maximum = MaximumMixLevel,
                StepFrequency = 1,
                Tag = group.Key,
            };
            slider.ValueChanged += MixSlider_ValueChanged;
            MixSliderHost.Children.Add(slider);
            _mixSliders.Add(new MixSliderEntry(group, slider));
        }
    }

    private void UpdateAudioStretchMethod(PlayerSettingsModel settings)
    {
        if (AudioStretchMethodComboBox.Items.Count == 0)
        {
            AudioStretchMethodComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.None, Tag = AudioSpeedAlgorithm.None });
            AudioStretchMethodComboBox.Items.Add(new ComboBoxItem { Content = nameof(AudioSpeedAlgorithm.WSOLA), Tag = AudioSpeedAlgorithm.WSOLA });
        }

        AudioSpeedAlgorithm method = settings.Audio.StretchMethod;
        int index = -1;
        for (int i = 0; i < AudioStretchMethodComboBox.Items.Count; i++)
        {
            if (AudioStretchMethodComboBox.Items[i] is ComboBoxItem item && item.Tag is AudioSpeedAlgorithm candidate && candidate == method)
            {
                index = i;
                break;
            }
        }

        if (AudioStretchMethodComboBox.SelectedIndex != index)
        {
            AudioStretchMethodComboBox.SelectedIndex = index;
        }
    }

    private void SubtitleSyncNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = SubtitleSyncNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = _mediaSettings.Subtitle.Sync;
        }

        value = Math.Round(Math.Clamp(value, SubtitleSyncNumberBox.Minimum, SubtitleSyncNumberBox.Maximum), 1);
        if (value != SubtitleSyncNumberBox.Value)
        {
            SubtitleSyncNumberBox.Value = value;
        }

        if (Math.Abs(_mediaSettings.Subtitle.Sync - value) > 0.001)
        {
            ApplySubtitle(settings => settings.Sync = value);
        }
    }

    private void UpdateSubtitleSync(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        SubtitleSyncNumberBox.RestoreValue = presetSettings.Subtitle.Sync;
        SubtitleSyncNumberBox.ResetValue = _defaultSettings.Subtitle.Sync;

        double value = settings.Subtitle.Sync;
        if (Math.Abs(SubtitleSyncNumberBox.Value - value) > 0.001)
        {
            SubtitleSyncNumberBox.Value = value;
        }
    }

    private void UpdateSubtitleDecoder(PlayerSettingsModel settings)
    {
        List<PlaybackComponentOption> options = [.. PlaybackComponents.GetSubtitleDecoderOptions()];
        PlaybackComponentOption choice = PlayerMenuCreator.EnsureChoice(options, settings.Subtitle.Decoder);
        SubtitleDecoderDropDownButton.Flyout = CreateChoiceMenu(options, choice.Key, key =>
        {
            if (settings.Subtitle.Decoder != key)
            {
                ApplySubtitle(target => target.Decoder = key);
            }
        });
        SubtitleDecoderDropDownButton.Content = choice.Label;
    }

    private void UpdateSubtitleRenderer(PlayerSettingsModel settings)
    {
        List<PlaybackComponentOption> options = [.. PlaybackComponents.GetSubtitleRendererOptions()];
        PlaybackComponentOption choice = PlayerMenuCreator.EnsureChoice(options, settings.Subtitle.Renderer);
        SubtitleRendererDropDownButton.Flyout = CreateChoiceMenu(options, choice.Key, key =>
        {
            if (settings.Subtitle.Renderer != key)
            {
                ApplySubtitle(target => target.Renderer = key);
            }
        });
        SubtitleRendererDropDownButton.Content = choice.Label;
    }

    private void SubtitleOrderNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        if (double.IsNaN(SubtitleOrderNumberBox.Value))
        {
            SubtitleOrderNumberBox.Value = 0;
            if (_mediaSettings.Subtitle.Order != 0)
            {
                ApplySubtitle(settings => settings.Order = 0);
            }

            return;
        }

        int value = (int)Math.Round(SubtitleOrderNumberBox.Value);
        if (_mediaSettings.Subtitle.Order != value)
        {
            ApplySubtitle(settings => settings.Order = value);
        }
    }

    private void UpdateSubtitleOrder(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        SubtitleOrderNumberBox.RestoreValue = presetSettings.Subtitle.Order;
        SubtitleOrderNumberBox.ResetValue = _defaultSettings.Subtitle.Order;

        double value = settings.Subtitle.Order;
        if (Math.Abs(SubtitleOrderNumberBox.Value - value) > 0.5)
        {
            SubtitleOrderNumberBox.Value = value;
        }
    }

    private void SubtitleZoomNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = SubtitleZoomNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = _mediaSettings.Subtitle.Zoom;
        }

        value = Math.Round(Math.Clamp(value, SubtitleZoomNumberBox.Minimum, SubtitleZoomNumberBox.Maximum), 2);
        if (value != SubtitleZoomNumberBox.Value)
        {
            SubtitleZoomNumberBox.Value = value;
        }

        if (Math.Abs(_mediaSettings.Subtitle.Zoom - value) > 0.001)
        {
            ApplySubtitle(settings => settings.Zoom = value);
        }
    }

    private void UpdateSubtitleZoom(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        SubtitleZoomNumberBox.RestoreValue = presetSettings.Subtitle.Zoom;
        SubtitleZoomNumberBox.ResetValue = _defaultSettings.Subtitle.Zoom;

        double value = settings.Subtitle.Zoom;
        if (Math.Abs(SubtitleZoomNumberBox.Value - value) > 0.001)
        {
            SubtitleZoomNumberBox.Value = value;
        }
    }

    private void SubtitlePanXNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        if (double.IsNaN(SubtitlePanXNumberBox.Value))
        {
            SubtitlePanXNumberBox.Value = 0;
            if (_mediaSettings.Subtitle.PanX != 0)
            {
                ApplySubtitle(settings => settings.PanX = 0);
            }

            return;
        }

        int value = (int)Math.Round(SubtitlePanXNumberBox.Value);
        if (_mediaSettings.Subtitle.PanX != value)
        {
            ApplySubtitle(settings => settings.PanX = value);
        }
    }

    private void UpdateSubtitlePanX(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        SubtitlePanXNumberBox.RestoreValue = presetSettings.Subtitle.PanX;
        SubtitlePanXNumberBox.ResetValue = _defaultSettings.Subtitle.PanX;

        double value = settings.Subtitle.PanX;
        if (Math.Abs(SubtitlePanXNumberBox.Value - value) > 0.5)
        {
            SubtitlePanXNumberBox.Value = value;
        }
    }

    private void SubtitlePanYNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        if (double.IsNaN(SubtitlePanYNumberBox.Value))
        {
            SubtitlePanYNumberBox.Value = 0;
            if (_mediaSettings.Subtitle.PanY != 0)
            {
                ApplySubtitle(settings => settings.PanY = 0);
            }

            return;
        }

        int value = (int)Math.Round(SubtitlePanYNumberBox.Value);
        if (_mediaSettings.Subtitle.PanY != value)
        {
            ApplySubtitle(settings => settings.PanY = value);
        }
    }

    private void UpdateSubtitlePanY(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        SubtitlePanYNumberBox.RestoreValue = presetSettings.Subtitle.PanY;
        SubtitlePanYNumberBox.ResetValue = _defaultSettings.Subtitle.PanY;

        double value = settings.Subtitle.PanY;
        if (Math.Abs(SubtitlePanYNumberBox.Value - value) > 0.5)
        {
            SubtitlePanYNumberBox.Value = value;
        }
    }

    private void SubtitleFontFamilyComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        if (sender is not ComboBox comboBox || comboBox.SelectedItem is not ComboBoxItem item || item.Tag is not string family)
        {
            return;
        }

        if (_mediaSettings.Subtitle.Family != family)
        {
            ApplySubtitle(settings => settings.Family = family);
        }
    }

    private void UpdateSubtitleFontFamily(PlayerSettingsModel settings)
    {
        int IndexOfSubtitleFontFamily(string family)
        {
            for (int i = 0; i < SubtitleFontFamilyComboBox.Items.Count; i++)
            {
                if (SubtitleFontFamilyComboBox.Items[i] is ComboBoxItem item && item.Tag is string candidate && string.Equals(candidate, family, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        SubtitleFontSnapshot snapshot = SubtitleFontFolder.FontSnapshot;
        if (_fontSnapshot != snapshot || SubtitleFontFamilyComboBox.Items.Count == 0)
        {
            _fontSnapshot = snapshot;
            _subtitleFontWeightFamily = null;
            SubtitleFontFamilyComboBox.Items.Clear();
            SubtitleFontFamilyComboBox.Items.Add(new ComboBoxItem { Content = StringResource.Default, Tag = string.Empty });
            foreach (string family in snapshot.GetFamilies())
            {
                SubtitleFontFamilyComboBox.Items.Add(new ComboBoxItem { Content = family, Tag = family });
            }
        }

        int index = IndexOfSubtitleFontFamily(settings.Subtitle.Family);
        if (index < 0)
        {
            index = 0;
        }

        if (SubtitleFontFamilyComboBox.SelectedIndex != index)
        {
            SubtitleFontFamilyComboBox.SelectedIndex = index;
        }
    }

    private void SubtitleFontSizeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        if (sender is ComboBox comboBox && comboBox.SelectedItem is ComboBoxItem item && item.Tag is double size)
        {
            ApplySubtitleFontSize(size);
        }
    }

    private void SubtitleFontSizeComboBox_TextSubmitted(ComboBox sender, ComboBoxTextSubmittedEventArgs args)
    {
        if (_updatingUI)
        {
            return;
        }

        ApplySubtitleFontSize(ParseSubtitleFontSize(sender.Text));
    }

    private void ApplySubtitleFontSize(double size)
    {
        double value = size <= 0.0 ? 0.0 : Math.Clamp(size, PlayerSession.MinimumSubtitleFontSize, PlayerSession.MaximumSubtitleFontSize);
        if (_mediaSettings.Subtitle.Size != value)
        {
            ApplySubtitle(settings => settings.Size = value);
            return;
        }
    }

    private void UpdateSubtitleFontSize(PlayerSettingsModel settings)
    {
        if (SubtitleFontSizeComboBox.Items.Count == 0)
        {
            SubtitleFontSizeComboBox.Items.Add(new ComboBoxItem { Content = StringResource.Default, Tag = 0.0 });
            foreach (double size in SubtitleFontSizePresets)
            {
                SubtitleFontSizeComboBox.Items.Add(new ComboBoxItem { Content = FormatSubtitleFontSize(size), Tag = size });
            }
        }

        double value = settings.Subtitle.Size;
        int index = -1;
        int insertAt = SubtitleFontSizeComboBox.Items.Count;
        for (int i = 0; i < SubtitleFontSizeComboBox.Items.Count; i++)
        {
            if (SubtitleFontSizeComboBox.Items[i] is not ComboBoxItem item || item.Tag is not double candidate)
            {
                continue;
            }

            if (candidate == value)
            {
                index = i;
                break;
            }

            if (candidate > value)
            {
                insertAt = i;
                break;
            }
        }

        if (index < 0)
        {
            SubtitleFontSizeComboBox.Items.Insert(insertAt, new ComboBoxItem { Content = FormatSubtitleFontSize(value), Tag = value });
            index = insertAt;
        }

        if (SubtitleFontSizeComboBox.SelectedIndex != index)
        {
            SubtitleFontSizeComboBox.SelectedIndex = index;
        }
    }

    private void SubtitleFixedSizeToggleSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        bool value = ((ToggleSwitch)sender).IsOn;
        if (_mediaSettings.Subtitle.FixedSize != value)
        {
            ApplySubtitle(settings => settings.FixedSize = value);
        }
    }

    private void UpdateSubtitleFixedSize(PlayerSettingsModel settings)
    {
        SubtitleFixedSizeToggleSwitch.IsOn = settings.Subtitle.FixedSize;
    }

    private void SubtitleFontWeightComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        if (sender is not ComboBox comboBox || comboBox.SelectedItem is not ComboBoxItem item || item.Tag is not int weight)
        {
            return;
        }

        if (_mediaSettings.Subtitle.Weight != weight)
        {
            ApplySubtitle(settings => settings.Weight = weight);
        }
    }

    private string? _subtitleFontWeightFamily;

    private void UpdateSubtitleFontWeight(PlayerSettingsModel settings)
    {
        if (!string.Equals(_subtitleFontWeightFamily, settings.Subtitle.Family, StringComparison.Ordinal))
        {
            _subtitleFontWeightFamily = settings.Subtitle.Family;
            SubtitleFontWeightComboBox.Items.Clear();
            foreach (int weight in SubtitleFontFolder.FontSnapshot.GetWeights(settings.Subtitle.Family))
            {
                SubtitleFontWeightComboBox.Items.Add(new ComboBoxItem { Content = FormatSubtitleFontWeight(weight), Tag = weight });
            }
        }

        int value = settings.Subtitle.Weight > 0 ? settings.Subtitle.Weight : PlayerSession.DefaultSubtitleFontWeight;
        int index = -1;
        int insertAt = SubtitleFontWeightComboBox.Items.Count;
        for (int i = 0; i < SubtitleFontWeightComboBox.Items.Count; i++)
        {
            if (SubtitleFontWeightComboBox.Items[i] is not ComboBoxItem item || item.Tag is not int candidate)
            {
                continue;
            }

            if (candidate == value)
            {
                index = i;
                break;
            }

            if (candidate > value)
            {
                insertAt = i;
                break;
            }
        }

        if (index < 0)
        {
            SubtitleFontWeightComboBox.Items.Insert(insertAt, new ComboBoxItem { Content = FormatSubtitleFontWeight(value), Tag = value });
            index = insertAt;
        }

        if (SubtitleFontWeightComboBox.SelectedIndex != index)
        {
            SubtitleFontWeightComboBox.SelectedIndex = index;
        }
    }

    private void SubtitleFontStyleComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        if (sender is not ComboBox comboBox || comboBox.SelectedItem is not ComboBoxItem item || item.Tag is not FontStyle style)
        {
            return;
        }

        string value = style.ToString();
        if (_mediaSettings.Subtitle.Style != value)
        {
            ApplySubtitle(settings => settings.Style = value);
        }
    }

    private void UpdateSubtitleFontStyle(PlayerSettingsModel settings)
    {
        if (SubtitleFontStyleComboBox.Items.Count == 0)
        {
            foreach (FontStyle style in Enum.GetValues<FontStyle>())
            {
                SubtitleFontStyleComboBox.Items.Add(new ComboBoxItem { Content = FormatSubtitleFontStyle(style), Tag = style });
            }
        }

        var value = settings.Subtitle.ToFontStyle();
        int index = 0;
        for (int i = 0; i < SubtitleFontStyleComboBox.Items.Count; i++)
        {
            if (SubtitleFontStyleComboBox.Items[i] is ComboBoxItem item && item.Tag is FontStyle candidate && candidate == value)
            {
                index = i;
                break;
            }
        }

        if (SubtitleFontStyleComboBox.SelectedIndex != index)
        {
            SubtitleFontStyleComboBox.SelectedIndex = index;
        }
    }

    private void SubtitleFontColorPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        if (_updatingUI)
        {
            return;
        }

        Color color = args.NewColor;
        if (!_mediaSettings.Subtitle.FontColor.Equals(color))
        {
            ApplySubtitle(settings => settings.FontColor = color);
        }
    }

    private void UpdateSubtitleFontColor(PlayerSettingsModel settings)
    {
        Color color = settings.Subtitle.FontColor;
        if (!SubtitleFontColorPicker.Color.Equals(color))
        {
            SubtitleFontColorPicker.Color = color;
        }

        SubtitleFontColorPreview.Background = new SolidColorBrush(color);
    }

    private void SubtitleOutlineWidthNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = SubtitleOutlineWidthNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = _mediaSettings.Subtitle.OutlineWidth;
        }

        value = Math.Round(Math.Clamp(value, SubtitleOutlineWidthNumberBox.Minimum, SubtitleOutlineWidthNumberBox.Maximum), 1);
        if (value != SubtitleOutlineWidthNumberBox.Value)
        {
            SubtitleOutlineWidthNumberBox.Value = value;
        }

        if (_mediaSettings.Subtitle.OutlineWidth != value)
        {
            ApplySubtitle(settings => settings.OutlineWidth = value);
        }
    }

    private void SubtitleTextAlignmentComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        if (sender is not ComboBox comboBox || comboBox.SelectedItem is not ComboBoxItem item)
        {
            return;
        }

        SubtitleTextAlignment? value = item.Tag is SubtitleTextAlignment alignment ? alignment : null;
        if (_mediaSettings.Subtitle.TextAlignment != value)
        {
            ApplySubtitle(settings => settings.TextAlignment = value);
        }
    }

    private void UpdateSubtitleTextAlignment(PlayerSettingsModel settings)
    {
        if (SubtitleTextAlignmentComboBox.Items.Count == 0)
        {
            SubtitleTextAlignmentComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.Default, Tag = null });
            SubtitleTextAlignmentComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.AlignmentBottomLeft, Tag = SubtitleTextAlignment.BottomLeft });
            SubtitleTextAlignmentComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.AlignmentBottomCenter, Tag = SubtitleTextAlignment.BottomCenter });
            SubtitleTextAlignmentComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.AlignmentBottomRight, Tag = SubtitleTextAlignment.BottomRight });
            SubtitleTextAlignmentComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.AlignmentMiddleLeft, Tag = SubtitleTextAlignment.MiddleLeft });
            SubtitleTextAlignmentComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.AlignmentMiddleCenter, Tag = SubtitleTextAlignment.MiddleCenter });
            SubtitleTextAlignmentComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.AlignmentMiddleRight, Tag = SubtitleTextAlignment.MiddleRight });
            SubtitleTextAlignmentComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.AlignmentTopLeft, Tag = SubtitleTextAlignment.TopLeft });
            SubtitleTextAlignmentComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.AlignmentTopCenter, Tag = SubtitleTextAlignment.TopCenter });
            SubtitleTextAlignmentComboBox.Items.Add(new ComboBoxItem { Content = StringResourceProvider.Instance.AlignmentTopRight, Tag = SubtitleTextAlignment.TopRight });
        }

        SubtitleTextAlignment? value = settings.Subtitle.TextAlignment;
        int index = 0;
        for (int i = 0; i < SubtitleTextAlignmentComboBox.Items.Count; i++)
        {
            object? tag = (SubtitleTextAlignmentComboBox.Items[i] as ComboBoxItem)?.Tag;
            if (value is { } chosen ? Equals(tag, chosen) : tag is null)
            {
                index = i;
                break;
            }
        }

        if (SubtitleTextAlignmentComboBox.SelectedIndex != index)
        {
            SubtitleTextAlignmentComboBox.SelectedIndex = index;
        }
    }

    private void UpdateSubtitleOutlineWidth(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        SubtitleOutlineWidthNumberBox.RestoreValue = presetSettings.Subtitle.OutlineWidth;
        SubtitleOutlineWidthNumberBox.ResetValue = _defaultSettings.Subtitle.OutlineWidth;

        double value = settings.Subtitle.OutlineWidth;
        if (Math.Abs(SubtitleOutlineWidthNumberBox.Value - value) > 0.001)
        {
            SubtitleOutlineWidthNumberBox.Value = value;
        }
    }

    private void SubtitleOutlineColorPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        if (_updatingUI)
        {
            return;
        }

        Color color = args.NewColor;
        if (!_mediaSettings.Subtitle.OutlineColor.Equals(color))
        {
            ApplySubtitle(settings => settings.OutlineColor = color);
        }
    }

    private void UpdateSubtitleOutlineColor(PlayerSettingsModel settings)
    {
        Color color = settings.Subtitle.OutlineColor;
        if (!SubtitleOutlineColorPicker.Color.Equals(color))
        {
            SubtitleOutlineColorPicker.Color = color;
        }

        SubtitleOutlineColorPreview.Background = new SolidColorBrush(color);
    }

    private void SubtitleShadowDistanceNumberBox_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        double value = SubtitleShadowDistanceNumberBox.Value;
        if (double.IsNaN(value))
        {
            value = _mediaSettings.Subtitle.ShadowDistance;
        }

        value = Math.Round(Math.Clamp(value, SubtitleShadowDistanceNumberBox.Minimum, SubtitleShadowDistanceNumberBox.Maximum), 2);
        if (value != SubtitleShadowDistanceNumberBox.Value)
        {
            SubtitleShadowDistanceNumberBox.Value = value;
        }

        if (Math.Abs(_mediaSettings.Subtitle.ShadowDistance - value) > 0.001)
        {
            ApplySubtitle(settings => settings.ShadowDistance = value);
        }
    }

    private void UpdateSubtitleShadowDistance(PlayerSettingsModel settings, PlayerSettingsModel presetSettings)
    {
        SubtitleShadowDistanceNumberBox.RestoreValue = presetSettings.Subtitle.ShadowDistance;
        SubtitleShadowDistanceNumberBox.ResetValue = _defaultSettings.Subtitle.ShadowDistance;

        double value = settings.Subtitle.ShadowDistance;
        if (Math.Abs(SubtitleShadowDistanceNumberBox.Value - value) > 0.001)
        {
            SubtitleShadowDistanceNumberBox.Value = value;
        }
    }

    private void SubtitleShadowColorPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        if (_updatingUI)
        {
            return;
        }

        Color color = args.NewColor;
        if (!_mediaSettings.Subtitle.ShadowColor.Equals(color))
        {
            ApplySubtitle(settings => settings.ShadowColor = color);
        }
    }

    private void UpdateSubtitleShadowColor(PlayerSettingsModel settings)
    {
        Color color = settings.Subtitle.ShadowColor;
        if (!SubtitleShadowColorPicker.Color.Equals(color))
        {
            SubtitleShadowColorPicker.Color = color;
        }

        SubtitleShadowColorPreview.Background = new SolidColorBrush(color);
    }

    private void SubtitleShadowToggleSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        bool value = ((ToggleSwitch)sender).IsOn;
        if (_mediaSettings.Subtitle.ShadowEnabled != value)
        {
            ApplySubtitle(settings => settings.ShadowEnabled = value);
        }
    }

    private void UpdateSubtitleShadowEnabled(PlayerSettingsModel settings)
    {
        SubtitleShadowToggleSwitch.IsOn = settings.Subtitle.ShadowEnabled;
    }

    private void SubtitleOpacitySlider_ValueChanged(object? sender, EventArgs e)
    {
        if (_updatingUI)
        {
            return;
        }

        int value = (int)Math.Round(SubtitleOpacitySlider.Value);
        if (_mediaSettings.Subtitle.Opacity != value)
        {
            ApplySubtitle(settings => settings.Opacity = value);
        }
    }

    private void UpdateSubtitleOpacity(PlayerSettingsModel settings, PlayerSettingsModel preset)
    {
        SubtitleOpacitySlider.RestoreValue = preset.Subtitle.Opacity;
        SubtitleOpacitySlider.ResetValue = _defaultSettings.Subtitle.Opacity;

        double value = settings.Subtitle.Opacity;
        if (Math.Abs(SubtitleOpacitySlider.Value - value) > 0.5)
        {
            SubtitleOpacitySlider.Value = value;
        }
    }

    #endregion

    #region Settings

    private void LoadSettings()
    {
        string? RecordOf(MediaModel media, SettingsCategory category)
        {
            if (category == _playerCategory)
            {
                return PlayerSettingsStore.GetPlayerRecord(media);
            }

            return KindOf(category) is { } kind ? PlayerSettingsStore.GetStreamRecord(media, kind, TrackOf(kind)) : null;
        }

        if (_media is not { } media)
        {
            return;
        }

        foreach (SettingsCategory category in _categories)
        {
            PresetSettingsModel current = category.Get(_mediaSettings);
            category.Set(_mediaSettings, current.ResolveRecord(RecordOf(media, category)));
        }

        _presetSettings = LoadPresetSettings(_mediaSettings);
    }

    private PlayerSettingsModel LoadPresetSettings(PlayerSettingsModel settings)
    {
        PlayerSettingsModel presets = new();
        foreach (SettingsCategory category in _categories)
        {
            PresetSettingsModel current = category.Get(settings);
            category.Set(presets, current.FindPreset(current.PresetKey) ?? current);
        }

        return presets;
    }

    private void ApplyStream<TModel>(SettingsCategory category, Action<TModel> change) where TModel : PresetSettingsModel
    {
        if (_updatingUI || _media is not { } media || KindOf(category) is not { } kind)
        {
            return;
        }

        var settings = (TModel)category.Get(_mediaSettings);
        // Tracks follow only the values this change replaces, so each one keeps the rest of its own settings.
        string before = settings.ToValuesJson();
        change(settings);

        if (TrackOf(kind) is { } track)
        {
            PlayerSettingsStore.SetStreamTrackRecord(media, kind, track, settings.ToRecordJson());
        }
        else
        {
            string changedFields = ChangedJsonFields(before, settings.ToValuesJson());
            if (changedFields != EmptyValues)
            {
                PropagateToTracks(media, kind, settings, changedFields);
            }
        }

        _presetSettings = LoadPresetSettings(_mediaSettings);
        DispatchDataChangeEvent();
        UpdateUI();
    }

    private void SaveCategory(SettingsCategory category)
    {
        if (_updatingUI || _media is not { } media)
        {
            return;
        }

        PresetSettingsModel settings = category.Get(_mediaSettings);
        if (category == _playerCategory)
        {
            PlayerSettingsStore.SetPlayerRecord(media, settings.ToRecordJson());
        }
        else if (KindOf(category) is { } kind)
        {
            if (TrackOf(kind) is { } track)
            {
                PlayerSettingsStore.SetStreamTrackRecord(media, kind, track, settings.ToRecordJson());
            }
            else
            {
                PropagateToTracks(media, kind, settings, settings.ToValuesJson());
            }
        }

        _presetSettings = LoadPresetSettings(_mediaSettings);
    }

    /// <summary>
    /// Writes the media record and gives every recorded track those values. A track whose preset allows variation
    /// keeps them as a variation over it; one whose preset allows none has them synced into the preset.
    /// </summary>
    private static void PropagateToTracks(MediaModel media, MediaStreamKind kind, PresetSettingsModel settings, string valuesJson)
    {
        PlayerSettingsStore.SetStreamGlobalRecord(media, kind, settings.ToRecordJson());

        foreach ((TrackIdentityModel track, string record) in PlayerSettingsStore.GetStreamTrackRecords(media, kind))
        {
            PresetSettingsModel trackSettings = settings.ResolveRecord(record);
            trackSettings.ApplyValuesJson(valuesJson);
            PlayerSettingsStore.SetStreamTrackRecord(media, kind, track, trackSettings.ToRecordJson());
        }
    }

    private void NotifySettingsChanged()
    {
        ViewModel.SettingsChangedLiveData.Emit(true);
    }

    #endregion

    #region Session

    private void AttachSession(PlayerSession? session)
    {
        if (_session != session)
        {
            DetachSessionEvents();
            _session = session;
        }

        if (session is null)
        {
            return;
        }

        session.TrackSelectionChanged -= Session_TrackSelectionChanged;
        session.TrackSelectionChanged += Session_TrackSelectionChanged;
        session.MixLevelSetChanged -= Session_MixLevelSetChanged;
        session.MixLevelSetChanged += Session_MixLevelSetChanged;
    }

    private void DetachSessionEvents()
    {
        if (_session is null)
        {
            return;
        }

        _session.TrackSelectionChanged -= Session_TrackSelectionChanged;
        _session.MixLevelSetChanged -= Session_MixLevelSetChanged;
    }

    private void Session_TrackSelectionChanged()
    {
        CoroutineUtils.RunInMainThread(RefreshTracks);
    }

    private void Session_MixLevelSetChanged()
    {
        CoroutineUtils.RunInMainThread(RefreshTracks);
    }

    private void RefreshTracks()
    {
        if (_media is null || !IsLoaded)
        {
            return;
        }

        RefreshScopeComboBox();
        LoadSettings();
        UpdateUI();
    }

    #endregion

    #region Misc

    private PresetSettingsModel ActiveSettings()
    {
        return _activeTab.Category.Get(_mediaSettings);
    }

    private static PresetSettingsModel WithPresetKey(PresetSettingsModel settings, string presetKey)
    {
        settings.PresetKey = presetKey;
        return settings;
    }

    private static PresetSettingsModel KeepPreset(PresetSettingsModel current, PresetSettingsModel defaults)
    {
        defaults.PresetKey = current.PresetKey;
        defaults.PresetName = current.PresetName;
        defaults.AllowVariation = current.AllowVariation;
        return defaults;
    }

    private void DispatchDataChangeEvent()
    {
        if (_updatingUI)
        {
            return;
        }

        DataChanged?.Invoke();
    }

    private sealed class SettingsCategory
    {
        public required Func<PlayerSettingsModel, PresetSettingsModel> Get { get; init; }
        public required Action<PlayerSettingsModel, PresetSettingsModel> Set { get; init; }
        public bool IsModified { get; set; }
    }

    private sealed class SettingsTab
    {
        public required string Key { get; init; }
        public required SelectorBarItem Item { get; init; }
        public required StackPanel Content { get; init; }
        public required SettingsCategory Category { get; init; }
    }

    #endregion

    #region Mixing Settings

    private static Dictionary<string, int>? FindLevels(AudioSettingsModel settings, RemixLevelSet set, ChannelLayout layout)
    {
        Dictionary<ChannelLayout, Dictionary<string, int>> levels = set == RemixLevelSet.Remix ? settings.RemixLevels : settings.DownmixLevels;
        return levels.TryGetValue(layout, out Dictionary<string, int>? groups) ? groups : null;
    }

    private static Dictionary<string, int> EditableLevels(AudioSettingsModel settings, RemixLevelSet set, ChannelLayout layout)
    {
        Dictionary<ChannelLayout, Dictionary<string, int>> levels = set == RemixLevelSet.Remix ? settings.RemixLevels : settings.DownmixLevels;
        if (!levels.TryGetValue(layout, out Dictionary<string, int>? groups))
        {
            groups = [];
            levels[layout] = groups;
        }

        return groups;
    }

    private ChannelLayout SelectedAudioLayout()
    {
        if (_session?.SelectedTracks(MediaStreamKind.Audio) is { Count: > 0 } tracks && tracks[0].Stream is AudioStreamInfo audio)
        {
            return audio.ChannelLayout;
        }

        return ChannelLayout.Stereo;
    }

    private static int LevelOf(Dictionary<string, int>? levels, Dictionary<string, int>? inherited, RemixChannelGroup group)
    {
        if (levels is not null && levels.TryGetValue(group.Key, out int level))
        {
            return level;
        }

        return inherited is not null && inherited.TryGetValue(group.Key, out int inheritedLevel) ? inheritedLevel : (int)Math.Round(group.DefaultLevel * 100);
    }

    private sealed class MixSliderEntry(RemixChannelGroup group, SliderSettingView slider)
    {
        public RemixChannelGroup Group { get; } = group;
        public SliderSettingView Slider { get; } = slider;
        public int Level { get; set; } = (int)Math.Round(group.DefaultLevel * 100);
    }

    #endregion

    #region Utilities

    private static MenuFlyout CreateChoiceMenu(IReadOnlyList<PlaybackComponentOption> options, string? selectedKey, Action<string> select)
    {
        return CreateMenu(PlayerMenuCreator.CreateChoiceItems(options, selectedKey, select));
    }

    private static MenuFlyout CreateMenu(IEnumerable<BaseMenuFlyoutItemModel> items)
    {
        var flyout = new MenuFlyout();
        foreach (BaseMenuFlyoutItemModel item in items)
        {
            flyout.Items.Add(item.CreateMenuFlyoutItem());
        }

        return flyout;
    }

    private string FormatSubtitleFontSize(double size)
    {
        return size > 0.0 ? size.ToString("0.##", CultureInfo.CurrentCulture) : StringResource.Default;
    }

    private string FormatSubtitleFontWeight(int weight)
    {
        string number = weight.ToString(CultureInfo.CurrentCulture);
        return weight == PlayerSession.DefaultSubtitleFontWeight ? $"{number} ({StringResource.Default})" : number;
    }

    private string FormatSubtitleFontStyle(FontStyle style)
    {
        return style switch
        {
            FontStyle.Oblique => StringResource.FontStyleOblique,
            FontStyle.Italic => StringResource.FontStyleItalic,
            _ => StringResource.FontStyleNormal,
        };
    }

    private static double ParseSubtitleFontSize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0.0;
        }

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double size) && double.IsFinite(size))
        {
            return size;
        }

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out size) && double.IsFinite(size))
        {
            return size;
        }

        return 0.0;
    }

    private static string ChangedJsonFields(string beforeJson, string afterJson)
    {
        JsonObject before = JsonSerializer.Deserialize<JsonObject>(beforeJson) ?? [];
        JsonObject after = JsonSerializer.Deserialize<JsonObject>(afterJson) ?? [];

        JsonObject changed = [];
        foreach (KeyValuePair<string, JsonNode?> property in after)
        {
            if (!before.TryGetPropertyValue(property.Key, out JsonNode? value) || !JsonNode.DeepEquals(value, property.Value))
            {
                changed[property.Key] = property.Value?.DeepClone();
            }
        }

        return changed.ToJsonString();
    }

    #endregion
}
