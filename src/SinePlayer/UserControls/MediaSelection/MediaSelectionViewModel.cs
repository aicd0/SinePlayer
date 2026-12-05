// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.UI.Xaml.Controls;

using SinePlayer.Common.Constants;
using SinePlayer.Core.Common.Utils;
using SinePlayer.Data.Database;
using SinePlayer.Data.Models.Favorite;
using SinePlayer.Data.Models.Media;
using SinePlayer.Data.Models.Misc;
using SinePlayer.ViewModels;

namespace SinePlayer.UserControls.MediaSelection;

internal sealed partial class MediaSelectionViewModel : INotifyPropertyChanged
{
    private readonly Func<int> _totalItemCountProvider;
    private readonly List<MediaItemViewModel> _selectedItems = [];
    private readonly List<MediaModel> _selectedMedia = [];
    private int _selectionResolutionVersion = 0;
    private Task _selectionResolutionTask = Task.CompletedTask;

    public MediaSelectionViewModel(Func<int> totalItemCountProvider)
    {
        _totalItemCountProvider = totalItemCountProvider;
        _isIncludeCollectionMedia = AppDB.MainRegistry.CreateKey(RegistryNames.STATE)
            .GetValueOrDefault(RegistryNames.StateKey.SELECTION_INCLUDE_COLLECTION_MEDIA, false);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool _isSelectMode = false;
    public bool IsSelectMode
    {
        get => _isSelectMode;
        set
        {
            _isSelectMode = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelectMode)));
        }
    }

    private ListViewSelectionMode _mediaItemSelectionMode = ListViewSelectionMode.None;
    public ListViewSelectionMode MediaItemSelectionMode
    {
        get => _mediaItemSelectionMode;
        set
        {
            _mediaItemSelectionMode = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MediaItemSelectionMode)));
        }
    }

    private bool _isIncludeCollectionMedia;
    public bool IsIncludeCollectionMedia
    {
        get => _isIncludeCollectionMedia;
        set
        {
            _isIncludeCollectionMedia = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsIncludeCollectionMedia)));
        }
    }

    private bool _isAnyMediaSelected = false;
    public bool IsAnyMediaSelected
    {
        get => _isAnyMediaSelected;
        set
        {
            _isAnyMediaSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsAnyMediaSelected)));
        }
    }

    private bool _isCommandBarSelectAllToggled = false;
    public bool IsCommandBarSelectAllToggled
    {
        get => _isCommandBarSelectAllToggled;
        set
        {
            _isCommandBarSelectAllToggled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCommandBarSelectAllToggled)));
        }
    }

    private bool _isCommandBarFavoriteEnabled = false;
    public bool IsCommandBarFavoriteEnabled
    {
        get => _isCommandBarFavoriteEnabled;
        set
        {
            _isCommandBarFavoriteEnabled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCommandBarFavoriteEnabled)));
        }
    }

    private bool _isCommandBarUnFavoriteEnabled = false;
    public bool IsCommandBarUnFavoriteEnabled
    {
        get => _isCommandBarUnFavoriteEnabled;
        set
        {
            _isCommandBarUnFavoriteEnabled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCommandBarUnFavoriteEnabled)));
        }
    }

    private bool _isCommandBarHideEnabled = false;
    public bool IsCommandBarHideEnabled
    {
        get => _isCommandBarHideEnabled;
        set
        {
            _isCommandBarHideEnabled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCommandBarHideEnabled)));
        }
    }

    private bool _isCommandBarUnHideEnabled = false;
    public bool IsCommandBarUnHideEnabled
    {
        get => _isCommandBarUnHideEnabled;
        set
        {
            _isCommandBarUnHideEnabled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCommandBarUnHideEnabled)));
        }
    }

    public async Task<IReadOnlyList<MediaModel>> GetSelectedMedia()
    {
        await _selectionResolutionTask;
        return (List<MediaModel>)[.. _selectedMedia];
    }

    public void SetSelectMode(bool enabled)
    {
        if (IsSelectMode == enabled)
        {
            return;
        }

        IsSelectMode = enabled;
        MediaItemSelectionMode = enabled ? ListViewSelectionMode.Multiple : ListViewSelectionMode.None;
        _selectedItems.Clear();
        ResolveSelection();
    }

    public void SetIncludeCollectionMedia(bool enabled)
    {
        if (IsIncludeCollectionMedia == enabled)
        {
            return;
        }

        IsIncludeCollectionMedia = enabled;
        AppDB.MainRegistry.CreateKey(RegistryNames.STATE)
            .Set(RegistryNames.StateKey.SELECTION_INCLUDE_COLLECTION_MEDIA, enabled);
        ResolveSelection();
    }

    public void SetSelection(IEnumerable<MediaItemViewModel> selectedItems)
    {
        _selectedItems.Clear();
        _selectedItems.AddRange(selectedItems);
        ResolveSelection();
    }

    public void UpdateCommandBarButtonStates()
    {
        IEnumerable<MediaModel> selectedMedia = _selectedMedia.Distinct();
        bool allSelected = _selectedItems.DistinctBy(x => x.Media).Count() == _totalItemCountProvider();
        bool anySelected = false;
        bool favoriteEnabled = false;
        bool unfavoriteEnabled = false;
        bool hideEnabled = false;
        bool unhideEnabled = false;

        IReadOnlySet<long>? favoriteIds = null;
        foreach (MediaModel media in selectedMedia)
        {
            favoriteIds ??= FavoriteModel.Instance.GetAllMediaIds();
            anySelected = true;

            if (favoriteIds.Contains(media.Id))
            {
                unfavoriteEnabled = true;
            }
            else
            {
                favoriteEnabled = true;
            }

            if (media.IsHidden)
            {
                unhideEnabled = true;
            }
            else
            {
                hideEnabled = true;
            }
        }

        IsAnyMediaSelected = anySelected;
        IsCommandBarSelectAllToggled = allSelected;
        IsCommandBarFavoriteEnabled = favoriteEnabled;
        IsCommandBarUnFavoriteEnabled = unfavoriteEnabled;
        IsCommandBarHideEnabled = hideEnabled;
        IsCommandBarUnHideEnabled = unhideEnabled;
    }

    private void ResolveSelection()
    {
        int version = ++_selectionResolutionVersion;
        List<MediaModel> direct = [.. _selectedItems.Select(x => x.Media)];
        _selectedMedia.Clear();
        _selectedMedia.AddRange(direct);

        if (IsIncludeCollectionMedia && IsSelectMode)
        {
            Task resolution = ResolveSelectionCore(direct, version);
            _selectionResolutionTask = resolution;
            CoroutineUtils.Run(() => resolution);
        }
        else
        {
            _selectionResolutionTask = Task.CompletedTask;
        }

        UpdateCommandBarButtonStates();
    }

    private async Task ResolveSelectionCore(List<MediaModel> direct, int version)
    {
        List<long> collectionIds = [.. direct
            .Where(x => x.IsCollection)
            .Select(x => x.Id)];
        if (collectionIds.Count == 0)
        {
            return;
        }

        List<long> memberIds = await CollectionModel.GetMemberMediaIds(collectionIds);
        List<MediaModel> members = await MediaModel.BatchFromId(memberIds);

        if (version != _selectionResolutionVersion)
        {
            return;
        }

        HashSet<long> seen = [.. direct.Select(x => x.Id)];
        _selectedMedia.Clear();
        _selectedMedia.AddRange(direct);
        _selectedMedia.AddRange(members.Where(x => !x.IsCollection && seen.Add(x.Id)));
        UpdateCommandBarButtonStates();
    }
}
