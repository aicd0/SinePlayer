// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;

using SinePlayer.Common.Actions;
using SinePlayer.Common.Localization;
using SinePlayer.Core.Common.Lifecycle;
using SinePlayer.Core.Common.Threading;
using SinePlayer.Core.Common.Utils;
using SinePlayer.Data.Models.Media;
using SinePlayer.Data.Models.Misc;
using SinePlayer.Data.Models.Playback;
using SinePlayer.ViewModels;

namespace SinePlayer.Views.Pages.Sidebar.MediaInfo;

internal partial class MediaInfoPageViewModel : INotifyPropertyChanged
{
    private const int MAX_TAG_SUGGESTIONS = 9;

    public event PropertyChangedEventHandler? PropertyChanged;

    private ActionHandler _actionHandler = ActionHandler.Dummy;
    private readonly List<(MediaModel Model, string Title)> _targetSnapshots = [];
    private MediaModel? _rootMedia;
    private MediaModel? _selectedMedia;
    private List<MediaModel> _containingCollections = [];
    private int _tagSuggestionRequestId = 0;

    private bool _isEmpty = true;
    public bool IsEmpty
    {
        get => _isEmpty;
        set
        {
            if (_isEmpty == value)
            {
                return;
            }

            _isEmpty = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEmpty)));
        }
    }

    private bool _isTargetSelectorVisible = false;
    public bool IsTargetSelectorVisible
    {
        get => _isTargetSelectorVisible;
        private set
        {
            if (_isTargetSelectorVisible == value)
            {
                return;
            }

            _isTargetSelectorVisible = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTargetSelectorVisible)));
        }
    }

    private int _selectedTargetIndex = -1;
    public int SelectedTargetIndex
    {
        get => _selectedTargetIndex;
        private set
        {
            if (_selectedTargetIndex == value)
            {
                return;
            }

            _selectedTargetIndex = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedTargetIndex)));
        }
    }

    private bool _isMedia = false;
    public bool IsMedia
    {
        get => _isMedia;
        private set
        {
            if (_isMedia == value)
            {
                return;
            }

            _isMedia = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsMedia)));
        }
    }

    private string _mediaTitle1 = string.Empty;
    public string MediaTitle1
    {
        get => _mediaTitle1;
        set
        {
            if (_mediaTitle1 == value)
            {
                return;
            }

            _mediaTitle1 = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MediaTitle1)));
        }
    }

    private string _mediaTitle2 = string.Empty;
    public string MediaTitle2
    {
        get => _mediaTitle2;
        set
        {
            if (_mediaTitle2 == value)
            {
                return;
            }

            _mediaTitle2 = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MediaTitle2)));
        }
    }

    private string _releaseDateText = string.Empty;
    public string ReleaseDateText
    {
        get => _releaseDateText;
        set
        {
            if (_releaseDateText == value)
            {
                return;
            }

            _releaseDateText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ReleaseDateText)));
        }
    }

    private double _rating;
    public double Rating
    {
        get => _rating;
        set
        {
            if (_rating == value)
            {
                return;
            }

            _rating = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rating)));
        }
    }

    private string _mediaDir = string.Empty;
    public string MediaDir
    {
        get => _mediaDir;
        set
        {
            if (_mediaDir == value)
            {
                return;
            }

            _mediaDir = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MediaDir)));
        }
    }

    private string? _coverImageUri = null;
    public string? CoverImageUri
    {
        get => _coverImageUri;
        private set
        {
            if (_coverImageUri == value)
            {
                return;
            }

            _coverImageUri = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CoverImageUri)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCoverImageVisible)));
        }
    }

    private bool _hasAnyTags = false;
    public bool HasAnyTags
    {
        get => _hasAnyTags;
        set
        {
            if (_hasAnyTags == value)
            {
                return;
            }

            _hasAnyTags = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasAnyTags)));
        }
    }

    public MediaModel? Media => _selectedMedia;
    public PlayQueueModel PlayQueue { get; set; } = PlayQueueModel.CreateEmpty();
    public PlaybackModel? Playback { get; set; }
    public bool IsCoverImageVisible => !string.IsNullOrEmpty(CoverImageUri);
    public ObservableCollection<MediaModel> Targets { get; } = [];
    public ObservableCollection<TagCollectionViewModel> MediaTags { get; } = [];
    public ObservableCollection<string> TagSuggestions { get; } = [];

    public readonly MutableLiveData<string> MediaDescriptionLiveData = new();
    public readonly MutableLiveData<CompletionStatusEnum> CompletionStatusLiveData = new();

    public void Initialize(ActionHandler actionHandler)
    {
        _actionHandler = actionHandler;
    }

    public void SetMedia(MediaModel? media)
    {
        if (_rootMedia == media)
        {
            return;
        }

        _rootMedia = media;
        _containingCollections = [];
        SyncTargets();
        RefreshTargets();
    }

    public void OnMediaUpdated(IEnumerable<long> ids)
    {
        HashSet<long> updatedIds = [.. ids];
        if (!Targets.Any(x => updatedIds.Contains(x.Id)))
        {
            return;
        }

        SyncTargets();

        if (_selectedMedia is { } selected && updatedIds.Contains(selected.Id))
        {
            LoadMediaInfo();
        }
    }

    public void RefreshTargets()
    {
        MediaModel? root = _rootMedia;
        if (root is null || root.Id < 0)
        {
            return;
        }

        CoroutineUtils.Run(async () =>
        {
            IReadOnlySet<long> collectionIds = await CollectionModel.GetCollectionIdsContainingAll((List<long>)[root.Id]);
            List<MediaModel> collections = await MediaModel.BatchFromId(collectionIds);
            collections.Sort((a, b) =>
            {
                int result = string.Compare(a.Title, b.Title, ignoreCase: true);
                return result != 0 ? result : a.Id.CompareTo(b.Id);
            });
            await MainThreadUtils.RunInMainThread(() =>
            {
                if (_rootMedia != root)
                {
                    return;
                }

                _containingCollections = collections;
                SyncTargets();
            });
        });
    }

    public void SetSelectedTargetIndex(int index)
    {
        if (index < 0 || index >= Targets.Count || index == _selectedTargetIndex)
        {
            return;
        }

        SetSelectedTarget(Targets[index]);
    }

    public bool AddNewTags(string command)
    {
        MediaModel? media = _selectedMedia;
        if (media is null || string.IsNullOrWhiteSpace(command))
        {
            return false;
        }

        command = command.ReplaceLineEndings(string.Empty);
        string key = string.Empty;
        string value = command;
        bool overwriteMode = false;
        for (int i = 0; i < command.Length; i++)
        {
            char c = command[i];
            if (LocalizationUtils.Commas.Contains(c))
            {
                break;
            }
            else if (LocalizationUtils.Colons.Contains(c))
            {
                key = command[..i];
                overwriteMode = i + 1 < command.Length && LocalizationUtils.Colons.Contains(command[i + 1]);
                value = command[(overwriteMode ? i + 2 : i + 1)..];
                break;
            }
        }

        key = key.Trim();
        if (string.IsNullOrEmpty(key))
        {
            key = StringResourceProvider.Instance.Default;
        }

        string[] values = value.Split(LocalizationUtils.Commas, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Dictionary<string, HashSet<string>> tags = media.TagsCopy;
        tags.TryGetValue(key, out HashSet<string>? existingCategoryTags);
        HashSet<string>? previousCategoryTags = existingCategoryTags is null ? null : [.. existingCategoryTags];
        if (existingCategoryTags is null)
        {
            existingCategoryTags = [];
            tags.Add(key, existingCategoryTags);
        }

        if (overwriteMode)
        {
            existingCategoryTags.Clear();
        }

        foreach (string tag in values)
        {
            existingCategoryTags.Add(tag);
        }

        HashSet<TagKey> addedTags = [];
        foreach (string tag in values)
        {
            if (previousCategoryTags is null || !previousCategoryTags.Contains(tag))
            {
                addedTags.Add(new(key, tag));
            }
        }

        CoroutineUtils.Run(async () =>
        {
            await media.SetTags(tags);
            if (addedTags.Count > 0)
            {
                TagHistoryModel.Instance.Record(addedTags);
            }
        });
        return true;
    }

    public void UpdateTagSuggestions(string text)
    {
        int requestId = ++_tagSuggestionRequestId;
        CoroutineUtils.Run(async () =>
        {
            List<string> suggestions = await SearchTagHistory(text);
            if (requestId != _tagSuggestionRequestId)
            {
                return;
            }

            TagSuggestions.Clear();
            foreach (string suggestion in suggestions)
            {
                TagSuggestions.Add(suggestion);
            }
        });
    }

    public void Reload()
    {
        LoadMediaInfo();
    }

    private void SyncTargets()
    {
        List<MediaModel> desiredTargets = [];
        if (_rootMedia is { } root)
        {
            desiredTargets.Add(root);
            desiredTargets.AddRange(_containingCollections);
        }

        if (TargetsMatch(desiredTargets))
        {
            return;
        }

        MediaModel? selected = _selectedMedia;
        if (selected is null || !desiredTargets.Contains(selected))
        {
            selected = desiredTargets.Count > 0 ? desiredTargets[0] : null;
        }

        _targetSnapshots.Clear();
        Targets.Clear();
        foreach (MediaModel target in desiredTargets)
        {
            Targets.Add(target);
            _targetSnapshots.Add((target, target.Title));
        }

        IsTargetSelectorVisible = Targets.Count > 1;

        // Target items were replaced, so the selector binding must be reapplied even if the selection is unchanged.
        SelectedTargetIndex = -1;
        SetSelectedTarget(selected);
    }

    private bool TargetsMatch(List<MediaModel> desiredTargets)
    {
        if (desiredTargets.Count != _targetSnapshots.Count)
        {
            return false;
        }

        for (int i = 0; i < desiredTargets.Count; i++)
        {
            MediaModel target = desiredTargets[i];
            (MediaModel model, string title) = _targetSnapshots[i];
            if (target != model || target.Title != title)
            {
                return false;
            }
        }

        return true;
    }

    private void SetSelectedTarget(MediaModel? target)
    {
        int index = target is null ? -1 : Targets.IndexOf(target);
        if (index < 0)
        {
            target = Targets.Count > 0 ? Targets[0] : null;
            index = target is null ? -1 : 0;
        }

        if (_selectedMedia == target && _selectedTargetIndex == index)
        {
            return;
        }

        bool selectionChanged = _selectedMedia != target;
        _selectedMedia = target;
        SelectedTargetIndex = index;
        if (selectionChanged)
        {
            LoadMediaInfo();
        }
    }

    private void LoadMediaInfo()
    {
        MediaModel? media = _selectedMedia;
        if (media == null)
        {
            IsEmpty = true;
            return;
        }

        IsEmpty = false;

        if (media.Title1.Length == 0)
        {
            MediaTitle1 = media.Title;
            MediaTitle2 = string.Empty;
        }
        else
        {
            MediaTitle1 = media.Title1;
            MediaTitle2 = media.Title2;
        }

        ReleaseDateText = media.ReleaseDate is { } releaseDate ?
            ReleaseDateFormatEnumExt.Format(
                releaseDate,
                ReleaseDateFormatEnumExt.StringToReleaseDateFormat(media.GetExt(MediaExt.RELEASE_DATE_FORMAT))) :
            string.Empty;

        MediaDescriptionLiveData.Emit(media.Description);

        MediaDir = media.Location;
        IsMedia = !media.IsCollection;
        CoverImageUri = MediaExt.GetCoverImageUri(media);

        TagCollectionViewModel.Update(MediaTags, media, _actionHandler);
        HasAnyTags = MediaTags.Count > 0;
        CompletionStatusLiveData.Emit(media.CompletionStatus);

        int rating = media.Rating;
        Rating = rating >= 0 ? rating * 0.05F : -1.0;
    }

    private async Task<List<string>> SearchTagHistory(string text)
    {
        text = text.Trim();
        if (text.IndexOfAny(LocalizationUtils.Commas) >= 0)
        {
            return [];
        }

        string categoryPrefix = string.Empty;
        string separator = ": ";
        string query = text;

        int colonIndex = text.IndexOfAny(LocalizationUtils.Colons);
        if (colonIndex >= 0)
        {
            categoryPrefix = text[..colonIndex].Trim();
            bool overwrite = colonIndex + 1 < text.Length && Array.IndexOf(LocalizationUtils.Colons, text[colonIndex + 1]) >= 0;
            int separatorLength = overwrite ? 2 : 1;
            separator = text.Substring(colonIndex, separatorLength) + " ";
            query = text[(colonIndex + separatorLength)..].Trim();
        }

        List<string> suggestions = [];
        await foreach (TagHistoryEntry entry in TagHistoryModel.Instance.Search(categoryPrefix, query))
        {
            suggestions.Add($"{entry.Category}{separator}{entry.Tag}");
            if (suggestions.Count >= MAX_TAG_SUGGESTIONS)
            {
                break;
            }
        }

        return suggestions;
    }
}
