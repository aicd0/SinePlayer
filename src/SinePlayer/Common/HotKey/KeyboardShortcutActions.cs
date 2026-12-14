// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Collections.Generic;

using SinePlayer.Common.Localization;

using Windows.System;

namespace SinePlayer.Common.HotKey;

internal static class KeyboardShortcutActions
{
    public const string AddNewTab = "AddNewTab";
    public const string AddNewWindow = "AddNewWindow";
    public const string CloseTab = "CloseTab";
    public const string DecreaseSubtitleFontSize = "DecreaseSubtitleFontSize";
    public const string ExitApp = "ExitApp";
    public const string ExitFullscreen = "ExitFullscreen";
    public const string IncreaseSubtitleFontSize = "IncreaseSubtitleFontSize";
    public const string JumpToNextChapter = "JumpToNextChapter";
    public const string JumpToNextTab = "JumpToNextTab";
    public const string JumpToPreviousChapter = "JumpToPreviousChapter";
    public const string JumpToPreviousTab = "JumpToPreviousTab";
    public const string OpenDevTools = "OpenDevTools";
    public const string OpenFile = "OpenFile";
    public const string OpenNextItem = "OpenNextItem";
    public const string OpenPreviousItem = "OpenPreviousItem";
    public const string PanSubtitleDown = "PanSubtitleDown";
    public const string PanSubtitleLeft = "PanSubtitleLeft";
    public const string PanSubtitleRight = "PanSubtitleRight";
    public const string PanSubtitleUp = "PanSubtitleUp";
    public const string PanVideoDown = "PanVideoDown";
    public const string PanVideoLeft = "PanVideoLeft";
    public const string PanVideoRight = "PanVideoRight";
    public const string PanVideoUp = "PanVideoUp";
    public const string PlayPause = "PlayPause";
    public const string Refresh = "Refresh";
    public const string SeekBackward = "SeekBackward";
    public const string SeekForward = "SeekForward";
    public const string SyncAudioBackward = "SyncAudioBackward";
    public const string SyncAudioForward = "SyncAudioForward";
    public const string SyncSubtitleBackward = "SyncSubtitleBackward";
    public const string SyncSubtitleForward = "SyncSubtitleForward";
    public const string SyncVideoBackward = "SyncVideoBackward";
    public const string SyncVideoForward = "SyncVideoForward";
    public const string ToggleFullscreen = "ToggleFullscreen";
    public const string VolumeDown = "VolumeDown";
    public const string VolumeUp = "VolumeUp";
    public const string ZoomIn = "ZoomIn";
    public const string ZoomOut = "ZoomOut";

    public const string RootScope = "";
    private const string PathSeparator = " / ";
    private const string PlayerScope = "/Player";

