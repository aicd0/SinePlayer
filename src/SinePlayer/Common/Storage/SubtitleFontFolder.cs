// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using SinePlayer.Core.Common.DebugTools;
using SinePlayer.Core.Common.ErrorHandling;
using SinePlayer.Core.Common.Lifecycle;
using SinePlayer.Core.Common.Storage;
using SinePlayer.Core.Common.Threading;
using SinePlayer.Core.Playback.Subtitle;
using SinePlayer.Data.Models.Misc;

namespace SinePlayer.Common.Storage;

internal static class SubtitleFontFolder
{
    private const string TAG = nameof(SubtitleFontFolder);

    private static readonly Lock _refreshLock = new();
    private static bool _isRefreshing = false;
    private static bool _isRefreshPending = false;
    private static bool _snapshotRequested = false;

    private static readonly SubtitleFontSnapshot _emptySnapshot = SubtitleFontCatalog.EmptySnapshot;
    private static SubtitleFontSnapshot _lastEmittedSnapshot = _emptySnapshot;
    private static readonly MutableLiveData<SubtitleFontSnapshot> _fontsChangedLiveData = new(_emptySnapshot);
    public static ILiveData<SubtitleFontSnapshot> FontsChangedLiveData => _fontsChangedLiveData;

    private static readonly IReadOnlySet<string> _supportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".otc",
        ".otf",
        ".ttc",
        ".ttf",
    };
    public static IReadOnlySet<string> SupportedExtensions => _supportedExtensions;

    public static string FolderPath => Path.Combine(StorageLocation.LocalFolderPath, "Fonts");

    public static SubtitleFontSnapshot FontSnapshot
    {
        get
        {
            RequestSnapshot(refresh: false);
            return _fontsChangedLiveData.Value;
        }
    }

    public static void Initialize()
    {
        SubtitleFontCatalog.SetFontPaths(GetEnabledPaths());
    }

    public static OperationResult EnsureFolder()
    {
        string folderPath = FolderPath;
        try
        {
            Directory.CreateDirectory(folderPath);
        }
        catch (Exception ex)
        {
            return OperationResult.Failure($"The fonts folder could not be created: {ex.Message}");
        }

        return OperationResult.Success();
    }

    public static Task<OperationResult> Import(IReadOnlyList<string> sourcePaths)
    {
        return TaskDispatcher.LongRunningThreadPool.Submit(() =>
        {
            OperationResult result = Import(sourcePaths, out bool changed);
            if (changed)
            {
                RequestSnapshot(refresh: true);
            }

            return result;
        });
    }

    public static void RequestFontSnapshot()
    {
        RequestSnapshot(refresh: false);
    }

    public static IReadOnlyList<SubtitleFontFile> GetFontFiles()
    {
        string folderPath = FolderPath;
        if (!Directory.Exists(folderPath))
        {
            return [];
        }

        HashSet<string> enabled = new(AppSettingsModel.EnabledFonts, StringComparer.OrdinalIgnoreCase);
        List<SubtitleFontFile> files = [];
        CollectFontFiles(folderPath, string.Empty, enabled, files);
        files.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase));
        return files;
    }

    public static void SetEnabledPaths(IReadOnlyList<string> relativePaths, bool enabled)
    {
        if (relativePaths.Count == 0)
        {
            return;
        }

        HashSet<string> names = new(AppSettingsModel.EnabledFonts, StringComparer.OrdinalIgnoreCase);
        foreach (string relativePath in relativePaths)
        {
            if (string.IsNullOrEmpty(relativePath))
            {
                continue;
            }

            if (enabled)
            {
                names.Add(relativePath);
            }
            else
            {
                names.Remove(relativePath);
            }
        }

        AppSettingsModel.EnabledFonts = [.. names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase)];
        RequestSnapshot(refresh: true);
    }

    private static void RequestSnapshot(bool refresh)
    {
        bool shouldStartWorker;
        lock (_refreshLock)
        {
            if (!refresh && _snapshotRequested)
            {
                return;
            }

            _snapshotRequested = true;
            _isRefreshPending = true;
            shouldStartWorker = !_isRefreshing;
            if (shouldStartWorker)
            {
                _isRefreshing = true;
            }
        }

        if (shouldStartWorker)
        {
            TaskDispatcher.LongRunningThreadPool.Submit(RefreshSnapshotWorker);
        }
    }

    private static void RefreshSnapshotWorker()
    {
        while (true)
        {
            lock (_refreshLock)
            {
                if (!_isRefreshPending)
                {
                    _isRefreshing = false;
                    return;
                }

                _isRefreshPending = false;
            }

            SubtitleFontCatalog.SetFontPaths(GetEnabledPaths());
            SubtitleFontSnapshot snapshot = SubtitleFontCatalog.GetSnapshot();

            lock (_refreshLock)
            {
                if (_isRefreshPending)
                {
                    continue;
                }

                if (_lastEmittedSnapshot == snapshot)
                {
                    continue;
                }

                _lastEmittedSnapshot = snapshot;
                _fontsChangedLiveData.Emit(snapshot);
            }
        }
    }

    private static IReadOnlyList<string> GetEnabledPaths()
    {
        List<string> paths = [];
        foreach (SubtitleFontFile file in GetFontFiles())
        {
            if (file.IsEnabled)
            {
                paths.Add(file.Path);
            }
        }

        return paths;
    }

    private static OperationResult Import(IReadOnlyList<string> sourcePaths, out bool changed)
    {
        changed = false;
        OperationResult created = EnsureFolder();
        if (!created.IsSuccessful)
        {
            return created;
        }

        string folderPath = FolderPath;
        string? failure = null;
        foreach (string sourcePath in sourcePaths)
        {
            string name = Path.GetFileName(sourcePath);
            if (!_supportedExtensions.Contains(Path.GetExtension(name)))
            {
                continue;
            }

            string destinationPath = Path.Combine(folderPath, name);
            if (string.Equals(sourcePath, destinationPath, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                File.Copy(sourcePath, destinationPath, overwrite: true);
                changed = true;
            }
            catch (Exception ex)
            {
                failure ??= $"'{name}' could not be imported: {ex.Message}";
            }
        }

        if (failure is not null)
        {
            return OperationResult.Failure(failure);
        }

        Logger.I(TAG, $"{sourcePaths.Count} picked file(s) were imported into '{folderPath}'");
        return OperationResult.Success();
    }

    private static void CollectFontFiles(string folderPath, string relativeFolder, HashSet<string> enabled, List<SubtitleFontFile> files)
    {
        string[] paths;
        try
        {
            paths = Directory.GetFiles(folderPath);
        }
        catch (Exception ex)
        {
            Logger.E(TAG, $"The folder '{folderPath}' could not be read", ex);
            return;
        }

        foreach (string path in paths)
        {
            string name = Path.GetFileName(path);
            if (!_supportedExtensions.Contains(Path.GetExtension(name)))
            {
                continue;
            }

            string relativePath = Path.Combine(relativeFolder, name);
            files.Add(new SubtitleFontFile(relativePath, path, enabled.Contains(relativePath)));
        }

        string[] folders;
        try
        {
            folders = Directory.GetDirectories(folderPath);
        }
        catch (Exception ex)
        {
            Logger.E(TAG, $"The subfolders of '{folderPath}' could not be read", ex);
            return;
        }

        foreach (string folder in folders)
        {
            CollectFontFiles(folder, Path.Combine(relativeFolder, Path.GetFileName(folder)), enabled, files);
        }
    }
}

/// <summary>
/// One file under the fonts folder, named by its path below that folder rather than by the family it carries inside —
/// which is also what is remembered when it is turned on, since two subfolders may each hold a file of the same name.
/// </summary>
internal readonly record struct SubtitleFontFile(string RelativePath, string Path, bool IsEnabled);