    private static readonly List<KeyboardShortcutActionEntry> sAll =
    [
        new() { Id = AddNewTab, Name = StringResourceProvider.Instance.NewTab },
        new() { Id = AddNewWindow, Name = StringResourceProvider.Instance.NewWindow },
        new() { Id = OpenFile, Name = StringResourceProvider.Instance.OpenFile },
        new() { Id = CloseTab, Name = StringResourceProvider.Instance.CloseTab },
        new() { Id = ExitApp, Name = StringResourceProvider.Instance.Exit },
        new() { Id = JumpToNextTab, Name = StringResourceProvider.Instance.JumpToNextTab },
        new() { Id = JumpToPreviousTab, Name = StringResourceProvider.Instance.JumpToPreviousTab },
        new() { Id = OpenNextItem, Name = StringResourceProvider.Instance.OpenNextItem, Scope = PlayerScope },
        new() { Id = OpenPreviousItem, Name = StringResourceProvider.Instance.OpenPreviousItem, Scope = PlayerScope },
        new() { Id = PlayPause, Name = StringResourceProvider.Instance.PlayPause, Scope = PlayerScope },
        new() { Id = Refresh, Name = StringResourceProvider.Instance.Refresh },
        new() { Id = SeekBackward, Name = StringResourceProvider.Instance.SeekBackward, CategoryPath = [StringResourceProvider.Instance.Playback], Scope = PlayerScope },
        new() { Id = SeekForward, Name = StringResourceProvider.Instance.SeekForward, CategoryPath = [StringResourceProvider.Instance.Playback], Scope = PlayerScope },
        new() { Id = JumpToPreviousChapter, Name = StringResourceProvider.Instance.JumpToPreviousChapter, CategoryPath = [StringResourceProvider.Instance.Playback], Scope = PlayerScope },
        new() { Id = JumpToNextChapter, Name = StringResourceProvider.Instance.JumpToNextChapter, CategoryPath = [StringResourceProvider.Instance.Playback], Scope = PlayerScope },
        new() { Id = ToggleFullscreen, Name = StringResourceProvider.Instance.ToggleFullscreen },
        new() { Id = VolumeDown, Name = StringResourceProvider.Instance.VolumeDown, Scope = PlayerScope },
        new() { Id = VolumeUp, Name = StringResourceProvider.Instance.VolumeUp, Scope = PlayerScope },
        new() { Id = SyncVideoForward, Name = StringResourceProvider.Instance.SyncForward, CategoryPath = [StringResourceProvider.Instance.Video], Scope = PlayerScope },
        new() { Id = SyncVideoBackward, Name = StringResourceProvider.Instance.SyncBackward, CategoryPath = [StringResourceProvider.Instance.Video], Scope = PlayerScope },
        new() { Id = ZoomIn, Name = StringResourceProvider.Instance.ZoomIn, CategoryPath = [StringResourceProvider.Instance.Video], Scope = PlayerScope },
        new() { Id = ZoomOut, Name = StringResourceProvider.Instance.ZoomOut, CategoryPath = [StringResourceProvider.Instance.Video], Scope = PlayerScope },
        new() { Id = PanVideoUp, Name = StringResourceProvider.Instance.PanUp, CategoryPath = [StringResourceProvider.Instance.Video], Scope = PlayerScope },
        new() { Id = PanVideoDown, Name = StringResourceProvider.Instance.PanDown, CategoryPath = [StringResourceProvider.Instance.Video], Scope = PlayerScope },
        new() { Id = PanVideoLeft, Name = StringResourceProvider.Instance.PanLeft, CategoryPath = [StringResourceProvider.Instance.Video], Scope = PlayerScope },
        new() { Id = PanVideoRight, Name = StringResourceProvider.Instance.PanRight, CategoryPath = [StringResourceProvider.Instance.Video], Scope = PlayerScope },
        new() { Id = SyncAudioForward, Name = StringResourceProvider.Instance.SyncForward, CategoryPath = [StringResourceProvider.Instance.Audio], Scope = PlayerScope },
        new() { Id = SyncAudioBackward, Name = StringResourceProvider.Instance.SyncBackward, CategoryPath = [StringResourceProvider.Instance.Audio], Scope = PlayerScope },
        new() { Id = SyncSubtitleForward, Name = StringResourceProvider.Instance.SyncForward, CategoryPath = [StringResourceProvider.Instance.Subtitle], Scope = PlayerScope },
        new() { Id = SyncSubtitleBackward, Name = StringResourceProvider.Instance.SyncBackward, CategoryPath = [StringResourceProvider.Instance.Subtitle], Scope = PlayerScope },
        new() { Id = IncreaseSubtitleFontSize, Name = StringResourceProvider.Instance.IncreaseFontSize, CategoryPath = [StringResourceProvider.Instance.Subtitle], Scope = PlayerScope },
        new() { Id = DecreaseSubtitleFontSize, Name = StringResourceProvider.Instance.DecreaseFontSize, CategoryPath = [StringResourceProvider.Instance.Subtitle], Scope = PlayerScope },
        new() { Id = PanSubtitleUp, Name = StringResourceProvider.Instance.PanUp, CategoryPath = [StringResourceProvider.Instance.Subtitle], Scope = PlayerScope },
        new() { Id = PanSubtitleDown, Name = StringResourceProvider.Instance.PanDown, CategoryPath = [StringResourceProvider.Instance.Subtitle], Scope = PlayerScope },
        new() { Id = PanSubtitleLeft, Name = StringResourceProvider.Instance.PanLeft, CategoryPath = [StringResourceProvider.Instance.Subtitle], Scope = PlayerScope },
        new() { Id = PanSubtitleRight, Name = StringResourceProvider.Instance.PanRight, CategoryPath = [StringResourceProvider.Instance.Subtitle], Scope = PlayerScope },
        new() { Id = ExitFullscreen, Name = StringResourceProvider.Instance.ExitFullscreen, IsInternal = true },
        new() { Id = OpenDevTools, Name = "Open dev tools", IsInternal = true },
    ];

    private static readonly KeyboardShortcutModel[] sDefaultShortcuts =
    [
        CreateShortcut(AddNewTab, VirtualKey.T, VirtualKeyModifiers.Control),
        CreateShortcut(OpenFile, VirtualKey.O, VirtualKeyModifiers.Control),
        CreateShortcut(CloseTab, VirtualKey.W, VirtualKeyModifiers.Control),
        CreateShortcut(JumpToNextTab, VirtualKey.Tab, VirtualKeyModifiers.Control),
        CreateShortcut(JumpToPreviousTab, VirtualKey.Tab, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift),
        CreateShortcut(OpenNextItem, VirtualKey.Down, VirtualKeyModifiers.Control),
        CreateShortcut(OpenPreviousItem, VirtualKey.Up, VirtualKeyModifiers.Control),
        CreateShortcut(PlayPause, VirtualKey.Space),
        CreateShortcut(Refresh, VirtualKey.F5),
        CreateShortcut(SeekBackward, VirtualKey.Left),
        CreateShortcut(SeekForward, VirtualKey.Right),
        CreateShortcut(JumpToPreviousChapter, VirtualKey.PageUp, VirtualKeyModifiers.Shift),
        CreateShortcut(JumpToNextChapter, VirtualKey.PageDown, VirtualKeyModifiers.Shift),
        CreateShortcut(ToggleFullscreen, VirtualKey.Enter),
        CreateShortcut(VolumeDown, VirtualKey.Down),
        CreateShortcut(VolumeUp, VirtualKey.Up),
    ];
    public static IReadOnlyList<KeyboardShortcutModel> DefaultShortcuts => sDefaultShortcuts;

    private static readonly KeyboardShortcutModel[] sInternalShortcuts =
    [
        CreateShortcut(ExitFullscreen, VirtualKey.Escape),
        CreateShortcut(OpenDevTools, VirtualKey.F11, VirtualKeyModifiers.Control),
    ];
    public static IReadOnlyList<KeyboardShortcutModel> InternalShortcuts => sInternalShortcuts;

    public static List<KeyboardShortcutActionEntry> GetAllEntries()
    {
        List<KeyboardShortcutActionEntry> entries = [];
        foreach (KeyboardShortcutActionEntry entry in sAll)
        {
            if (entry.IsInternal)
            {
                continue;
            }

            entries.Add(entry);
        }

        return entries;
    }

    public static KeyboardShortcutActionEntry? Get(string action)
    {
        foreach (KeyboardShortcutActionEntry entry in sAll)
        {
            if (entry.Id == action)
            {
                return entry;
            }
        }

        return null;
    }

    public static string GetFullName(string action)
    {
        return Get(action)?.FullName ?? action;
    }

    public static string JoinPath(params string[] parts)
    {
        return string.Join(PathSeparator, parts);
    }

    public static KeyboardShortcutActionGroup BuildTree(IEnumerable<KeyboardShortcutActionEntry> entries)
    {
        KeyboardShortcutActionGroup root = new();
        foreach (KeyboardShortcutActionEntry entry in entries)
        {
            KeyboardShortcutActionGroup group = root;
            foreach (string category in entry.CategoryPath)
            {
                group = group.GetOrAddGroup(category);
            }

            group.Entries.Add(entry);
        }

        return root;
    }

    private static KeyboardShortcutModel CreateShortcut(string action, VirtualKey key, VirtualKeyModifiers modifiers = VirtualKeyModifiers.None)
    {
        return new KeyboardShortcutModel
        {
            Action = action,
            Key = key,
            Modifiers = modifiers,
        };
    }
}

internal sealed class KeyboardShortcutActionEntry
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string[] CategoryPath { get; init; } = [];

    public string Scope { get; init; } = KeyboardShortcutActions.RootScope;

    public bool IsInternal { get; init; }

    public string FullName => CategoryPath.Length == 0 ? Name : KeyboardShortcutActions.JoinPath([.. CategoryPath, Name]);
}

internal sealed class KeyboardShortcutActionGroup
{
    public string Name { get; init; } = string.Empty;

    public List<KeyboardShortcutActionGroup> Groups { get; } = [];

    public List<KeyboardShortcutActionEntry> Entries { get; } = [];

    public KeyboardShortcutActionGroup GetOrAddGroup(string name)
    {
        foreach (KeyboardShortcutActionGroup group in Groups)
        {
            if (group.Name == name)
            {
                return group;
            }
        }

        KeyboardShortcutActionGroup created = new() { Name = name };
        Groups.Add(created);
        return created;
    }
}
